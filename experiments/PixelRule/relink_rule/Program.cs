using System.Text.Json;
using DetectView;
using TrackerX = DetectView.X.Tracker;

// 사용: RelinkRule <tracks.jsonl> <zones.json> <full|app>
// 끊긴 트랙 다시 잇기 변형을 견준다 (2026-12-12). TrackerCheck tracks 가 남긴 프레임별 박스(앱 재생 루프와 같은 검출 · DuplicateBoxes 뒤)를
// 추적기에 다시 넣고, 앱 유고 규칙(IncidentRules.cs 그대로)을 돌린다. 추적기에 안 넣은 프레임(state 가 ok 아님)은 건너뛰고
// 화면 구간(seg)이 바뀐 첫 프레임에서 비운다 — TrackExport 와 같은 순서.
//   orig = 파일에 적힌 번호 그대로 · app = 앱 Tracker 를 다시 돌림(orig 와 같아야 한다 — 하네스 확인) ·
//   x0 = 변형 추적기에서 새 기능 끔(app 과 같아야 한다) · rest = 다시 이을 때 자리 잡은 박스도 본다(make_variant.py) ·
//   shrink = 마지막 박스가 자리 잡은 박스의 0.8 넓이 이하일 때만(가려져 좁아진 흔적) · shrink32 = 거기에 자리 잡은 박스 √(W·H) ≥ 32px
// 구역: full = 화면 전체를 차로 구역 하나로 · app = zones.json 의 초안을 앱이 읽는 대로(차로 · 갓길 · 정지선·대기 — 파일에 없는 영상은 화면 전체)
// 변형마다 JSON 한 줄: 트랙 수 · 이어 붙인 곳(joins — 새 번호 하나에 파일의 번호가 바뀐 자리) · 쪼갠 수 · 선언 · 끝
var path = args[0];
string zmode = args[2];
ZoneShape[] full = [new ZoneShape(1, RoiKind.Lane, [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])];
Dictionary<int, ZoneShape[]>? bySeg = null;
if (zmode == "app")
{
    using var zdoc = JsonDocument.Parse(File.ReadAllText(args[1]));
    if (zdoc.RootElement.TryGetProperty(Path.GetFileNameWithoutExtension(path), out var segs))
    {
        bySeg = [];
        foreach (var sp in segs.EnumerateObject())
        {
            var list = new List<ZoneShape>();
            foreach (var z in sp.Value.EnumerateArray())
            {
                RoiKind k = z[0].GetString() switch
                {
                    "lane" => RoiKind.Lane, "shoulder" => RoiKind.Shoulder, "stopline" => RoiKind.Stopline,
                    var s => throw new ArgumentException($"구역 유형을 모름: {s}"),
                };
                list.Add(new ZoneShape(list.Count + 1, k, [.. z[1].EnumerateArray().Select(p => new RoiPoint(p[0].GetDouble(), p[1].GetDouble()))]));
            }
            bySeg[int.Parse(sp.Name)] = [.. list];
        }
    }
}
else if (zmode != "full") throw new ArgumentException($"구역 모드를 모름: {zmode}");

var vars = new List<Variant>
{
    new("orig", null),
    new("app", new AppTracker(new Tracker())),
    new("x0", new XTracker(new TrackerX())),
    new("rest", new XTracker(new TrackerX { RelinkRest = true })),
    new("shrink", new XTracker(new TrackerX { RelinkRest = true, RestShrink = 0.8 })),
    new("shrink32", new XTracker(new TrackerX { RelinkRest = true, RestShrink = 0.8, RestMinSize = 32 })),
};
int fw = 0, fh = 0, lastSeg = 0;
bool first = true;
foreach (var line in File.ReadLines(path))
{
    using var doc = JsonDocument.Parse(line);
    var r = doc.RootElement;
    if (first) { fw = r.GetProperty("fw").GetInt32(); fh = r.GetProperty("fh").GetInt32(); first = false; continue; }
    int seg = r.GetProperty("seg").GetInt32();
    if (seg != lastSeg)
    {
        foreach (var v in vars) v.Inc.Reset();
        lastSeg = seg;
    }
    if (r.GetProperty("state").GetString() != "ok") continue;
    var zones = bySeg == null ? full : bySeg.TryGetValue(seg, out var zs) ? zs : throw new InvalidDataException($"구역 파일에 화면 구간 {seg} 이 없음");
    double ms = r.GetProperty("ms").GetDouble();
    var raw = new List<Det>();
    var origIds = new List<int>();
    var origStill = new List<bool>();
    foreach (var d in r.GetProperty("dets").EnumerateArray())
    {
        var a = d.EnumerateArray().ToArray();
        raw.Add(new Det(a[3].GetDouble(), a[4].GetDouble(), a[5].GetDouble(), a[6].GetDouble(), a[1].GetString()!, a[2].GetDouble()));
        origIds.Add(a[0].GetInt32());
        origStill.Add(a[7].GetInt32() == 1);
    }
    foreach (var v in vars)
    {
        if (v.Seg != seg) { v.Tr?.Reset(); v.Seg = seg; }
        List<Det> dets = v.Tr == null
            ? [.. raw.Select((d, i) => d with { TrackId = origIds[i], Stationary = origStill[i] })]
            : v.Tr.Update(raw, ms, fw, fh);
        for (int i = 0; i < dets.Count; i++)
        {
            int id = dets[i].TrackId, o = origIds[i];
            if (v.LastOrig.TryGetValue(id, out var prev) && prev != o)
                v.Joins.Add(new { id, from = prev, to = o, ms, gap = ms - v.LastMs[id] });
            if (v.FirstNew.TryGetValue(o, out var fn) && fn != id) v.Splits.Add(o);
            v.FirstNew.TryAdd(o, id);
            v.LastOrig[id] = o; v.LastMs[id] = ms; v.LastBox[id] = dets[i];
            v.Ids.Add(id);
        }
        foreach (var e in v.Inc.Update(dets, zones, ms, fw, fh))
        {
            if (e.Kind == ZoneEventKind.Incident)
            {
                int i = dets.FindIndex(d => d.TrackId == e.TrackId);
                var b = dets[i];
                v.Decl.Add(new { orig = origIds[i], id = e.TrackId, ms = e.Ms, dwell = e.DwellMs, kind = e.ZoneKind.ToString(), seg, box = new[] { b.X, b.Y, b.W, b.H } });
            }
            else if (e.Kind == ZoneEventKind.IncidentEnd)
            {
                var b = v.LastBox[e.TrackId];
                v.Ends.Add(new { id = e.TrackId, orig = v.LastOrig[e.TrackId], ms = e.Ms, note = e.Note, lost = e.Lost, seg, box = new[] { b.X, b.Y, b.W, b.H } });
            }
        }
    }
}
foreach (var v in vars)
    Console.WriteLine(JsonSerializer.Serialize(new { name = v.Name, tracks = v.Ids.Count, joins = v.Joins, splits = v.Splits.Count, decl = v.Decl, ends = v.Ends }));

internal interface ITrack { List<Det> Update(List<Det> dets, double ms, int w, int h); void Reset(); }
internal sealed class AppTracker(Tracker t) : ITrack
{
    public List<Det> Update(List<Det> dets, double ms, int w, int h) => t.UpdateTagged(dets, ms, w, h);
    public void Reset() => t.Reset();
}
internal sealed class XTracker(TrackerX t) : ITrack
{
    public List<Det> Update(List<Det> dets, double ms, int w, int h) => t.UpdateTagged(dets, ms, w, h);
    public void Reset() => t.Reset();
}
internal sealed class Variant(string name, ITrack? tr)
{
    public string Name { get; } = name;
    public ITrack? Tr { get; } = tr;
    public IncidentDetector Inc { get; } = new();
    public int Seg { get; set; }
    public HashSet<int> Ids { get; } = [];
    public Dictionary<int, int> LastOrig { get; } = [];
    public Dictionary<int, double> LastMs { get; } = [];
    public Dictionary<int, Det> LastBox { get; } = [];
    public Dictionary<int, int> FirstNew { get; } = [];
    public HashSet<int> Splits { get; } = [];
    public List<object> Joins { get; } = [];
    public List<object> Decl { get; } = [];
    public List<object> Ends { get; } = [];
}

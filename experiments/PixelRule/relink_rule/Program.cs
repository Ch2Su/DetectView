using System.Text.Json;
using DetectView;

// 사용: RelinkRule <tracks.jsonl> <zones.json> <full|app>
// 끊긴 트랙 다시 잇기 변형을 견준다 (2026-12-12). TrackerCheck tracks 가 남긴 프레임별 박스(앱 재생 루프와 같은 검출 · DuplicateBoxes 뒤)를
// 추적기에 다시 넣고, 앱 유고 규칙(IncidentRules.cs 그대로)을 돌린다. 추적기에 안 넣은 프레임(state 가 ok 아님)은 건너뛰고
// 화면 구간(seg)이 바뀐 첫 프레임에서 비운다 — TrackExport 와 같은 순서(프레임이 없어 앱의 AnalysisPipeline 을 그대로 못 쓴다: 화면 전환·움직임 판정은
// 내보낼 때 그 클래스가 낸 seg·state 를 읽는다).
//   orig = 파일에 적힌 번호 그대로(앱에 넣기 전 추적기가 낸 것) · off = 앱 Tracker 에서 자리 잡은 박스를 끔(orig 와 같아야 한다 — 하네스 확인) ·
//   rest = 다시 이을 때 자리 잡은 박스를 조건 없이 · shrink = 마지막 박스가 그 박스의 0.8 넓이 이하일 때만(가려져 좁아진 흔적) ·
//   lost15 = 앱 추적기(거기에 자리 잡은 박스 √(W·H) ≥ 32px — 2026-12-13 앱에 넣음, 그 전 이름 shrink32 · app)에 12-13 전 유고 규칙 ·
//   app = 앱 기본값(추적기 · 유고 규칙 모두 — 선언된 후보를 5초까지 기다림, IncidentOptions.DeclaredLostMs · 2단계, 12-13 앱에 넣음 · 그 전 이름 hold5) ·
//   hold10 = 앱 추적기에 선언된 후보를 10초까지 기다리게
// orig · off · rest · shrink · lost15 의 유고 규칙은 12-13 전 것(DeclaredLostMs 0 — 선언한 후보도 1.5초에 끝)으로 묶어 둔다 — 1단계(다시 잇기) 표가 그대로 다시 나오게
// 구역: full = 화면 전체를 차로 구역 하나로 · app = zones.json 의 초안을 앱이 읽는 대로(차로 · 갓길 · 정지선·대기 — 파일에 없는 영상은 화면 전체)
// 변형마다 JSON 한 줄: 트랙 수 · 이어 붙인 곳(joins — 새 번호 하나에 파일의 번호가 바뀐 자리) · 쪼갠 수 · 선언 · 끝
// (끝의 ms 는 행의 시각, at 은 그 행이 나온 프레임 — 화면 구간이 바뀔 때 · 영상 끝에서 열린 후보도 끝으로 적는다) ·
// on = 선언된 번호마다 머리줄 '⚠ 유고 후보 N' 에 들어 있던 시간(ms — 프레임 사이 시간은 뒤 프레임 것으로)을 그 차가 보인 동안(seen) ·
//      안 보이다 다시 보인 공백(bridged — 이어 준 가림 · 깜빡임) · 마지막으로 본 뒤 끝 행까지(tail — 끝을 기다린 시간)로 나눠 · end = 영상 마지막 시각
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

var before = new IncidentOptions { DeclaredLostMs = 0 };
var vars = new List<Variant>
{
    new("orig", null, before),
    new("off", new Tracker { RestWindowMs = 0 }, before),
    new("rest", new Tracker { RelinkRestShrink = double.PositiveInfinity, RelinkRestMinSize = 0 }, before),
    new("shrink", new Tracker { RelinkRestMinSize = 0 }, before),
    new("lost15", new Tracker(), before),
    new("app", new Tracker()),
    new("hold10", new Tracker(), new IncidentOptions { DeclaredLostMs = 10000 }),
};
int fw = 0, fh = 0, lastSeg = 0;
double lastMs = 0;
bool first = true;
foreach (var line in File.ReadLines(path))
{
    using var doc = JsonDocument.Parse(line);
    var r = doc.RootElement;
    if (first) { fw = r.GetProperty("fw").GetInt32(); fh = r.GetProperty("fh").GetInt32(); first = false; continue; }
    int seg = r.GetProperty("seg").GetInt32();
    double ms = r.GetProperty("ms").GetDouble();
    if (seg != lastSeg)
    {
        foreach (var v in vars) v.EndAll(v.Inc.Reset("화면 구간 바뀜"), ms, lastSeg);
        lastSeg = seg;
    }
    lastMs = ms;
    if (r.GetProperty("state").GetString() != "ok") continue;
    var zones = bySeg == null ? full : bySeg.TryGetValue(seg, out var zs) ? zs : throw new InvalidDataException($"구역 파일에 화면 구간 {seg} 이 없음");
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
            : v.Tr.UpdateTagged(raw, ms, fw, fh);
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
                v.Active.Add(e.TrackId);
                v.On.TryAdd(e.TrackId, new OnTime { Orig = origIds[i] });
                v.Decl.Add(new { orig = origIds[i], id = e.TrackId, ms = e.Ms, dwell = e.DwellMs, kind = e.ZoneKind.ToString(), seg, box = new[] { b.X, b.Y, b.W, b.H } });
            }
            else if (e.Kind == ZoneEventKind.IncidentEnd) v.EndAll([e], ms, seg);
        }
        if (v.PrevMs >= 0)
            foreach (int id in v.Active)
            {
                var t = v.On[id];
                if (dets.Any(d => d.TrackId == id)) { t.Bridged += t.Run; t.Run = 0; t.Seen += ms - v.PrevMs; }
                else t.Run += ms - v.PrevMs;
            }
        v.PrevMs = ms;
    }
}
foreach (var v in vars) v.EndAll(v.Inc.Reset("영상 끝"), lastMs, lastSeg);
foreach (var v in vars)
    Console.WriteLine(JsonSerializer.Serialize(new { name = v.Name, tracks = v.Ids.Count, joins = v.Joins, splits = v.Splits.Count, decl = v.Decl, ends = v.Ends,
        on = v.On.Select(kv => new { id = kv.Key, orig = kv.Value.Orig, seen = kv.Value.Seen, bridged = kv.Value.Bridged, tail = kv.Value.Tail }), end = lastMs }));

internal sealed class Variant(string name, Tracker? tr, IncidentOptions? io = null)
{
    public string Name { get; } = name;
    public Tracker? Tr { get; } = tr;
    public IncidentDetector Inc { get; } = new(io);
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
    public HashSet<int> Active { get; } = [];
    public Dictionary<int, OnTime> On { get; } = [];
    public double PrevMs { get; set; } = -1;

    public void EndAll(IEnumerable<ZoneEvent> ends, double at, int seg)
    {
        foreach (var e in ends)
        {
            if (Active.Remove(e.TrackId)) { var t = On[e.TrackId]; t.Tail += t.Run; t.Run = 0; }
            var b = LastBox[e.TrackId];
            Ends.Add(new { id = e.TrackId, orig = LastOrig[e.TrackId], ms = e.Ms, at, note = e.Note, lost = e.Lost, seg, box = new[] { b.X, b.Y, b.W, b.H } });
        }
    }
}

internal sealed class OnTime
{
    public int Orig;
    public double Seen, Bridged, Tail, Run;
}

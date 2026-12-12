using System.Text.Json;
using DetectView;
using DetectView.X;

// 사용: QueueRule <tracks.jsonl> "<이름>=<mode>:<Q>:<R>:<onset>:<clue>:<clueR>;…" [<zones.json> <구역 모드>]
//   mode zone(앱 — 차로 구역 안 정지 차량 수) · off(정체 제외 없음) · local(후보 박스 큰 변 × R 안의 정지 차량만)
//   Q 정체로 볼 '자신 말고 정지 차량' 수 · onset 1 이면 세기 시작할 때만 정체를 본다
//   clue r = 자신이 출동 차량이거나 clueR × 박스 큰 변 안에 멈춘 출동 차량이 있으면 정체여도 막지 않는다 · p = 그 안에 사람(정지 여부 무관)
// 구역 파일을 안 주거나 그 영상이 파일에 없으면 화면 전체를 차로 구역 하나로 둔다. 변형마다 선언(트랙:시각ms:멈춘ms)을 한 줄씩 낸다
//   구역 모드 road = 방향별 도로(lane 만 — 갓길 포함) · road+stop = 거기에 신호 대기(stopline) · lane+stop = 갓길(shoulder)을 무시 구역으로 빼서 차로만
var path = args[0];
var specs = args[1].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(v =>
{
    var (name, p) = (v.Split('=')[0], v.Split('=')[1].Split(':'));
    return (name, det: new IncidentDetector(new IncidentOptions
    {
        Mode = p[0], QueueOthers = p.Length > 1 ? int.Parse(p[1]) : 3, Radius = p.Length > 2 ? double.Parse(p[2]) : 3,
        OnsetOnly = p.Length > 3 && p[3] == "1", Clue = p.Length > 4 ? p[4] : "", ClueRadius = p.Length > 5 ? double.Parse(p[5]) : 5,
    }), outv: new List<string>());
}).ToList();
ZoneShape[] zones = [new ZoneShape(1, RoiKind.Lane, [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])];
Dictionary<int, ZoneShape[]>? bySeg = null;
if (args.Length > 3)
{
    string mode = args[3];
    if (mode is not ("road" or "road+stop" or "lane+stop")) throw new ArgumentException($"구역 모드를 모름: {mode}");
    using var zdoc = JsonDocument.Parse(File.ReadAllText(args[2]));
    if (zdoc.RootElement.TryGetProperty(Path.GetFileNameWithoutExtension(path), out var segs))
    {
        bySeg = [];
        foreach (var sp in segs.EnumerateObject())
        {
            var list = new List<ZoneShape>();
            foreach (var z in sp.Value.EnumerateArray())
            {
                string kind = z[0].GetString()!;
                RoiPoint[] pts = [.. z[1].EnumerateArray().Select(p => new RoiPoint(p[0].GetDouble(), p[1].GetDouble()))];
                RoiKind? k = kind switch
                {
                    "lane" => RoiKind.Lane,
                    "stopline" => mode == "road" ? null : RoiKind.Stopline,
                    // lane+stop 은 갓길에 선 차를 빼고 잰다 — 무시 구역으로 둔다(갓길 구역으로 두면 2026-12-12 부터 앱이 '갓길 정차'로 선언한다). road 모드의 차로 구역은 갓길까지 덮는다
                    "shoulder" => mode == "lane+stop" ? RoiKind.Ignore : null,
                    _ => throw new ArgumentException($"구역 유형을 모름: {kind}"),
                };
                if (k is { } kk) list.Add(new ZoneShape(list.Count + 1, kk, pts));
            }
            bySeg[int.Parse(sp.Name)] = [.. list];
        }
    }
}
int fw = 0, fh = 0, lastSeg = 0;
bool first = true;
foreach (var line in File.ReadLines(path))
{
    using var doc = JsonDocument.Parse(line);
    var r = doc.RootElement;
    if (first) { fw = r.GetProperty("fw").GetInt32(); fh = r.GetProperty("fh").GetInt32(); first = false; continue; }
    int seg = r.GetProperty("seg").GetInt32();
    if (seg != lastSeg) { foreach (var s in specs) s.det.Reset(); lastSeg = seg; }
    if (bySeg != null) zones = bySeg.TryGetValue(seg, out var zs) ? zs : throw new InvalidDataException($"구역 파일에 화면 구간 {seg} 이 없음");
    if (r.GetProperty("state").GetString() != "ok") continue;
    double ms = r.GetProperty("ms").GetDouble();
    var dets = new List<Det>();
    foreach (var d in r.GetProperty("dets").EnumerateArray())
    {
        var a = d.EnumerateArray().ToArray();
        dets.Add(new Det(a[3].GetDouble(), a[4].GetDouble(), a[5].GetDouble(), a[6].GetDouble(), a[1].GetString()!, a[2].GetDouble())
                 with { TrackId = a[0].GetInt32(), Stationary = a[7].GetInt32() == 1 });
    }
    foreach (var s in specs)
        foreach (var e in s.det.Update(dets, zones, ms, fw, fh))
            if (e.Kind == ZoneEventKind.Incident) s.outv.Add($"{e.TrackId}:{e.Ms:F0}:{e.DwellMs:F0}");
}
foreach (var s in specs) Console.WriteLine($"{s.name}\t{string.Join(",", s.outv)}");

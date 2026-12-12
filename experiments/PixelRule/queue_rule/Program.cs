using System.Text.Json;
using DetectView;
using DetectView.X;

// 사용: QueueRule <tracks.jsonl> "<이름>=<mode>:<Q>:<R>:<onset>:<clue>:<clueR>;…"
//   mode zone(앱 — 차로 구역 안 정지 차량 수) · off(정체 제외 없음) · local(후보 박스 큰 변 × R 안의 정지 차량만)
//   Q 정체로 볼 '자신 말고 정지 차량' 수 · onset 1 이면 세기 시작할 때만 정체를 본다
//   clue r = 자신이 출동 차량이거나 clueR × 박스 큰 변 안에 멈춘 출동 차량이 있으면 정체여도 막지 않는다 · p = 그 안에 사람(정지 여부 무관)
// 화면 전체를 차로 구역 하나로 두고(실험 데이터엔 구역이 없다) 변형마다 선언(트랙:시각ms:멈춘ms)을 한 줄씩 낸다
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
int fw = 0, fh = 0, lastSeg = 0;
bool first = true;
foreach (var line in File.ReadLines(path))
{
    using var doc = JsonDocument.Parse(line);
    var r = doc.RootElement;
    if (first) { fw = r.GetProperty("fw").GetInt32(); fh = r.GetProperty("fh").GetInt32(); first = false; continue; }
    int seg = r.GetProperty("seg").GetInt32();
    if (seg != lastSeg) { foreach (var s in specs) s.det.Reset(); lastSeg = seg; }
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

using System.Globalization;
using System.Text;
using System.Text.Json;
using DetectView;

// pixelrule: experiments/PixelRule('유고 규칙을 그림으로' — 화소만 보는 모델에 유고 규칙을 가르치는 실험)의 장면에 **앱의 유고 규칙이 내는 판정**을 붙인다.
// 그 실험의 파이썬(rule_task.py)은 규칙을 옮겨 적은 사본으로 학습 장면의 정답을 만든다 — 고정 시험 세트의 정답과 그 사본이 맞는지는 여기서, 루트 IncidentRules.cs 로 낸다.
// 장면은 한 순간이라(구역 + 차량 상자 + 멈춤 여부) 같은 장면을 0~5초 동안 0.5초마다 넣어 5초 지속 조건을 채운 뒤 선언됐는지를 읽는다
// (간격이 LostMs 1.5초를 넘으면 감지기가 '못 본 시간'으로 보고 다시 센다).
//   입력 줄: {"id":"test-0","fw":192,"fh":112,"zones":[{"kind":"lane","pts":[[x,y],...]},...],"vehicles":[{"x":..,"y":..,"w":..,"h":..,"stationary":true},...]}
//   출력 줄: {"id":"test-0","incident":[true,false,...]}   (차량 순서대로)
// 사용: pixelrule <장면.jsonl> <판정.jsonl>
internal static class PixelRuleLabel
{
    public static int Run(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("사용법: pixelrule <장면.jsonl> <판정.jsonl>");
            return 2;
        }
        int scenes = 0, cars = 0, incidents = 0;
        using (var w = new StreamWriter(args[1], false, new UTF8Encoding(false)) { NewLine = "\n" })
        {
            foreach (string line in File.ReadLines(args[0]))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                using var doc = JsonDocument.Parse(line);
                JsonElement root = doc.RootElement;
                string id = root.GetProperty("id").GetString() ?? "";
                int fw = root.GetProperty("fw").GetInt32(), fh = root.GetProperty("fh").GetInt32();

                var zones = new List<ZoneShape>();
                foreach (JsonElement z in root.GetProperty("zones").EnumerateArray())
                {
                    string? key = z.GetProperty("kind").GetString();
                    if (!RoiKinds.TryParse(key, out RoiKind kind)) throw new FormatException($"{id}: 모르는 구역 유형 '{key}'");
                    // 파이썬 쪽과 같은 식(정수 픽셀 / 프레임 크기)이라 0~1 좌표가 비트까지 같다
                    RoiPoint[] pts = z.GetProperty("pts").EnumerateArray().Select(p => new RoiPoint(p[0].GetDouble() / fw, p[1].GetDouble() / fh)).ToArray();
                    zones.Add(new ZoneShape(zones.Count + 1, kind, pts));
                }

                var dets = new List<Det>();
                foreach (JsonElement v in root.GetProperty("vehicles").EnumerateArray())
                    dets.Add(new Det(v.GetProperty("x").GetDouble(), v.GetProperty("y").GetDouble(), v.GetProperty("w").GetDouble(), v.GetProperty("h").GetDouble(), "car", 0.9)
                    { TrackId = dets.Count + 1, Stationary = v.GetProperty("stationary").GetBoolean() });

                var detector = new IncidentDetector();
                for (double ms = 0; ms <= 5000; ms += 500) detector.Update(dets, zones, ms, fw, fh);

                bool[] verdict = dets.Select(d => detector.IsActive(d.TrackId)).ToArray();
                w.WriteLine($"{{\"id\":{JsonSerializer.Serialize(id)},\"incident\":[{string.Join(",", verdict.Select(b => b ? "true" : "false"))}]}}");
                scenes++; cars += dets.Count; incidents += verdict.Count(b => b);
            }
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{args[1]} — 장면 {scenes}개 · 차량 {cars}대 · 유고 후보 {incidents}대 (IncidentDetector, 0~5초 0.5초 간격)"));
        return 0;
    }
}

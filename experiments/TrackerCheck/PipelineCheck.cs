using OpenCvSharp;
using DetectView;
using Tracker = DetectView.Tracker;   // OpenCvSharp.Tracker 와 겹친다

// ⑭ 분석 단계 (AnalysisPipeline — 2026-12-13 재생 루프에서 꺼냈다). 감지기 하나하나는 ⑧~⑬ 이 본다 — 여기는 그것들을 잇는 순서를 본다:
// 추적기 → 유고 규칙이 손으로 이은 것과 같은가, 그리고 루프가 넘기는 깃발들(시크 · 구역 변경 · 조용한 프레임(다시 보기) · 검출 실패한 한 장 · 프레임 없는 끝내기).
// 예전엔 이 순서가 재생 루프 안에 있어 UI 테스트(Test-Incident 의 다시 보기 등)로만 볼 수 있었다.
// 화면은 변하지 않는 회색 한 장이다(화면 전환 감지가 '그대로'로 본다) — 검은 끊김만 검은 장을 넣는다. 화면 식별(뷰)은 ⑫·⑬ 이 본다(여기선 등록부 없이)
static class PipelineCheck
{
    public static void SelfTest(Action<bool, string> check)
    {
        Console.WriteLine("⑭ 분석 단계 (AnalysisPipeline — 추적기·구역 이벤트·유고 규칙을 잇는 순서, 2026-12-13)");
        const int W = 1280, H = 720;
        using var gray = new Mat(H, W, MatType.CV_8UC3, new Scalar(128, 128, 128));
        using var black = new Mat(H, W, MatType.CV_8UC3, new Scalar(0, 0, 0));
        ZoneShape[] zs = [new(1, RoiKind.Lane, [new(0.30, 0.40), new(0.70, 0.40), new(0.70, 0.90), new(0.30, 0.90)])];
        static double Ms(int i) => i * 1000 / 30.0;
        List<Det> Car() => [new Det(0.5 * W - 40, 0.7 * H - 40, 80, 40, "car", 0.9)];   // 차로 안에 멈춘 차 (추적 전 — 번호 없음)
        static string Ev(IEnumerable<ZoneEvent>? es) => es == null ? "없음" : string.Join(" · ", es.Select(e => $"{e.CsvEvent}@{e.Ms:0}{(e.Note.Length > 0 ? $"({e.Note})" : "")}"));
        static bool Is(List<ZoneEvent>? es, params ZoneEventKind[] kinds) => (es?.Count ?? 0) == kinds.Length && kinds.Select((k, i) => es![i].Kind == k).All(b => b);

        // 1) 차로에 멈춘 차 10초 — 손으로 이은 것(추적기 → 구역 이벤트 → 유고 규칙)과 이벤트가 같고, 선언 뒤 박스에 유고 표시가 붙는다
        var hand = new List<ZoneEvent>();
        {
            var tr = new Tracker(); var ze = new ZoneEventDetector(); var inc = new IncidentDetector();
            for (int i = 0; i < 300; i++)
            {
                var d = tr.UpdateTagged(Car(), Ms(i), W, H);
                hand.AddRange(ze.Update(d, zs, Ms(i), W, H));
                hand.AddRange(inc.Update(d, zs, Ms(i), W, H));
            }
        }
        double declMs = hand.First(e => e.Kind == ZoneEventKind.Incident).Ms;
        int declFrame = (int)Math.Round(declMs * 30 / 1000);
        {
            using var p = new AnalysisPipeline(file: true, views: null);
            var all = new List<ZoneEvent>();
            AnalysisStep last = default;
            bool marksOk = true, fedOk = true;
            for (int i = 0; i < 300; i++)
            {
                last = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
                if (last.Events != null) all.AddRange(last.Events);
                fedOk &= last.Fed && last.Badge == SceneBadgeKind.None;
                marksOk &= last.Dets.Count == 1 && last.Dets[0].Incident == (i >= declFrame) && last.LaneIncidents == (i >= declFrame ? 1 : 0)
                           && last.Tracked.Count == 1 && !last.Tracked[0].Incident && last.Tracked[0].TrackId == last.Dets[0].TrackId;
            }
            check(all.SequenceEqual(hand) && all.Count(e => e.Kind == ZoneEventKind.Incident) == 1 && fedOk,
                  $"차로에 멈춘 차 10초: {Ev(all)} — 손으로 이은 것과 같음 ({Ev(hand)})");
            check(marksOk && last.ShoulderIncidents == 0, $"선언({declMs:0}ms) 뒤부터 박스에 유고 표시 · 차로 후보 1 (표시 전 박스 Tracked 엔 안 붙음)");

            // 2) 프레임 없이 끝내기(멈춘 채 구역 변경 · 프레임 없는 시크): 끝 행 하나를 로그에 넣으라고 돌려준다
            var ends = p.EndIncidentsOffFrame("구역 변경", out bool log);
            check(Is(ends, ZoneEventKind.IncidentEnd) && log && ends[0].Note.Contains("구역 변경"), $"프레임 없이 끝내기: {Ev(ends)} · 로그에 넣음 {log}");
        }

        // 3) 시크 · 구역 변경: 선언돼 있던 후보의 끝 행이 그 프레임에 나오고 표시가 걷힌다. 추적기는 시크에서만 비운다(새 번호)
        {
            using var p = new AnalysisPipeline(file: true, views: null);
            AnalysisStep s = default;
            for (int i = 0; i < 240; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            int id0 = s.Dets[0].TrackId;
            var edit = p.Step(new AnalysisInput(gray, Car(), Ms(240), Ms(240), zs, ZonesChanged: true));
            check(Is(edit.Events?.Where(e => e.Kind == ZoneEventKind.IncidentEnd).ToList(), ZoneEventKind.IncidentEnd) && edit.LaneIncidents == 0 && edit.Dets[0].TrackId == id0 && !edit.Dets[0].Incident,
                  $"구역 변경: {Ev(edit.Events)} · 후보 0 · 번호 그대로 #{edit.Dets[0].TrackId}");
            for (int i = 241; i < 480; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            bool again = s.LaneIncidents == 1;
            var seek = p.Step(new AnalysisInput(gray, Car(), Ms(900), Ms(900), zs, Restart: true));
            check(again && Is(seek.Events?.Where(e => e.Kind == ZoneEventKind.IncidentEnd).ToList(), ZoneEventKind.IncidentEnd) && seek.Events![0].Note.Contains("시크") && seek.LaneIncidents == 0 && seek.Dets[0].TrackId != id0,
                  $"시크: {Ev(seek.Events)} · 후보 0 · 새 번호 #{seek.Dets[0].TrackId} (앞 #{id0})");
        }

        // 4) 조용한 프레임(후보 장면 다시 보기): 시작 전 상태의 끝 행은 내고, 다시 보는 동안의 선언·진입은 내지 않되 판정·표시는 그대로.
        //    끝나고 처음 보이는 프레임에서 그 상태를 조용히 비우고 새로 세어 5초 뒤 다시 선언한다
        {
            using var p = new AnalysisPipeline(file: true, views: null);
            for (int i = 0; i < 240; i++) p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            var first = p.Step(new AnalysisInput(gray, Car(), 0, 0, zs, Restart: true, Quiet: true));   // 다시 보기 시크 — 구간 처음으로
            bool quietSilent = true, shown = false, sawIncident = false;
            AnalysisStep s = default;
            for (int i = 1; i < 240; i++)
            {
                s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs, Quiet: true));
                quietSilent &= s.Events == null;
                sawIncident |= s.IncidentEvents != null;
                shown |= s.LaneIncidents == 1 && s.Dets[0].Incident;
            }
            check(Is(first.Events, ZoneEventKind.IncidentEnd) && first.Events![0].Note.Contains("시크") && quietSilent && sawIncident && shown,
                  $"다시 보기: 시작 프레임 {Ev(first.Events)} · 보는 동안 로그 이벤트 없음 {quietSilent} · 판정은 그대로(선언 {sawIncident} · 빨간 박스 {shown})");

            var offQuiet = p.EndIncidentsOffFrame("구역 변경", out bool logQuiet);
            using var p2 = new AnalysisPipeline(file: true, views: null);
            for (int i = 0; i < 240; i++) p2.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs, Quiet: true));
            var seekQuiet = p2.Step(new AnalysisInput(gray, Car(), Ms(900), Ms(900), zs, Restart: true));
            check(offQuiet.Count == 1 && !logQuiet && seekQuiet.Events == null && seekQuiet.LaneIncidents == 0,
                  $"다시 보는 동안 선언된 후보의 끝 행은 로그에 안 넣음: 프레임 없이 끝내기 {offQuiet.Count}건 · 넣음 {logQuiet} · 시크 {Ev(seekQuiet.Events)}");

            using var p3 = new AnalysisPipeline(file: true, views: null);
            for (int i = 0; i < 240; i++) p3.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs, Quiet: true));
            var resume = p3.Step(new AnalysisInput(gray, Car(), Ms(240), Ms(240), zs));   // 다시 보기가 끝난 뒤 이어 재생
            var after = new List<ZoneEvent>();
            for (int i = 241; i < 480; i++) if (p3.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs)).Events is { } es) after.AddRange(es);
            var redeclared = after.Where(e => e.Kind == ZoneEventKind.Incident).ToList();
            check(resume.LaneIncidents == 0 && !resume.Dets[0].Incident && resume.Events?.Any(e => e.Kind is ZoneEventKind.Incident or ZoneEventKind.IncidentEnd) != true
                  && redeclared.Count == 1 && Math.Abs(redeclared[0].Ms - (Ms(240) + 5000)) <= 40,
                  $"다시 보기 뒤 이어 재생: 그 프레임 {Ev(resume.Events)} · 후보 {resume.LaneIncidents} → 새로 세어 {Ev(redeclared)} (손계산 {Ms(240) + 5000:0})");
        }

        // 5) 검출에 실패한 한 장(멈춘 채 옮긴 한 장): 추적기·감지기에 넣지 않는다 — 박스는 받은 그대로, 후보는 그대로 남는다.
        //    검은 끊김: 화면 전환 감지가 '끊김'으로 보는 동안 추적기에 넣지 않는다
        {
            using var p = new AnalysisPipeline(file: true, views: null);
            AnalysisStep s = default;
            for (int i = 0; i < 240; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            int id0 = s.Dets[0].TrackId;
            var fail = p.Step(new AnalysisInput(gray, [], Ms(240), Ms(240), zs, Detected: false));
            var next = p.Step(new AnalysisInput(gray, Car(), Ms(241), Ms(241), zs));
            check(!fail.Fed && fail.Dets.Count == 0 && fail.Events == null && fail.LaneIncidents == 1 && next.Events == null && next.Dets[0].TrackId == id0 && next.Dets[0].Incident,
                  $"검출 실패한 한 장: 추적기에 안 넣음 · 이벤트 {Ev(fail.Events)} · 후보 {fail.LaneIncidents} → 다음 프레임 #{next.Dets[0].TrackId} 그대로 유고 표시");

            var b = p.Step(new AnalysisInput(black, Car(), Ms(242), Ms(242), zs));
            check(!b.Fed && b.Badge == SceneBadgeKind.Blank && b.Dets[0].TrackId == 0, $"검은 끊김: 추적기에 안 넣음(번호 없는 박스) · 배지 {b.Badge}");
        }

        // 6) 카메라: 추적기만 돈다 — 구역이 있어도 이벤트·유고 없음
        {
            using var p = new AnalysisPipeline(file: false, views: null);
            bool quiet = true; AnalysisStep s = default;
            for (int i = 0; i < 240; i++) { s = p.Step(new AnalysisInput(gray, Car(), 0, Ms(i), zs)); quiet &= s.Events == null && s.Badge == SceneBadgeKind.None; }
            check(quiet && s.Fed && s.Dets[0].TrackId > 0 && s.Dets[0].Stationary && s.LaneIncidents == 0, $"카메라: 번호 #{s.Dets[0].TrackId} 정지 {s.Dets[0].Stationary} · 이벤트·후보 없음");
        }
    }
}

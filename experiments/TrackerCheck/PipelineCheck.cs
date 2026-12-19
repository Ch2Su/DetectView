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

        // 7) 선언된 후보의 박스가 검출에서 잠깐 빠진다(모델 신뢰도가 한두 프레임 문턱 아래로 — test4 8.63초): 그 프레임에도 같은 번호·표시로 그린다(Det.Held).
        //    AnalysisPipeline.HeldBoxMs(0.3초)를 넘으면 그리지 않는다. 화면 표시만이다 — Tracked·이벤트엔 없고, 선언 전의 멈춘 차는 그려 두지 않는다
        {
            using var p = new AnalysisPipeline(file: true, views: null);
            AnalysisStep s = default;
            for (int i = 0; i < 90; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            bool stillEarly = s.Dets[0].Stationary && !s.Dets[0].Incident;
            var early = p.Step(new AnalysisInput(gray, [], Ms(90), Ms(90), zs));   // 선언 전(멈춤 판정은 난 뒤)에 한 프레임 빠짐
            for (int i = 91; i < 240; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            Det seen = s.Dets[0];
            var miss = p.Step(new AnalysisInput(gray, [], Ms(240), Ms(240), zs));
            var back = p.Step(new AnalysisInput(gray, Car(), Ms(241), Ms(241), zs));
            bool heldOk = miss.Fed && miss.Dets.Count == 1 && miss.Dets[0] == seen with { Held = true };   // 번호·정지·유고 표시·자리까지 직전 박스 그대로
            check(stillEarly && early.Dets.Count == 0 && seen.Incident && heldOk && miss.Tracked.Count == 0 && miss.Events == null && miss.LaneIncidents == 1
                  && back.Dets.Count == 1 && back.Dets[0] == seen && back.Events == null,
                  $"선언된 후보가 한 프레임 빠짐: 그 프레임에 직전 박스 그대로 {heldOk} (Held · Tracked {miss.Tracked.Count}개 · 이벤트 {Ev(miss.Events)}) → 돌아오면 #{back.Dets[0].TrackId} 그대로 · 선언 전에 빠진 프레임은 박스 {early.Dets.Count}개");

            // 오래 빠지면: 0.27초(8프레임)까지는 그리고 0.33초(10프레임)부터는 그리지 않는다 — 후보 수는 그대로(유고 규칙은 5초까지 기다린다). 돌아오면 끝 행·다시 선언 없이 잇는다
            var shown = new List<int>();
            bool countKept = true, noEvents = true;
            for (int i = 242; i <= 256; i++)
            {
                s = p.Step(new AnalysisInput(gray, [], Ms(i), Ms(i), zs));
                if (s.Dets.Count > 0) shown.Add(i - 241);
                countKept &= s.LaneIncidents == 1; noEvents &= s.Events == null;
            }
            var back2 = p.Step(new AnalysisInput(gray, Car(), Ms(257), Ms(257), zs));
            check(shown.Count >= 8 && shown.Count <= 9 && shown[^1] == shown.Count && countKept && noEvents && back2.Dets.Count == 1 && back2.Dets[0] == seen && back2.Events == null,
                  $"오래 빠짐(15프레임): 박스를 그린 프레임 {shown.Count}장(8~9 — 0.3초) · 후보 수 그대로 {countKept} · 이벤트 없음 {noEvents} → 돌아오면 #{back2.Dets[0].TrackId} 그대로 유고 표시");

            // 검은 끊김(추적기에 안 넣는 프레임)엔 그리지 않는다
            var blk = p.Step(new AnalysisInput(black, [], Ms(258), Ms(258), zs));
            check(!blk.Fed && blk.Dets.Count == 0 && blk.LaneIncidents == 1, $"검은 끊김엔 그려 두지 않음: 박스 {blk.Dets.Count}개 · 후보 {blk.LaneIncidents}");

            // 갓길 정차도 같은 길 — 그려 두는 박스에 갓길 표시가 따라간다
            ZoneShape[] sh = [new(1, RoiKind.Shoulder, [new(0.30, 0.40), new(0.70, 0.40), new(0.70, 0.90), new(0.30, 0.90)])];
            using var p2 = new AnalysisPipeline(file: true, views: null);
            for (int i = 0; i < 240; i++) s = p2.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), sh));
            var missSh = p2.Step(new AnalysisInput(gray, [], Ms(240), Ms(240), sh));
            check(s.Dets[0].ShoulderStop && missSh.Dets.Count == 1 && missSh.Dets[0] == s.Dets[0] with { Held = true } && missSh.ShoulderIncidents == 1,
                  $"갓길 정차가 한 프레임 빠짐: 그려 둔 박스 {missSh.Dets.Count}개 · 갓길 표시 {missSh.Dets.Count == 1 && missSh.Dets[0].ShoulderStop}");

            // 움직이기 시작한 후보(해소까지 1초 유예 중)가 빠지면 추적기가 민 자리에 — 뒤에 남는 박스가 없다.
            // 추적기의 속도는 최근 1초의 평균이다: 0.9초(27프레임) 움직인 뒤라 한 프레임에 6px 가 아니라 5.4px 쯤 민다
            using var p3 = new AnalysisPipeline(file: true, views: null);
            for (int i = 0; i < 240; i++) s = p3.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            for (int i = 1; i <= 27; i++) s = p3.Step(new AnalysisInput(gray, [Car()[0] with { X = Car()[0].X + 6 * i }], Ms(239 + i), Ms(239 + i), zs));
            var missMv = p3.Step(new AnalysisInput(gray, [], Ms(267), Ms(267), zs));
            double ahead = missMv.Dets.Count == 1 ? missMv.Dets[0].X - s.Dets[0].X : double.NaN;
            check(s.Dets[0].Incident && !s.Dets[0].Stationary && missMv.Dets.Count == 1 && missMv.Dets[0].Held && missMv.Dets[0].TrackId == s.Dets[0].TrackId && ahead > 3 && ahead < 9,
                  $"움직이기 시작한 후보(6px/프레임 · 0.9초째)가 한 프레임 빠짐: 그려 둔 박스가 마지막 박스보다 {ahead:0.#}px 앞 (추적기가 민 자리 — 5.4px 안팎)");
        }

        // 8) 화면 아래 끝에 걸쳐 멈춘 차 (2026-12-18 리뷰 5번): 레터박스 좌표를 되돌린 박스는 프레임 아래로 몇 px 넘는다(test4 추적 결과 — 11초에 37개, 최대 723.5).
        //    예전엔 발 위치를 0~1 로 자른 값 1.0 이 어떤 다각형에도 들지 않아(RoiGeometry.Contains 의 반직선 규칙 — 아래·오른쪽 끝은 밖) 화면 끝까지 그린 구역에서도
        //    진입도 유고 후보도 나지 않았다(719.5 는 나고 720.0 은 안 났다). 발은 마지막 화소의 가운데로 당긴다(RoiGeometry.Foot)
        {
            ZoneShape[] full = [new(1, RoiKind.Lane, [new(0, 0), new(1, 0), new(1, 1), new(0, 1)])];
            ZoneShape[] shortOf = [new(1, RoiKind.Lane, [new(0.02, 0.05), new(0.98, 0.05), new(0.98, 0.995), new(0.02, 0.995)])];
            (int Enter, int Decl) Run(ZoneShape[] zones, double bottom)
            {
                using var p = new AnalysisPipeline(file: true, views: null);
                var all = new List<ZoneEvent>();
                for (int i = 0; i < 180; i++)
                {
                    var st = p.Step(new AnalysisInput(gray, [new Det(500, bottom - 150, 200, 150, "truck", 0.9)], Ms(i), Ms(i), zones));
                    if (st.Events != null) all.AddRange(st.Events);
                }
                return (all.Count(e => e.Kind == ZoneEventKind.Enter), all.Count(e => e.Kind == ZoneEventKind.Incident));
            }
            var notes = new List<string>(); bool ok = true;
            foreach (double bottom in new[] { 719.5, 720.0, 720.5, 723.5 })
            {
                var (enter, decl) = Run(full, bottom);
                ok &= enter == 1 && decl == 1;
                notes.Add($"아래 {bottom:0.0} → 진입 {enter} · 선언 {decl}");
            }
            check(ok, $"8) 화면 끝까지 그린 차로에서 아래 끝에 걸쳐 6초 멈춘 트럭(프레임 높이 720): {string.Join(" / ", notes)}");
            var (e2, d2) = Run(shortOf, 720.5);
            var (e3, d3) = Run(shortOf, 715.0);
            check(e2 == 0 && d2 == 0 && e3 == 1 && d3 == 1,
                  $"구역이 끝에 못 미치면(y 0.995 — 716.4px) 끝에 걸친 차의 발(719.5px)은 여전히 밖: 진입 {e2} · 선언 {d2} (아래 715 는 진입 {e3} · 선언 {d3}) — 끝까지 덮으려면 구역 점을 화면 끝에 찍는다");
        }

        // 9) 구역 이벤트·유고 판정이 예상 못 한 예외를 내면(2026-12-19 셋째 리뷰 3a): 감지기를 비우며 선언돼 있던 후보의 끝 행('관찰 끊김 (오류)')을 낸다 —
        //    예전엔 그 catch 가 끝 행을 버려 헤더 표시만 걷히고 로그엔 열린 후보 행만 남았다. 지금 그 예외를 내는 입력은 없어 점이 없는(null) 구역으로 일으킨다
        {
            int errors = 0;
            using var p = new AnalysisPipeline(file: true, views: null) { OnError = (_, _) => errors++ };
            AnalysisStep s = default;
            for (int i = 0; i < 240; i++) s = p.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs));
            ZoneShape[] broken = [new(1, RoiKind.Lane, null!)];
            var err = p.Step(new AnalysisInput(gray, Car(), Ms(240), Ms(240), broken));
            check(s.LaneIncidents == 1 && errors == 1 && Is(err.Events, ZoneEventKind.IncidentEnd) && err.Events![0].Note.Contains("오류") && err.LaneIncidents == 0 && !err.Dets[0].Incident,
                  $"9) 구역 처리 예외: 오류 {errors}번 · 그 프레임 {Ev(err.Events)} · 후보 {s.LaneIncidents} → {err.LaneIncidents}");
            // 다시 보는 동안(조용한 프레임) 선언된 후보면 끝 행도 내지 않는다 — 시작 행이 로그에 없다
            using var q = new AnalysisPipeline(file: true, views: null) { OnError = (_, _) => { } };
            for (int i = 0; i < 240; i++) q.Step(new AnalysisInput(gray, Car(), Ms(i), Ms(i), zs, Quiet: true));
            var qerr = q.Step(new AnalysisInput(gray, Car(), Ms(240), Ms(240), broken, Quiet: true));
            check(qerr.Events == null && qerr.LaneIncidents == 0, $"   다시 보는 동안의 예외: 그 프레임 {Ev(qerr.Events)} · 후보 {qerr.LaneIncidents}");
        }

        // 10) 오래 이어진 검은 끊김을 포기한 프레임 (2026-12-19 넷째 리뷰 34번): 화면 전환 감지는 검은 화면이 5초 넘으면 한 번 포기하고 전환으로 친다 — 그 프레임 자체는 검은 그림이다.
        //     예전엔 분석 단계·화면 식별이 '움직이는 중'만 걸러 그 검은 프레임을 추적기에 넣고(번호가 붙는다) 화면 식별도 했다 — 검은 그림은 알 수 없음이라
        //     다음 식별이 1초 뒤로 밀려, 화면이 돌아와 자리 잡은 뒤에도 0.4~0.6초 동안 뷰를 몰랐다(그동안 구역 이벤트 · 유고 감지가 멈춰 있다).
        //     화면이 바뀐 처리(추적기 비우기 · 구역 이벤트 멈춤 · 후보 끝내기)와 로그의 '화면 전환' 행은 그 프레임 그대로 둔다(사용자 결정)
        {
            using var reg = new ViewRegistry();
            using var scene = ViewsCheck.Scene(0, 0);   // 특징이 많은 무늬 화면 — 처음에 V1 로 등록된다
            ZoneShape[] vz = [new(1, RoiKind.Lane, [new(0.30, 0.40), new(0.70, 0.40), new(0.70, 0.90), new(0.30, 0.90)], 1)];
            using var p = new AnalysisPipeline(file: true, views: reg);
            AnalysisStep giveUp = default, back = default;
            double giveUpMs = double.NaN, backMs = double.NaN;
            var blankRows = new List<ZoneEvent>();   // 검은 동안(2.0~7.4초) 나온 행
            List<ZoneEvent>? backEvents = null;
            for (int i = 0; i < 300; i++)
            {
                double t = Ms(i);
                var frame = t < 2000 || t >= 7400 ? scene : black;   // 7.0초에 포기 · 7.4초에 화면이 돌아온다
                var st = p.Step(new AnalysisInput(frame, Car(), t, t, vz));
                if (t >= 2000 && t < 7400 && st.Events != null) blankRows.AddRange(st.Events);
                if (st.ViewChanged && t >= 2000 && t < 7400 && double.IsNaN(giveUpMs)) { giveUp = st; giveUpMs = t; }
                if (t >= 7400 && st.Fed && double.IsNaN(backMs)) { back = st; backMs = t; backEvents = st.Events; }
            }
            check(giveUpMs == 7000 && !giveUp.Fed && giveUp.Badge == SceneBadgeKind.Blank && giveUp.Dets.Count == 1 && giveUp.Dets[0].TrackId == 0,
                  $"10) 검은 끊김 5초를 포기한 프레임({giveUpMs:0}ms — 7000 이어야): 추적기에 안 넣음(넣음 {giveUp.Fed} · 번호 #{(giveUp.Dets.Count > 0 ? giveUp.Dets[0].TrackId : -1)}) · 배지 {giveUp.Badge} (검은 화면)");
            var rows = blankRows.Where(e => e.Kind == ZoneEventKind.ViewChanged).ToList();
            check(rows.Count == 1 && rows[0].Ms == 7000 && rows[0].Note == "" && Is(giveUp.Events?.Where(e => e.Kind == ZoneEventKind.ViewChanged).ToList(), ZoneEventKind.ViewChanged),
                  $"   그 프레임에 로그의 '화면 전환' 행 하나 (검은 동안 나온 행: {Ev(blankRows)})");
            check(backMs is > 7590 and < 7610 && back.ViewNow == 1 && back.Badge == SceneBadgeKind.Changed && back.BadgeText == "뷰 V1 · 아는 화면"
                  && backEvents != null && backEvents.Any(e => e.Kind == ZoneEventKind.ViewChanged && e.Note == "뷰 V1 · 구역 1개"),
                  $"   화면이 돌아와(7.4초) 처음 자리 잡은 프레임({backMs:0}ms — 7600 이어야)에서 곧바로 V1 로 알아봄: 뷰 V{back.ViewNow} · 배지 {back.Badge} '{back.BadgeText}' · {Ev(backEvents)}");

            // 돌아온 화면을 알아보지 못하는 경우(무늬 없는 회색) — 알 수 없음이 이어지면 1초 → 2초 → 4초마다 다시 보는데, 검은 프레임의 식별이 그 첫 번을 써 버리지 않는다:
            // 자리 잡은 첫 프레임(7.6초)에 보고 1초 뒤(8.6초)에 다시 본다. 예전엔 검은 프레임(7.0초)에서 첫 번을 써 8.0초 · 10.0초에 봤다
            using var reg2 = new ViewRegistry();
            using var thumb = new SceneThumbnail();
            using var vs = new ViewSession(reg2);
            var scd = new SceneChangeDetector();
            var tries = new List<double>();
            for (int i = 0; i < 360; i++)
            {
                double t = Ms(i);
                var frame = t < 2000 ? scene : t < 7400 ? black : gray;
                var v = vs.Update(frame, t, scd.Update(thumb.Compute(frame), t));
                if (t >= 2000 && v.Identified != null) tries.Add(t);
            }
            check(tries.Count >= 2 && Math.Abs(tries[0] - 7600) < 10 && Math.Abs(tries[1] - tries[0] - 1000) < 40,
                  $"   돌아온 화면을 모르면: 검은 끊김 뒤 식별 시각 {string.Join(" · ", tries.Select(x => $"{x:0}"))}ms — 7600 · 8600 이어야 (검은 프레임은 식별하지 않음)");
        }
    }
}

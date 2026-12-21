using System.Text.Json;
using System.Text.Json.Nodes;
using DetectView;

// ⑯ 검수 기록 · 기록 파일 지키기 (ReviewLabels.cs · Roi.cs RecordFile — 2026-12-18 전체 코드 리뷰 1·3·4·8·9번).
// 검수는 화면(MainWindow.Review.cs)에서만 닿아 예전엔 UI 테스트(Test-Incident)로만 봤다 — 파일 꼴과 '같은 후보 알아보기'는 화면 없이 볼 수 있어 여기서 본다:
//   돌발 여부(incident)가 다시 열어도 그대로인가 · 나란히 선 두 차가 검수 하나를 나눠 쓰지 않는가 · 읽지 못한 파일을 덮어쓰지 않는가 ·
//   저장된 사용자 표시를 어느 프레임에서 되살리는가 · 그려 둔 박스(Det.Held)가 '같게 보인다'에서 갈리는가 ·
//   다른 화면(뷰)의 같은 자리를 같은 후보로 보지 않는가 · 읽지 못했던 파일을 다시 읽어 이을 때도 그 프레임의 다른 차를 보는가 (2026-12-19 넷째 리뷰 27 · 28번) ·
//   같은 새 검수를 나눠 쓰던 행 가운데 뒤 선언하고만 맞는 검수도 잇는가 · 앱이 모르는 역할의 앱 표시를 손으로 쓴 표시로 두는가 (2026-12-20 여섯째 리뷰 38 · 46번) ·
//   같은 추적 구간에서 끝난 옆 차의 검수를 잇지 않는가 · 다시 읽어 이을 때 같은 새 검수를 나눠 쓰던 다른 차가 저마다 제 검수를 받는가 (2026-12-21 일곱째 리뷰 47번).
// 보지 않는 것: 화면 쪽 배선(선언돼 있는 후보의 번호 → 검수 사전 · 이 프레임의 다른 차 박스를 넘기는 것 · 고르기 직전 다시 읽기) — Test-Incident 가 본다
static class ReviewCheck
{
    private static NormBox B(double x, double y, double w = 0.20, double h = 0.20) => new(x, y, x + w, y + h);

    private static ReviewMark Cand(NormBox box, double ms, string? role, int track = 6) =>
        new() { Src = ReviewMark.SrcCandidate, Ms = ms, FromMs = ms - 5000, Box = box, Track = track, Label = "truck", Role = role };

    private static ReviewMark Manual(double ms) =>
        new() { Src = ReviewMark.SrcManual, Ms = ms, Box = B(0.1, 0.1), Label = "truck", Role = "subject" };

    private static ZoneEvent Declared(NormBox? box, double ms, int track) =>
        new(ZoneEventKind.Incident, ms, track, "truck", 1, RoiKind.Lane, DwellMs: 5000) { Box = box };

    private static JsonObject Doc(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();
    private static bool? Bool(JsonObject o, string key) => o[key] is JsonValue v && v.TryGetValue(out bool b) ? b : null;
    private static int MarkCount(string path) => (Doc(path)["marks"] as JsonArray)?.Count ?? -1;
    private static string Why(Action a) { try { a(); return ""; } catch (Exception ex) { return $"{ex.GetType().Name}: {ex.Message}"; } }

    public static void SelfTest(Action<bool, string> check)
    {
        Console.WriteLine("⑯ 검수 기록 · 기록 파일 지키기 (ReviewLabels · RecordFile, 2026-12-18)");
        string dir = Path.Combine(Path.GetTempPath(), "DetectView-reviewcheck-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(dir);
        try
        {
            IncidentFlag(check, dir);
            SameCandidate(check);
            UnreadFile(check, dir);
            MarksDue(check, dir);
            HeldBox(check);
            ViewOfCandidate(check, dir);
            RematchAfterReread(check);
            RematchSharedFresh(check);
            UnknownRole(check, dir);
            OtherTrackSameSession(check);
            RematchSplit(check);
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { } }
    }

    // 1~3) 돌발 여부(incident) — 손으로 쓴 true 는 남고, 표시에서 계산한 true 는 표시를 따라 내려간다 (리뷰 4번)
    private static void IncidentFlag(Action<bool, string> check, string dir)
    {
        // 1) 표시 없이 영상 단위로만 '돌발'이라 손으로 쓴 파일 → 앱이 정상 하나를 고르고 저장 → 다시 열어 정상을 하나 더 → 여전히 true.
        //    예전엔 다시 열면 '앱 표시가 있으니 앱이 계산한 값'으로 짐작해 둘째 저장에서 false 로 덮었다
        string p = Path.Combine(dir, "hand_true.label.json");
        File.WriteAllText(p, """{ "incident": true, "unmarked": "unknown", "note": "손으로 쓴 영상 단위 정답", "marks": [] }""");
        var s = ReviewStore.Load(p);
        s.Add(Cand(B(0.30, 0.40), 5200, "normal"));
        s.Save();
        var d1 = Doc(p);
        var s2 = ReviewStore.Load(p);
        s2.Add(Cand(B(0.60, 0.40), 9200, "normal", track: 9));
        s2.Save();
        var d2 = Doc(p);
        check(Bool(d1, "incident") == true && Bool(d1, "incident_by_hand") == true && Bool(d2, "incident") == true && Bool(d2, "incident_by_hand") == true
              && MarkCount(p) == 2 && d2["note"]?.GetValue<string>() == "손으로 쓴 영상 단위 정답",
            $"1) 손으로 쓴 incident: true 는 정상만 골라 저장하고 다시 열어 또 골라도 남는다 (incident_by_hand 로 따로 적는다 · 모르는 키도 그대로) — 첫 저장 {Bool(d1, "incident")}/{Bool(d1, "incident_by_hand")} · 다시 열어 저장 {Bool(d2, "incident")}/{Bool(d2, "incident_by_hand")} · 표시 {MarkCount(p)}");

        // 2) 손으로 쓴 표시(정상)가 있는 파일에 앱이 돌발을 골라 true 가 됐다 → 다시 열어 그 표시를 정상으로 바꾸면 false.
        //    예전엔 다시 열면 '손으로 쓴 표시가 있으니 손으로 쓴 true'로 짐작해 굳었다(돌발을 정상으로 바꿔도 true)
        p = Path.Combine(dir, "app_true.label.json");
        File.WriteAllText(p, """{ "incident": false, "marks": [ { "t": 1.0, "box": [0.1, 0.1, 0.2, 0.2], "role": "normal" } ] }""");
        s = ReviewStore.Load(p);
        s.Add(Cand(B(0.30, 0.40), 5200, "subject"));
        s.Save();
        d1 = Doc(p);
        s2 = ReviewStore.Load(p);
        bool readBack = s2.Marks.Count == 1 && s2.HandMarkCount == 1;
        if (readBack) s2.Marks[0].Role = "normal";
        s2.Save();
        d2 = Doc(p);
        check(readBack && Bool(d1, "incident") == true && d1["incident_by_hand"] == null && Bool(d2, "incident") == false && d2["incident_by_hand"] == null && MarkCount(p) == 2,
            $"2) 앱이 표시에서 계산한 incident: true 는 굳지 않는다 — 다시 열어 돌발을 정상으로 바꾸면 false (손으로 쓴 표시는 그대로) — 돌발 저장 {Bool(d1, "incident")} · 정상으로 바꿔 저장 {Bool(d2, "incident")} · 표시 {MarkCount(p)}");

        // 3) 손으로 낮추는 길: incident_by_hand 를 false 로 고치면 표시만으로 다시 계산한다(키는 다시 쓰지 않는다). 손으로 쓴 돌발 표시가 받치는 true 는 그 표시가 있는 동안 true
        p = Path.Combine(dir, "lowered.label.json");
        File.WriteAllText(p, """{ "incident": true, "incident_by_hand": false, "marks": [] }""");
        s = ReviewStore.Load(p);
        s.Add(Cand(B(0.30, 0.40), 5200, "normal"));
        s.Save();
        d1 = Doc(p);
        string q = Path.Combine(dir, "hand_subject.label.json");
        File.WriteAllText(q, """{ "incident": true, "marks": [ { "t": 2.0, "x": 0.5, "y": 0.5 } ] }""");
        s = ReviewStore.Load(q);
        s.Add(Cand(B(0.30, 0.40), 5200, "normal"));
        s.Save();
        d2 = Doc(q);
        check(Bool(d1, "incident") == false && d1["incident_by_hand"] == null && Bool(d2, "incident") == true && d2["incident_by_hand"] == null,
            $"3) incident_by_hand: false 면 표시로 다시 계산(false) · 손으로 쓴 돌발 표시(role 없음 = subject)가 받치는 true 는 그대로 — {Bool(d1, "incident")} · {Bool(d2, "incident")}");

        // 3b) 표시 하나 없이 incident: true 만 손으로 쓴 파일(unmarked 키 없음)은 '검수 끝'이 아니다 — 돌발 영상인데 표시 안 한 차가 모두 '아님'일 수는 없어
        //     track_tokens 도 이 꼴이면 나머지를 모름(-1)으로 읽는다(rest_unknown). 예전엔 키가 없으니 검수 끝으로 열어, 앱에서 차 하나를 정상으로 고르기만 해도
        //     저장한 파일(표시 하나 · unmarked 없음)이 나머지 차를 모두 '아님(0)'으로 바꿨다 (2026-12-18 리뷰 16번). 표시가 있는 손 파일 · 돌발 아닌 손 파일은 그대로 검수 끝
        p = Path.Combine(dir, "hand_true_bare.label.json");
        File.WriteAllText(p, """{ "incident": true, "marks": [] }""");
        s = ReviewStore.Load(p);
        bool openedDone = s.Done;
        s.Add(Cand(B(0.30, 0.40), 5200, "normal"));
        s.Save();
        var d3 = Doc(p);
        string unmarked = d3["unmarked"] is JsonValue uv && uv.TryGetValue(out string? us) ? us ?? "" : "(없음)";
        string withMark = Path.Combine(dir, "hand_true_marked.label.json"), notIncident = Path.Combine(dir, "hand_false_bare.label.json"), noMarksKey = Path.Combine(dir, "hand_true_nokey.label.json");
        File.WriteAllText(withMark, """{ "incident": true, "marks": [ { "t": 2.0, "x": 0.5, "y": 0.5 } ] }""");
        File.WriteAllText(notIncident, """{ "incident": false, "marks": [] }""");
        File.WriteAllText(noMarksKey, """{ "incident": true }""");
        bool markedDone = ReviewStore.Load(withMark).Done, falseDone = ReviewStore.Load(notIncident).Done, noKeyDone = ReviewStore.Load(noMarksKey).Done;
        check(!openedDone && unmarked == "unknown" && Bool(d3, "incident") == true && MarkCount(p) == 1 && markedDone && falseDone && !noKeyDone,
            $"3b) 표시 없이 incident: true 만 쓴 손 파일은 검수 끝이 아니다 — 하나 골라 저장해도 unmarked unknown 이 남는다(나머지는 모름) · 표시가 있거나 돌발 아닌 손 파일은 검수 끝 — 열 때 검수 끝 {openedDone} · 저장 뒤 unmarked '{unmarked}' · 표시 있음 {markedDone} · 돌발 아님 {falseDone} · marks 키 없음 {noKeyDone}");
    }

    // 4~6) 같은 후보 알아보기 — 나란히 선 두 차가 검수 하나를 나눠 쓰지 않는다 (리뷰 3번)
    private static void SameCandidate(Action<bool, string> check)
    {
        // 같은 크기 트럭 둘이 폭의 30% 만큼 어긋나 나란히 섰다 — IoU 0.538 (중복 박스 필터는 둘 다 남긴다: 넓이비는 1 이지만 IoS 0.7 < 0.8)
        NormBox boxA = B(0.30, 0.40), boxB = B(0.36, 0.40);
        var markA = Cand(boxA, 5200, "normal", track: 6);
        var evB = Declared(boxB, 5400, 7);
        double iou = boxA.IoU(boxB);
        // 4) 자리 · 멈춘 구간만으로는 옆 차도 '같은 후보'다(그래서 아래 둘이 필요하다) — 지금 선언돼 있는 A 가 쓰는 검수는 B 에 주지 않는다
        var plain = ReviewStore.PickFor(evB, [markA]);
        var busy = ReviewStore.PickFor(evB, [markA], busy: m => ReferenceEquals(m, markA));
        check(iou is > 0.5 and < 0.6 && ReviewStore.SameCandidate(markA, evB) && ReferenceEquals(plain, markA) && busy == null,
            $"4) 나란히 선 두 트럭(IoU {iou:0.000}): 자리 · 구간만 보면 같은 후보지만, 함께 선언돼 있는 옆 차가 쓰는 검수는 잇지 않는다 — 가림 없이 {(plain == null ? "없음" : "A 의 검수")} · A 가 선언 중 {(busy == null ? "없음(새 검수)" : "A 의 검수")}");

        // 5) 다시 연 파일에 A 의 검수만 있다 — A 보다 B 가 먼저 선언돼도, 그 프레임에 A 의 박스가 보이면(검수 박스가 그쪽과 더 겹친다) 가져가지 않는다.
        //    A 자신은(시크 뒤 새 번호 · 박스가 조금 흔들림) 옆에 B 가 보여도 제 검수를 잇는다
        var early = ReviewStore.PickFor(evB, [markA], others: [boxA]);
        var evA2 = Declared(B(0.302, 0.401), 5400, 15);
        var again = ReviewStore.PickFor(evA2, [markA], busy: _ => false, others: [boxB]);
        check(early == null && ReferenceEquals(again, markA),
            $"5) 검수 박스가 그 프레임의 다른 차와 더 겹치면 그 차의 것으로 남긴다 · 시크 뒤 다시 선언된 같은 차(새 번호)는 제 검수를 잇는다 — B 먼저 {(early == null ? "없음(새 검수)" : "A 의 검수")} · A 다시 {(again == null ? "없음" : "A 의 검수")}");

        // 6) 둘 다 검수가 있으면 순서와 상관없이 가장 많이 겹치는 것 · 빈 칸(검수 없는 행)은 건너뛴다 · 박스 없는 이벤트와 한참 뒤(구간이 안 겹침)는 없음
        var markB = Cand(boxB, 5400, "subject", track: 7);
        var b1 = ReviewStore.PickFor(evB, [markA, null, markB]);
        var b2 = ReviewStore.PickFor(evB, [markB, markA]);
        var a1 = ReviewStore.PickFor(Declared(boxA, 5200, 6), [null, markB, markA]);
        var noBox = ReviewStore.PickFor(Declared(null, 5400, 7), [markA, markB]);
        var later = ReviewStore.PickFor(Declared(boxB, 65000, 31), [markA, markB]);
        check(ReferenceEquals(b1, markB) && ReferenceEquals(b2, markB) && ReferenceEquals(a1, markA) && noBox == null && later == null,
            $"6) 검수가 둘이면 가장 많이 겹치는 것(순서 무관) · 박스 없는 이벤트와 한참 뒤 다시 선 차는 새 검수 — B→{Name(b1, markA, markB)}·{Name(b2, markA, markB)} · A→{Name(a1, markA, markB)} · 박스 없음→{Name(noBox, markA, markB)} · 60초 뒤→{Name(later, markA, markB)}");
    }

    private static string Name(ReviewMark? m, ReviewMark a, ReviewMark b) => m == null ? "없음" : ReferenceEquals(m, a) ? "A" : ReferenceEquals(m, b) ? "B" : "?";

    // 7~11) 읽지 못한 파일을 덮어쓰지 않는다 (리뷰 1번)
    private static void UnreadFile(Action<bool, string> check, string dir)
    {
        string p = Path.Combine(dir, "locked.label.json");
        var first = ReviewStore.Empty(p);
        for (int i = 0; i < 5; i++) first.Add(Cand(B(0.1 + 0.15 * i, 0.4, 0.1, 0.1), 5000 + 4000 * i, i % 2 == 0 ? "subject" : "normal", track: 6 + i));
        first.Save();
        string orig = File.ReadAllText(p);

        // 7) 다른 프로그램이 쓰기용으로 열어 둔(읽기는 나눠 주는) 파일은 읽힌다 — File.ReadAllText 는 이런 파일을 못 열어 '읽지 못함'이 됐다
        string roi = Path.Combine(dir, "shared.roi.json");
        var zones = new RoiSet();
        zones.Add(RoiKind.Lane, [new(0.1, 0.1), new(0.9, 0.1), new(0.9, 0.9)]);
        zones.Add(RoiKind.Shoulder, [new(0.1, 0.2), new(0.4, 0.2), new(0.4, 0.9)]);
        zones.Save(roi);
        string plainWhy, sharedWhy;
        int marksRead = -1, zonesRead = -1;
        using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        using (new FileStream(roi, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            plainWhy = Why(() => File.ReadAllText(p));
            sharedWhy = Why(() => { marksRead = ReviewStore.Load(p).Marks.Count; zonesRead = RoiSet.Load(roi).Zones.Count; });
        }
        check(plainWhy.StartsWith("IOException") && sharedWhy.Length == 0 && marksRead == 5 && zonesRead == 2,
            $"7) 쓰기용으로 열려 있는 파일도 읽는다(공유 읽기) — 검수 표시 {marksRead} · 구역 {zonesRead}{(sharedWhy.Length > 0 ? $" · {sharedWhy}" : "")} (대조: File.ReadAllText 는 {(plainWhy.Length > 0 ? "공유 위반" : "읽힘")})");

        // 8) 혼자 쥔(공유 없음) 파일은 못 읽는다 → 읽지 못한 기록(Unread)은 쓸 것이 없으면 그대로 두고, 고른 뒤 저장은 원본을 .bad 로 못 남기니 덮어쓰지 않고 던진다
        string loadWhy, emptyWhy, saveWhy;
        bool guardKept, intactLocked;
        var u = ReviewStore.Unread(p);
        using (var held = new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            loadWhy = Why(() => ReviewStore.Load(p));
            emptyWhy = Why(u.Save);
            u.Add(Cand(B(0.5, 0.5), 30000, "unsure", track: 40));
            saveWhy = Why(u.Save);
            guardKept = u.GuardsOriginal;
            held.Position = 0;
            intactLocked = new StreamReader(held).ReadToEnd() == orig;
        }
        check(loadWhy.StartsWith("IOException") && emptyWhy.Length == 0 && saveWhy.StartsWith("IOException") && saveWhy.Contains(".bad") && guardKept && intactLocked
              && !File.Exists(p + ".bad") && !File.Exists(p + ".tmp"),
            $"8) 잠긴 파일: 읽기는 실패 · 쓸 것 없는 저장은 아무것도 안 함 · 고른 뒤 저장은 덮어쓰지 않고 실패(원본 그대로 · .bad/.tmp 없음) — 읽기 '{Short(loadWhy)}' · 빈 저장 '{emptyWhy}' · 저장 '{Short(saveWhy)}' · 원본 그대로 {intactLocked}");

        // 9) 잠금이 풀린 뒤 저장 → 원본을 .bad 로 남긴 뒤에 쓴다(한 번 알린다). 그다음 저장은 평소대로
        string okWhy = Why(u.Save);
        bool kept = u.KeptOriginalAsBad, guardOff = !u.GuardsOriginal;
        string bad = File.Exists(p + ".bad") ? File.ReadAllText(p + ".bad") : "";
        int now = MarkCount(p);
        u.Save();
        check(okWhy.Length == 0 && kept && guardOff && bad == orig && now == 1 && !u.KeptOriginalAsBad,
            $"9) 잠금이 풀린 뒤 저장: 원본(표시 5)은 .bad 로 남고 새 파일엔 고른 것 {now}건 · 알림은 한 번 — .bad 가 원본과 같음 {bad == orig} · 남겼다는 표시 {kept} → 다음 저장 {u.KeptOriginalAsBad}{(okWhy.Length > 0 ? $" · {okWhy}" : "")}");

        // 10) 읽지 못한 기록에 고른 것이 없으면(쓸 것이 없으면) 원본을 지우지 않는다 — 보통의 빈 기록은 파일을 지운다(구역 파일과 같다)
        string keep = Path.Combine(dir, "keep.label.json");
        File.Copy(p + ".bad", keep);
        ReviewStore.Unread(keep).Save();
        bool stays = File.Exists(keep) && File.ReadAllText(keep) == orig;
        ReviewStore.Empty(keep).Save();
        check(stays && !File.Exists(keep), $"10) 쓸 것이 없을 때: 읽지 못한 기록은 원본을 그대로 두고({stays}), 보통의 빈 기록은 파일을 지운다({!File.Exists(keep)})");

        // 11) 형식이 틀린 파일은 던지고(부르는 쪽이 .bad 로 남긴 뒤 빈 기록으로), .bad 남기기는 잠긴 원본이면 false · 원본이 없으면 true(지킬 것이 없다).
        //     쓰는 도중의 글을 읽었을 수 있어 형식 오류는 두 번 더 읽어 본다
        string broken = Path.Combine(dir, "broken.label.json");
        File.WriteAllText(broken, """{ "incident": true, "marks": [ { "t": 1.0, "box": [0.1, 0.2""");
        string brokenWhy = Why(() => ReviewStore.Load(broken));
        string brokenRoiWhy = Why(() => RoiSet.Load(broken));
        bool keptBroken = RecordFile.KeepAsBad(broken, out _) && File.Exists(broken + ".bad");
        bool keptLocked;
        string? lockedWhy;
        using (new FileStream(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) keptLocked = RecordFile.KeepAsBad(p, out lockedWhy);
        bool keptMissing = RecordFile.KeepAsBad(Path.Combine(dir, "none.label.json"), out _);
        int calls = 0;
        int torn = RecordFile.Read(broken, _ => ++calls < 2 ? throw new FormatException("쓰는 도중") : calls);
        int always = 0;
        string alwaysWhy = Why(() => RecordFile.Read<int>(broken, _ => { always++; throw new JsonException("깨짐"); }));
        check(brokenWhy.Length > 0 && !brokenWhy.StartsWith("IOException") && brokenRoiWhy.Length > 0 && keptBroken && !keptLocked && lockedWhy != null && keptMissing
              && torn == 2 && always == 3 && alwaysWhy.StartsWith("JsonException"),
            $"11) 형식이 틀리면 던진다 · .bad 남기기: 읽히는 원본 {keptBroken} / 잠긴 원본 {keptLocked} / 원본 없음 {keptMissing} · 형식 오류는 다시 읽어 본다(둘째에 풀림 {torn == 2} · 끝내 틀리면 {always}번 뒤 던짐) — '{Short(brokenWhy)}'");
    }

    private static string Short(string s) => s.Length > 70 ? s[..70] + "…" : s;

    // 12~13) 저장된 사용자 표시를 되살릴 프레임 (리뷰 9번 — ReviewStore.ManualMarksDue)
    private static void MarksDue(Action<bool, string> check, string dir)
    {
        var s = ReviewStore.Empty(Path.Combine(dir, "due.label.json"));
        ReviewMark at0 = Manual(0), at3 = Manual(3000), at72 = Manual(7200);
        s.Add(at0); s.Add(at3); s.Add(at72);
        s.Add(Cand(B(0.3, 0.4), 5200, "normal"));   // 후보 검수는 되살릴 표시가 아니다(다시 선언될 때 잇는다)
        string Due(double prev, double pos, bool jumped) => string.Join("·", s.ManualMarksDue(prev, pos, jumped).Select(m => (m.Ms / 1000).ToString("0.0")));

        // 12) 이어 재생: 앞 프레임 뒤부터 이 프레임까지 — 프레임 간격이 몇 초여도(화면 녹화) 지나간 표시는 다 넣는다. 예전엔 1.5초 넘는 간격을 시크로 짐작해 빠뜨렸다
        string step = Due(7166.667, 7200, false), before = Due(7133.333, 7166.667, false), after = Due(7200, 7233.333, false), gap = Due(2000, 7500, false);
        check(step == "7.2" && before == "" && after == "" && gap == "3.0·7.2",
            $"12) 이어 재생: 그 프레임에서 한 번만('{before}' → '{step}' → '{after}') · 프레임 간격이 5.5초여도 지나간 표시를 다 넣는다('{gap}')");

        // 13) 옮겨 온 프레임(시크 · 한 장 보기)과 영상의 첫 프레임: 건너뛴 구간은 넣지 않고 그 프레임에 찍은 표시만. 예전엔 옮겨 간 프레임 · 첫 프레임의 표시가 안 보였다
        string onMark = Due(1000, 7200, true), past = Due(1000, 7500, true), firstFrame = Due(double.NaN, 0, false), back = Due(9000, 3000, true);
        check(onMark == "7.2" && past == "" && firstFrame == "0.0" && back == "3.0",
            $"13) 옮겨 온 프레임: 표시한 프레임이면 그 표시('{onMark}' · 뒤로 옮겨도 '{back}') · 건너뛴 구간은 안 넣는다('{past}') · 첫 프레임의 표시('{firstFrame}')");

        // 14) 파일의 t 는 ms 로 반올림된다 — 60fps 프레임(7216.667 ms)에 찍은 표시를 저장했다 다시 읽으면 7217 ms 다. 그 프레임에서 한 번만 되살아난다(이어 재생 · 시크 둘 다)
        string p = Path.Combine(dir, "round.label.json");
        var w = ReviewStore.Empty(p);
        w.Add(Manual(7216.667));
        w.Save();
        var r = ReviewStore.Load(p);
        double readMs = r.Marks.Count == 1 ? r.Marks[0].Ms : double.NaN;
        int Count(double prev, double pos, bool jumped) => r.ManualMarksDue(prev, pos, jumped).Count();
        int[] play = [Count(7183.333, 7200, false), Count(7200, 7216.667, false), Count(7216.667, 7233.333, false)];
        int[] seek = [Count(100, 7200, true), Count(100, 7216.667, true), Count(100, 7233.333, true)];
        check(Math.Abs(readMs - 7217) < 1e-6 && play is [0, 1, 0] && seek is [0, 1, 0],
            $"14) ms 로 반올림돼 저장된 표시(7216.667 → {readMs:0.###})도 찍은 프레임에서 한 번만 — 이어 재생 {string.Join("/", play)} · 시크 {string.Join("/", seek)}");
    }

    // 15) 그려 둔 박스(Det.Held)는 모양이 같아도 '같게 보인다'에서 갈린다 (리뷰 8번 — BoxLayer.LooksSame 이 쓰는 Det.LooksSameAs).
    //     예전엔 같은 자리에서 '검출된 박스 ↔ 그려 둔 박스'로 바뀐 프레임을 건너뛰어, 레이어가 든 목록의 Held 가 옛 값으로 남았다(후보가 풀릴 때 걷을 박스를 잘못 골랐다)
    private static void HeldBox(Action<bool, string> check)
    {
        var d = new Det(100, 100, 80, 40, "truck", 0.90) { TrackId = 6, Stationary = true, Incident = true };
        bool held = d.LooksSameAs(d with { Held = true }, 1, 1);
        bool same = d.LooksSameAs(d, 1, 1) && d.LooksSameAs(d with { X = 100.3, Conf = 0.904 }, 1, 1) && d.LooksSameAs(d with { X = 100.8 }, 0.5, 0.5);
        bool moved = d.LooksSameAs(d with { X = 100.8 }, 1, 1), conf = d.LooksSameAs(d with { Conf = 0.91 }, 1, 1), id = d.LooksSameAs(d with { TrackId = 7 }, 1, 1);
        check(!held && same && !moved && !conf && !id,
            $"15) 같게 보이는가: 그려 둔 박스(Held)로 바뀌면 다르다({!held}) · 0.5px 미만 · 표시 자릿수 밖의 신뢰도 차이는 같다({same}) · 옮겨짐 · 신뢰도 0.01 · 번호가 다르면 다르다({!moved}/{!conf}/{!id})");
    }

    // 16) 다른 화면(뷰)의 같은 자리 — 화면 번호를 둘 다 알고 다르면 같은 후보가 아니다 (넷째 리뷰 27번 — 예전엔 자리 · 구간만 봐서, 화면이 바뀐 직후
    //     다른 화면의 같은 자리에 선 차가 앞 화면 후보의 검수를 이었다). 화면 번호가 없는 옛 표시(0)는 예전처럼 자리 · 구간으로 본다.
    // 16b) 화면 번호는 파일에 view 로 남고 다시 읽힌다(모르는 키로 두지 않는다 · 0 이면 쓰지 않는다) · 유고 규칙이 낸 후보 이벤트는 멈추기 시작한 구역의 화면 번호를 단다
    private static void ViewOfCandidate(Action<bool, string> check, string dir)
    {
        NormBox box = B(0.30, 0.40);
        var mark = new ReviewMark { Src = ReviewMark.SrcCandidate, Ms = 5200, FromMs = 200, Box = box, Track = 6, Label = "truck", Role = "normal", View = 1 };
        var other = Declared(B(0.302, 0.401), 6800, 9) with { View = 2 };
        var same = Declared(B(0.302, 0.401), 6800, 9) with { View = 1 };
        var oldMark = Cand(box, 5200, "normal");   // View 0 — 화면 번호를 적기 전 파일
        bool otherView = ReviewStore.SameCandidate(mark, other), sameView = ReviewStore.SameCandidate(mark, same), oldOk = ReviewStore.SameCandidate(oldMark, other);
        var picked = ReviewStore.PickFor(other, [mark]);
        check(!otherView && sameView && oldOk && picked == null,
            $"16) 다른 화면의 같은 자리 · 겹치는 구간은 같은 후보가 아니다 — V1 검수 ↔ V2 후보 {otherView} · 같은 V1 {sameView} · 화면 번호 없는 옛 검수 ↔ V2 {oldOk} · 이을 검수 {(picked == null ? "없음(새 검수)" : "V1 의 검수")}");

        string p = Path.Combine(dir, "view.label.json");
        var s = ReviewStore.Empty(p);
        s.Add(new ReviewMark { Src = ReviewMark.SrcCandidate, Ms = 5200, FromMs = 200, Box = box, Track = 6, Label = "truck", Role = "subject", View = 2 });
        s.Add(Cand(B(0.60, 0.40), 9200, "normal", track: 8));
        s.Save();
        var saved = Doc(p)["marks"] as JsonArray;
        int savedView = saved?[0] is JsonObject m0 && m0["view"] is JsonValue vv && vv.TryGetValue(out int vi) ? vi : 0;
        bool zeroOmitted = saved?[1] is JsonObject m1 && !m1.ContainsKey("view");
        var back = ReviewStore.Load(p).Marks;
        int readView = back.Count > 0 ? back[0].View : -1;
        bool noExtra = back.Count > 0 && back[0].Extra == null;

        var det = new IncidentDetector();
        var zone = new ZoneShape(1, RoiKind.Lane, [new(0, 0), new(1, 0), new(1, 1), new(0, 1)], ViewId: 3);
        ZoneEvent? declared = null;
        for (double ms = 0; ms <= 7000 && declared == null; ms += 100)
            declared = det.Update([new Det(300, 200, 80, 40, "truck", 0.90) { TrackId = 6, Stationary = true }], [zone], ms, 640, 360).FirstOrDefault(e => e.Kind == ZoneEventKind.Incident);
        int eventView = declared?.View ?? -1;
        check(savedView == 2 && zeroOmitted && readView == 2 && noExtra && eventView == 3,
            $"16b) 화면 번호는 파일의 view 로 남고 다시 읽힌다 — 쓴 값 {savedView} · 0 이면 안 씀 {zeroOmitted} · 읽은 값 {readView} · 모르는 키로 안 둠 {noExtra} · 구역 화면 V3 에서 선언된 후보의 화면 번호 {eventView}");
    }

    // 17) 읽지 못했던 검수 파일을 다시 읽어 화면의 후보 행에 이을 때도 선언한 프레임의 다른 차를 본다 (넷째 리뷰 28번 — 예전엔 다시 읽을 때만 다른 차 박스 없이 골라,
    //     B 만 고른 파일을 나란히 선 A 가 먼저 선언돼 가져갔다: A 를 고르면 B 의 '돌발'이 덮였다). 같은 새 검수를 나눠 쓰던 두 행(시크 뒤 다시 선언된 같은 차)은 같은 것을 받는다
    private static void RematchAfterReread(Action<bool, string> check)
    {
        NormBox boxA = B(0.30, 0.40), boxB = B(0.36, 0.40);
        var markB = Cand(boxB, 5400, "subject", track: 7);
        var evA = Declared(boxA, 5200, 6);
        var evB = Declared(boxB, 5400, 7);
        var freshA = Cand(boxA, 5200, null, track: 6);
        var freshB = Cand(boxB, 5400, null, track: 7);
        var swap = ReviewStore.Rematch([(evA, freshA, new[] { boxB }), (evB, freshB, new[] { boxA })], [markB]);
        var a = swap[0];
        var b = swap[1];
        var evB2 = Declared(B(0.361, 0.401), 5600, 15);
        var swap2 = ReviewStore.Rematch([(evB, freshB, new[] { boxA }), (evB2, freshB, new[] { boxA })], [markB]);
        check(a == null && ReferenceEquals(b, markB) && ReferenceEquals(swap2[0], markB) && ReferenceEquals(swap2[1], markB),
            $"17) 다시 읽은 B 의 검수는 먼저 선언된 옆 차 A 가 가져가지 않는다 — A→{Of(a)} · B→{Of(b)} · B 를 나눠 쓰던 두 행→{Of(swap2[0])} · {Of(swap2[1])}");
        string Of(ReviewMark? m) => m == null ? "없음" : ReferenceEquals(m, markB) ? "B 의 검수" : "?";
    }

    // 18) 같은 새 검수를 나눠 쓰던 두 행(시크 뒤 다시 선언된 같은 차) 가운데 뒤 선언하고만 맞는 파일의 검수도 잇는다 (2026-12-20 여섯째 리뷰 38번 —
    //     예전엔 첫 행의 선언만 보고 골라, 뒤 선언 때 고른 검수(멈춘 구간이 뒤 선언과만 겹친다)가 이어지지 않아 '검수 전'으로 남았다)
    private static void RematchSharedFresh(Action<bool, string> check)
    {
        NormBox box1 = B(0.36, 0.40), box2 = B(0.361, 0.401);
        var ev1 = Declared(box1, 5400, 7);      // 멈추기 시작 0.4초 · 선언 5.4초
        var ev2 = Declared(box2, 20400, 15);    // 시크 뒤 같은 차 — 멈추기 시작 15.4초 · 선언 20.4초
        var fresh = Cand(box1, 5400, null, track: 7);
        var mark = Cand(box2, 20400, "subject", track: 15);   // 뒤 선언 때 고른 검수 (from 15.4초 — 앞 선언과는 구간이 안 겹친다)
        var swap = ReviewStore.Rematch([(ev1, fresh, Array.Empty<NormBox>()), (ev2, fresh, Array.Empty<NormBox>())], [mark]);
        var got = swap[0];
        bool firstAlone = ReviewStore.SameCandidate(mark, ev1);
        check(!firstAlone && ReferenceEquals(got, mark) && ReferenceEquals(swap[1], mark),
            $"18) 같은 새 검수를 나눠 쓰던 두 행 — 뒤 선언하고만 맞는 파일의 검수도 잇는다 (앞 선언과 같은 후보 {firstAlone}) → {(got == null ? "없음" : ReferenceEquals(got, mark) ? "그 검수" : "?")}");
    }

    // 19) 앱 표시(src candidate · manual)에 앱이 모르는 역할(손으로 고친 'pending')이 붙어 있으면 손으로 쓴 표시로 글자 그대로 둔다 (2026-12-20 여섯째 리뷰 46번 —
    //     예전엔 앱 표시로 읽어 행에 '돌발'로 보이고(모르는 역할의 글자) 돌발 여부 계산에선 돌발이 아니었다). 앱이 쓰는 역할과 role 이 없는 표시(subject)는 그대로 읽는다
    private static void UnknownRole(Action<bool, string> check, string dir)
    {
        string p = Path.Combine(dir, "unknown-role.label.json");
        File.WriteAllText(p, """
            { "marks": [
              { "t": 5.4, "from": 0.4, "box": [0.36, 0.40, 0.56, 0.60], "role": "pending", "src": "candidate", "track": 7, "label": "truck" },
              { "t": 6.0, "box": [0.10, 0.10, 0.20, 0.20], "src": "manual", "label": "car" },
              { "t": 7.0, "box": [0.30, 0.10, 0.40, 0.20], "role": "both", "src": "manual", "label": "car" } ] }
            """);
        var s = ReviewStore.Load(p);
        int read = s.Marks.Count;
        bool roles = s.Marks.Count == 2 && s.Marks[0].Role == "subject" && s.Marks[1].Role == "both";
        if (s.Marks.Count > 0) s.Marks[0].Role = "normal";
        s.Save();
        var saved = Doc(p)["marks"] as JsonArray;
        var pending = saved?.OfType<JsonObject>().FirstOrDefault(o => o["role"]?.GetValue<string>() == "pending");
        bool verbatim = pending != null && pending["src"]?.GetValue<string>() == "candidate" && pending["track"]?.GetValue<int>() == 7 && pending["from"]?.GetValue<double>() == 0.4;
        check(read == 2 && roles && saved?.Count == 3 && verbatim,
            $"19) 모르는 역할(pending)의 앱 표시는 손으로 쓴 표시로 둔다 — 앱 표시로 읽은 수 {read} (role 없음 → subject · both 그대로 {roles}) · 저장한 표시 {saved?.Count} · pending 글자 그대로 {verbatim}");
    }

    // 20) 같은 추적 구간(추적기를 비운 뒤)에서 다른 번호의 후보가 받은 검수는 잇지 않는다 (2026-12-21 일곱째 리뷰 47번 — 예전엔 지금 선언돼 있는 후보의 것만 막아,
    //     A 가 끝난 뒤 바로 옆에 선언된 B 가 A 의 검수를 이어 B 를 고르면 A 의 행도 바뀌었다). 구간이 바뀐 뒤(시크 — 새 번호)의 같은 차와 같은 번호는 그대로 잇는다
    private static void OtherTrackSameSession(Action<bool, string> check)
    {
        NormBox boxA = B(0.30, 0.40), boxB = B(0.36, 0.40);
        var markA = Cand(boxA, 5200, "normal", track: 6);
        var evA = Declared(boxA, 5200, 6);
        var rowsA = new[] { (evA, (ReviewMark?)markA) };
        var evB = Declared(boxB, 9000, 7);                       // A 가 끝난 뒤 같은 구간(첫 번호 1)에서 옆 차
        var heldB = ReviewStore.HeldByOtherTracks(evB, rowsA, sessionFirstTrack: 1);
        var b = ReviewStore.PickFor(evB, [markA], busy: heldB.Contains);
        var evA2 = Declared(B(0.302, 0.401), 9000, 15);          // 시크 뒤(첫 번호 12) 같은 차
        var heldA2 = ReviewStore.HeldByOtherTracks(evA2, rowsA, sessionFirstTrack: 12);
        var a2 = ReviewStore.PickFor(evA2, [markA], busy: heldA2.Contains);
        var evA3 = Declared(boxA, 9000, 6);                      // 같은 구간에서 같은 번호로 다시 선 같은 차
        var heldA3 = ReviewStore.HeldByOtherTracks(evA3, rowsA, sessionFirstTrack: 1);
        var a3 = ReviewStore.PickFor(evA3, [markA], busy: heldA3.Contains);
        check(b == null && ReferenceEquals(a2, markA) && ReferenceEquals(a3, markA),
            $"20) 같은 추적 구간에서 끝난 옆 차 A 의 검수는 B 가 잇지 않는다 · 시크 뒤 새 번호의 A · 같은 번호의 A 는 잇는다 — B→{(b == null ? "없음(새 검수)" : "A 의 검수")} · 시크 뒤 A→{(a2 == null ? "없음" : "A 의 검수")} · 같은 번호 A→{(a3 == null ? "없음" : "A 의 검수")}");
    }

    // 21) 다시 읽어 이을 때 같은 새 검수를 나눠 쓰던 두 행이 서로 다른 읽은 표시를 고르면(시크 뒤 같은 자리에 선 옆 차가 앞 차의 새 검수를 이었다) 저마다 제 것을 받는다
    //     (2026-12-21 일곱째 리뷰 47번 — 예전엔 묶음 전체에 가장 많이 겹친 하나를 줘, 두 행이 모두 A 의 검수를 받고 B 의 검수는 '검수 전'으로 남았다)
    private static void RematchSplit(Action<bool, string> check)
    {
        NormBox boxA = B(0.30, 0.40), boxB = B(0.36, 0.40);
        var markA = Cand(boxA, 5200, "normal", track: 6);
        var markB = Cand(boxB, 5400, "subject", track: 15);
        var evA = Declared(boxA, 5200, 6);
        var evB = Declared(boxB, 5400, 15);
        var fresh = Cand(boxA, 5200, null, track: 6);
        var got = ReviewStore.Rematch([(evA, fresh, Array.Empty<NormBox>()), (evB, fresh, Array.Empty<NormBox>())], [markA, markB]);
        check(ReferenceEquals(got[0], markA) && ReferenceEquals(got[1], markB),
            $"21) 같은 새 검수를 나눠 쓰던 두 차가 다시 읽은 파일에서 저마다 다른 검수를 고르면 저마다 받는다 — A→{Of(got[0])} · B→{Of(got[1])}");
        string Of(ReviewMark? m) => m == null ? "없음" : ReferenceEquals(m, markA) ? "A 의 검수" : ReferenceEquals(m, markB) ? "B 의 검수" : "?";
    }
}

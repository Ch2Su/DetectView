using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DetectView
{
    /// <summary>
    /// 검수 한 건 — 사용자가 유고 후보(또는 직접 찍은 차)를 정상·돌발·판단 보류로 고른 것 (MainWindow.Review.cs, 2026-12-12 시안 '검수' 안 2 — 사용자 선택).
    /// 영상 옆 <c>&lt;영상&gt;.label.json</c> 의 marks 한 줄이 된다 — <c>experiments/PixelRule/track_tokens.py</c> 의 --label 이 그대로 읽는 꼴
    /// (t 초 · box 또는 x·y 점(프레임 0~1) · role). src · track · label · from · view 는 앱이 붙이는 참고 칸이다(track_tokens 는 안 읽는다)
    /// </summary>
    internal sealed class ReviewMark
    {
        public const string SrcCandidate = "candidate";   // 규칙이 낸 유고 후보를 고른 것
        public const string SrcManual = "manual";         // 규칙이 놓친 차를 사용자가 멈춘 화면에서 찍은 것

        public required string Src { get; init; }
        /// <summary>영상 시각 (ms) — 후보는 선언한 때, 사용자 표시는 찍은 프레임</summary>
        public double Ms { get; init; }
        /// <summary>후보가 멈추기 시작한 때 (ms, 없으면 −1) — 다시 열었을 때 같은 후보를 알아보는 데 쓴다(<see cref="ReviewStore.SameCandidate"/>)</summary>
        public double FromMs { get; init; } = -1;
        /// <summary>그 시각 그 차의 박스 (프레임 0~1). 없으면 점(<see cref="X"/>, <see cref="Y"/>)</summary>
        public NormBox? Box { get; init; }
        public double X { get; init; }
        public double Y { get; init; }
        /// <summary>앱의 추적 번호 (참고 — 0 = 없음). 시크하면 새 번호가 붙으므로 같은 차를 알아보는 데는 박스를 쓴다</summary>
        public int Track { get; init; }
        /// <summary>후보를 선언한 화면(뷰)의 번호 — 파일의 view (0 = 모름: 화면 번호를 적기 전 파일 · 구역 파일의 뷰 번호가 없음). 둘 다 알고 다르면 같은 후보가 아니다(<see cref="ReviewStore.SameCandidate"/>)</summary>
        public int View { get; init; }
        /// <summary>검출 라벨 (참고 — 다시 열었을 때 사용자 표시 행의 글자)</summary>
        public string Label { get; init; } = "";
        /// <summary>track_tokens 의 role — normal(정상) · subject(돌발 — 문제 차량) · responder(돌발 — 출동 차량) · unsure(판단 보류). null = 검수 전(파일에 안 쓴다)</summary>
        public string? Role { get; set; }
        /// <summary>파일에서 읽은 칸 가운데 앱이 모르는 것 (손으로 더한 note 등) — 쓸 때 그대로 둔다</summary>
        public JsonObject? Extra { get; init; }
        /// <summary>화면 전용(파일에 안 쓴다) — 바꾼 뒤의 저장이 실패해 고른 값이 아직 파일에 없다. 칩에 ⚠ (MainWindow.Review.cs SaveReview)</summary>
        public bool Unsaved { get; set; }
    }

    /// <summary>
    /// 영상 하나의 검수 기록 (<c>&lt;영상&gt;.label.json</c>) — 순수(WPF 없음). 구역 파일처럼 영상 옆에 두고 바뀔 때마다 바로 쓴다.
    /// <list type="bullet">
    /// <item><c>incident</c>: 돌발(subject · responder · both) 표시가 하나라도 있으면 true</item>
    /// <item><c>unmarked: "unknown"</c>: 기본 — 앱에선 영상을 중간까지만 보거나 후보만 고르고 닫는 일이 흔해, 표시 안 한 차를 '아님(0)'으로 배우면 안 된다.
    /// 사용자가 [검수 끝]을 누르면(<see cref="Done"/>) 이 키를 빼 표시 안 한 차를 '아님'으로 둔다 — 돌발 없는 평소 영상도 '아님' 영상이 된다</item>
    /// <item>손으로 쓴 파일이 이미 있으면 src 가 없는 표시와 앱이 모르는 키(type · not_object_tracks …)는 그대로 둔다 — 앱은 src 가 있는 표시만 고친다.
    /// 손으로 쓴 incident: true(영상 단위 정답)도 낮추지 않는다(<see cref="_incidentFloor"/>) — 앱이 쓸 때 <c>"incident_by_hand": true</c> 로 따로 남긴다
    /// (낮추려면 그 키를 손으로 false 로 고친다 — 지우기만 하면 '돌발 표시 없는 true'라 다시 손으로 쓴 것으로 본다. track_tokens 는 이 키를 읽지 않는다)</item>
    /// <item>열 때 읽지 못한 파일(<see cref="GuardsOriginal"/>)은 원본을 <c>.bad</c> 로 남긴 뒤에만 덮어쓴다 — <see cref="RecordFile"/></item>
    /// </list>
    /// 한 스레드(UI)에서만 쓴다
    /// </summary>
    internal sealed class ReviewStore
    {
        private const string ByHandKey = "incident_by_hand";
        private static readonly string[] OwnKeys = ["incident", ByHandKey, "unmarked", "marks"];
        private static readonly string[] MarkKeys = ["t", "box", "x", "y", "role", "src", "track", "label", "from", "view"];
        private static readonly string[] IncidentRoles = ["subject", "responder", "both"];   // track_tokens 가 1(돌발)로 읽는 역할
        private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private readonly JsonObject _doc;                     // 읽은 파일 — 앱이 모르는 키를 그대로 쓴다
        private readonly List<JsonNode> _handMarks = [];      // src 가 없는 표시(손으로 쓴 것) — 그대로 앞에 쓴다
        private readonly List<ReviewMark> _marks = [];        // 앱이 쓴 표시 (Role 이 있는 것만 파일로)
        // 손으로 쓴 incident: true — 표시 없이 영상 단위로만 '돌발'이라 적은 파일이 있다(track_tokens: 그 영상의 트랙은 모두 모름). 앱이 '정상'만 고른 뒤 false 로 덮지 않게.
        // 파일의 incident 값만으로는 손으로 쓴 것인지 앱이 표시에서 계산해 쓴 것인지 다시 열었을 때 알 수 없다 — 그래서 쓸 때 incident_by_hand 로 따로 남긴다.
        // 예전엔 '손으로 쓴 표시가 있거나 앱 표시가 없으면 손으로 쓴 것'으로 짐작해, 다시 열면 손으로 쓴 true 가 풀리거나(정상 하나 더 고르면 false)
        // 앱이 계산한 true 가 굳었다(돌발을 정상으로 바꿔도 true) — 2026-12-18 리뷰 4번 · 셀프 테스트 ⑯
        private readonly bool _incidentFloor;

        private ReviewStore(string path, JsonObject doc, bool done, bool incidentFloor)
        {
            FilePath = path;
            _doc = doc;
            Done = done;
            _incidentFloor = incidentFloor;
        }

        public static string PathFor(string videoPath) => videoPath + ".label.json";

        public string FilePath { get; }

        /// <summary>[검수 끝] — 표시 안 한 차는 모두 '아님'. 파일에 <c>unmarked</c> 키가 없는 것과 같다(손으로 다 표시한 파일도 그렇다)</summary>
        public bool Done { get; set; }

        /// <summary>앱이 쓴 표시 (검수 전인 것은 넣지 않는다)</summary>
        public IReadOnlyList<ReviewMark> Marks => _marks;

        /// <summary>손으로 쓴 표시 수 (src 가 없는 것)</summary>
        public int HandMarkCount => _handMarks.Count;

        public static ReviewStore Empty(string path) => new(path, new JsonObject(), done: false, incidentFloor: false);

        /// <summary>열 때 파일을 읽지 못했다(다른 프로그램이 잠금 등) — 빈 기록으로 시작하되 원본을 지킨다(<see cref="GuardsOriginal"/>)</summary>
        public static ReviewStore Unread(string path) => new(path, new JsonObject(), done: false, incidentFloor: false) { GuardsOriginal = true };

        /// <summary>
        /// 원본을 지키는 중 — 읽지 못한 파일이 그 자리에 있다. 저장은 원본을 <c>.bad</c> 로 남긴 뒤에만 덮어쓰고(못 남기면 던진다) 쓸 것이 없어도 지우지 않는다.
        /// 아직 고른 것이 없을 때(<see cref="Pristine"/>) 다시 읽히면 부르는 쪽이 읽은 기록으로 바꾼다(MainWindow.Review.cs RetryUnreadReview)
        /// </summary>
        public bool GuardsOriginal { get; private set; }

        /// <summary>고른 것이 없다 — 다른 기록으로 바꿔도 잃는 것이 없다</summary>
        public bool Pristine => _marks.Count == 0 && !Done;

        /// <summary>마지막 <see cref="Save"/> 가 읽지 못했던 원본을 <c>.bad</c> 로 남기고 덮어썼다 (부르는 쪽이 한 번 알린다)</summary>
        public bool KeptOriginalAsBad { get; private set; }

        /// <summary>파일이 없으면 빈 기록. 형식이 틀리면 던진다 (부르는 쪽이 사유를 알리고 .bad 로 남긴 뒤 빈 기록으로 — 구역 파일과 같다)</summary>
        public static ReviewStore Load(string path)
        {
            return File.Exists(path) ? RecordFile.Read(path, text => Parse(path, text)) : Empty(path);
        }

        private static ReviewStore Parse(string path, string text)
        {
            var doc = JsonNode.Parse(text) as JsonObject ?? throw new FormatException("JSON 객체가 아님");
            bool done = !(doc["unmarked"] is JsonValue u && u.TryGetValue(out string? s) && s == "unknown");
            bool? incident = doc["incident"] is JsonValue iv && iv.TryGetValue(out bool b) ? b : null;
            var marks = doc["marks"];
            if (marks != null && marks is not JsonArray) throw new FormatException("marks 가 목록이 아님");
            // 표시 하나 없이 incident: true 만 있는 파일은 '나머지는 아님(검수 끝)'일 수 없다 — 돌발 영상에 돌발 차가 없게 된다. track_tokens 도 이 꼴이면 나머지를
            // 모름(-1)으로 읽는다(rest_unknown). 예전엔 unmarked 키가 없으니 검수 끝으로 열어, 차 하나를 정상으로 고르기만 해도 저장한 파일(표시 하나 · unmarked 없음)이
            // 나머지를 모두 '아님(0)'으로 바꿨다 (2026-12-18 리뷰 16번 — 셀프 테스트 ⑯ 3b). 새 키(review_completed 같은)는 두지 않는다 — 손으로 쓴 옛 정답 파일
            // (표시 있음 · unmarked 없음 = 나머지는 아님)이 모두 모름이 된다
            if (incident == true && (marks as JsonArray)?.Count is null or 0) done = false;
            var hand = new List<JsonNode>();
            var app = new List<ReviewMark>();
            int i = 0;
            foreach (var n in (marks as JsonArray) ?? new JsonArray())
            {
                i++;
                if (n is not JsonObject o) throw new FormatException($"marks 의 {i}번째가 객체가 아님");
                if (o["src"] is JsonValue sv && sv.TryGetValue(out string? src) && src is ReviewMark.SrcCandidate or ReviewMark.SrcManual && AppRole(o))
                    app.Add(ParseMark(o, src, i));
                else
                    hand.Add(o.DeepClone());
            }
            // 영상 단위 정답(손으로 쓴 true): 앱이 남긴 키가 있으면 그 값, 없으면(손으로만 쓴 파일 · 예전 판이 쓴 파일) 돌발 표시가 하나도 없는데 true 인 것 —
            // 표시에서 계산한 true 가 아니니 손으로 쓴 것이다. 돌발 표시가 있는 true 는 표시가 받치고 있어 굳히지 않는다(그 표시를 정상으로 바꾸면 내려간다)
            bool? byHand = doc[ByHandKey] is JsonValue hv && hv.TryGetValue(out bool hb) ? hb : null;
            bool roleMark = app.Any(m => IncidentRoles.Contains(m.Role)) || hand.Any(IsIncidentRole);
            var store = new ReviewStore(path, doc, done, incidentFloor: byHand ?? (incident == true && !roleMark));
            store._handMarks.AddRange(hand);
            store._marks.AddRange(app);
            return store;
        }

        // 앱이 읽어 고칠 표시의 역할인가 — 앱이 쓰는 역할(normal · subject · responder · unsure)과 손으로 고친 both, 그리고 없음(subject 로 읽는다).
        // 그 밖의 역할(손으로 고친 'pending' 등)을 단 앱 표시는 손으로 쓴 표시로 글자 그대로 둔다 — 예전엔 앱 표시로 읽어 행에 '돌발'로 보이고(RoleText 의 그 밖)
        // 돌발 여부(incident) 계산에선 돌발이 아니어서, 고르면 그 값을 덮어썼다 (2026-12-20 여섯째 리뷰 46번 — 셀프 테스트 ⑯ 19)
        private static readonly string[] AppRoles = ["normal", "subject", "responder", "unsure", "both"];
        private static bool AppRole(JsonObject o) => o["role"] switch
        {
            null => true,
            JsonValue v when v.TryGetValue(out string? r) => string.IsNullOrEmpty(r) || AppRoles.Contains(r),
            _ => false,
        };

        // 손으로 쓴 표시(JSON 그대로)가 돌발 역할인가 — role 이 없으면 track_tokens 처럼 subject
        private static bool IsIncidentRole(JsonNode h) => IncidentRoles.Contains(h["role"] is JsonValue v && v.TryGetValue(out string? r) ? r : "subject");

        private static ReviewMark ParseMark(JsonObject o, string src, int i)
        {
            double Num(string key) => o[key] is JsonValue v && v.TryGetValue(out double d) && double.IsFinite(d) ? d : throw new FormatException($"marks 의 {i}번째에 {key} 가 없음");
            NormBox? box = null;
            if (o["box"] is JsonArray a)
            {
                var c = a.Select(n => n is JsonValue v && v.TryGetValue(out double d) ? d : double.NaN).ToArray();
                if (c.Length != 4 || c.Any(d => !double.IsFinite(d))) throw new FormatException($"marks 의 {i}번째 box 가 숫자 넷이 아님");
                box = new NormBox(c[0], c[1], c[2], c[3]);
            }
            JsonObject? extra = null;
            foreach (var (k, v) in o)
                if (!MarkKeys.Contains(k)) (extra ??= new JsonObject())[k] = v?.DeepClone();
            return new ReviewMark
            {
                Src = src,
                Ms = Num("t") * 1000,
                FromMs = o["from"] is JsonValue f && f.TryGetValue(out double fs) ? fs * 1000 : -1,
                Box = box,
                X = box == null ? Num("x") : 0,
                Y = box == null ? Num("y") : 0,
                Track = o["track"] is JsonValue tv && tv.TryGetValue(out int t) ? t : 0,
                View = o["view"] is JsonValue vw && vw.TryGetValue(out int view) && view > 0 ? view : 0,
                Label = o["label"] is JsonValue lv && lv.TryGetValue(out string? l) ? l ?? "" : "",
                // role 이 없으면 track_tokens 처럼 subject(문제 차량)
                Role = o["role"] is JsonValue rv && rv.TryGetValue(out string? r) && !string.IsNullOrEmpty(r) ? r : "subject",
                Extra = extra,
            };
        }

        /// <summary>
        /// 같은 유고 후보인가 — 같은 자리(박스 IoU ≥ 0.5)에서 멈춘 구간(멈추기 시작 ~ 선언)이 겹친다(2초 여유).
        /// 추적 번호는 시크하면 새로 붙어(#6 → #15) 쓰지 않는다. 같은 자리에 한참 뒤 다시 선 차는 구간이 안 겹쳐 따로 고른다.
        /// 화면(뷰) 번호를 둘 다 알고 다르면 같은 후보가 아니다 — 화면이 바뀐 직후 다른 화면의 같은 자리에 선 차가 앞 화면 후보의 검수를 잇지 않게(2026-12-19 넷째 리뷰 27번).
        /// 번호를 모르는 옛 표시(0)는 예전처럼 자리 · 구간으로 본다
        /// </summary>
        public static bool SameCandidate(ReviewMark m, ZoneEvent ev)
        {
            const double SlackMs = 2000;   // 늘리지 말 것 — 다시 보기 뒤 이어 재생하면 서 있던 차가 모두 그때부터 새로 세어, 옆 차까지 이 여유에 든다 (2026-12-24 코드 리뷰 2번 — ReviewLinks)
            return SameSpot(m, ev) && StopFrom(m) <= ev.Ms + SlackMs && ev.Ms - ev.DwellMs <= m.Ms + SlackMs;
        }

        /// <summary>같은 자리인가 — 유고 후보의 검수이고 박스가 반 넘게 겹치며(IoU ≥ 0.5) 같은 화면이다. 멈춘 구간은 보지 않는다</summary>
        internal static bool SameSpot(ReviewMark m, ZoneEvent ev) =>
            m.Src == ReviewMark.SrcCandidate && m.Box is { } a && ev.Box is { } b && a.IoU(b) >= 0.5 && SameView(m, ev.View);

        /// <summary>검수의 화면(뷰)이 이 화면인가 — 어느 한쪽 번호를 모르면(0) 같은 것으로 본다</summary>
        internal static bool SameView(ReviewMark m, int view) => m.View <= 0 || view <= 0 || m.View == view;

        /// <summary>검수의 차가 멈추기 시작한 때 (ms) — 적혀 있지 않은 옛 표시는 선언 5초 전</summary>
        internal static double StopFrom(ReviewMark m) => m.FromMs >= 0 ? m.FromMs : m.Ms - 5000;

        /// <summary>
        /// 새로 선언된 후보(ev)에 이을 검수를 고른다 — pool(화면의 행들이 쓰는 검수 · 파일의 표시) 가운데 같은 후보(<see cref="SameCandidate"/>)이고 박스가 가장 많이 겹치는 것. 없으면 null(새 검수를 단다).
        /// 나란히 선 두 차는 박스 IoU 가 0.5 를 넘고(같은 크기 트럭이 60px 어긋나면 0.54 — 중복 박스 필터는 둘 다 남긴다) 멈춘 구간도 겹쳐 '같은 후보'로 보인다.
        /// 예전엔 처음 맞는 검수를 그대로 이어, 한 차를 '정상'으로 고르면 옆 차의 행도 정상이 됐다(2026-12-18 리뷰 3번 · 셀프 테스트 ⑯). 그래서 둘을 뺀다:
        /// <list type="bullet">
        /// <item>busy — 다른 차의 것으로 아는 검수: 같은 추적 구간에서 다른 번호의 후보가 받은 것(<see cref="HeldByOtherTracks"/>)과 그 시각에 다른 번호가 그 자리에 서 있던 것
        /// (<see cref="ReviewLinks"/> 가 정한다). 시크 뒤 다시 선언된 같은 차는 추적기를 비운 뒤라(새 구간) 그대로 잇는다</item>
        /// <item>others — 이 프레임의 다른 차량 박스. 검수의 박스가 그쪽과 더 많이 겹치면 그 차의 것이다(지난번에 한 차만 고른 파일을 다시 열었을 때,
        /// 아직 선언되지 않은 그 차 대신 옆 차가 먼저 선언되며 가져가지 않게)</item>
        /// </list>
        /// </summary>
        public static ReviewMark? PickFor(ZoneEvent ev, IEnumerable<ReviewMark?> pool, Func<ReviewMark, bool>? busy = null, IReadOnlyList<NormBox>? others = null)
        {
            if (ev.Box is not { } box) return null;
            ReviewMark? best = null;
            double bestIou = 0;
            foreach (var m in pool)
            {
                if (m == null || ReferenceEquals(m, best) || !SameCandidate(m, ev) || busy?.Invoke(m) == true) continue;
                var mb = m.Box!.Value;
                double iou = mb.IoU(box);
                if (iou <= bestIou || others?.Any(o => mb.IoU(o) > iou) == true) continue;
                best = m;
                bestIou = iou;
            }
            return best;
        }

        /// <summary>
        /// 새로 선언된 후보(ev)가 잇지 말아야 할 검수 — 같은 추적 구간(추적기를 비운 뒤로 — 번호가 sessionFirstTrack 이상)에서 다른 번호의 후보가 받은 검수(rows — <see cref="ReviewLinks"/>).
        /// 그 구간에선 번호가 바뀌면 다른 물체다(추적기는 비우기 전까지 같은 물체에 같은 번호를 준다). 예전엔 지금 선언돼 있는 후보가 쓰는 것만 막아,
        /// 후보 A 가 끝난 뒤 바로 옆에 선언된 B 가 A 의 검수를 이어 B 를 고르면 A 의 행도 바뀌었다 (2026-12-21 일곱째 리뷰 47번 — 셀프 테스트 ⑯ 20).
        /// 대가: 한 구간 안에서 추적이 끊겨 새 번호로 다시 선언된 같은 차도 새 검수를 받는다(파일엔 그 차의 후보 표시가 둘이 될 수 있다)
        /// </summary>
        public static HashSet<ReviewMark> HeldByOtherTracks(ZoneEvent ev, IEnumerable<(ZoneEvent Event, ReviewMark? Review)> rows, int sessionFirstTrack)
        {
            var held = new HashSet<ReviewMark>(ReferenceEqualityComparer.Instance);
            foreach (var (e, r) in rows)
                if (r != null && e.Kind == ZoneEventKind.Incident && e.TrackId != ev.TrackId && e.TrackId >= sessionFirstTrack) held.Add(r);
            return held;
        }

        /// <summary>
        /// 열 때 읽지 못한 검수 파일을 다시 읽었을 때, 후보들이 달고 있던 '검수 전' 새 검수(fresh)를 바꿀 읽은 표시 — 행마다 하나(rows 와 같은 순서, 바꿀 것이 없으면 null).
        /// 읽은 표시 하나는 한 묶음에만 (<see cref="ReviewLinks.Reread"/>). rows 는 선언 순의 (선언 이벤트, 달고 있던 새 검수, 선언한 프레임의 다른 차량 박스)
        /// </summary>
        public static ReviewMark?[] Rematch(IReadOnlyList<(ZoneEvent Event, ReviewMark Fresh, IReadOnlyList<NormBox>? Others)> rows, IReadOnlyList<ReviewMark> marks)
        {
            var result = new ReviewMark?[rows.Count];
            var taken = new HashSet<ReviewMark>(ReferenceEqualityComparer.Instance);
            // 같은 새 검수를 나눠 쓰는 행은 함께 본다. 행마다 고른 읽은 표시가 하나뿐이면 모든 행이 그것을 받는다 — 시크 뒤 다시 선언된 같은 차는 뒤 선언하고만 맞는 검수도 잇는다
            // (예전엔 첫 행의 선언만 보고 골라 그런 검수가 이어지지 않았다 — 2026-12-20 여섯째 리뷰 38번 · 셀프 테스트 ⑯ 18).
            // 행마다 다른 표시를 고르면 그 행들은 다른 차다(시크 뒤 같은 자리에 선 옆 차가 앞 차의 새 검수를 이었다) — 저마다 고른 것을 받고 못 고른 행은 새 검수 그대로.
            // 예전엔 묶음 전체에 가장 많이 겹친 하나를 줘, 다른 차의 행이 그 검수를 받고 제 표시는 '검수 전'으로 남았다 (2026-12-21 일곱째 리뷰 47번 — 셀프 테스트 ⑯ 21)
            foreach (var group in Enumerable.Range(0, rows.Count).GroupBy(i => rows[i].Fresh, ReferenceEqualityComparer.Instance))
            {
                var picks = group.Select(i => (Row: i, Mark: PickFor(rows[i].Event, marks, busy: taken.Contains, rows[i].Others))).ToList();
                var distinct = picks.Where(p => p.Mark != null).Select(p => p.Mark!).Distinct<ReviewMark>(ReferenceEqualityComparer.Instance).ToList();
                foreach (var (row, mark) in picks) result[row] = distinct.Count == 1 ? distinct[0] : mark;
                taken.UnionWith(distinct);
            }
            return result;
        }

        /// <summary>
        /// 검수 전 후보들(선언 시각 · 추적 번호) 가운데 (afterMs, afterTrack) 다음 것의 자리 — 뒤에 없으면 처음 것, 비었으면 −1. 순서는 선언 시각, 같으면 번호다.
        /// 영상 첫머리 · 옮긴 자리 · 화면이 바뀐 직후부터 서 있던 차들은 한 프레임에 함께 선언돼 시각이 같다 — 예전엔 시각만 견줘(그보다 큰 것) 함께 선언된 둘째부터를
        /// 건너뛰어, 고르지 않고 [다음 후보 ›]만 누르면 끝내 나오지 않았다 (2026-12-24 코드 리뷰 6번 — 셀프 테스트 ⑯ 28).
        /// '크거나 같은 것'으로만 바꾸면 같은 시각의 둘 사이만 오간다 — 번호까지 견줘야 한다
        /// </summary>
        public static int NextAfter(IReadOnlyList<(double Ms, int Track)> cands, double afterMs, int afterTrack)
        {
            int next = -1, first = -1;
            for (int i = 0; i < cands.Count; i++)
            {
                if (first < 0 || cands[i].CompareTo(cands[first]) < 0) first = i;
                if (cands[i].CompareTo((afterMs, afterTrack)) > 0 && (next < 0 || cands[i].CompareTo(cands[next]) < 0)) next = i;
            }
            return next >= 0 ? next : first;
        }

        /// <summary>
        /// 방금 보인 프레임(posMs)에서 로그에 되살릴 사용자 표시. 이어 재생한 프레임이면 앞 프레임(prevMs) 뒤부터 이 프레임까지의 표시(간격이 몇 초여도 — 화면 녹화의 긴 프레임 간격),
        /// 옮겨 온 프레임(jumped — 시크 · 한 장 보기, 또는 앞 프레임이 없는 영상의 첫 프레임)이면 이 프레임에 찍은 표시만 — 건너뛴 구간은 지나간 것이 아니다.
        /// 파일의 t 는 ms 로 반올림돼 있어 프레임 시각과 0.5 ms 까지 어긋난다 — 1 ms 여유를 두되 잇단 프레임의 구간이 겹치지 않게 양쪽에 같이 둔다
        /// </summary>
        public IEnumerable<ReviewMark> ManualMarksDue(double prevMs, double posMs, bool jumped)
        {
            double after = jumped || double.IsNaN(prevMs) ? posMs - 1 : prevMs + 1;
            return _marks.Where(m => m.Src == ReviewMark.SrcManual && m.Ms > after && m.Ms <= posMs + 1);
        }

        /// <summary>검수를 고른 표시를 넣는다 (이미 있으면 그대로)</summary>
        public void Add(ReviewMark m)
        {
            if (!_marks.Contains(m)) _marks.Add(m);
        }

        public bool Remove(ReviewMark m) => _marks.Remove(m);

        public bool Contains(ReviewMark m) => _marks.Contains(m);

        /// <summary>
        /// 파일로 쓴다(임시 파일에 다 쓴 뒤 옮긴다). 남길 것이 없으면(앱 표시 없음 · 검수 끝 아님 · 손으로 쓴 것 없음) 파일을 지운다 — 구역 파일과 같다.
        /// 실패는 던진다(부르는 쪽이 상태바에 알린다)
        /// </summary>
        public void Save()
        {
            var written = _marks.Where(m => m.Role != null).ToList();
            bool extraKeys = _doc.Any(kv => !OwnKeys.Contains(kv.Key));
            KeptOriginalAsBad = false;
            if (written.Count == 0 && _handMarks.Count == 0 && !Done && !extraKeys && !_incidentFloor)
            {
                if (GuardsOriginal) return;   // 읽지 못한 원본 — 쓸 것이 없으면 그대로 둔다(지우지 않는다)
                if (File.Exists(FilePath)) FileSaveRetry.Locked(() => File.Delete(FilePath));
                return;
            }
            bool incident = _incidentFloor || written.Any(m => IncidentRoles.Contains(m.Role)) || _handMarks.Any(IsIncidentRole);

            // 위 키는 한 줄씩, 표시는 한 줄에 하나 — 사람이 열어 보고 손으로 고치기 쉽게 (track_tokens 는 JSON 이면 된다)
            var lines = new List<string> { $"\"incident\": {(incident ? "true" : "false")}" };
            if (_incidentFloor) lines.Add($"\"{ByHandKey}\": true");
            if (!Done) lines.Add("\"unmarked\": \"unknown\"");
            foreach (var (k, v) in _doc)
                if (!OwnKeys.Contains(k)) lines.Add($"{JsonSerializer.Serialize(k, Compact)}: {(v == null ? "null" : v.ToJsonString(Compact))}");
            var marks = _handMarks.Select(h => h.ToJsonString(Compact)).Concat(written.Select(m => ToJson(m).ToJsonString(Compact))).ToList();
            lines.Add(marks.Count == 0 ? "\"marks\": []" : "\"marks\": [\n    " + string.Join(",\n    ", marks) + "\n  ]");
            string text = "{\n  " + string.Join(",\n  ", lines) + "\n}\n";

            // 열 때 읽지 못한 원본이 그 자리에 있으면 .bad 로 남긴 뒤에만 덮어쓴다 (못 남기면 던진다 — 부르는 쪽의 '저장 실패' 길)
            if (GuardsOriginal)
            {
                bool had = File.Exists(FilePath);
                RecordFile.KeepAsBadOrThrow(FilePath);
                GuardsOriginal = false;
                KeptOriginalAsBad = had;
            }
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            FileSaveRetry.Locked(() => File.Move(tmp, FilePath, overwrite: true));   // 잠깐의 잠김은 다시 해 본다 (Roi.cs FileSaveRetry)
        }

        private static double R(double v, int digits) => Math.Round(v, digits, MidpointRounding.AwayFromZero);

        private static JsonObject ToJson(ReviewMark m)
        {
            var o = new JsonObject { ["t"] = R(m.Ms / 1000, 3) };
            if (m.Box is { } b) o["box"] = new JsonArray(R(b.X1, 4), R(b.Y1, 4), R(b.X2, 4), R(b.Y2, 4));
            else { o["x"] = R(m.X, 4); o["y"] = R(m.Y, 4); }
            o["role"] = m.Role;
            o["src"] = m.Src;
            if (m.Track > 0) o["track"] = m.Track;
            if (m.View > 0) o["view"] = m.View;
            if (m.Label.Length > 0) o["label"] = m.Label;
            if (m.FromMs >= 0) o["from"] = R(m.FromMs / 1000, 3);
            if (m.Extra != null)
                foreach (var (k, v) in m.Extra) o[k] = v?.DeepClone();
            return o;
        }

        /// <summary>role → 화면 글자 (칩 · 판정 줄 · 상태바)</summary>
        public static string RoleText(string? role) => role switch
        {
            null => "검수 전",
            "normal" => "정상",
            "responder" => "돌발 · 출동",
            "unsure" => "보류",
            _ => "돌발",   // subject · both (손으로 고친 값)
        };

        /// <summary>role → 길게 (상태바 · 툴팁)</summary>
        public static string RoleLongText(string? role) => role switch
        {
            null => "검수 전",
            "normal" => "정상 (오경보)",
            "responder" => "돌발 — 출동 차량",
            "unsure" => "판단 보류",
            "both" => "돌발 — 둘이 한 상자",
            _ => "돌발 — 문제 차량",
        };

        public static string FormatSeconds(double ms) => (ms / 1000).ToString("0.0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// 어느 유고 후보(선언)에 어느 검수를 이었는지 — 순수(WPF 없음, 셀프 테스트 ⑯ 22~27). 화면의 로그 행이 아니라 여기에 따로 기억한다: [비우기]로 행을 지워도 추적은 이어지고 고른 검수는
    /// 파일에 남아 있어, 행만 보고 고르면 그 뒤 바로 옆에 선언된 다른 차가 그 검수를 이었다 — 그 차를 고르면 앞 차의 기록이 덮였다 (2026-12-24 코드 리뷰 3번).
    /// 새로 선언된 후보에 이을 검수(<see cref="Declared"/>)는 이 차례로 고른다:
    /// <list type="number">
    /// <item>그 검수의 차로 이미 아는 번호 — 같은 추적 구간(추적기를 비운 뒤)에서 이 번호가 받았거나, 검수의 멈춘 구간을 다시 보이는 동안 이 번호가 그 자리에 서 있었다. 그 뒤 떠난 적이 없으면
    /// 시간이 얼마나 지났든 같은 멈춤이다. 다시 보기를 끝내고 이어 재생하거나 구역을 고치면 번호는 그대로인 채 5초를 새로 세어 다시 선언하는데, 멈춘 구간만 견주면
    /// (<see cref="ReviewStore.SameCandidate"/>) 겹치지 않아 방금 고른 차가 '검수 전'으로 또 나왔다 (2026-12-24 코드 리뷰 2번)</item>
    /// <item>자리 · 멈춘 구간이 겹치는 검수(<see cref="ReviewStore.PickFor"/>). 다른 차의 것으로 아는 검수는 뺀다: 같은 구간에서 다른 번호가 받은 것(<see cref="ReviewStore.HeldByOtherTracks"/>) ·
    /// 그 시각에 함께 보이던 다른 번호가 그 자리에 서 있던 것(<see cref="OtherStoodThere"/>) · 이 프레임에서 다른 차의 박스에 더 겹치는 것</item>
    /// <item>없으면 새 검수('검수 전')</item>
    /// </list>
    /// 부르는 차례: 보이는 프레임마다 <see cref="Shown"/>, 그 프레임에서 선언된 후보마다 <see cref="Declared"/> (MainWindow.Review.cs). 한 스레드(UI)에서만 쓴다
    /// </summary>
    internal sealed class ReviewLinks
    {
        /// <summary>
        /// 서 있는 차의 박스가 검수의 박스와 이만큼 겹치면 그 검수의 자리에 선 것이다. 검수의 시각은 영상 시각이라 그때를 다시 보이면 같은 프레임 · 거의 같은 박스가 나온다 —
        /// 나란히 선 옆 차(IoU 0.54 쯤)와 갈리게 '같은 자리'(0.5)보다 높게 둔다
        /// </summary>
        private const double StandIou = 0.8;
        /// <summary>선언 뒤 이만큼(ms)까지도 누가 그 자리에 서 있는지 본다 — 멈춘 구간을 건너뛰어 그 뒤로 옮겨 왔을 때 옆 차에게 주지 않는 데만 쓴다</summary>
        private const double AfterMs = 5000;
        // 섰던 차가 떠난 것 · 오래 못 본 것은 유고 규칙이 후보를 끝내는 시간(GraceMs · DeclaredLostMs)과 같게 본다
        private static readonly IncidentOptions s_rule = new();

        private sealed class Link(ZoneEvent e, ReviewMark mark, NormBox[] others)
        {
            public readonly ZoneEvent Event = e;
            public ReviewMark Mark = mark;
            public readonly NormBox[] Others = others;   // 선언한 프레임의 다른 차량 박스
        }

        // 한 번호가 이 추적 구간에서 보인 동안 (영상 시각 ms)
        private sealed class Sight
        {
            public double First, Last;
            public bool Stood;                                // 선 적이 있다 — 떠남은 섰던 차에만 있다 (막 보이기 시작한 차는 아직 판정 전이라 '움직임'으로 나온다)
            public double MovingSince = -1;                   // 섰다가 움직이기 시작한 때 (서 있으면 −1)
            public double LeftMs = double.NegativeInfinity;   // 섰던 자리를 떠난(또는 오래 못 본) 마지막 때 — 그 앞에 서 있던 자리의 검수는 '이미 아는 번호'로 잇지 않는다
        }

        private sealed class Stay { public int Frames; public double LastMs; }

        // 검수 하나의 자리에 서 있던 번호들
        private sealed class Spot
        {
            public readonly Dictionary<int, Stay> During = [];   // 멈춘 구간(멈추기 시작 ~ 선언)을 보이는 동안
            public readonly Dictionary<int, Stay> After = [];    // 선언 뒤 AfterMs 까지
        }

        private readonly List<Link> _links = [];   // 이 영상에서 선언된 후보 모두 (선언 순) — [비우기]로 행이 사라진 것도
        // 아래는 지금 추적 구간의 것 — 추적기를 비우면 번호가 새로 붙으니 같이 비운다
        private int _firstTrack = 1;
        private readonly Dictionary<int, Sight> _sights = [];
        private readonly Dictionary<ReviewMark, Spot> _spots = new(ReferenceEqualityComparer.Instance);
        private readonly List<(int Track, NormBox Box)> _now = [];   // 방금 보인 프레임의 차량

        /// <summary>영상을 열거나 내렸다 — 번호가 1부터 다시 시작하므로 남기면 안 된다</summary>
        public void Clear()
        {
            _links.Clear();
            _firstTrack = 1;
            _sights.Clear();
            _spots.Clear();
            _now.Clear();
        }

        /// <summary>
        /// 프레임 하나가 화면에 나왔다 — 다시 보는 동안도 부른다(고른 후보의 멈춘 구간이 다시 보이는 때가 그때다). firstTrack = 그 프레임의 추적 구간 첫 번호(<see cref="Tracker.SessionFirstId"/>),
        /// dets = 화면에 그린 박스(frameW × frameH 픽셀 기준), marks = 파일의 표시(<see cref="ReviewStore.Marks"/>)
        /// </summary>
        public void Shown(double ms, int view, int firstTrack, IReadOnlyList<Det> dets, double frameW, double frameH, IReadOnlyList<ReviewMark> marks)
        {
            if (firstTrack != _firstTrack)
            {
                _firstTrack = firstTrack;
                _sights.Clear();
                _spots.Clear();
            }
            _now.Clear();
            if (frameW < 1 || frameH < 1) return;
            var standing = new List<(int Track, NormBox Box)>();
            foreach (var d in dets)
            {
                if (d.TrackId <= 0 || DuplicateBoxes.GroupOf(d.Label) != "vehicle") continue;
                var box = NormBox.Of(d, frameW, frameH);
                _now.Add((d.TrackId, box));
                if (d.Held) continue;   // 검출 없이 잠깐 그려 둔 박스 — 자리는 알지만(_now) 본 것은 아니다
                Note(d.TrackId, ms, d.Stationary);
                if (d.Stationary) standing.Add((d.TrackId, box));
            }
            if (standing.Count == 0) return;
            foreach (var m in _links.Select(l => l.Mark).Concat(marks))
            {
                if (ms < ReviewStore.StopFrom(m) - 1 || ms > m.Ms + AfterMs) continue;   // 파일의 시각은 ms 로 반올림돼 있다 — 1 ms 여유
                if (m.Src != ReviewMark.SrcCandidate || m.Box is not { } at || !ReviewStore.SameView(m, view)) continue;
                var (track, iou) = standing.Select(v => (v.Track, IoU: at.IoU(v.Box))).MaxBy(v => v.IoU);   // 한 프레임에 하나 — 가장 겹치는 차
                if (iou < StandIou) continue;
                if (!_spots.TryGetValue(m, out var spot)) _spots[m] = spot = new Spot();
                var stays = ms <= m.Ms + 1 ? spot.During : spot.After;
                if (!stays.TryGetValue(track, out var stay)) stays[track] = stay = new Stay();
                else if (stay.LastMs == ms) continue;   // 여러 후보가 나눠 쓰거나 파일에도 있는 검수 — 이 프레임은 이미 셌다
                stay.Frames++;
                stay.LastMs = ms;
            }
        }

        private void Note(int track, double ms, bool still)
        {
            if (!_sights.TryGetValue(track, out var s)) _sights[track] = s = new Sight { First = ms };
            else if (ms - s.Last >= s_rule.DeclaredLostMs) s.LeftMs = ms;   // 오래 못 봤다 — 추적기는 10초까지 같은 번호로 잇지만 그사이 다른 차가 섰을 수 있다
            s.Last = ms;
            if (still)
            {
                s.Stood = true;
                s.MovingSince = -1;
            }
            else if (s.Stood)
            {
                if (s.MovingSince < 0) s.MovingSince = ms;
                if (ms - s.MovingSince >= s_rule.GraceMs) s.LeftMs = ms;
            }
        }

        /// <summary>방금 보인 프레임(<see cref="Shown"/>)에서 후보가 선언됐다 — 이을 검수를 골라 기억하고 돌려준다. 박스가 없는 이벤트로는 부르지 않는다. marks = 파일의 표시</summary>
        public ReviewMark Declared(ZoneEvent e, IReadOnlyList<ReviewMark> marks)
        {
            var others = _now.Where(v => v.Track != e.TrackId).Select(v => v.Box).ToArray();
            var pool = _links.Select(l => l.Mark).Concat(marks).ToList();
            var held = ReviewStore.HeldByOtherTracks(e, _links.Select(l => (l.Event, (ReviewMark?)l.Mark)), _firstTrack);
            bool Busy(ReviewMark m) => held.Contains(m) || OtherStoodThere(m, e.TrackId);
            var mark = pool.Where(m => SameStop(m, e) && !Busy(m)).MaxBy(m => m.Ms)
                ?? ReviewStore.PickFor(e, pool, Busy, others)
                ?? new ReviewMark
                {
                    Src = ReviewMark.SrcCandidate,
                    Ms = e.Ms,
                    FromMs = Math.Max(0, e.Ms - e.DwellMs),
                    Box = e.Box,
                    Track = e.TrackId,
                    Label = e.Label,
                    View = e.View,
                };
            _links.Add(new Link(e, mark, others));
            return mark;
        }

        // 이 번호가 그 검수의 차이고 그 뒤 떠난 적이 없다 — 이 번호가 이미 받았거나(번호는 한 영상에서 다시 쓰이지 않는다) 멈춘 구간에 그 자리에 서 있었다.
        // 자리도 본다: 가려졌다 나오며 번호가 옆 차로 옮겨 붙었으면 다른 차다
        private bool SameStop(ReviewMark m, ZoneEvent e)
        {
            if (!ReviewStore.SameSpot(m, e)) return false;
            double left = _sights.TryGetValue(e.TrackId, out var s) ? s.LeftMs : double.NegativeInfinity;
            return _links.Any(l => ReferenceEquals(l.Mark, m) && l.Event.TrackId == e.TrackId && l.Event.Ms > left)
                || (_spots.TryGetValue(m, out var spot) && spot.During.TryGetValue(e.TrackId, out var stay) && stay.LastMs > left);
        }

        // 그 검수의 자리에 서 있던 차가 따로 있다 — 이 번호보다 오래(프레임 수로) 서 있었고 둘이 함께 보인 적이 있는 번호. 시크하면 번호가 새로 붙어 고른 차가 다시 선언되기 전에
        // 떠나면 이것으로만 안다(예전엔 옆 차가 그 검수를 이었다 — 2026-12-24 코드 리뷰 3번). 함께 보인 적이 없으면 추적이 끊겨 번호가 바뀐 같은 차일 수 있어 막지 않는다
        private bool OtherStoodThere(ReviewMark m, int track)
        {
            if (!_spots.TryGetValue(m, out var spot)) return false;
            var stays = spot.During.Count > 0 ? spot.During : spot.After;
            int mine = stays.TryGetValue(track, out var own) ? own.Frames : 0;
            return stays.Any(kv => kv.Key != track && kv.Value.Frames > mine && SeenTogether(kv.Key, track));
        }

        private bool SeenTogether(int a, int b) =>
            _sights.TryGetValue(a, out var x) && _sights.TryGetValue(b, out var y) && x.First <= y.Last && y.First <= x.Last;

        /// <summary>
        /// 열 때 읽지 못한 검수 파일을 이제 읽었다(marks). 후보들이 달고 있던 '검수 전' 새 검수를 읽은 표시로 바꾸고(<see cref="ReviewStore.Rematch"/>) 바뀐 것만 (선언 이벤트 → 받은 검수)로 돌려준다.
        /// [비우기]로 행이 사라진 후보도 함께 본다 — 빼면 남은 옆 차의 행이 그 후보의 검수를 가져간다 (2026-12-24 코드 리뷰 3번)
        /// </summary>
        public Dictionary<ZoneEvent, ReviewMark> Reread(IReadOnlyList<ReviewMark> marks)
        {
            var changed = new Dictionary<ZoneEvent, ReviewMark>(ReferenceEqualityComparer.Instance);
            var fresh = _links.Where(l => l.Mark.Role == null).ToList();
            var got = ReviewStore.Rematch(fresh.Select(l => (l.Event, l.Mark, (IReadOnlyList<NormBox>?)l.Others)).ToList(), marks);
            // 새 검수의 자리에 서 있던 번호의 기억도 옮긴다 — 안 옮기면 다시 보고 고른 뒤 이어 재생할 때 같은 차가 또 '검수 전'이다. 나눠 쓰던 후보들이 서로 다른 표시를 받았으면 누구의 것인지 몰라 두고 간다
            foreach (var group in Enumerable.Range(0, fresh.Count).GroupBy<int, ReviewMark>(i => fresh[i].Mark, ReferenceEqualityComparer.Instance).ToList())
            {
                var kept = group.Select(i => got[i]).OfType<ReviewMark>().Distinct<ReviewMark>(ReferenceEqualityComparer.Instance).ToList();
                if (kept.Count == 1 && _spots.Remove(group.Key, out var spot)) _spots[kept[0]] = spot;
            }
            for (int i = 0; i < fresh.Count; i++)
                if (got[i] is { } m) changed[fresh[i].Event] = fresh[i].Mark = m;
            return changed;
        }
    }
}

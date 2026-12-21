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
            if (m.Src != ReviewMark.SrcCandidate || m.Box is not { } a || ev.Box is not { } b || a.IoU(b) < 0.5) return false;
            if (m.View > 0 && ev.View > 0 && m.View != ev.View) return false;
            const double SlackMs = 2000;
            double mFrom = m.FromMs >= 0 ? m.FromMs : m.Ms - 5000;
            double eFrom = ev.Ms - ev.DwellMs;
            return mFrom <= ev.Ms + SlackMs && eFrom <= m.Ms + SlackMs;
        }

        /// <summary>
        /// 새로 선언된 후보(ev)에 이을 검수를 고른다 — pool(화면의 행들이 쓰는 검수 · 파일의 표시) 가운데 같은 후보(<see cref="SameCandidate"/>)이고 박스가 가장 많이 겹치는 것. 없으면 null(새 검수를 단다).
        /// 나란히 선 두 차는 박스 IoU 가 0.5 를 넘고(같은 크기 트럭이 60px 어긋나면 0.54 — 중복 박스 필터는 둘 다 남긴다) 멈춘 구간도 겹쳐 '같은 후보'로 보인다.
        /// 예전엔 처음 맞는 검수를 그대로 이어, 한 차를 '정상'으로 고르면 옆 차의 행도 정상이 됐다(2026-12-18 리뷰 3번 · 셀프 테스트 ⑯). 그래서 둘을 뺀다:
        /// <list type="bullet">
        /// <item>busy — 지금 선언돼 있는(끝 행이 아직 없는) 다른 번호의 후보가 쓰는 검수, 그리고 같은 추적 구간에서 다른 번호의 후보가 받은 검수(<see cref="HeldByOtherTracks"/>).
        /// 시크 뒤 다시 선언된 같은 차는 추적기를 비운 뒤라(새 구간) 그대로 잇는다</item>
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
        /// 새로 선언된 후보(ev)가 잇지 말아야 할 검수 — 같은 추적 구간(추적기를 비운 뒤로 — 번호가 sessionFirstTrack 이상)에서 다른 번호의 후보 행이 받은 검수.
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
        /// 열 때 읽지 못한 검수 파일을 다시 읽었을 때, 화면의 후보 행들이 달고 있던 '검수 전' 새 검수(fresh)를 바꿀 읽은 표시 — 행마다 하나(rows 와 같은 순서, 바꿀 것이 없으면 null).
        /// 읽은 표시 하나는 한 묶음에만 (MainWindow.Review.cs RetryUnreadReview). rows 는 로그 순서(선언 순)의 (선언 이벤트, 달고 있던 새 검수, 선언한 프레임의 다른 차량 박스)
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
}

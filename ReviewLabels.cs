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
    /// (t 초 · box 또는 x·y 점(프레임 0~1) · role). src · track · label · from 은 앱이 붙이는 참고 칸이다(track_tokens 는 안 읽는다)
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
    /// 손으로 쓴 incident: true(영상 단위 정답)도 낮추지 않는다(<see cref="_incidentFloor"/>)</item>
    /// </list>
    /// 한 스레드(UI)에서만 쓴다
    /// </summary>
    internal sealed class ReviewStore
    {
        private static readonly string[] OwnKeys = ["incident", "unmarked", "marks"];
        private static readonly string[] MarkKeys = ["t", "box", "x", "y", "role", "src", "track", "label", "from"];
        private static readonly string[] IncidentRoles = ["subject", "responder", "both"];   // track_tokens 가 1(돌발)로 읽는 역할
        private static readonly JsonSerializerOptions Compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        private readonly JsonObject _doc;                     // 읽은 파일 — 앱이 모르는 키를 그대로 쓴다
        private readonly List<JsonNode> _handMarks = [];      // src 가 없는 표시(손으로 쓴 것) — 그대로 앞에 쓴다
        private readonly List<ReviewMark> _marks = [];        // 앱이 쓴 표시 (Role 이 있는 것만 파일로)
        // 손으로 쓴 incident: true — 표시 없이 영상 단위로만 '돌발'이라 적은 파일이 있다(track_tokens: 그 영상의 트랙은 모두 모름). 앱이 '정상'만 고른 뒤 false 로 덮지 않게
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

        /// <summary>파일이 없으면 빈 기록. 형식이 틀리면 던진다 (부르는 쪽이 사유를 알리고 .bad 로 남긴 뒤 빈 기록으로 — 구역 파일과 같다)</summary>
        public static ReviewStore Load(string path)
        {
            if (!File.Exists(path)) return Empty(path);
            var doc = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject ?? throw new FormatException("JSON 객체가 아님");
            bool done = !(doc["unmarked"] is JsonValue u && u.TryGetValue(out string? s) && s == "unknown");
            bool? incident = doc["incident"] is JsonValue iv && iv.TryGetValue(out bool b) ? b : null;
            var marks = doc["marks"];
            if (marks != null && marks is not JsonArray) throw new FormatException("marks 가 목록이 아님");
            var hand = new List<JsonNode>();
            var app = new List<ReviewMark>();
            int i = 0;
            foreach (var n in (marks as JsonArray) ?? new JsonArray())
            {
                i++;
                if (n is not JsonObject o) throw new FormatException($"marks 의 {i}번째가 객체가 아님");
                if (o["src"] is JsonValue sv && sv.TryGetValue(out string? src) && src is ReviewMark.SrcCandidate or ReviewMark.SrcManual)
                    app.Add(ParseMark(o, src, i));
                else
                    hand.Add(o.DeepClone());
            }
            var store = new ReviewStore(path, doc, done, incidentFloor: incident == true && (hand.Count > 0 || app.Count == 0));
            store._handMarks.AddRange(hand);
            store._marks.AddRange(app);
            return store;
        }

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
                Label = o["label"] is JsonValue lv && lv.TryGetValue(out string? l) ? l ?? "" : "",
                // role 이 없으면 track_tokens 처럼 subject(문제 차량)
                Role = o["role"] is JsonValue rv && rv.TryGetValue(out string? r) && !string.IsNullOrEmpty(r) ? r : "subject",
                Extra = extra,
            };
        }

        /// <summary>
        /// 같은 유고 후보인가 — 같은 자리(박스 IoU ≥ 0.5)에서 멈춘 구간(멈추기 시작 ~ 선언)이 겹친다(2초 여유).
        /// 추적 번호는 시크하면 새로 붙어(#6 → #15) 쓰지 않는다. 같은 자리에 한참 뒤 다시 선 차는 구간이 안 겹쳐 따로 고른다
        /// </summary>
        public static bool SameCandidate(ReviewMark m, ZoneEvent ev)
        {
            if (m.Src != ReviewMark.SrcCandidate || m.Box is not { } a || ev.Box is not { } b || a.IoU(b) < 0.5) return false;
            const double SlackMs = 2000;
            double mFrom = m.FromMs >= 0 ? m.FromMs : m.Ms - 5000;
            double eFrom = ev.Ms - ev.DwellMs;
            return mFrom <= ev.Ms + SlackMs && eFrom <= m.Ms + SlackMs;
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
            if (written.Count == 0 && _handMarks.Count == 0 && !Done && !extraKeys && !_incidentFloor)
            {
                if (File.Exists(FilePath)) RetryLocked(() => File.Delete(FilePath));
                return;
            }
            bool incident = _incidentFloor
                || written.Any(m => IncidentRoles.Contains(m.Role))
                || _handMarks.Any(h => IncidentRoles.Contains(h["role"] is JsonValue v && v.TryGetValue(out string? r) ? r : "subject"));

            // 위 키는 한 줄씩, 표시는 한 줄에 하나 — 사람이 열어 보고 손으로 고치기 쉽게 (track_tokens 는 JSON 이면 된다)
            var lines = new List<string> { $"\"incident\": {(incident ? "true" : "false")}" };
            if (!Done) lines.Add("\"unmarked\": \"unknown\"");
            foreach (var (k, v) in _doc)
                if (!OwnKeys.Contains(k)) lines.Add($"{JsonSerializer.Serialize(k, Compact)}: {(v == null ? "null" : v.ToJsonString(Compact))}");
            var marks = _handMarks.Select(h => h.ToJsonString(Compact)).Concat(written.Select(m => ToJson(m).ToJsonString(Compact))).ToList();
            lines.Add(marks.Count == 0 ? "\"marks\": []" : "\"marks\": [\n    " + string.Join(",\n    ", marks) + "\n  ]");
            string text = "{\n  " + string.Join(",\n  ", lines) + "\n}\n";

            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            RetryLocked(() => File.Move(tmp, FilePath, overwrite: true));
        }

        // 바꿔 끼우기·지우기는 다른 프로그램이 그 파일을 지우기 공유 없이 열고 있으면 'Access to the path is denied' 로 실패한다
        // (편집기 · 백신 검사 · track_tokens 가 읽는 중 · UI 테스트의 Get-Content — 닫으면 바로 된다). 그런 잠김은 잠깐이라 몇 번(최대 0.2초) 다시 해 본다:
        // 저장 실패는 칩 '⚠' · [검수] '저장 실패'로 크게 보이니(MainWindow.Review.cs) 잠깐의 잠김으로 헛경보가 나지 않게 (2026-12-13 — Test-Incident 4d 가 한 번 걸렸다).
        // 계속 막히면(권한 · 임시 파일 자리의 폴더 — 그건 WriteAllText 에서 다시 해 보지 않고 바로 실패한다) 마지막 예외를 던진다
        private static void RetryLocked(Action io)
        {
            for (int i = 0; ; i++)
            {
                try { io(); return; }
                catch (Exception ex) when (i < 4 && ex is IOException or UnauthorizedAccessException) { System.Threading.Thread.Sleep(50); }
            }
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

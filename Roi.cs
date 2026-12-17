using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DetectView
{
    /// <summary>
    /// 관심 구역(ROI) 유형 — 나중에 유고 규칙이 '갓길에 멈춤'과 '신호대기 줄에 멈춤'을 가르는 데 쓴다
    /// (CLAUDE.md '관심 구역'). 무시 구역은 규칙에서 빼는 자리(방향 안내 글자·기둥·레터박스 등).
    /// </summary>
    internal enum RoiKind { Lane, Shoulder, Stopline, Ignore }

    internal static class RoiKinds
    {
        public static readonly RoiKind[] All = [RoiKind.Lane, RoiKind.Shoulder, RoiKind.Stopline, RoiKind.Ignore];

        /// <summary>화면에 보이는 이름 (UI 테스트가 목록 항목·콤보 항목 이름으로 읽는다)</summary>
        public static string Name(RoiKind k) => k switch
        {
            RoiKind.Lane => "차로",
            RoiKind.Shoulder => "갓길",
            RoiKind.Stopline => "정지선·대기",
            _ => "무시",
        };

        /// <summary>구역 파일(.roi.json)에 적히는 이름</summary>
        public static string Key(RoiKind k) => k switch
        {
            RoiKind.Lane => "lane",
            RoiKind.Shoulder => "shoulder",
            RoiKind.Stopline => "stopline",
            _ => "ignore",
        };

        public static bool TryParse(string? key, out RoiKind kind)
        {
            foreach (var k in All)
                if (Key(k) == key) { kind = k; return true; }
            kind = default;
            return false;
        }
    }

    /// <summary>프레임 안의 점 — 프레임 크기를 1 로 본 0~1 좌표 (해상도·창 크기와 무관하다)</summary>
    internal readonly record struct RoiPoint(double X, double Y);

    internal sealed class RoiZone
    {
        public RoiZone(int id, RoiKind kind, IEnumerable<RoiPoint> points, int viewId = 0)
        {
            Id = id;
            Kind = kind;
            ViewId = viewId;
            Points = points.Select(p => new RoiPoint(RoiGeometry.Clamp01(p.X), RoiGeometry.Clamp01(p.Y))).ToList();
        }

        /// <summary>1 부터, 지운 번호는 다시 쓰지 않는다 (나중에 이벤트 로그가 번호로 구역을 가리킨다)</summary>
        public int Id { get; }

        /// <summary>
        /// 이 구역을 그린 뷰(카메라 자세)의 번호 — 구역은 그 뷰에서만 보이고 이벤트에 쓰인다 (화면 식별 2b, ViewIdentity.cs).
        /// 0 = 뷰가 정해지지 않은 구역(뷰 식별 전에 저장한 옛 파일) — 영상을 연 뒤 처음 알아본 뷰의 것이 된다 (<see cref="RoiSet.AdoptUnassigned"/>)
        /// </summary>
        public int ViewId { get; set; }
        public RoiKind Kind { get; set; }
        public List<RoiPoint> Points { get; }

        /// <summary>"Z1"</summary>
        public string Label => $"Z{Id}";
        /// <summary>"Z1 차로"</summary>
        public string DisplayName => $"{Label} {RoiKinds.Name(Kind)}";

        public bool Contains(double x, double y) => RoiGeometry.Contains(Points, x, y);
    }

    /// <summary>
    /// 구역 하나의 모양 스냅샷 — 재생 루프 스레드가 읽는 불변 값. UI 스레드가 구역을 고치는 동안 루프가 같은 목록을 읽지 않게
    /// (구역은 멈춘 뒤에만 편집되지만 멈추는 순간 루프가 한 프레임을 더 처리 중일 수 있다) 바뀔 때마다 새로 만들어 참조를 바꾼다
    /// </summary>
    internal sealed record ZoneShape(int Id, RoiKind Kind, RoiPoint[] Points, int ViewId = 0)
    {
        public string Name => $"Z{Id} {RoiKinds.Name(Kind)}";
        public bool Contains(double x, double y) => RoiGeometry.Contains(Points, x, y);
    }

    /// <summary>
    /// 영상 옆 파일(구역 <c>.roi.json</c> · 검수 <c>.label.json</c>)을 임시 파일에서 바꿔 끼우거나 지울 때의 잠깐의 잠김을 다시 해 본다.
    /// 다른 프로그램이 그 파일을 지우기 공유 없이 열고 있으면(편집기 · 백신 검사 · track_tokens 가 읽는 중 · UI 테스트의 Get-Content — 닫으면 바로 된다)
    /// 'Access to the path is denied' 로 실패한다. 그런 잠김은 잠깐이라 몇 번(최대 0.2초) 다시 해 본다: 저장 실패는 화면에 크게 보이니
    /// (구역 개수 칸 '⚠ 저장 안 됨' · 검수 칩 '⚠') 잠깐의 잠김으로 헛경보가 나지 않게 (2026-12-13 — Test-Incident 4d 가 한 번 걸렸다).
    /// 계속 막히면(권한 · 임시 파일 자리의 폴더 — 그건 임시 파일 쓰기에서 다시 해 보지 않고 바로 실패한다) 마지막 예외를 던진다
    /// </summary>
    internal static class FileSaveRetry
    {
        public static void Locked(Action io)
        {
            for (int i = 0; ; i++)
            {
                try { io(); return; }
                catch (Exception ex) when (i < 4 && ex is IOException or UnauthorizedAccessException) { System.Threading.Thread.Sleep(50); }
            }
        }
    }

    /// <summary>
    /// 영상 옆 기록 파일(구역 <c>.roi.json</c> · 검수 <c>.label.json</c>)을 읽고, 읽지 못한 원본을 지킨다 (2026-12-18 리뷰 1번).
    /// 예전엔 다른 프로그램이 파일을 쥔 채 영상을 열면 읽기가 실패해 빈 기록으로 시작했고(.bad 복사가 실패해도 넘어갔다), 그 뒤 하나만 고쳐도 저장이 원본을 덮어썼다
    /// (표시 5건 → 1건, 구역 3개 → 1개). 지금은: ① 쓰기용으로 열려 있는 파일도 읽는다(공유 읽기 — 잠깐의 잠김은 다시 해 본다) ② 그래도 못 읽었으면
    /// 원본을 <c>.bad</c> 로 남긴 것이 확인된 뒤에만 덮어쓰거나 지운다 — 못 남기면 저장이 실패로 끝난다(화면의 '저장 안 됨' 길)
    /// </summary>
    internal static class RecordFile
    {
        /// <summary>파일 글 전체. File.ReadAllText 는 다른 프로그램이 쓰기용으로 열어 둔 파일을 못 연다(공유 위반) — 공유 읽기로 열고 잠깐의 잠김은 다시 해 본다</summary>
        public static string ReadText(string path)
        {
            string text = "";
            FileSaveRetry.Locked(() =>
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                text = sr.ReadToEnd();
            });
            return text;
        }

        /// <summary>읽어서 푼다. 공유 읽기라 다른 프로그램이 쓰는 도중의 글을 읽었을 수 있다 — 형식 오류는 두 번 더 읽어 본 뒤에 던진다</summary>
        public static T Read<T>(string path, Func<string, T> parse)
        {
            for (int i = 0; ; i++)
            {
                string text = ReadText(path);
                try { return parse(text); }
                catch (Exception ex) when (i < 2 && ex is FormatException or JsonException) { System.Threading.Thread.Sleep(50); }
            }
        }

        /// <summary>읽지 못한 원본을 옆에 <c>.bad</c> 로 남긴다. 남겼거나 남길 원본이 없으면 true — false 면 덮어쓰면 안 된다(사유는 why)</summary>
        public static bool KeepAsBad(string path, out string? why)
        {
            why = null;
            try
            {
                if (File.Exists(path)) FileSaveRetry.Locked(() => File.Copy(path, path + ".bad", true));
                return true;
            }
            catch (Exception ex) { why = ex.Message; return false; }
        }

        /// <summary>저장 직전 — 열 때 읽지 못한 원본을 <c>.bad</c> 로 남기고, 못 남기면 던진다(덮어쓰지 않는다)</summary>
        public static void KeepAsBadOrThrow(string path)
        {
            if (!KeepAsBad(path, out string? why))
                throw new IOException($"열 때 읽지 못한 파일을 따로 남기지(.bad) 못해 덮어쓰지 않았습니다 — {why}");
        }
    }

    /// <summary>
    /// 구역 순수 알고리즘 (WPF 없음 — experiments/TrackerCheck 가 소스로 링크해 selftest 로 본다)
    /// </summary>
    internal static class RoiGeometry
    {
        public static double Clamp01(double v) => double.IsNaN(v) ? 0 : Math.Clamp(v, 0, 1);

        /// <summary>
        /// 발 위치(프레임 0~1) — 박스 아래 가운데(cx · bottom, 프레임 픽셀)를 프레임의 가장자리 화소 가운데까지만 내보낸다. 구역 이벤트 · 유고 규칙 · 사용자 표시 행이 같이 쓴다.
        /// 레터박스 좌표를 되돌린 박스는 프레임 밖으로 몇 px 넘는다(1280×720 에서 아래가 723.5 까지 — test4). 0~1 로만 자르면 발이 정확히 1.0 이 되는데,
        /// <see cref="Contains"/> 의 반직선 규칙에선 아래 · 오른쪽 끝 위의 점이 어떤 다각형에도 들지 않아 화면 끝까지 그린 구역에서도 진입 · 유고 후보가 나지 않았다
        /// (2026-12-18 리뷰 5번 — 아래가 719.5 인 박스는 잡히고 720.0 은 놓쳤다). 화소 가운데로 당기면 끝(1.0)에 찍은 구역이 그 발을 덮는다 —
        /// 구역이 끝에 못 미치면(예: y 0.995) 끝에 걸친 발은 여전히 밖이다(구역을 그린 대로 본다)
        /// </summary>
        public static (double X, double Y) Foot(double cx, double bottom, double frameW, double frameH) => (InsideFrame(cx, frameW), InsideFrame(bottom, frameH));

        private static double InsideFrame(double v, double size) =>
            double.IsNaN(v) ? 0 : size >= 1 ? Math.Clamp(v, 0.5, size - 0.5) / size : Clamp01(v / size);

        /// <summary>다각형 넓이 (신발끈 공식, 절댓값)</summary>
        public static double Area(IReadOnlyList<RoiPoint> p)
        {
            double a = 0;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                a += p[j].X * p[i].Y - p[i].X * p[j].Y;
            return Math.Abs(a) / 2;
        }

        /// <summary>점이 다각형 안에 있는가 (반직선 교차 — 변 위의 점은 어느 쪽이든 될 수 있다)</summary>
        public static bool Contains(IReadOnlyList<RoiPoint> p, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                double xi = p[i].X, yi = p[i].Y, xj = p[j].X, yj = p[j].Y;
                if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) inside = !inside;
            }
            return inside;
        }

        /// <summary>라벨을 놓을 자리 — 넓이 가중 무게중심 (넓이가 거의 0 이면 점 평균)</summary>
        public static RoiPoint Centroid(IReadOnlyList<RoiPoint> p)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                double cross = p[j].X * p[i].Y - p[i].X * p[j].Y;
                a += cross;
                cx += (p[j].X + p[i].X) * cross;
                cy += (p[j].Y + p[i].Y) * cross;
            }
            if (Math.Abs(a) < 1e-12) return new RoiPoint(p.Average(q => q.X), p.Average(q => q.Y));
            return new RoiPoint(cx / (3 * a), cy / (3 * a));
        }

        /// <summary>점들 중 (x, y) 에서 maxDist 안에서 가장 가까운 것의 번호 (없으면 -1). 좌표는 화면 DIP 처럼 같은 단위면 된다</summary>
        public static int NearestVertex(IReadOnlyList<(double X, double Y)> p, double x, double y, double maxDist)
        {
            int best = -1;
            double bestD = maxDist * maxDist;
            for (int i = 0; i < p.Count; i++)
            {
                double dx = p[i].X - x, dy = p[i].Y - y, d = dx * dx + dy * dy;
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>
        /// 변 가운데 ○ 중 (x, y) 에서 maxDist 안에서 가장 가까운 것의 변 번호 i (변 i = 점 i → 점 i+1, 없으면 -1).
        /// minEdge 보다 짧은 변은 ○ 를 그리지 않으므로 건너뛴다
        /// </summary>
        public static int NearestEdgeMidpoint(IReadOnlyList<(double X, double Y)> p, double x, double y, double maxDist, double minEdge)
        {
            int best = -1;
            double bestD = maxDist * maxDist;
            for (int i = 0; i < p.Count; i++)
            {
                var a = p[i];
                var b = p[(i + 1) % p.Count];
                if (Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) < minEdge) continue;
                double dx = (a.X + b.X) / 2 - x, dy = (a.Y + b.Y) / 2 - y, d = dx * dx + dy * dy;
                if (d <= bestD) { bestD = d; best = i; }
            }
            return best;
        }
    }

    /// <summary>
    /// 영상 하나의 구역들 + 파일 입출력. 파일은 영상 옆 <c>&lt;영상&gt;.roi.json</c> (프레임 0~1 좌표라 해상도가 달라도 그대로 쓴다).
    /// 순수 코드 — 그리기·편집은 RoiLayer, 패널은 MainWindow.Roi.cs
    /// </summary>
    internal sealed class RoiSet
    {
        /// <summary>쓰는 판. 2 = 구역마다 뷰 번호(view)와 파일의 뷰 목록(views — 번호·기준 화면 JPEG)이 있다. 1(뷰 식별 전)도 읽는다</summary>
        public const int Version = 2;
        public const int MinPoints = 3;

        private readonly List<RoiZone> _zones = [];

        public IReadOnlyList<RoiZone> Zones => _zones;

        /// <summary>다음에 붙일 번호 — 지운 번호는 다시 쓰지 않는다 (파일에도 적어 다시 열어도 이어진다)</summary>
        public int NextId { get; private set; } = 1;

        /// <summary>파일에서 읽은 뷰들 (ViewRegistry 의 시작값). 새로 만든 구역 집합이면 빈 목록</summary>
        public IReadOnlyList<ViewInfo> SavedViews { get; private set; } = [];

        /// <summary>파일에서 읽은 다음 뷰 번호 (지운 번호를 다시 쓰지 않으려고 파일에도 적는다)</summary>
        public int NextViewId { get; private set; } = 1;

        public static string PathFor(string videoPath) => videoPath + ".roi.json";

        public RoiZone Add(RoiKind kind, IEnumerable<RoiPoint> points, int viewId = 0)
        {
            var z = new RoiZone(NextId, kind, points, viewId);
            if (z.Points.Count < MinPoints) throw new ArgumentException($"구역은 점이 {MinPoints}개 이상이어야 한다");
            NextId++;
            _zones.Add(z);
            return z;
        }

        /// <summary>이 뷰의 구역들 (파일 순서)</summary>
        public IEnumerable<RoiZone> ZonesOf(int viewId) => _zones.Where(z => z.ViewId == viewId);

        /// <summary>뷰가 정해지지 않은 구역(옛 파일)을 이 뷰의 것으로 한다. 바꾼 구역 수</summary>
        public int AdoptUnassigned(int viewId)
        {
            if (viewId <= 0) return 0;
            int n = 0;
            foreach (var z in _zones)
                if (z.ViewId == 0) { z.ViewId = viewId; n++; }
            return n;
        }

        public bool Remove(int id) => _zones.RemoveAll(z => z.Id == id) > 0;

        public RoiZone? Find(int id) => _zones.FirstOrDefault(z => z.Id == id);

        /// <summary>
        /// 지금 구역들의 불변 복사본 — 재생 루프 스레드가 구역 이벤트 감지(ZoneEvents.cs)에 쓴다. 이 객체의 점 목록은 UI 스레드가 고치므로
        /// 루프는 원본을 읽지 않고 이 복사본을 읽는다 (바뀔 때마다 새로 만들어 참조를 바꾼다)
        /// </summary>
        public ZoneShape[] Snapshot() => _zones.Select(z => new ZoneShape(z.Id, z.Kind, z.Points.ToArray(), z.ViewId)).ToArray();

        /// <summary>
        /// (x, y) 를 품은 구역 중 가장 작은 것 — 큰 구역 안의 작은 구역(차로 안의 정지선·대기 등)도 고를 수 있게.
        /// 좌표가 프레임 밖(0~1 밖)이면 없음. <paramref name="viewId"/> 를 주면 그 뷰의 구역만 본다
        /// </summary>
        public RoiZone? ZoneAt(double x, double y, int? viewId = null)
        {
            if (x < 0 || x > 1 || y < 0 || y > 1) return null;
            RoiZone? best = null;
            double bestArea = double.MaxValue;
            foreach (var z in _zones)
            {
                if (viewId != null && z.ViewId != viewId) continue;
                if (!z.Contains(x, y)) continue;
                double a = RoiGeometry.Area(z.Points);
                if (a < bestArea) { bestArea = a; best = z; }
            }
            return best;
        }

        // ---------- 파일 ----------

        /// <summary>
        /// 파일 내용. <paramref name="views"/>·<paramref name="nextView"/> 는 앱이 알고 있는 뷰들(ViewRegistry)이다 — 기준 화면 JPEG 를 base64 로 적는다.
        /// 안 주면 이 집합이 파일에서 읽은 뷰를 그대로 다시 쓴다 (읽고 고치기만 하는 호출이 뷰를 잃지 않게)
        /// </summary>
        public string ToJson(IReadOnlyList<ViewInfo>? views = null, int nextView = 0)
        {
            views ??= SavedViews;
            nextView = Math.Max(nextView, Math.Max(NextViewId, views.Count == 0 ? 1 : views.Max(v => v.Id) + 1));
            var sb = new StringBuilder();
            sb.Append("{\n  \"version\": ").Append(Version).Append(",\n  \"nextId\": ").Append(NextId)
              .Append(",\n  \"nextView\": ").Append(nextView).Append(",\n  \"views\": [");
            for (int i = 0; i < views.Count; i++)
            {
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    { \"id\": ").Append(views[i].Id).Append(", \"ref\": \"").Append(Convert.ToBase64String(views[i].RefJpeg)).Append("\" }");
            }
            sb.Append(views.Count == 0 ? "],\n  \"zones\": [" : "\n  ],\n  \"zones\": [");
            for (int i = 0; i < _zones.Count; i++)
            {
                var z = _zones[i];
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    { \"id\": ").Append(z.Id);
                if (z.ViewId > 0) sb.Append(", \"view\": ").Append(z.ViewId);
                sb.Append(", \"kind\": \"").Append(RoiKinds.Key(z.Kind)).Append("\", \"points\": [");
                for (int k = 0; k < z.Points.Count; k++)
                {
                    if (k > 0) sb.Append(", ");
                    sb.Append('[').Append(Num(z.Points[k].X)).Append(", ").Append(Num(z.Points[k].Y)).Append(']');
                }
                sb.Append("] }");
            }
            sb.Append(_zones.Count == 0 ? "]\n}\n" : "\n  ]\n}\n");
            return sb.ToString();
        }

        private static string Num(double v) => Math.Round(v, 5).ToString("0.#####", CultureInfo.InvariantCulture);

        // 숫자가 아닌 값에 TryGetDouble 을 부르면 false 가 아니라 InvalidOperationException 이라, 종류부터 본다
        private static bool TryNumber(JsonElement e, out double value)
        {
            value = 0;
            return e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out value);
        }

        /// <summary>읽지 못하면 <see cref="FormatException"/> (사유가 메시지에). 좌표가 0~1 밖이면 안으로 맞춘다</summary>
        public static RoiSet FromJson(string json)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(json); }
            catch (JsonException ex) { throw new FormatException("JSON 형식이 아님: " + ex.Message, ex); }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) throw new FormatException("최상위가 객체가 아님");
                if (!root.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.Number || !ver.TryGetInt32(out int v) || v < 1 || v > Version)
                    throw new FormatException($"지원하지 않는 판 (version 1~{Version} 만 읽는다)");

                int nextId = 1;
                if (root.TryGetProperty("nextId", out var ni)
                    && !(ni.ValueKind == JsonValueKind.Number && ni.TryGetInt32(out nextId) && nextId >= 1))
                    throw new FormatException("nextId 가 1 이상의 정수가 아님");

                // 판 2: 뷰 목록(번호·기준 화면). 판 1 파일엔 없다 — 그 구역들은 뷰가 정해지지 않은 채(0) 읽는다
                var views = new List<ViewInfo>();
                var viewIds = new HashSet<int>();
                int nextView = 1;
                if (v >= 2)
                {
                    if (root.TryGetProperty("nextView", out var nv)
                        && !(nv.ValueKind == JsonValueKind.Number && nv.TryGetInt32(out nextView) && nextView >= 1))
                        throw new FormatException("nextView 가 1 이상의 정수가 아님");
                    if (root.TryGetProperty("views", out var vs))
                    {
                        if (vs.ValueKind != JsonValueKind.Array) throw new FormatException("views 가 배열이 아님");
                        int vi = 0;
                        foreach (var ve in vs.EnumerateArray())
                        {
                            string vat = $"views[{vi++}]";
                            if (ve.ValueKind != JsonValueKind.Object) throw new FormatException($"{vat} 가 객체가 아님");
                            if (!ve.TryGetProperty("id", out var vide) || vide.ValueKind != JsonValueKind.Number || !vide.TryGetInt32(out int vid) || vid < 1)
                                throw new FormatException($"{vat}.id 가 1 이상의 정수가 아님");
                            if (!viewIds.Add(vid)) throw new FormatException($"{vat}.id {vid} 가 겹침");
                            byte[] jpeg;
                            try
                            {
                                string? b64 = ve.TryGetProperty("ref", out var re) && re.ValueKind == JsonValueKind.String ? re.GetString() : null;
                                jpeg = string.IsNullOrEmpty(b64) ? [] : Convert.FromBase64String(b64);
                            }
                            catch (FormatException) { throw new FormatException($"{vat}.ref 가 base64 가 아님"); }
                            if (jpeg.Length == 0) throw new FormatException($"{vat}.ref (기준 화면)가 없음");
                            views.Add(new ViewInfo(vid, jpeg));
                        }
                    }
                    nextView = Math.Max(nextView, viewIds.Count == 0 ? 1 : viewIds.Max() + 1);
                }

                if (!root.TryGetProperty("zones", out var zs) || zs.ValueKind != JsonValueKind.Array)
                    throw new FormatException("zones 배열이 없음");

                var set = new RoiSet { SavedViews = views, NextViewId = nextView };
                var seen = new HashSet<int>();
                int maxId = 0, index = 0;
                foreach (var ze in zs.EnumerateArray())
                {
                    string at = $"zones[{index++}]";
                    if (ze.ValueKind != JsonValueKind.Object) throw new FormatException($"{at} 가 객체가 아님");

                    if (!ze.TryGetProperty("id", out var ide) || ide.ValueKind != JsonValueKind.Number || !ide.TryGetInt32(out int id) || id < 1)
                        throw new FormatException($"{at}.id 가 1 이상의 정수가 아님");
                    if (!seen.Add(id)) throw new FormatException($"{at}.id {id} 가 겹침");

                    string? ks = ze.TryGetProperty("kind", out var ke) && ke.ValueKind == JsonValueKind.String ? ke.GetString() : null;
                    if (!RoiKinds.TryParse(ks, out var kind)) throw new FormatException($"{at}.kind 를 모름: {ks ?? "(없음)"}");

                    if (!ze.TryGetProperty("points", out var pe) || pe.ValueKind != JsonValueKind.Array)
                        throw new FormatException($"{at}.points 배열이 없음");
                    var pts = new List<RoiPoint>();
                    foreach (var pt in pe.EnumerateArray())
                    {
                        double x = 0, y = 0;
                        if (pt.ValueKind != JsonValueKind.Array || pt.GetArrayLength() != 2
                            || !TryNumber(pt[0], out x) || !TryNumber(pt[1], out y)
                            || !double.IsFinite(x) || !double.IsFinite(y))
                            throw new FormatException($"{at}.points 의 점이 [x, y] 숫자 둘이 아님");
                        pts.Add(new RoiPoint(x, y));
                    }
                    if (pts.Count < MinPoints) throw new FormatException($"{at}.points 가 {MinPoints}개 미만");

                    int viewId = 0;
                    if (v >= 2 && ze.TryGetProperty("view", out var vwe))
                    {
                        if (vwe.ValueKind != JsonValueKind.Number || !vwe.TryGetInt32(out viewId) || viewId < 0)
                            throw new FormatException($"{at}.view 가 0 이상의 정수가 아님");
                        if (viewId > 0 && !viewIds.Contains(viewId)) throw new FormatException($"{at}.view {viewId} 가 views 에 없음");
                    }

                    set._zones.Add(new RoiZone(id, kind, pts, viewId));
                    maxId = Math.Max(maxId, id);
                }
                set.NextId = Math.Max(nextId, maxId + 1);
                return set;
            }
        }

        /// <summary>파일이 없으면 빈 구역들. 읽지 못하면 예외 (FormatException·IOException 등)</summary>
        public static RoiSet Load(string path) =>
            File.Exists(path) ? RecordFile.Read(path, FromJson) : new RoiSet();

        /// <summary>구역이 하나도 없으면 파일을 지운다 (빈 파일을 영상 옆에 남기지 않는다). 쓰다 끊겨도 옛 파일이 상하지 않게 임시 파일에 쓴 뒤 바꾼다</summary>
        public void Save(string path, IReadOnlyList<ViewInfo>? views = null, int nextView = 0)
        {
            if (_zones.Count == 0)
            {
                if (File.Exists(path)) FileSaveRetry.Locked(() => File.Delete(path));
                return;
            }
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, ToJson(views, nextView), new UTF8Encoding(false));
            FileSaveRetry.Locked(() => File.Move(tmp, path, overwrite: true));   // 잠깐의 잠김은 다시 해 본다 (FileSaveRetry)
        }
    }
}

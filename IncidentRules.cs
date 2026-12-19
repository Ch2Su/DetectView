using System;
using System.Collections.Generic;
using System.Linq;

namespace DetectView
{
    /// <summary>유고 규칙 파라미터</summary>
    internal sealed record IncidentOptions
    {
        /// <summary>
        /// 차로(또는 갓길)에서 '정지'가 이만큼(ms) 이어지면 유고 후보 — '정지' 판정(추적기: 1초 동안 거의 안 움직임, 관측이 짧으면 0.2초부터) 위에 더하는 값이다.
        /// 사용자가 5초를 골랐다 (3·5·10초 중): 신호대기 안의 정지를 덜 잡고 사고 차량을 너무 늦게 잡지도 않는 중간값.
        /// 갓길 정차도 같은 값이다(2026-12-12 사용자 선택 — 고속도로 갓길은 비상 때만 서는 곳이라 더 기다릴 까닭이 적다)
        /// </summary>
        public double HoldMs { get; init; } = 5000;
        /// <summary>정지 판정이 끊기거나 구역을 벗어나도 이 시간(ms) 안에 돌아오면 이어진 것으로 본다 — 박스 떨림·잠깐의 판정 흔들림을 흡수</summary>
        public double GraceMs { get; init; } = 1000;
        /// <summary>추적이 이만큼(ms) 끊기면 '추적 끝' (이보다 짧은 가림은 추적기가 이어 준다)</summary>
        public double LostMs { get; init; } = 1500;
        /// <summary>
        /// 이미 선언한 후보는 추적이 이만큼(ms)까지 끊겨도 끝내지 않고 기다린다 — 같은 번호로 돌아오면 끝 행·다시 선언 없이 잇고, 안 돌아오면 이만큼 기다린 뒤
        /// 마지막으로 본 때로 '추적 끝'을 낸다(<see cref="LostMs"/> 보다 짧으면 <see cref="LostMs"/> — 0 이면 선언 전과 같다).
        /// 추적기는 멈춘 트랙을 10초(<see cref="Tracker.StationaryGapMs"/>)까지 같은 번호로 잇는데 규칙이 1.5초에 끝내면, 검출이 깜빡이는 사고 차량이 끝난 뒤
        /// 5초를 다시 채우지 못해 표시가 꺼지거나 같은 차가 두 번 선언됐다. 사용자가 5초를 골랐다(2026-12-13 — 정답 붙은 영상 45개에서 돌아온 공백은 모두 5초 안이라
        /// 10초는 끝 행만 늦췄다, experiments/PixelRule/README.md '선언된 후보의 긴 끊김'). 대가: 돌아오지 않는 후보의 '관찰 끊김 (추적 끝)' 행이 마지막으로 본 5초 뒤에 나오고
        /// 그동안 머리줄의 후보 수에 남는다(행의 시각은 그대로 마지막으로 본 때). 선언 전 차는 이 값과 상관없이 못 본 시간을 정차로 세지 않는다
        /// </summary>
        public double DeclaredLostMs { get; init; } = 5000;
        /// <summary>같은 차로(갓길) 구역에 (자신 말고) 정지한 차량이 이만큼 이상이면 줄지어 선 정체로 보고 유고 후보로 치지 않는다 — 단 이미 선언한 것은 풀지 않는다.
        /// 갓길 구역은 그 구역 안에서 따로 센다(IC 출구 갓길에 선 줄)</summary>
        public int QueueOthers { get; init; } = 3;
    }

    /// <summary>
    /// 유고 규칙 (유고 감지 4단계, 2026-11-03) — 순수 알고리즘. 규칙은 하나다(사용자가 고름): <b>도로 구역에 멈춘 차량</b> — 등급은 멈춘 구역이 정한다.
    /// 추적기를 거친 차량 박스(<see cref="DuplicateBoxes.GroupOf"/> 가 vehicle — car·truck·bus·motorcycle·scooter·bicycle·pickup·responder)가
    /// <see cref="Det.Stationary"/> 인 채 발 위치(박스 아래 가운데, 프레임 0~1 좌표)가 차로·갓길 구역 안에서 <see cref="IncidentOptions.HoldMs"/> 이어지면 유고 후보를 선언한다 —
    /// 차로면 '차로 정차 (높음)', 갓길이면 '갓길 정차 (낮음)'(이벤트의 <see cref="ZoneEvent.ZoneKind"/>).
    /// <list type="bullet">
    /// <item>갓길(2026-12-12 사용자 선택 — 시안 '갓길 정차 알림' 안 2): 예전엔 갓길 구역을 그려도 규칙이 보지 않아, 갓길에 선 차를 잡으려면 차로 구역이 갓길을 덮게 그려야 했다
    /// (갓길을 제대로 '갓길'로 그리면 오히려 놓쳤다). 정답 붙은 ITS 영상에서 문제 차량이 있는 영상 11개 중 7개가 갓길·도류대 정차였다(experiments/PixelRule/README.md '구역을 그려서')</item>
    /// <item>발을 품은 차로·갓길 구역이 여럿이면 넓이가 가장 작은 것 — 차로 구역 안에 갓길을 따로 그리면 그 자리는 갓길이다. 갓길까지 덮게 그린 차로 구역은 그대로 차로다</item>
    /// <item>제외: 발이 무시 구역 안, 발이 정지선·대기 구역 안(신호대기), 같은 차로·갓길 구역에 정지한 차량이 자신 말고 <see cref="IncidentOptions.QueueOthers"/> 대 이상(줄지어 선 정체)</item>
    /// <item>선언한 뒤엔 정체 제외를 다시 보지 않는다 — 사고 차량 뒤로 차가 밀려 정체가 생기는 게 흔한 결과라, 그걸로 유고를 풀면 사고를 놓친다</item>
    /// <item>풀림: 정지가 아니거나 차로를 벗어난 것을 본 때부터 <see cref="IncidentOptions.GraceMs"/> 이어짐(못 본 시간은 세지 않는다) / 추적이 <see cref="IncidentOptions.LostMs"/>(선언한 후보는 <see cref="IncidentOptions.DeclaredLostMs"/>) 끊김 / 화면 전환·시크·구역 변경(<see cref="Suspend"/>·<see cref="Reset"/>).
    /// 끝 행이 '해소'(초록)인 것은 끝내는 프레임에 차가 움직이고 있을 때뿐이다 — 멈춘 채 발만 구역을 벗어났으면 <see cref="LeftZoneNote"/> 로 '확인 필요'(호박색)</item>
    /// <item>멈춘 채 발이 차로↔갓길 경계를 넘나들어도 이어 센다 — 등급·구역 번호는 멈추기 시작한 구역(나눠 그린 차로끼리와 같다)</item>
    /// <item>차로 위 사람은 이번 규칙에 없다</item>
    /// </list>
    /// 이벤트는 <see cref="ZoneEvent"/>(Incident·IncidentEnd)라 구역 이벤트와 같은 로그·CSV 로 간다. 한 스레드(재생 루프)에서만 쓴다
    /// </summary>
    internal sealed class IncidentDetector
    {
        private sealed class State
        {
            public string Label = "";
            public double LastSeenMs;
            public double Since = -1;       // 조건이 처음 참이 된 때
            public double LastTrueMs;       // 조건이 마지막으로 참이던 때
            public double FalseSinceMs = -1; // 조건이 거짓인 것을 처음 본 때 (참으로 돌아오면 -1) — 보인 프레임으로만 잡는다
            public bool Declared;
            public int ZoneId;
            public RoiKind ZoneKind = RoiKind.Lane;   // 멈추기 시작한 구역의 유형 — 차로(높음)·갓길(낮음)
            public int ZoneView;                      // 그 구역을 그린 화면(뷰) — 후보 이벤트에 단다(검수가 다른 화면의 같은 자리와 가르는 데만 — ZoneEvent.View)
        }

        /// <summary>멈춘 채 발만 구역을 벗어나 끝난 후보의 사유 — 끝 행 '관찰 끊김 (구역 벗어남) — 확인 필요' · CSV note</summary>
        public const string LeftZoneNote = "구역 벗어남";

        private readonly IncidentOptions _o;
        private readonly Dictionary<int, State> _tracks = [];
        private readonly HashSet<int> _seen = [];
        private bool _suspended;

        public IncidentDetector(IncidentOptions? options = null) => _o = options ?? new IncidentOptions();

        /// <summary>지금 선언된(풀리지 않은) 유고 후보 수 — 차로·갓길 모두</summary>
        public int ActiveCount => _tracks.Values.Count(s => s.Declared);

        /// <summary>지금 선언된 유고 후보 가운데 멈추기 시작한 구역이 이 유형인 것의 수 (헤더의 '⚠ 유고 후보 N' · '갓길 정차 N')</summary>
        public int ActiveCountOf(RoiKind kind) => _tracks.Values.Count(s => s.Declared && s.ZoneKind == kind);

        /// <summary>이 추적 번호가 지금 유고 후보인가 (화면 박스 강조용)</summary>
        public bool IsActive(int trackId) => _tracks.TryGetValue(trackId, out var s) && s.Declared;

        /// <summary>이 추적 번호가 지금 유고 후보면 그 등급(멈추기 시작한 구역의 유형 — 차로·갓길), 아니면 null</summary>
        public RoiKind? ActiveKind(int trackId) => _tracks.TryGetValue(trackId, out var s) && s.Declared ? s.ZoneKind : null;

        /// <summary>멈춘 상태 (화면 전환 뒤 Reset 까지 — 구역 이벤트와 같다)</summary>
        public bool Suspended => _suspended;

        /// <summary>
        /// 상태를 버리고 다시 시작한다 — 시크·구역 편집·소스 전환. 선언돼 있던 유고 후보는 끝내는 이벤트(Note)로 돌려준다
        /// (로그에 열린 채 남지 않게). 멈춘 상태도 풀린다
        /// </summary>
        public List<ZoneEvent> Reset(string note = "시크·구역 변경")
        {
            var ends = EndAll(note);
            _tracks.Clear();
            _suspended = false;
            return ends;
        }

        /// <summary>화면 전환 — 이후 아무것도 내지 않는다. 선언돼 있던 유고 후보는 끝내는 이벤트로 돌려준다</summary>
        public List<ZoneEvent> Suspend()
        {
            var ends = EndAll("화면 전환");
            _tracks.Clear();
            _suspended = true;
            return ends;
        }

        private List<ZoneEvent> EndAll(string note)
        {
            var ends = new List<ZoneEvent>();
            foreach (var (id, s) in _tracks)
                if (s.Declared) ends.Add(End(id, s, s.LastTrueMs, note, lost: false));
            return ends;
        }

        /// <summary>이 후보를 '추적 끝'으로 버리기까지 못 봐도 되는 시간 — 선언한 것만 <see cref="IncidentOptions.DeclaredLostMs"/> 까지 늘어난다</summary>
        private double LostLimit(State s) => s.Declared ? Math.Max(_o.LostMs, _o.DeclaredLostMs) : _o.LostMs;

        private static ZoneEvent End(int id, State s, double ms, string note, bool lost) =>
            new(ZoneEventKind.IncidentEnd, ms, id, s.Label, s.ZoneId, s.ZoneKind, DwellMs: ms - s.Since, Lost: lost, Note: note);

        /// <summary>이번 프레임에서 확정된 유고 후보 선언·해소 이벤트들 (없으면 빈 목록)</summary>
        public List<ZoneEvent> Update(IReadOnlyList<Det> dets, IReadOnlyList<ZoneShape> zones, double ms, int frameW, int frameH)
        {
            var events = new List<ZoneEvent>();
            if (_suspended) return events;
            if (zones.Count == 0 || frameW <= 0 || frameH <= 0)
            {
                events.AddRange(EndAll("구역 없음"));
                _tracks.Clear();
                return events;
            }

            // 1) 차량마다 발 위치 → (발을 품은 도로 구역 — 차로·갓길 가운데 가장 작은 것, 정지선·대기 안인가, 무시 안인가). 정체 제외를 위해 도로 구역별 정지 차량 수를 센다
            var cands = new List<(Det D, ZoneShape? Road, bool Cond)>();
            var stationaryIn = new Dictionary<int, int>();
            foreach (var d in dets)
            {
                if (d.TrackId <= 0 || DuplicateBoxes.GroupOf(d.Label) != "vehicle") continue;
                var (fx, fy) = RoiGeometry.Foot(d.X + d.W / 2, d.Y + d.H, frameW, frameH);
                if (zones.Any(z => z.Kind == RoiKind.Ignore && z.Contains(fx, fy))) { cands.Add((d, null, false)); continue; }
                ZoneShape? road = null;
                double roadArea = double.MaxValue;
                bool stopline = false;
                foreach (var z in zones)
                {
                    if (!z.Contains(fx, fy)) continue;
                    if (z.Kind == RoiKind.Stopline) stopline = true;
                    else if (z.Kind is RoiKind.Lane or RoiKind.Shoulder)
                    {
                        // 차로와 갓길을 함께 견준다 — 차로 구역 안에 따로 그린 갓길은 더 작으니 그 자리는 갓길이 된다(넓이가 같으면 먼저 그린 것)
                        double a = RoiGeometry.Area(z.Points);
                        if (a < roadArea) { roadArea = a; road = z; }
                    }
                }
                if (road != null && d.Stationary) stationaryIn[road.Id] = stationaryIn.GetValueOrDefault(road.Id) + 1;
                cands.Add((d, road, d.Stationary && road != null && !stopline));
            }

            // 2) 조건이 참인 차량의 후보·선언, 거짓인 차량의 풀림
            _seen.Clear();
            foreach (var (d, road, cond) in cands)
            {
                _seen.Add(d.TrackId);
                _tracks.TryGetValue(d.TrackId, out State? s);
                if (s != null && ms - s.LastSeenMs >= LostLimit(s))
                {
                    // LostMs(선언한 후보는 DeclaredLostMs) 넘게 못 본 차가 다시 보였다 — 그사이 Update 가 불리지 않았으면(앱 루프는 검은 끊김·카메라가 움직이는 동안 감지기를 건너뛴다) 3) 의
                    // '추적 끝'이 아직 나지 않았다. 추적기는 멈춘 트랙을 10초까지 같은 번호로 다시 이으므로, 이 관측을 반영하기 전에 같은 판정을 하고 다시 보인 때부터 센다.
                    // 예전엔 공백 앞의 '멈춘 시각'에서 이어 세어 화면이 3초 끊겼다 돌아오자마자 선언했다 — 못 본 시간을 정차로 셌다 (2026-11-28 GPT-6.2 Astra 리뷰 1번)
                    if (s.Declared) events.Add(End(d.TrackId, s, s.LastSeenMs, "추적 끝", lost: true));
                    _tracks.Remove(d.TrackId);
                    s = null;
                }
                if (s != null) { s.LastSeenMs = ms; s.Label = d.Label; }

                bool declared = s?.Declared == true;
                bool queue = road != null && stationaryIn.GetValueOrDefault(road.Id) - 1 >= _o.QueueOthers;
                bool holds = cond && (declared || !queue);

                if (holds)
                {
                    s ??= _tracks[d.TrackId] = new State { Label = d.Label, LastSeenMs = ms };
                    if (s.Since < 0) { s.Since = ms; s.ZoneId = road!.Id; s.ZoneKind = road.Kind; s.ZoneView = road.ViewId; }
                    s.LastTrueMs = ms;
                    s.FalseSinceMs = -1;
                    if (!s.Declared && ms - s.Since >= _o.HoldMs)
                    {
                        s.Declared = true;
                        // 박스는 판정에 안 쓰고 검수 기록(label.json — 사용자가 이 차를 정상·돌발로 고른 것)이 차를 가리키는 데만 쓴다
                        events.Add(new ZoneEvent(ZoneEventKind.Incident, ms, d.TrackId, s.Label, s.ZoneId, s.ZoneKind, DwellMs: ms - s.Since) { Box = NormBox.Of(d, frameW, frameH), View = s.ZoneView });
                    }
                }
                else if (s != null && s.Since >= 0)
                {
                    // 유예는 거짓을 처음 본 때부터 잰다. 마지막으로 참이던 때부터 재면 그사이 못 본 시간(LostMs 보다 짧은 가림 — 추적은 이어진다)까지
                    // '조건이 깨진 시간'으로 들어가, 1초 넘게 가려졌다 다시 보인 첫 프레임 하나가 박스 떨림으로 차로 밖이면 곧바로 '유고 해소'가 났다
                    // (2026-12-12 GPT-6.3 Astra 리뷰 P1 — 셀프 테스트 ⑪ 11). 끝 행의 시각은 그대로 마지막으로 참이던 때다
                    if (s.FalseSinceMs < 0) s.FalseSinceMs = ms;
                    if (ms - s.FalseSinceMs >= _o.GraceMs)
                    {
                        // 사유는 끝내는 이 프레임의 정지 판정으로 가른다: 움직이고 있으면 사유 없음('유고 해소 (다시 움직임)' — 차가 움직이는 것을 봤다),
                        // 멈춰 있으면 발만 차로·갓길 밖(또는 정지선·무시 구역 안)이다 — 경계에 선 차의 박스가 떨리거나 가려져 모양이 바뀐 것일 수 있고
                        // 조금 옮겨 구역 밖에 다시 선 것일 수도 있다. 어느 쪽이든 차는 아직 서 있으니 풀렸다고 하지 않고 '관찰 끊김 (구역 벗어남) — 확인 필요'로 남긴다
                        // (2026-12-13 GPT-6.3 Astra 후속 리뷰 · 사용자 선택 — 예전엔 둘을 가르지 않아 서 있는 차도 초록 '다시 움직임'이었다, 셀프 테스트 ⑪ 14)
                        if (s.Declared) events.Add(End(d.TrackId, s, s.LastTrueMs, d.Stationary ? LeftZoneNote : "", lost: false));
                        _tracks.Remove(d.TrackId);
                    }
                }
            }

            // 3) 이번 프레임에 안 보인 트랙: 오래 안 보이면 후보를 버리고 선언돼 있으면 '추적 끝'으로 푼다
            foreach (var (id, s) in _tracks.ToList())
            {
                if (_seen.Contains(id) || ms - s.LastSeenMs < LostLimit(s)) continue;
                if (s.Declared) events.Add(End(id, s, s.LastSeenMs, "추적 끝", lost: true));
                _tracks.Remove(id);
            }
            return events;
        }
    }
}

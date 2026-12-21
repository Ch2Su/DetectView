using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using OpenCvSharp;

namespace DetectView
{
    /// <summary>영상 위 배지가 알리는 상태 (화면 전환 감지 — MainWindow 의 ShowSceneBadge 가 그린다)</summary>
    internal enum SceneBadgeKind
    {
        None,
        /// <summary>카메라가 돌아가거나 장면이 바뀌는 중 — 박스에 번호를 붙이지 않는다</summary>
        Moving,
        /// <summary>스트림이 끊겨 검은 화면이다 (카메라가 도는 것과 다르다) — 역시 번호를 붙이지 않는다</summary>
        Blank,
        /// <summary>안정됐고 직전과 다른 화면이라 추적기를 비우고 번호를 새로 매겼다 (몇 초만). 어느 뷰인지는 글자로 알린다(뷰 식별 2b)</summary>
        Changed,
        /// <summary>안정됐지만 어느 뷰인지 알아보지 못했다(특징이 모자라거나 애매함) — 알아볼 때까지 구역 이벤트는 멈춰 있다</summary>
        UnknownView,
    }

    /// <summary>분석 단계에 넣는 프레임 하나</summary>
    /// <param name="Frame">화면에 내보낼 프레임 — 화면 전환 감지의 작은 그림과 화면 식별이 읽기만 한다</param>
    /// <param name="Dets">이 프레임의 검출(같은 자리 중복을 뺀 것). <paramref name="Detected"/> 가 거짓이면 빈 목록</param>
    /// <param name="PosMs">영상 시각 (카메라는 0)</param>
    /// <param name="TrackMs">추적기에 넘길 시각 — 파일은 영상 시각, 카메라는 루프의 벽시계</param>
    /// <param name="Zones">구역 스냅샷 전체(모든 뷰) — 이 프레임 동안 한 번만 읽은 것</param>
    /// <param name="Restart">앞 프레임과 이어지지 않는다(시크 · 카메라 재개) — 추적기·감지기를 비우고 뷰를 다시 알아본다</param>
    /// <param name="ZonesChanged">구역을 읽었거나 고쳤다 — 구역 이벤트·유고 감지를 비운다</param>
    /// <param name="Quiet">이 프레임에서 새로 나온 이벤트를 내지 않는다(후보 장면 다시 보기) — 판정·표시는 그대로</param>
    /// <param name="Detected">검출이 됐다. 거짓(멈춘 채 옮긴 한 장의 검출 실패)이면 '못 봤다' — 추적기·감지기에 넣지 않는다</param>
    internal readonly record struct AnalysisInput(Mat Frame, List<Det> Dets, double PosMs, double TrackMs, ZoneShape[] Zones,
        bool Restart = false, bool ZonesChanged = false, bool Quiet = false, bool Detected = true);

    /// <summary>분석 단계가 프레임 하나에 낸 것</summary>
    /// <param name="Dets">화면에 그릴 박스 — 추적 번호·정지, 유고 후보·갓길 정차 표시가 붙었다(추적기에 안 넣은 프레임은 받은 그대로).
    /// 선언된 후보가 이 프레임 검출에서 빠졌으면 잠깐 그대로 그리는 박스(<see cref="Det.Held"/>)가 끝에 더해진다</param>
    /// <param name="Tracked">유고 표시를 붙이기 전의 박스 (VLM 그림을 뗄 때 쓴다)</param>
    /// <param name="Events">로그에 넣을 이벤트 (없으면 null). <see cref="AnalysisInput.Quiet"/> 면 그 프레임에서 새로 나온 것은 빠져 있다</param>
    /// <param name="IncidentEvents">이 프레임에서 유고 감지가 낸 이벤트 — 조용한 프레임에도 그대로 (없으면 null)</param>
    /// <param name="Badge">영상 위 배지</param>
    /// <param name="BadgeText">배지의 뷰 글자</param>
    /// <param name="ViewNow">지금 뷰 번호 (모르거나 식별기가 없으면 0)</param>
    /// <param name="LaneIncidents">지금 선언된 차로 유고 후보 수</param>
    /// <param name="ShoulderIncidents">지금 선언된 갓길 정차 수</param>
    /// <param name="Fed">추적기에 넣었다 (화면이 움직이는 중 · 검은 끊김 · 검출 실패면 거짓)</param>
    /// <param name="ViewChanged">이 프레임에서 화면이 바뀌어 추적기를 비웠다</param>
    /// <param name="TrackSession">지금 추적 구간의 첫 번호(<see cref="Tracker.SessionFirstId"/>) — 이 번호 이상인 후보끼리만 번호가 다르면 다른 차다(검수 잇기)</param>
    internal readonly record struct AnalysisStep(List<Det> Dets, List<Det> Tracked, List<ZoneEvent>? Events, List<ZoneEvent>? IncidentEvents,
        SceneBadgeKind Badge, string BadgeText, int ViewNow, int LaneIncidents, int ShoulderIncidents, bool Fed, bool ViewChanged, int TrackSession);

    /// <summary>
    /// 검출 뒤의 분석 단계 (2026-12-13 — 재생 루프 PlaybackLoop 에서 꺼냈다): 화면 전환 감지 → 화면 식별·자세 지켜보기(<see cref="ViewSession"/>) → 추적기 →
    /// 구역 진입·나감 이벤트 → 유고 규칙. 언제 비우고 · 언제 추적기에 넣지 않고 · 어느 구역으로 판정하는지의 순서가 여기 한곳에 있다 —
    /// 앱의 재생 루프와 실험 도구(TrackerCheck <c>tracks</c>)가 같은 것을 쓴다(예전엔 도구가 이 순서를 손으로 따라 적었다).
    /// <list type="bullet">
    /// <item>파일: 영상 시각으로 돌린다. 화면이 움직이는 동안·검은 끊김은 추적기에 넣지 않고(박스는 번호 없이), 안정된 화면이 직전과 다르면 추적기를 비우고
    /// 어느 뷰인지 알아볼 때까지 구역 이벤트·유고 감지를 멈춘다. 구역은 지금 뷰의 것만 쓴다</item>
    /// <item>카메라: 추적기만 돈다(화면 전환 감지·구역·유고 없음 — <c>file: false</c>)</item>
    /// <item>조용한 프레임(<see cref="AnalysisInput.Quiet"/> — 후보 장면 다시 보기): 판정은 그대로 하되 그 프레임에서 새로 나온 이벤트를 내지 않고,
    /// 그렇게 쌓인 감지 상태를 비울 때 나오는 끝 행도 내지 않는다(시작 행이 로그에 없다). 조용하지 않은 첫 프레임에서 그 상태를 조용히 비우고 새로 센다</item>
    /// </list>
    /// WPF 없음 · 락 없음 — 한 스레드(재생 루프)에서만 쓴다
    /// </summary>
    internal sealed class AnalysisPipeline : IDisposable
    {
        /// <summary>'화면 전환 · 번호 새로 매김' 배지를 보이는 길이 (영상 시각 ms)</summary>
        public const double SceneNoticeMs = 2000;

        private readonly bool _file;
        private readonly Tracker _tracker;
        private readonly SceneThumbnail? _thumb;
        private readonly SceneChangeDetector _scene = new();
        private readonly ZoneEventDetector _zoneEvents = new();
        private readonly IncidentDetector _incidents;
        private readonly ViewSession? _session;

        private bool _quietDirty;   // 감지기에 조용한 프레임 동안 쌓인 상태가 있다 — 그 상태를 비울 때 나오는 끝 행도 내지 않는다
        private double _sceneNoticeUntilMs = double.NegativeInfinity;   // '화면 전환' 배지를 보일 영상 시각의 끝
        private SceneBadgeKind _badge;
        private string _badgeText = "";
        private ZoneShape[] _viewZones = [];
        private ZoneShape[]? _viewZonesFrom;
        private int _viewZonesView = -1;

        /// <summary>
        /// 선언된 후보의 박스를 검출 없이 그려 두는 시간 (ms). 본 깜빡임은 1~2프레임(33~67 ms)이라 넉넉하고,
        /// 차가 정말 가려지면 박스가 곧 사라질 만큼 짧다(1초·5초 안은 가려진 차 위에 박스가 남아 받지 않았다)
        /// </summary>
        public const double HeldBoxMs = 300;

        /// <summary>단계 하나가 실패했을 때(무엇 · 예외) — 재생은 이어간다. 안 주면 디버그 출력</summary>
        public Action<string, Exception>? OnError { get; init; }
        /// <summary>화면 식별이 남기는 한 줄(글자 배움 · 잘못 알아본 방문 등). 안 주면 디버그 출력</summary>
        public Action<string>? OnNote { get; init; }

        /// <param name="file">파일 재생인가 — 거짓(카메라)이면 추적기만 돈다</param>
        /// <param name="views">뷰 등록부 — null 이면 화면 식별 없이 구역 전체로 판정한다</param>
        public AnalysisPipeline(bool file, ViewRegistry? views, Tracker? tracker = null, IncidentOptions? incidentOptions = null)
        {
            _file = file;
            _tracker = tracker ?? new Tracker();
            _incidents = new IncidentDetector(incidentOptions);
            if (file)
            {
                _thumb = new SceneThumbnail();
                if (views != null) _session = new ViewSession(views);
            }
        }

        private void Fail(string what, Exception ex)
        {
            if (OnError != null) OnError(what, ex);
            else Debug.WriteLine($"{what} 오류: {ex.Message}");
        }

        /// <summary>
        /// 구역 이벤트 감지만 비운다 — 화면에 새 프레임을 내보내지 않고 구역 변경을 처리할 때 <see cref="EndIncidentsOffFrame"/> 앞에 부른다
        /// </summary>
        public void ResetZoneEvents() => _zoneEvents.Reset();

        /// <summary>
        /// 화면에 새 프레임을 내보내지 않고 선언된 유고 후보를 끝낸다 (멈춘 채 구역을 고쳤을 때 · 시크한 곳에 프레임이 없을 때).
        /// 끝낸 행을 돌려준다(없으면 빈 목록). <paramref name="log"/> 가 거짓이면 조용한 프레임 동안 선언된 것이라 로그에 넣지 않고 표시만 걷는다
        /// </summary>
        public List<ZoneEvent> EndIncidentsOffFrame(string reason, out bool log)
        {
            var ends = _incidents.Reset(reason);
            log = !_quietDirty;
            return ends;
        }

        /// <summary>화면에 내보낼 프레임 하나를 분석한다 — 내보내는 프레임에만 부른다(버린 프레임을 넣으면 시각이 어긋난다)</summary>
        public AnalysisStep Step(in AnalysisInput f)
        {
            double posMs = f.PosMs;
            int width = f.Frame.Width, height = f.Frame.Height;
            ZoneShape[] zones = f.Zones;
            List<Det> dets = f.Dets;
            List<ZoneEvent>? events = null;

            if (f.Restart)
            {
                _tracker.Reset();
                _scene.Reset();
                _zoneEvents.Reset();   // 시크는 사용자가 지금 화면에 구역이 맞다고 보는 것 — 멈췄던 이벤트도 다시 시작
                var seekEnds = _incidents.Reset("시크");   // 선언돼 있던 유고 후보는 끝내는 행으로 (로그에 열린 채 남지 않게)
                if (seekEnds.Count > 0 && !_quietDirty) (events ??= []).AddRange(seekEnds);   // 조용한 동안 선언된 것은 시작 행이 없다 — 버린다
                _quietDirty = false;
                _sceneNoticeUntilMs = double.NegativeInfinity;
                _badge = SceneBadgeKind.None;
                _session?.Reset();   // 앞뒤가 이어지지 않는다 — 시크한 위치가 어느 뷰인지 다시 보고 그 뷰에서 새로 지켜본다
            }
            if (f.ZonesChanged)
            {
                _zoneEvents.Reset();
                var editEnds = _incidents.Reset("구역 변경");
                if (editEnds.Count > 0 && !_quietDirty) (events ??= []).AddRange(editEnds);
                _quietDirty = false;
            }
            // 조용한 구간(다시 보기)이 끝나고 처음 보이는 프레임 — 그동안 쌓인 감지 상태를 조용히 비우고 여기서부터 새로 센다
            // (그대로 이으면 로그에 없는 선언의 끝 행·나감 행이 나온다). 시크·구역 변경이었으면 위에서 이미 비웠다.
            // 추적기는 그대로라 그 자리에 계속 멈춘 차는 5초 뒤 다시 선언된다 — 다시 보기 뒤 이어 재생하면 같은 후보가 한 번 더 기록된다(뒤로 시크해 다시 본 것과 같다)
            if (_quietDirty && !f.Quiet)
            {
                _zoneEvents.Reset();
                _incidents.Reset("다시 보기 끝");
                _quietDirty = false;
            }
            int keepEvents = events?.Count ?? 0;   // 여기까지(조용해지기 전 상태의 끝 행)는 조용한 프레임이어도 낸다
            if (f.Quiet) _quietDirty = true;

            bool feed = f.Detected;   // 검출에 실패한 한 장은 '못 봤다' — 추적기·감지기에 빈 목록을 넣지 않는다
            bool changedNow = false;
            if (_thumb != null)
            {
                var sc = _scene.Update(_thumb.Compute(f.Frame), posMs);
                // 화면 식별 · 자세 지켜보기 (ViewSession)
                var vs = default(ViewStep);
                if (_session != null)
                {
                    try { vs = _session.Update(f.Frame, posMs, sc); }
                    catch (Exception ex) { Fail("뷰 처리", ex); }
                    if (vs.Note != null)
                    {
                        string note = $"뷰 {posMs / 1000:0.00}초: {vs.Note}";
                        if (OnNote != null) OnNote(note); else Debug.WriteLine(note);
                    }
                }
                // 자세 지켜보기가 움직이는 중이어도 이 프레임에서 화면 전환 감지가 전환을 알렸으면 그쪽을 처리한다 — 전환은 이 한 프레임에만 오는 알림이라
                // 움직임 쪽으로 빠지면 사라진다(지켜보기는 ViewSession 이 멈추고 식별 뒤 다시 시작한다)
                if (sc.Unsettled || (vs.Moving && !sc.ViewChanged))
                {
                    feed = false;   // 움직이는 중 — 박스는 그대로 보이되 번호는 안 붙인다
                    _badge = sc.Unsettled && sc.Blanked ? SceneBadgeKind.Blank : SceneBadgeKind.Moving;
                }
                else
                {
                    changedNow = sc.ViewChanged || vs.Changed;
                    if (changedNow)
                    {
                        _tracker.Reset();   // 직전과 다른 화면 — 이전 트랙은 이어지지 않는다 (번호는 이어서 센다)
                        _sceneNoticeUntilMs = posMs + SceneNoticeMs;
                        // 구역은 그 구역을 그린 뷰의 것 — 어느 뷰인지 알아볼 때까지(ViewSession) 이벤트를 멈추고 선언된 유고 후보를 끝낸다
                        var marker = _zoneEvents.Suspend(posMs);
                        var viewEnds = _incidents.Suspend();
                        if (viewEnds.Count > 0) (events ??= []).AddRange(viewEnds);
                        _badgeText = "";
                        if (_session == null && marker != null && zones.Length > 0) (events ??= []).Add(marker);   // 식별기가 없으면 예전처럼 멈춘 채 둔다
                    }
                    if (vs.Identified is { } vid)
                    {
                        if (vid.Outcome == ViewOutcome.Unknown)
                        {
                            if (changedNow && zones.Length > 0)
                                (events ??= []).Add(new ZoneEvent(ZoneEventKind.ViewChanged, posMs, 0, "", 0, default));   // 뷰를 알 수 없어 이벤트를 멈췄다는 표시
                        }
                        else
                        {
                            int viewId = vid.ViewId;
                            if (vs.Announce)
                            {
                                _sceneNoticeUntilMs = posMs + SceneNoticeMs;
                                bool isNew = vid.Outcome == ViewOutcome.New;
                                int zonesHere = zones.Count(z => z.ViewId == viewId);
                                _badgeText = isNew ? $"새 뷰 V{viewId} · 구역 없음" : $"뷰 V{viewId} · 아는 화면";
                                if (zones.Length > 0)   // 구역이 있는 영상의 로그에만 (구역이 없는 영상의 로그를 채우지 않는다)
                                {
                                    string note = isNew ? $"새 뷰 V{viewId} (구역 없음)" : zonesHere > 0 ? $"뷰 V{viewId} · 구역 {zonesHere}개" : $"뷰 V{viewId} (구역 없음)";
                                    (events ??= []).Add(new ZoneEvent(ZoneEventKind.ViewChanged, posMs, 0, "", 0, default, Note: note));
                                }
                            }
                            _zoneEvents.Reset();   // 멈춘 상태를 풀고 이 뷰의 구역으로 시작한다 (이미 안에 있는 물체는 '이미 안에 있음')
                            _incidents.Reset("화면 전환");
                        }
                    }
                    else if (changedNow && sc.BlankFrame && _session != null && zones.Length > 0)
                    {
                        // 검은 끊김을 포기한 프레임 — 검은 그림은 식별하지 않는다(ViewSession). 예전엔 이 그림을 식별한 '알 수 없음'이 위의 '화면 전환' 행을 냈다 —
                        // 그 행은 그대로 이 프레임에 남긴다(2026-12-19 넷째 리뷰 34번 · 사용자 결정)
                        (events ??= []).Add(new ZoneEvent(ZoneEventKind.ViewChanged, posMs, 0, "", 0, default));
                    }
                    // 이 프레임의 구역 — 지금 뷰의 것만 (구역 스냅샷이나 뷰가 바뀔 때만 다시 거른다). 식별기가 없으면 전체
                    int viewNow = _session?.ViewNow ?? 0;
                    if (!ReferenceEquals(zones, _viewZonesFrom) || viewNow != _viewZonesView)
                    {
                        _viewZones = _session == null ? zones : viewNow > 0 ? zones.Where(z => z.ViewId == viewNow).ToArray() : [];
                        _viewZonesFrom = zones;
                        _viewZonesView = viewNow;
                    }
                    _badge = _session != null && viewNow == 0 ? SceneBadgeKind.UnknownView
                           : posMs < _sceneNoticeUntilMs ? SceneBadgeKind.Changed : SceneBadgeKind.None;
                    if (sc.BlankFrame)
                    {
                        // 검은 끊김을 포기한 프레임 자체는 검은 그림이다 — 바뀐 처리(추적기 비우기 · 구역 이벤트 멈춤 · 후보 끝내기)만 하고 추적기엔 넣지 않는다.
                        // 예전엔 '움직이는 중'만 걸러 이 그림의 박스에 번호를 붙여 넣었다(2026-12-19 넷째 리뷰 34번 — 셀프 테스트 ⑭ 10)
                        feed = false;
                        _badge = SceneBadgeKind.Blank;
                    }
                }
            }

            List<Det> tracked = dets;
            List<ZoneEvent>? incidentEvents = null;
            if (feed)
            {
                // 추적기가 실패해도 재생은 이어간다(박스는 번호 없이)
                try { dets = _tracker.UpdateTagged(dets, f.TrackMs, width, height); }
                catch (Exception ex) { Fail("추적기", ex); _tracker.Reset(); }
                tracked = dets;

                if (_file)
                {
                    try
                    {
                        var ze = _zoneEvents.Update(dets, _viewZones, posMs, width, height);
                        if (ze.Count > 0) (events ??= []).AddRange(ze);
                        var ie = _incidents.Update(dets, _viewZones, posMs, width, height);
                        if (ie.Count > 0) { (events ??= []).AddRange(ie); incidentEvents = ie; }
                        // 유고 후보로 선언된 차량의 박스를 강조한다 (BoxLayer 가 빨갛게 그리고 라벨에 '유고 후보'가 붙는다 — 갓길 정차는 호박색 '갓길 정차')
                        if (_incidents.ActiveCount > 0)
                        {
                            dets = dets.Select(d => d.TrackId > 0 && _incidents.ActiveKind(d.TrackId) is RoiKind k
                                ? d with { Incident = true, ShoulderStop = k == RoiKind.Shoulder } : d).ToList();
                            AddHeldBoxes(dets, f.TrackMs);   // 위 Select 가 새 목록을 만들었다 — tracked 엔 더해지지 않는다
                        }
                    }
                    catch (Exception ex)
                    {
                        Fail("구역 이벤트", ex);
                        _zoneEvents.Reset();
                        // 선언돼 있던 후보의 끝 행('관찰 끊김 (오류)')은 낸다 — 예전엔 버려서 헤더 표시만 걷히고 로그엔 열린 후보 행만 남았다(2026-12-19 셋째 리뷰 3a — 셀프 테스트 ⑭ 9).
                        // 조용한 프레임(다시 보기)이면 아래에서 걸러진다 — 그때 선언된 후보는 시작 행이 로그에 없다
                        var errEnds = _incidents.Reset("오류");
                        if (errEnds.Count > 0) (events ??= []).AddRange(errEnds);
                    }
                }
            }
            // 조용한 프레임에서 나온 이벤트(진입·나감·선언·화면 전환 표시)는 내지 않는다 — 판정·표시는 그대로
            if (f.Quiet && events != null && events.Count > keepEvents) events.RemoveRange(keepEvents, events.Count - keepEvents);
            if (events is { Count: 0 }) events = null;

            return new AnalysisStep(dets, tracked, events, incidentEvents, _badge, _badgeText, _session?.ViewNow ?? 0,
                _incidents.ActiveCountOf(RoiKind.Lane), _incidents.ActiveCountOf(RoiKind.Shoulder), feed, changedNow, _tracker.SessionFirstId);
        }

        /// <summary>
        /// 선언된 후보의 박스가 검출에서 빠진 동안 잠깐(<see cref="HeldBoxMs"/>) 그대로 그린다 (2026-12-18 사용자 선택 — 선언된 후보만 · 0.3초 · 모양은 같게).
        /// 멈춰 선 차인데도 모델 신뢰도가 한두 프레임 문턱 아래로 떨어져 후보 박스가 깜빡였다(test4 8.63 · 8.77 · 8.80초 — 트럭 뒤로 승용차가 지나갈 때 0.94 → 0.13).
        /// 화면 표시만이다 — 감지기들은 이 박스를 보지 않는다(판정은 원래 끊기지 않는다: 추적기가 같은 번호로 잇고 유고 규칙도 못 본 1.5초까지 기다린다).
        /// 자리는 추적기가 다시 이을 때 보는 자리다: 멈춘 트랙은 마지막 박스 그대로, 움직이기 시작한 트랙(해소까지 1초 유예 중)은 등속으로 민 자리.
        /// 추적기에 넣은 프레임에서만 부른다 — 화면이 움직이는 중·검은 끊김·검출 실패한 한 장엔 그리지 않는다
        /// </summary>
        private void AddHeldBoxes(List<Det> dets, double trackMs)
        {
            foreach (var t in _tracker.Tracks)
            {
                double unseenMs = trackMs - t.LastMs;   // 0 = 이 프레임에 검출과 이어졌다
                if (unseenMs <= 0 || unseenMs > HeldBoxMs || _incidents.ActiveKind(t.Id) is not RoiKind k) continue;
                dets.Add(t.Predict(trackMs, HeldBoxMs) with
                {
                    TrackId = t.Id, Stationary = t.IsStationary, Incident = true, ShoulderStop = k == RoiKind.Shoulder, Held = true,
                });
            }
        }

        public void Dispose()
        {
            _session?.Dispose();
            _thumb?.Dispose();
        }
    }
}

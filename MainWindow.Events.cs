using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace DetectView
{
    /// <summary>유고 후보 행의 VLM 상태 (MainWindow.Vlm.cs) — 없음이면 둘째 줄이 없다</summary>
    internal enum VlmRowState { None, Pending, Done, Failed, Skipped }

    /// <summary>VLM 단서 칩 하나 — 글자와 색(App.xaml 의 키에서)</summary>
    internal sealed record VlmChip(string Text, Brush Back, Brush Edge, Brush Fore);

    /// <summary>이벤트 로그 목록의 한 줄 — 구역 이벤트(ZoneEvent)에 목록이 쓰는 글자·색을 붙인 것.
    /// 유고 후보 행은 VLM 설명이 켜져 있으면 둘째 줄(단서 칩 + 한 줄 설명)이 붙는다 — 그 값만 나중에 바뀌므로 PropertyChanged 로 알린다</summary>
    internal sealed class EventListItem : INotifyPropertyChanged
    {
        public EventListItem(ZoneEvent e)
        {
            Event = e;
            var ts = TimeSpan.FromMilliseconds(Math.Max(0, e.Ms));
            Time = $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}.{ts.Milliseconds / 100}";
            if (e.Kind == ZoneEventKind.ViewChanged)
            {
                LabelText = "화면 전환";
                LabelBrush = RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod);
                ZoneText = "";
                ZoneBrush = LabelBrush;
            }
            else if (e.Kind == ZoneEventKind.UserMark)
            {
                // 사용자가 찍은 차 — '✚ CAR #22' (박스 밖을 찍었으면 '✚ 점'). 규칙의 후보(빨강)와 가르게 강조색(파랑)
                LabelText = e.Label.Length == 0 ? "✚ 점" : $"✚ {e.Label.ToUpperInvariant()}{(e.TrackId > 0 ? $" #{e.TrackId}" : "")}";
                LabelBrush = RoiTheme.Res<Brush>("AccentBrush", Brushes.LightSkyBlue);
                ZoneText = e.ZoneName;
                ZoneBrush = RoiTheme.SolidOf(e.ZoneKind);
            }
            else
            {
                bool incident = e.Kind == ZoneEventKind.Incident;
                LabelText = $"{(incident ? "⚠ " : "")}{e.Label.ToUpperInvariant()} #{e.TrackId}";
                LabelBrush = !incident ? RoiTheme.BoxBrushOf(e.Label)
                           : e.IsShoulderStop ? RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod) : RoiTheme.Res<Brush>("DangerBrush", Brushes.IndianRed);
                ZoneText = e.ZoneName;
                ZoneBrush = RoiTheme.SolidOf(e.ZoneKind);
            }
            // 유고 후보 행은 빨갛게(갓길 정차는 호박), 풀린 행(다시 움직임)은 초록, 관찰이 끊긴 행(확인 필요)은 호박색으로 (그 밖의 이벤트는 기본 글자색 — ZoneEvent.ActionText)
            ActionBrush = e.Kind switch
            {
                ZoneEventKind.Incident when e.IsShoulderStop => RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod),
                ZoneEventKind.Incident => RoiTheme.Res<Brush>("DangerBrush", Brushes.IndianRed),
                ZoneEventKind.IncidentEnd when e.Note.Length == 0 => RoiTheme.Res<Brush>("OkBrush", Brushes.LightGreen),
                ZoneEventKind.IncidentEnd => RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod),
                ZoneEventKind.UserMark => RoiTheme.Res<Brush>("AccentBrush", Brushes.LightSkyBlue),
                _ => RoiTheme.Res<Brush>("TextBrush", Brushes.White),
            };
            ActionText = e.ActionText;
            // 유고 후보 행만 옅은 빨강 바탕 · 왼쪽 막대 · 위아래 여백 · 굵은 글자 — 로그를 훑을 때 눈에 걸리게 (2026-12-01 시안 '작은 개선' a, 사용자 선택).
            // 막대(3px) 만큼 왼쪽 여백을 줄여 글자 줄은 다른 행과 같다. 사용자 표시 행도 같은 꼴에 파랑 (2026-12-12 시안 '검수').
            // 갓길 정차(한 단계 낮은 후보)는 같은 꼴에 호박 — 빨강 = 차로, 호박 = 갓길 (2026-12-12 시안 '갓길 정차 알림' 안 2, 사용자 선택)
            bool candidate = e.Kind == ZoneEventKind.Incident;
            bool shoulder = candidate && e.IsShoulderStop;
            bool userMark = e.Kind == ZoneEventKind.UserMark;
            RowBack = shoulder ? RoiTheme.Res<Brush>("ShoulderRowBrush", Brushes.Transparent)
                    : candidate ? RoiTheme.Res<Brush>("IncidentRowBrush", Brushes.Transparent)
                    : userMark ? RoiTheme.Res<Brush>("UserMarkRowBrush", Brushes.Transparent) : Brushes.Transparent;
            RowEdge = candidate || userMark ? new Thickness(3, 0, 0, 0) : new Thickness(0);
            RowEdgeBrush = shoulder ? RoiTheme.Res<Brush>("WarnBrush", Brushes.Goldenrod)
                         : candidate ? RoiTheme.Res<Brush>("DangerBrush", Brushes.IndianRed)
                         : userMark ? RoiTheme.Res<Brush>("AccentBrush", Brushes.LightSkyBlue) : Brushes.Transparent;
            RowPadding = candidate || userMark ? new Thickness(3, 4, 6, 4) : new Thickness(6, 0, 6, 0);
            ActionWeight = candidate || userMark ? FontWeights.SemiBold : FontWeights.Normal;
            ReplayVisibility = candidate ? Visibility.Visible : Visibility.Collapsed;
            Reviewable = candidate || userMark;
            DisplayName = string.Join(" ", new[] { Time, LabelText, ZoneText, ActionText }.Where(s => s.Length > 0));
        }

        public ZoneEvent Event { get; }
        public string Time { get; }
        public string LabelText { get; }
        public Brush LabelBrush { get; }
        public string ZoneText { get; }
        public Brush ZoneBrush { get; }
        public string ActionText { get; }
        public Brush ActionBrush { get; }
        public FontWeight ActionWeight { get; }
        public Brush RowBack { get; }
        public Thickness RowEdge { get; }
        /// <summary>왼쪽 막대 색 — 유고 후보 빨강 · 갓길 정차 호박 · 사용자 표시 파랑</summary>
        public Brush RowEdgeBrush { get; }
        public Thickness RowPadding { get; }
        /// <summary>[다시 보기] 버튼 — 유고 후보 행에만 (MainWindow.Replay.cs)</summary>
        public Visibility ReplayVisibility { get; }
        /// <summary>UIA 이름 — "00:11.2 CAR #40 Z1 차로 진입". VLM 줄은 넣지 않는다(UI 테스트가 이 이름을 그대로 읽는다 — VLM 은 <see cref="VlmStatus"/>)</summary>
        public string DisplayName { get; }

        public override string ToString() => DisplayName;

        // ---------- 검수 칩 (유고 후보 · 사용자 표시 행 — MainWindow.Review.cs, 2026-12-12 시안 '검수' 안 2) ----------

        /// <summary>검수 칩이 붙는 행 (유고 후보 · 사용자 표시)</summary>
        public bool Reviewable { get; }

        /// <summary>이 행이 가리키는 검수 — 같은 차를 가리키는 행(시크 뒤 다시 선언된 후보)끼리 같은 객체를 나눠 쓴다. 고른 값(Role)은 그 객체에 있다</summary>
        public ReviewMark? Review { get; private set; }

        /// <summary>유고 후보를 선언한 프레임의 다른 차량 박스 (프레임 0~1) — 검수를 고를 때 그 차의 것을 가져가지 않게(<see cref="ReviewStore.PickFor"/>). 열 때 읽지 못한 파일을 다시 읽어 이을 때도 쓴다</summary>
        public IReadOnlyList<NormBox>? OtherBoxes { get; set; }

        public Visibility ReviewVisibility => Reviewable ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>칩 글자 — "검수 전" · "정상" · "돌발" · "돌발 · 출동" · "보류" (UIA 이름이라 UI 테스트가 읽는다). 저장이 실패한 채면 앞에 "⚠ "</summary>
        public string ReviewText => (Review?.Unsaved == true ? "⚠ " : "") + ReviewStore.RoleText(Review?.Role);

        public Brush ReviewFore => Review?.Role switch
        {
            null => Res("SubTextBrush", Brushes.LightGray),
            "normal" => Res("OkBrush", Brushes.LightGreen),
            "unsure" => Res("WarnBrush", Brushes.Goldenrod),
            _ => Res("DangerBrush", Brushes.IndianRed),
        };
        public Brush ReviewBack => Review?.Role switch
        {
            null => Brushes.Transparent,
            "normal" => Res("ReviewOkBackBrush", Brushes.Transparent),
            "unsure" => Res("ReviewWarnBackBrush", Brushes.Transparent),
            _ => Res("ReviewDangerBackBrush", Brushes.Transparent),
        };
        public Brush ReviewEdge => Review?.Unsaved == true ? Res("WarnBrush", Brushes.Goldenrod) : Review?.Role == null ? Res("EdgeBrush", Brushes.SlateGray) : ReviewFore;

        public string ReviewToolTip => Review?.Unsaved == true
            ? $"⚠ 저장 안 됨: {ReviewStore.RoleLongText(Review.Role)} — 고른 것이 아직 <영상>.label.json 에 없습니다. [검수] → 다시 저장 (다음에 고를 때 · 영상을 바꿀 때 · 창을 닫을 때도 다시 씁니다)"
            : Review?.Role == null
            ? "검수 — 누르면 정상 (오경보) · 돌발 · 판단 보류를 고릅니다 (행을 고른 채 1 · 2 · 3, 0 은 지우기). 고른 것은 영상 옆 <영상>.label.json 에 바로 저장됩니다"
            : $"검수: {ReviewStore.RoleLongText(Review.Role)} — 누르면 바꿉니다 (영상 옆 <영상>.label.json 에 저장됨)";

        public void AttachReview(ReviewMark m)
        {
            Review = m;
            Changed();
        }

        /// <summary>고른 값이 바뀌었다 (같은 검수를 나눠 쓰는 행 모두)</summary>
        public void RefreshReview() => Changed();

        // ---------- VLM 줄 (유고 후보 행에만 — MainWindow.Vlm.cs, docs/vlm-annotation.md '두 줄 행') ----------

        public VlmRowState VlmState { get; private set; }

        /// <summary>끝난(실패·건너뜀 포함) 결과 — CSV 가 읽는다</summary>
        public VlmResult? Vlm { get; private set; }

        public Visibility VlmVisibility => VlmState == VlmRowState.None ? Visibility.Collapsed : Visibility.Visible;
        public IReadOnlyList<VlmChip> VlmChips { get; private set; } = [];
        public string VlmText { get; private set; } = "";
        public Brush? VlmTextBrush { get; private set; }

        /// <summary>행 툴팁(문자열이라 UIA HelpText 로도 나간다) — 설명 전문·모델·걸린 시간. VLM 상태가 없으면 null(툴팁 없음)</summary>
        public string? VlmToolTip { get; private set; }

        /// <summary>UIA ItemStatus — "분석 중" · "단서: 출동 차량, 차로 위 사람 — 설명" · "실패 — 사유" · "건너뜀 — 사유" · ""(없음). UI 테스트가 읽는다</summary>
        public string VlmStatus { get; private set; } = "";

        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetVlmPending(string model)
        {
            VlmState = VlmRowState.Pending;
            Vlm = null;
            VlmChips = [];
            VlmText = "분석 중…";
            VlmTextBrush = Res("SubTextBrush", Brushes.LightGray);
            VlmToolTip = $"VLM 분석 중 ({model}) — 보통 2~4초. 끝나면 이 줄에 단서와 한 줄 설명이 붙습니다 (참고용 — 유고 판정은 그대로)";
            VlmStatus = "분석 중";
            Changed();
        }

        public void SetVlm(VlmResult r, string model)
        {
            Vlm = r;
            switch (r.Outcome)
            {
                case VlmOutcome.Done when r.Observation is { } o:
                    VlmState = VlmRowState.Done;
                    // 단서는 VLM 이 '예'라고 답한 것만 — 없으면 '단서 없음' 칩 하나 (없다고 확인한 것은 아니다)
                    VlmChips = o.Cues.Count > 0 ? o.Cues.Select(c => Chip(c.Name, c.Group)).ToArray() : [Chip("단서 없음", null)];
                    VlmText = o.Description.Length > 0 ? o.Description : "(설명 없음)";
                    VlmTextBrush = Res("SubTextBrush", Brushes.LightGray);
                    string names = o.Cues.Count > 0 ? string.Join(" · ", o.Cues.Select(c => c.Name)) : "없음";
                    VlmToolTip = $"VLM 설명 · {model} · {r.Seconds:0.0}초 — 참고용 (유고 판정은 규칙이 한다)\n{VlmText}\n" +
                                 $"단서: {names} — VLM 이 그렇다고 답한 것만 (칩이 없다고 없는 것은 아니다)";
                    VlmStatus = $"단서: {(o.Cues.Count > 0 ? string.Join(", ", o.Cues.Select(c => c.Name)) : "없음")} — {VlmText}";
                    break;
                case VlmOutcome.Skipped:
                    VlmState = VlmRowState.Skipped;
                    VlmChips = [];
                    VlmText = $"건너뜀 — {r.Reason}";
                    VlmTextBrush = Res("SubTextBrush", Brushes.LightGray);
                    VlmToolTip = $"VLM 건너뜀 — {r.Reason}";
                    VlmStatus = VlmText;
                    break;
                default:
                    VlmState = VlmRowState.Failed;
                    VlmChips = [];
                    VlmText = $"실패 — {r.Reason}";
                    VlmTextBrush = Res("WarnBrush", Brushes.Goldenrod);
                    VlmToolTip = $"VLM 실패 — {r.Reason}. 다음 유고 후보 때 다시 시도합니다 (Ollama 가 떠 있는지 확인)";
                    VlmStatus = VlmText;
                    break;
            }
            Changed();
        }

        /// <summary>분석 중에 끄거나 비웠다 — VLM 줄을 지운다</summary>
        public void ClearVlm()
        {
            VlmState = VlmRowState.None;
            Vlm = null;
            VlmChips = [];
            VlmText = "";
            VlmToolTip = null;
            VlmStatus = "";
            Changed();
        }

        // CSV 의 vlm · vlm_cues · vlm_desc 열 (MainWindow.Btn_EventSave_Click)
        public string CsvVlm => VlmState switch
        {
            VlmRowState.Pending => "pending",
            VlmRowState.Done => "done",
            VlmRowState.Failed => "failed",
            VlmRowState.Skipped => "skipped",
            _ => "",
        };
        public string CsvVlmCues => VlmState == VlmRowState.Done && Vlm?.Observation is { } o ? string.Join(";", o.Cues.Select(c => c.Key)) : "";
        public string CsvVlmDesc => VlmState switch
        {
            VlmRowState.Done => Vlm?.Observation?.Description ?? "",
            VlmRowState.Failed or VlmRowState.Skipped => Vlm?.Reason ?? "",
            _ => "",
        };

        // 칩 색 — 사고·고장 쪽은 위험 계열, 정상 맥락은 강조(파랑) 계열, 그 밖은 기본 (App.xaml 의 키 — 코드에 색을 쓰지 않는다)
        private static VlmChip Chip(string text, VlmCueGroup? group) => group switch
        {
            VlmCueGroup.Incident => new(text, Res("DangerHoverBackBrush", Brushes.Maroon), Res("DangerEdgeBrush", Brushes.Brown), Res("DangerTextBrush", Brushes.Pink)),
            VlmCueGroup.Context => new(text, Res("AccentBackBrush", Brushes.MidnightBlue), Res("EdgeBrush", Brushes.SlateGray), Res("AccentBrush", Brushes.LightSkyBlue)),
            _ => new(text, Res("RaisedBrush", Brushes.DimGray), Res("EdgeBrush", Brushes.SlateGray), Res("SubTextBrush", Brushes.LightGray)),
        };

        private static Brush Res(string key, Brush fallback) => RoiTheme.Res<Brush>(key, fallback);

        // 모든 VLM 속성이 바뀌었다고 한 번에 알린다 (빈 이름 = 전부)
        private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    /// <summary>
    /// 구역 진입·나감 이벤트 로그 (유고 감지 3단계, 2026-11-03). 감지는 재생 루프(ZoneEvents.cs)가 하고, 여기는 영상 아래 접이식 로그 패널이다
    /// (사용자가 시안 셋 중 '영상 아래 접이식 로그'와 '화면 + [CSV 저장] 버튼'을 골랐다). 최근 이벤트가 위. 영상(파일)이 열려 있을 때만 보이고
    /// 소스를 내리면 비운다 — 남기려면 [CSV 저장]. 이벤트가 많은 장면(신호대기 행렬)이 있어 목록(<see cref="_eventItems"/>)은 <see cref="MaxEvents"/> 행까지만 두고 오래된 것부터 버리지만,
    /// 헤더 개수와 [CSV 저장]은 영상을 연 뒤(또는 [비우기] 뒤)의 모든 이벤트(<see cref="_eventLog"/>)를 쓴다 — 예전엔 CSV 도 목록만 써서 오래 분석하면 초반 기록이
    /// 소리 없이 빠졌고, 중간에 한 번 저장했어도 나중에 다시 저장하면(같은 파일을 덮는다) 첫 CSV 에 있던 후보가 사라졌다(2026-12-01 리뷰 2번)
    /// </summary>
    public partial class MainWindow
    {
        private const int MaxEvents = 2000;
        // 목록에 실제로 둘 행 수 — Debug 의 시험용 결함 event-rows-2 면 2 (TestFaults — 넘치는 길을 짧은 영상으로 본다)
        private static readonly int s_maxEventRows =
#if DEBUG
            TestFaults.EventListRows() ??
#endif
            MaxEvents;

        private readonly ObservableCollection<EventListItem> _eventItems = [];   // 화면 목록 — 최근 것이 위, s_maxEventRows 행까지
        // 이번 영상의 모든 이벤트(오래된 것부터) — 헤더 개수·[CSV 저장]·VLM 결과를 붙일 행 찾기. 행은 목록과 같은 객체라 VLM 결과가 둘에 같이 붙는다.
        // 한도를 두지 않는다 — 행 하나가 수백 바이트라 신호대기 행렬을 한 시간 돌려도(초당 몇 건) 수 MB 다
        private readonly List<EventListItem> _eventLog = [];
        private int _eventCount;   // _eventLog 에서 화면 전환 표시를 뺀 수 (헤더 '이벤트 N건' — 프레임마다 세지 않게)
        private bool _eventsExpanded;

        // 재생 루프(다른 스레드)가 읽는 값 — 구역 스냅샷은 불변 참조를 바꿔 넘기고, 구역이 바뀌었다는 깃발은 루프가 꺼내며 감지기를 비운다 (MainWindow.Roi.cs)
        private volatile ZoneShape[] _zoneShapes = [];
        private int _zoneEventsReset;

        private void InitEvents()
        {
            EventList.ItemsSource = _eventItems;
            UpdateEventPanel();
        }

        // 구역이 바뀌었다 (읽음·편집·비움) — 루프가 새 구역으로 다시 시작하게 한다 (이미 안에 있던 물체는 '이미 안에 있음'으로 새 기준)
        private void PublishZoneShapes()
        {
            _zoneShapes = ZoneLayer.Model.Snapshot();
            Interlocked.Exchange(ref _zoneEventsReset, 1);
        }

        // UI 스레드. 재생 루프가 프레임을 내보내는 같은 디스패치에서 부른다.
        // vlmJobs: 이 프레임에서 VLM 에 보낼 유고 후보(MainWindow.Vlm.cs) — 그 행은 '분석 중'으로 넣는다. 일은 이 디스패치 뒤에 큐에 들어가
        // 결과가 왔는데 붙일 행이 없는 일이 없다. 그 사이 끄거나 비웠으면(세대가 다르면) 보내지 않는 일이라 표시하지 않는다
        private void AddZoneEvents(IReadOnlyList<ZoneEvent> events, IReadOnlyList<VlmJob>? vlmJobs = null)
        {
            foreach (var e in events)
            {
                var item = new EventListItem(e);
                if (vlmJobs != null && vlmJobs.Any(j => ReferenceEquals(j.Event, e) && j.Epoch == _vlmEpoch)) item.SetVlmPending(VlmClient.Model);
                AddZoneEventRow(item);
            }
            UpdateEventPanel();
        }

        // 행 하나를 로그 · 목록에 넣는다 (구역 이벤트 · 사용자 표시 — MainWindow.Review.cs). 유고 후보 · 사용자 표시면 검수를 잇는다
        private void AddZoneEventRow(EventListItem item)
        {
            _eventLog.Add(item);
            if (item.Event.Kind != ZoneEventKind.ViewChanged) _eventCount++;
            _eventItems.Insert(0, item);
            if (_eventItems.Count > s_maxEventRows) _eventItems.RemoveAt(_eventItems.Count - 1);
            AttachReviewTo(item);
        }

        // keepIncidentCount: [비우기] — 헤더의 '⚠ 유고 후보 N' 은 로그가 아니라 보이는 프레임의 판정 상태라 그대로 둔다. 소스를 내릴 땐 0 으로
        private void ClearZoneEvents(bool keepIncidentCount = false)
        {
            ForgetVlmWork();   // 기다리던 VLM 일·진행 중 요청을 버린다 — 붙일 행이 없어진다 (소스 전환·[비우기])
            ForgetReviewRows();   // 검수는 파일(<영상>.label.json)에 이미 있다 — 행과 판정 줄만
            _eventItems.Clear();
            _eventLog.Clear();
            _eventCount = 0;
            if (!keepIncidentCount) ShowIncidentCount(0, 0);
            UpdateEventPanel();
        }

        private int _incidentCount, _shoulderCount;

        // 지금 풀리지 않은 유고 후보 수 — 헤더에 빨간 글자로 (로그를 접어 둬도 보이게). 보이는 프레임의 상태라 일시정지하면 그대로 남는다.
        // 갓길 정차(한 단계 낮은 후보)는 그 옆에 호박색으로 따로 센다 — '⚠ 유고 후보 1' 만 보고 차로인지 갓길인지 모르지 않게 (2026-12-12 시안 '갓길 정차 알림' 안 2).
        // 프레임마다 부르므로 같은 값이면 건드리지 않는다. 0 이면 숨긴다 (UIA 에서도 사라진다)
        private void ShowIncidentCount(int lane, int shoulder)
        {
            if (lane != _incidentCount)
            {
                _incidentCount = lane;
                Txt_EventIncident.Text = lane > 0 ? $"⚠ 유고 후보 {lane}" : "";
                Txt_EventIncident.Visibility = lane > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            if (shoulder != _shoulderCount)
            {
                _shoulderCount = shoulder;
                Txt_EventShoulder.Text = shoulder > 0 ? $"갓길 정차 {shoulder}" : "";
                Txt_EventShoulder.Visibility = shoulder > 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        // 헤더 글자·버튼·접힘 — 영상(파일)일 때만 패널이 보인다 (ApplyModeToUi 도 부른다)
        private void UpdateEventPanel()
        {
            EventLogPanel.Visibility = _mode == SourceMode.File ? Visibility.Visible : Visibility.Collapsed;
            Btn_EventToggle.Content = $"이벤트 {_eventCount}건";   // 목록에서 빠진 오래된 것까지 — [CSV 저장]이 쓰는 수
            Ui.SetGlyph(Btn_EventToggle, _eventsExpanded ? "" : "");   // 펼쳤으면 ⌄ (접기), 접었으면 ⌃ (펼치기)
            EventList.Visibility = _eventsExpanded ? Visibility.Visible : Visibility.Collapsed;
            Btn_EventSave.IsEnabled = _eventLog.Count > 0;
            Btn_EventClear.IsEnabled = _eventLog.Count > 0;
            Btn_EventToggle.ToolTip = _eventsExpanded ? "이벤트 목록을 접습니다"
                : $"이벤트 목록을 펼칩니다 — 구역에 들어오고 나간 물체가 최근 순으로 쌓입니다 (구역은 왼쪽 패널에서 그립니다). 목록엔 최근 {s_maxEventRows}행까지, [CSV 저장]은 처음부터 모두";
            Btn_EventSave.ToolTip = _eventLog.Count > 0 ? "영상을 연 뒤의 이벤트를 모두(목록에서 빠진 오래된 것까지) 영상 옆 <영상>.events.csv 로 저장합니다 (있으면 덮어씀)" : "저장할 이벤트가 없습니다";
            UpdateEventHint();
            UpdateReviewUi();   // 헤더 '검수 N/M'
        }

        // 지금 뷰에 구역이 없으면 그 뷰에선 이벤트가 쌓일 수 없다 — 헤더에 그 까닭을, 펼친 목록이 비었으면 그리는 법을 보인다.
        // 예전엔 구역을 안 그린 뷰와 구역을 두고 지켜봤지만 아무 일 없던 뷰가 똑같이 '이벤트 0건'이었다(2026-12-01 셋째 리뷰 — 시안 '작은 개선' b, 사용자 선택).
        // 뷰를 아직 모르면(뷰 확인 중) 말하지 않는다. 뷰·구역이 바뀔 때(RefreshRoiList)와 패널이 바뀔 때(UpdateEventPanel) 부른다
        private void UpdateEventHint()
        {
            int view = ZoneLayer.ViewId;
            bool noZones = _mode == SourceMode.File && view > 0 && !ZoneLayer.VisibleZones.Any();
            Txt_EventHint.Text = noZones ? $"이 뷰(V{view})엔 구역이 없습니다" : "";
            Txt_EventHint.Visibility = noZones ? Visibility.Visible : Visibility.Collapsed;
            Txt_EventEmpty.Visibility = noZones && _eventsExpanded && _eventItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Btn_EventToggle_Click(object sender, RoutedEventArgs e)
        {
            _eventsExpanded = !_eventsExpanded;
            UpdateEventPanel();
        }

        // 로그와 그 행에 붙을 VLM 일만 버린다. 예전엔 헤더의 유고 표시까지 0 으로 지워, 멈춰 있는 동안(다음 프레임이 안 온다) 판정기엔 후보가 남고
        // 영상의 빨간 박스도 그대로인데 헤더만 비었다 (2026-11-28 GPT-6.2 Astra 리뷰 3번 — 재생 중엔 다음 프레임이 되돌려 놓았다)
        private void Btn_EventClear_Click(object sender, RoutedEventArgs e) => ClearZoneEvents(keepIncidentCount: true);

        // 쉼표·따옴표·줄바꿈이 있으면 따옴표로 감싼다 (note 열 — 해소 사유·뷰 이름에 쓰이는 글자 · label 열 — 손으로 쓴 사용자 표시의 라벨은 아무 글자나 올 수 있다)
        private static string CsvText(string s) =>
            s.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

        private void Btn_EventSave_Click(object sender, RoutedEventArgs e)
        {
            if (_filePath == null || _eventLog.Count == 0) return;
            string path = _filePath + ".events.csv";
            try
            {
                // 끝의 vlm · vlm_cues · vlm_desc 는 유고 후보 행의 VLM 설명(MainWindow.Vlm.cs) — 상태(pending·done·failed·skipped), '예'인 단서 이름(;), 설명 또는 실패 사유
                var sb = new StringBuilder("ms,time,event,track,label,zone,zone_kind,dwell_ms,note,vlm,vlm_cues,vlm_desc\r\n");
                foreach (var it in _eventLog)   // 시간 순(오래된 것부터) — 목록에서 빠진 것까지
                {
                    var ev = it.Event;
                    bool marker = ev.Kind == ZoneEventKind.ViewChanged;
                    bool noZone = marker || ev.ZoneId <= 0;   // 사용자 표시(user_mark)는 구역 밖일 수 있다 · 박스 밖을 찍으면 번호·라벨도 없다
                    sb.Append(ev.Ms.ToString("0", CultureInfo.InvariantCulture)).Append(',')
                      .Append(it.Time).Append(',')
                      .Append(ev.CsvEvent).Append(',')
                      .Append(marker || ev.TrackId <= 0 ? "" : ev.TrackId.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(marker ? "" : CsvText(ev.Label)).Append(',')   // 검출 라벨이 아니라 손으로 쓴 검수 파일의 글자일 수 있다 (2026-12-18 리뷰 26번 — 'truck,heavy' 가 열을 밀었다)
                      .Append(noZone ? "" : $"Z{ev.ZoneId}").Append(',')
                      .Append(noZone ? "" : RoiKinds.Key(ev.ZoneKind)).Append(',')
                      .Append(ev.Kind is ZoneEventKind.Exit or ZoneEventKind.Incident or ZoneEventKind.IncidentEnd ? ev.DwellMs.ToString("0", CultureInfo.InvariantCulture) : "").Append(',')
                      .Append(CsvText(ev.Note)).Append(',')
                      .Append(it.CsvVlm).Append(',')
                      .Append(CsvText(it.CsvVlmCues)).Append(',')
                      .Append(CsvText(it.CsvVlmDesc))
                      .Append("\r\n");
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                Txt_Status.Text = $"이벤트 저장: {Path.GetFileName(path)} ({_eventCount}건)";
            }
            catch (Exception ex)   // 이벤트 핸들러에서 새면 앱이 죽는다 — 저장 실패는 알리기만 하고 로그는 그대로 둔다
            {
                Txt_Status.Text = $"이벤트 저장 실패: {ex.Message}";
            }
        }
    }
}

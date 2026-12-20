using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DetectView
{
    /// <summary>왼쪽 패널 구역 목록의 한 줄 — 구역(RoiZone)에 목록이 쓰는 색·이름을 붙인 것</summary>
    internal sealed class RoiListItem
    {
        public RoiListItem(RoiZone z)
        {
            Id = z.Id;
            Label = z.Label;
            KindName = RoiKinds.Name(z.Kind);
            DisplayName = z.DisplayName;
            Brush = RoiTheme.SolidOf(z.Kind);
            FillBrush = RoiTheme.FillOf(z.Kind);
        }

        public int Id { get; }
        public string Label { get; }
        public string KindName { get; }
        public string DisplayName { get; }
        public Brush Brush { get; }
        public Brush FillBrush { get; }

        public override string ToString() => DisplayName;
    }

    /// <summary>
    /// 관심 구역(ROI) — 왼쪽 패널 '구역' 절과 영상 위 RoiLayer 를 잇고 파일에 바로 저장한다 (2026-11-03, 시안 안 2).
    /// 파일(영상)에서만: 영상을 열면 <c>&lt;영상&gt;.roi.json</c> 을 읽고, 소스를 내리면 비운다. 편집은 파일을 멈춘 채일 때만 —
    /// 재생 중엔 프레임이 계속 바뀌고, SAHI 중엔 화면이 정해져 있다. 구역은 프레임 0~1 좌표라 창 크기·해상도와 무관하다.
    /// 목록·콤보·버튼은 UpdateRoiUi 한 곳에서 켜고 끈다 (ApplyModeToUi 와 같은 방식 — 재생·SAHI·소스가 바뀔 때마다 부른다)
    /// </summary>
    public partial class MainWindow
    {
        private string? _roiPath;
        private RoiKind _roiNewKind = RoiKind.Lane;   // [추가] 로 만드는 구역의 유형 — 마지막으로 고르거나 선택한 유형
        private bool _roiSyncing;                      // 목록·콤보를 코드로 맞추는 중 (SelectionChanged 가 되돌아오지 않게)
        // 마지막 구역 저장이 실패한 사유 (null = 화면과 파일이 같다). 실패하면 고친 구역은 화면에만 남는다 — 개수 칸에 '⚠ 저장 안 됨'(호박색 · 툴팁에 사유)으로 남기고
        // 구역을 다시 고칠 때 · 영상을 내리기 전(ClearRoi) · 창을 닫기 전(OnClosed)에 다시 쓴다(파일은 늘 통째로 쓴다). 예전엔 상태바 한 줄뿐이라 다음 문구에 덮였다
        // (2026-12-13 — 검수 저장 실패와 같은 식, MainWindow.Review.cs)
        private string? _roiSaveError;
        // 열 때 읽지 못한 구역 파일을 .bad 로 남기지 못했다 — 원본이 그 자리에 그대로 있다. 저장 직전에 다시 남겨 보고, 못 남기면 덮어쓰지(지우지) 않는다(WriteRoiFile — 2026-12-18 리뷰 1번)
        private bool _roiGuardOriginal;

        // 알고 있는 뷰들 (화면 식별 2b — ViewIdentity.cs). 영상(파일)을 열 때 구역 파일의 뷰 목록으로 만들고 재생 루프가 식별·등록한다.
        // 소스를 내릴 때 재생 루프가 끝났으면 놓는다(DisposeViewRegistry — ClearRoi · OnClosed). 루프가 아직 돌면 Identify 중일 수 있어 종료자에 맡긴다
        private ViewRegistry? _viewRegistry;
        private int _shownViewId;                      // 지금 화면이 어느 뷰인지 (UI 가 알고 있는 값 — 루프가 프레임과 함께 알려 준다. 0 = 모름)

        private void InitRoi()
        {
            foreach (var k in RoiKinds.All)
                ZoneKindSelector.Items.Add(new ComboBoxItem { Content = RoiKinds.Name(k), Tag = k });

            ZoneLayer.ZonesChanged += OnRoiZonesChanged;
            ZoneLayer.SelectionChanged += OnRoiSelectionChanged;
            ZoneLayer.DraftingChanged += UpdateRoiUi;
            RefreshRoiList();
            UpdateRoiUi();
        }

        // 영상을 연 직후 — 영상 옆 구역 파일을 읽는다. 읽지 못하면 빈 구역으로 시작하고 사유를 돌려준다(파일은 .bad 로 복사해 둔다 —
        // 이어서 편집하면 저장이 그 파일을 덮어쓰므로. 복사가 안 됐으면(다른 프로그램이 잠금) 저장 직전에 다시 남겨 보고, 못 남기면 저장이 실패한다 — _roiGuardOriginal)
        private string? LoadRoi(string videoPath, double frameW, double frameH)
        {
            _roiPath = RoiSet.PathFor(videoPath);
            RoiSet set;
            string? warn = null;
            _roiGuardOriginal = false;
            try
            {
                set = RoiSet.Load(_roiPath);
                // 뷰의 기준 화면이 그림으로 풀리지 않으면 그 뷰는 영영 알아보지 못한다 — 형식이 틀린 파일과 같이 다룬다(사유를 알리고 .bad 로 남긴 뒤 빈 구역으로)
                if (ViewRegistry.FirstUnreadable(set.SavedViews) is var bad and > 0)
                    throw new FormatException($"뷰 V{bad} 의 기준 화면(ref)을 그림으로 읽을 수 없음");
            }
            catch (Exception ex)   // 구역은 부가 기능 — 어떤 이유로든 못 읽어도 영상 열기를 막지 않는다 (OpenVideoFile 의 catch 는 '영상 로드 실패' 로 소스를 내린다)
            {
                set = new RoiSet();
                warn = $"구역 파일을 읽지 못했습니다 ({Path.GetFileName(_roiPath)}): {ex.Message}";
                _roiGuardOriginal = !RecordFile.KeepAsBad(_roiPath, out _);
                if (_roiGuardOriginal) warn += " — 파일은 그대로 두고, 구역을 고쳐 저장할 때 .bad 로 남깁니다";
            }
            _roiSaveError = null;
            ZoneLayer.SetFrameSize(frameW, frameH);
            ZoneLayer.ViewId = 0;   // 어느 뷰인지는 재생 루프가 첫 화면을 알아본 뒤에 알려 준다
            _shownViewId = 0;
            ZoneLayer.SetZones(set);
            DisposeViewRegistry();   // 소스를 내릴 때 이미 놓았지만 — 남아 있으면
            _viewRegistry = new ViewRegistry(set.SavedViews, set.NextViewId);
            PublishZoneShapes();
            RefreshRoiList();
            UpdateRoiUi();
            return warn;
        }

        // 소스를 내릴 때 — 구역은 열려 있는 영상의 것이다. 저장이 실패한 채면 내리기 전에 한 번 더 쓴다(뷰 목록도 함께 — 등록부를 놓기 전에)
        private void ClearRoi()
        {
            if (_roiPath != null && FlushRoi() is { } why)
                AddDropNote($"구역을 저장하지 못한 채 영상을 내렸습니다 ({Path.GetFileName(_roiPath)}): {why}");
            _roiSaveError = null;
            _roiGuardOriginal = false;
            _roiPath = null;
            DisposeViewRegistry();
            _shownViewId = 0;
            ZoneLayer.SetFrameSize(0, 0);
            ZoneLayer.ViewId = 0;
            ZoneLayer.SetZones(new RoiSet());
            PublishZoneShapes();
            RefreshRoiList();
            UpdateRoiUi();
        }

        // 뷰 등록부의 OpenCV 자원(뷰마다 특징점 기술자 Mat · 매처)을 바로 놓는다. 예전엔 참조만 null 로 바꿔 종료자에 맡겨, 영상을 이어 열면
        // 옛 영상의 네이티브 메모리가 GC 가 돌 때까지 남았다 (2026-11-28 GPT-6.2 Astra 리뷰 4번 — 늘어나는 양은 재지 않았다).
        // 재생 루프도 이것을 쓰므로 루프가 끝난 뒤에만 해제한다 — 소스를 내리는 길(TearDownSourceAsync · OnClosed)은 루프를 기다린 뒤에 오고, 열기에 실패한 길(ResetToIdle)은
        // 루프를 아직 시작하지 않았다. 그래도 루프가 돌고 있으면 해제하지 않고 종료자에 맡긴다
        private void DisposeViewRegistry()
        {
            var old = _viewRegistry;
            _viewRegistry = null;
            if (old != null && _playbackTask == null) old.Dispose();
        }

        /// <summary>
        /// 재생 루프가 알아본 지금 화면의 뷰(0 = 모름)를 받는다 — 영상 프레임과 같은 디스패치에서 부른다. 같은 값이면 아무것도 안 한다.
        /// 바뀌면 구역 목록·그림이 그 뷰의 구역으로 바뀌고, 뷰가 정해지지 않은 옛 구역은 처음 알아본 뷰의 것이 된다
        /// </summary>
        private void ShowCurrentView(int viewId)
        {
            if (viewId == _shownViewId) return;
            _shownViewId = viewId;
            ZoneLayer.ViewId = viewId;
            if (viewId > 0 && _viewRegistry != null && ZoneLayer.Model.AdoptUnassigned(_viewRegistry.FirstViewId) > 0)
                PublishZoneShapes();   // 루프의 구역 이벤트가 새 구역으로 다시 시작한다 (파일엔 다음 편집 때 저장된다)
            RefreshRoiList();
            UpdateRoiUi();
        }

        // 부르는 쪽(OnRoiZonesChanged)이 이어서 RefreshRoiList 로 개수 칸의 '⚠ 저장 안 됨'을 맞춘다
        private void SaveRoi()
        {
            if (_roiPath == null) return;
            try
            {
                bool keptBad = WriteRoiFile();
                _roiSaveError = null;
                if (keptBad) Txt_Status.Text = $"열 때 읽지 못한 구역 파일은 {Path.GetFileName(_roiPath)}.bad 로 남기고 새로 썼습니다";
            }
            catch (Exception ex)   // 이벤트 핸들러에서 새면 앱이 죽는다 — 화면의 구역은 그대로 두고 '저장 안 됨'을 남긴다 (영상이 읽기 전용 폴더에 있을 때 등)
            {
                _roiSaveError = ex.Message;
                Txt_Status.Text = $"구역 저장 실패: {ex.Message} — 고친 구역은 아직 파일에 없습니다 (구역을 고칠 때 · 영상을 바꿀 때 · 창을 닫을 때 다시 씁니다)";
            }
        }

        // 구역 파일을 쓴다(구역이 없으면 지운다). 열 때 읽지 못한 원본이 그 자리에 있으면 먼저 .bad 로 남긴다 — 못 남기면 던지고 원본은 그대로다. 원본을 이번에 남겼으면 true
        private bool WriteRoiFile()
        {
            bool kept = false;
            if (_roiGuardOriginal)
            {
                kept = File.Exists(_roiPath);
                RecordFile.KeepAsBadOrThrow(_roiPath!);
                _roiGuardOriginal = false;
            }
            ZoneLayer.Model.Save(_roiPath!, _viewRegistry?.Snapshot(), _viewRegistry?.NextId ?? 0);
            return kept;
        }

        // 저장이 실패한 채 남은 구역을 한 번 더 쓴다 — 영상을 내리기 전 · 창을 닫기 전(ConfirmLeaveUnsaved · 묻는 창의 [다시 저장]). 다시 실패하면 사유 (실패가 없었으면 null)
        private string? FlushRoi()
        {
            if (_roiPath == null || _roiSaveError == null) return null;
            try
            {
                WriteRoiFile();
                _roiSaveError = null;
                return null;
            }
            catch (Exception ex) { _roiSaveError = ex.Message; return ex.Message; }   // 툴팁도 마지막 사유로
        }

        private void OnRoiZonesChanged()
        {
            PublishZoneShapes();   // 구역 이벤트 감지가 새 구역으로 다시 시작한다
            SaveRoi();
            RefreshRoiList();
            UpdateRoiUi();
        }

        private void OnRoiSelectionChanged()
        {
            RefreshRoiList();
            UpdateRoiUi();
        }

        // 목록·개수·파일 이름·유형 콤보를 지금 구역들에 맞춘다
        private void RefreshRoiList()
        {
            var zones = ZoneLayer.VisibleZones.ToList();   // 지금 뷰의 구역만 — 구역은 그린 뷰에서만 보인다
            _roiSyncing = true;
            try
            {
                var items = zones.Select(z => new RoiListItem(z)).ToList();
                ZoneList.ItemsSource = items;
                ZoneList.SelectedItem = items.FirstOrDefault(i => i.Id == ZoneLayer.SelectedId);
                string count = _roiPath == null ? "" : ZoneLayer.ViewId > 0 ? $"V{ZoneLayer.ViewId} · {zones.Count}개" : "뷰 확인 중";
                bool unsaved = _roiPath != null && _roiSaveError != null;
                // 저장이 실패한 채면 앞에 '⚠ 저장 안 됨'(호박색) — 구역은 그대로 보이는데 파일엔 없다. 글자 꼴은 UI 테스트가 읽는다(Test-Roi 7b)
                Txt_ZoneCount.Text = unsaved ? $"⚠ 저장 안 됨 · {count}" : count;
                Txt_ZoneCount.Foreground = RoiTheme.Res<Brush>(unsaved ? "WarnBrush" : "SubTextBrush", Brushes.Gray);
                Txt_ZoneCount.ToolTip = _roiPath == null ? null   // UIA HelpText — 구역은 영상 옆 이 파일에 바로 저장된다
                    : unsaved ? $"⚠ 구역을 저장하지 못했습니다 — {_roiSaveError}\n고친 구역은 화면에만 있습니다. 구역을 다시 고칠 때 · 영상을 바꿀 때 · 창을 닫을 때 다시 씁니다\n\n구역 파일: {_roiPath}"
                    : $"구역 파일: {_roiPath}";

                var sel = ZoneLayer.SelectedZone;
                if (sel != null) _roiNewKind = sel.Kind;
                ZoneKindSelector.SelectedIndex = sel == null ? -1 : Array.IndexOf(RoiKinds.All, sel.Kind);
            }
            finally { _roiSyncing = false; }
            UpdateEventHint();   // 이벤트 패널의 '이 뷰엔 구역이 없습니다' (MainWindow.Events.cs)
        }

        // 구역 편집은 파일 재생을 멈춘 채일 때만 (재생 중엔 프레임이 계속 바뀐다, SAHI 중엔 화면이 정해져 있다).
        // 목록·버튼·콤보를 켜고 끄고 사유를 툴팁(UIA HelpText)에 둔다. 재생·일시정지·EOF·SAHI·소스 전환 때마다 부른다
        private void UpdateRoiUi()
        {
            bool file = _mode == SourceMode.File;
            bool viewKnown = ZoneLayer.ViewId > 0;   // 어느 뷰의 구역인지 알아야 그릴 수 있다 (화면 식별 2b)
            // 카메라가 돌아가는 중(또는 스트림이 끊긴) 화면은 어느 뷰의 구역을 그리는지 말할 수 없다 — 멈추기 전의 옛 뷰 번호가 남아 있어도 편집하지 못하게
            bool settled = _sceneBadge is not (SceneBadgeKind.Moving or SceneBadgeKind.Blank);
            // 놓친 사고 표시 중엔 그 층(MarkLayer)이 마우스를 다 받아 구역을 못 그린다 — 구역 안내가 표시 안내와 겹쳐 '끌기: 점 추가'로 잘못 읽혔다 (MainWindow.Review.cs)
            bool editable = file && !_isPlaying && !_sahiBusy && ZoneLayer.HasFrameSize && viewKnown && settled && !_markMode && !_leavingSource;   // 내리는 중 (MainWindow.xaml.cs _leavingSource)
            ZoneLayer.Editable = editable;   // 끄면 그리던 것을 버리고 DraftingChanged 로 이 함수가 다시 불린다 — 값이 같아 안전하다

            bool drafting = ZoneLayer.Drafting;
            bool hasSel = ZoneLayer.SelectedId != 0;
            Btn_ZoneAdd.IsEnabled = editable;
            Btn_ZoneDelete.IsEnabled = editable && hasSel && !drafting;
            ZoneList.IsEnabled = editable && !drafting;
            ZoneKindSelector.IsEnabled = editable && hasSel && !drafting;

            string why = !file || _leavingSource ? "파일을 열면 구역을 편집할 수 있습니다"
                : _sahiBusy ? "정밀 분석이 끝나면 구역을 편집할 수 있습니다"
                : _markMode ? "놓친 사고 표시를 그만두면(Esc) 구역을 편집할 수 있습니다"
                : !settled && !_isPlaying ? "카메라가 움직이는 동안은 구역을 편집할 수 없습니다 — 화면이 멈춘 곳으로 시크하세요"
                : _isPlaying || viewKnown ? "일시정지하면 구역을 편집할 수 있습니다"
                : "지금 화면이 어느 뷰인지 알아본 뒤 구역을 편집할 수 있습니다";
            Btn_ZoneAdd.ToolTip = editable ? "영상 위를 클릭해 점을 찍어 새 구역을 그립니다 (첫 점을 누르거나 Enter 로 닫기)" : why;
            Btn_ZoneDelete.ToolTip = editable ? (hasSel ? "고른 구역을 지웁니다" : "지울 구역을 목록이나 영상에서 고르세요") : why;
            ZoneList.ToolTip = editable ? null : why;
            ZoneKindSelector.ToolTip = editable ? (hasSel ? null : "구역을 고르면 유형을 바꿀 수 있습니다") : why;
            UpdateReviewUi();   // 놓친 사고 표시도 멈춘 파일에서만 — 재생·SAHI·구역 그리기가 바뀌는 같은 때 (MainWindow.Review.cs)
        }

        private void Btn_ZoneAdd_Click(object sender, RoutedEventArgs e) => ZoneLayer.BeginAdd(_roiNewKind);

        private void Btn_ZoneDelete_Click(object sender, RoutedEventArgs e) => ZoneLayer.DeleteSelectedZone();

        private void ZoneList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_roiSyncing) return;
            ZoneLayer.SelectedId = (ZoneList.SelectedItem as RoiListItem)?.Id ?? 0;
            RefreshRoiComboOnly();
            UpdateRoiUi();
        }

        private void ZoneKindSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_roiSyncing || ZoneKindSelector.SelectedItem is not ComboBoxItem { Tag: RoiKind kind }) return;
            _roiNewKind = kind;
            ZoneLayer.SetSelectedKind(kind);   // 바뀌었으면 ZonesChanged → 저장·목록 갱신
        }

        // 목록에서 고른 구역의 유형을 콤보에만 맞춘다 (목록을 다시 만들면 방금 한 선택이 흔들린다)
        private void RefreshRoiComboOnly()
        {
            var sel = ZoneLayer.SelectedZone;
            _roiSyncing = true;
            try
            {
                if (sel != null) _roiNewKind = sel.Kind;
                ZoneKindSelector.SelectedIndex = sel == null ? -1 : Array.IndexOf(RoiKinds.All, sel.Kind);
            }
            finally { _roiSyncing = false; }
        }
    }
}

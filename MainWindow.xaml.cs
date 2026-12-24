using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;

namespace DetectView
{
    /// <summary>
    /// 메인 창 — 공용 상태와 모드 공통 UI(정지·재생/일시정지·슬라이더·모드별 표시).
    /// 기능별 코드는 partial 파일에 있다:
    ///   MainWindow.File.cs      파일 열기 · VFR 메타데이터 분석
    ///   MainWindow.Camera.cs    카메라 열거 · 시작
    ///   MainWindow.Screen.cs    화면 HUD (캡처 루프 · 오버레이)
    ///   MainWindow.Playback.cs  파일/카메라 재생 루프 · 시크
    ///   MainWindow.Inference.cs 모델 로드 · GPU 선택 · 검출
    ///   MainWindow.Npu.cs       추론 장치(GPU · TensorRT · NPU) 바꿔 끼우기 · 왼쪽 패널 "추론 장치" 선택 · NPU 준비
    ///   MainWindow.Trt.cs       TensorRT 준비 (NVIDIA TensorRT for RTX — FP16 짝 모델)
    ///   MainWindow.Sahi.cs      SAHI 정밀 분석 (알고리즘은 Sahi.cs)
    ///   MainWindow.Roi.cs       관심 구역 — 왼쪽 패널 '구역' 절 · 구역 파일 · 지금 뷰 (그리기는 RoiLayer.cs, 모델은 Roi.cs)
    ///   MainWindow.Scene.cs     화면 전환 · 뷰 배지
    ///   MainWindow.Events.cs    구역 이벤트·유고 후보 로그 패널 · CSV 저장
    ///   MainWindow.Replay.cs    유고 후보 장면 다시 보기
    ///   MainWindow.Review.cs    유고 후보 검수 — 칩 · 판정 줄 · 놓친 사고 표시 (기록은 ReviewLabels.cs)
    ///   MainWindow.Vlm.cs       유고 후보 행의 VLM 설명 (로컬 Ollama — 질문·호출은 VlmAnnotator.cs, 그림은 VlmCrop.cs)
    /// </summary>
    public partial class MainWindow : Window
    {
        private enum SourceMode { None, File, Camera, Screen }

        // 재생 루프(파일/카메라/화면 공통) 제어
        private Task? _playbackTask;
        private CancellationTokenSource? _cts;
        private readonly ManualResetEventSlim _playSignal = new(false);

        private SourceMode _mode = SourceMode.None;
        private double _smoothedFps;
        private int _loadGeneration;  // 소스 교체 시 증가 → 백그라운드 분석 결과 무효화에 사용
        private bool _isPlaying;

        public MainWindow()
        {
            InitializeComponent();
            // 상태바 문구의 툴팁(잘린 실패 사유의 전문 · HUD 캡처 안내)은 그 문구의 것이다 — 글자가 바뀌면 여기 한곳에서 비운다. 그래서 툴팁은 늘 글자를 쓴 **뒤에** 정한다.
            // 예전엔 글자를 바꾸는 곳마다 비워야 했는데 대부분 비우지 않아, 옛 실패 사유가 다른 문구('이벤트 저장: …' · '재생 완료')의 툴팁(UIA HelpText)으로 남았다
            // (2026-12-24 코드 리뷰 8번 — Test-FileDetectFault 5e)
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock))
                .AddValueChanged(Txt_Status, (_, _) => Txt_Status.ToolTip = null);
            InitializeYoloModel();
            InitHudTracking();
            InitRoi();
            // 화면 식별(ORB)의 첫 호출은 수백 ms 걸린다 — 재생 루프에서 처음 부르면 영상이 멈칫하니 다른 스레드에서 미리 한 번 돌려 둔다
            _ = Task.Run(() => { try { ViewMatcher.WarmUp(); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"화면 식별 준비 실패: {ex.Message}"); } });
            InitEvents();
            InitVlm();
            KeyDown += Window_ReviewKeyDown;   // 검수: 판정 줄의 1 · 2 · 3 · 0 · Esc, 놓친 사고 표시의 Esc (MainWindow.Review.cs)
            FrameBoxes.LegendTextChanged += ShowClassCounts;   // HUD 오버레이의 범례는 StartHud 에서 잇는다
            FrameBoxes.TrackTextChanged += ShowTrackMarks;
            Loaded += (_, _) => { RefreshCameras(); RefreshMonitors(); };

            // 추론 장치: 창이 뜬 뒤 TensorRT·NPU 를 쓸 수 있는지 확인해 "추론 장치" 항목을 열고, 쓸 수 있으면 TensorRT 로 바꾼다(2026-12-06 — 아래 InitInferenceDeviceAsync).
            // --npu 면 확인 뒤 NPU 로, --gpu 면 GPU(DirectML)에 머문다 (테스트·바로가기용 — UI 테스트는 --gpu 로 띄운다)
            var cmd = Environment.GetCommandLineArgs().Skip(1).ToArray();
            InferenceDevice? startDevice = cmd.Contains("--npu", StringComparer.OrdinalIgnoreCase) ? InferenceDevice.Npu
                                         : cmd.Contains("--gpu", StringComparer.OrdinalIgnoreCase) ? InferenceDevice.Gpu
                                         : null;
            Loaded += async (_, _) => await InitInferenceDeviceAsync(startDevice);
        }

        private void Btn_RefreshCameras_Click(object sender, RoutedEventArgs e)
        {
            RefreshCameras();
            RefreshMonitors();
        }

        // ---------- 모드 전환 공통 ----------
        // 전환(파일·카메라·HUD 시작, 정지)은 이전 루프가 끝나길 await 한다. 그 사이 다른 모드 버튼이 눌려 두 전환이 겹치면,
        // 늦게 끝난 쪽의 StopPlaybackAsync 후반이 먼저 끝난 쪽이 새로 만든 _cts·_playbackTask 를 해제·null 로 덮어
        // 멈출 수 없는 루프가 남는다 → 전환 중 들어온 모드 클릭은 무시한다 (버튼 상태는 그대로 ApplyModeToUi 한 곳에서). UI 스레드 전용.
        // 창 닫기(OnClosed)는 막지 않는다
        private bool _switchingMode;
        // 소스를 내리는 중(TearDownSourceAsync · OnClosed) — 검수 · 구역 · 놓친 사고 표시를 고치지 못하게 한다. 내리기 전 확인(ConfirmLeaveUnsaved)은 이미 지났으니
        // 그 사이 고친 것의 저장이 실패하면 묻지 못하고 잃는다(재생 루프가 내려가기를 기다리는 동안 — 예전엔 칩 · 키 · 판정 줄로 고를 수 있어 상태바에
        // '검수를 저장하지 못한 채 영상을 내렸습니다'만 남았다 — 2026-12-20 여섯째 리뷰 39번, Test-FileDetectFault 9g). UI 스레드 전용
        private bool _leavingSource;

        // 지금 소스를 모두 내린다: 재생·HUD 루프 정지, 캡처 해제, HUD 오버레이 닫기.
        // 예전엔 HUD 에서 [정지] 없이 파일·카메라로 바꾸면 오버레이를 안 닫아 마지막 박스가 바탕화면에 남았다
        private async Task TearDownSourceAsync()
        {
            BeginLeavingSource();
            try
            {
                await StopPlaybackAsync();
                DisposeCapture();
                CloseOverlay();
                ClearRoi();   // 구역은 열려 있던 영상의 것
                ClearReview();   // 검수도 (이미 <영상>.label.json 에 있다)
                ClearZoneEvents();   // 이벤트 로그도 (남기려면 [CSV 저장])
                ShowSceneBadge(SceneBadgeKind.None);
                // 내린 소스의 실패 알림 깃발도 — '분석 중단'이 남으면 다음 소스(HUD·카메라)를 재개할 때 상태바가 내린 파일의 문구로 덮이고 툴팁이 지워졌다
                // (2026-12-12 리뷰, Test-FileDetectFault 6)
                _analysisStopped = false;
                _frameFailNote = null;
                // 내린 소스의 마지막 화면·박스·상태 칸도 — 새 소스가 첫 프레임을 못 내면(프레임 없는 파일) 앞 영상의 화면이 새 영상인 것처럼 남았다
                // (2026-12-12 GPT-6.3 Astra 리뷰 P2 — Test-VfrPlayback '프레임 없는 파일')
                MainImage.Source = null;
                FrameBoxes.Clear();
                Txt_Resolution.Text = "";
                Txt_InferenceFps.Text = "";
                Txt_DetectionCount.Text = "";
            }
            finally
            {
                _leavingSource = false;
                UpdateRoiUi();   // 다음 소스가 세워지면 그쪽이 다시 맞춘다 (모드가 None 이면 편집은 꺼진 채)
            }
        }

        // 소스를 내리기 시작한다 — 판정 줄을 닫고 편집 · 놓친 사고 표시를 끈다(UpdateRoiUi → UpdateReviewUi 가 표시 모드를 그만둔다). TearDownSourceAsync · OnClosed
        private void BeginLeavingSource()
        {
            _leavingSource = true;
            HideReviewStrip();
            UpdateRoiUi();
        }

        // 저장이 실패한 채(구역 · 검수) 영상을 내리며 다시 써도 실패했다 — 고친 것은 잃었다. 그 사유를 다음 소스의 첫 상태 문구에 붙인다 (한 번만 — 꺼내면 비운다).
        // 소스를 내리는 길은 모두 ConfirmLeaveUnsaved 가 먼저 묻고 오므로 보통은 여기까지 오지 않는다 — 묻지 않고 내리는 길이 생겨도 잃은 것을 알리는 안전망:
        // 파일은 열기(MainWindow.File.cs) · 정지·열기 실패는 ResetToIdle · 카메라는 시작 문구. HUD 는 루프가 상태를 계속 고쳐 써서 꺼내지 않고 HUD 를 내릴 때까지 붙여 둔다 (UpdateHudStatus)
        private string? _dropNote;

        private void AddDropNote(string note)
        {
            _dropNote = _dropNote == null ? note : $"{_dropNote} · {note}";
            Txt_Status.Text = _dropNote;
        }

        private string? TakeDropNote()
        {
            string? n = _dropNote;
            _dropNote = null;
            return n;
        }

        private string WithDropNote(string status) => TakeDropNote() is { } dropped ? $"{status} · {dropped}" : status;

        // 구역 · 검수 저장이 실패한 채 소스를 내리거나 창을 닫으려 한다 — 한 번 더 써 보고, 그래도 실패하면 묻는다 (UnsavedDialog —
        // 2026-12-13 시안 '저장하지 못한 채 닫기 · 영상 바꾸기' 안 1, 사용자 선택. 예전엔 내릴 때 한 번 더 써 보고 실패하면 다음 소스의 상태 문구에만 남기고 잃었고,
        // 창을 닫을 땐 알릴 곳도 없었다). true = 이어 간다(써졌거나 사용자가 버리기로 했다) · false = 멈춘다([취소]).
        // 소스를 내리는 길(파일 열기 · 카메라 · 화면 HUD · 정지 · 창 닫기)은 모두 내리기 전에 이것을 부른다 — 길을 더할 땐 여기도
        private bool ConfirmLeaveUnsaved(string whenText, string discardLabel)
        {
            if (_roiSaveError == null && _reviewSaveError == null) return true;
            var saves = RetryUnsaved();
            if (saves.AllSaved) return true;   // 잠깐 잠겼던 것 — 묻지 않고 이어 간다
            string video = _filePath != null ? System.IO.Path.GetFileName(_filePath) : "영상";
            var dlg = new UnsavedDialog($"{video} 옆에 쓰지 못했습니다. 이대로 {whenText} 화면에서 고친 것은 사라집니다.", discardLabel, saves, RetryUnsaved) { Owner = this };
            if (dlg.ShowDialog() != true) return false;
            if (dlg.Discarded)
            {
                // 버리기로 했다 — 내릴 때(ClearRoi · ClearReview · OnClosed) 다시 쓰지도, 잃었다고 알리지도 않는다
                _roiSaveError = null;
                _reviewSaveError = null;
            }
            return true;
        }

        // 실패한 채 남은 저장을 한 번 더 — 묻는 창의 [다시 저장]도 이것. 화면 표시(구역 개수 칸 · 검수 칩의 ⚠)도 결과에 맞춘다 ([취소]하고 남을 때 어긋나지 않게)
        private UnsavedSaves RetryUnsaved()
        {
            string? roiWhy = FlushRoi();
            string? reviewWhy = FlushReview();
            RefreshRoiList();
            AfterReviewSave();
            int zones = ZoneLayer.Model.Zones.Count;
            return new UnsavedSaves(
                roiWhy, roiWhy == null ? null : zones > 0 ? $"화면의 구역 {zones}개" : "구역을 모두 지움 (파일이 그대로 남아 있음)", _roiPath,
                reviewWhy, reviewWhy == null ? null : UnsavedReviewText(), _review?.FilePath);
        }

        private string UnsavedReviewText()
        {
            if (_review == null) return "";
            int n = _review.Marks.Count, k = _review.Marks.Count(m => m.Unsaved);
            string text = k > 0 ? $"고른 것 {n}건 — 그중 {k}건은 아직 파일에 없음" : $"고른 것 {n}건";
            return _review.Done ? $"{text} · 검수 끝" : text;
        }

        // 소스 없음 상태로. 정지뿐 아니라 새 소스를 못 열었을 때도 쓴다 — 예전엔 이전 루프를 이미 내린 뒤 열기에 실패하면
        // _mode·버튼이 옛 모드로 남아, 재생을 눌러도 아무 일이 없거나 HUD 처럼 보였다
        private void ResetToIdle(string status)
        {
            _mode = SourceMode.None;
            _durationMs = 0;
            _smoothedFps = 0;
            _loadGeneration++;
            MainImage.Source = null;
            FrameBoxes.Clear();
            ClearRoi();   // 열기에 실패한 경우(구역을 읽은 뒤 실패)에도 구역이 남지 않게
            ClearReview();
            ClearZoneEvents();
            ShowSceneBadge(SceneBadgeKind.None);
            PlaceholderText.Text = "파일을 열거나 카메라를 시작하세요";

            ApplyModeToUi();
            Txt_Status.Text = WithDropNote(status);   // 구역·검수를 저장하지 못한 채 내렸으면 그 사유도 (ClearRoi · ClearReview)
            Txt_Resolution.Text = "";
            Txt_InferenceFps.Text = "";
            Txt_DetectionCount.Text = "";
        }

        // 지금 그려진 범례(클래스별 검출 수 "CAR 7 · TRUCK 1")를 검출 수 칸의 UIA ItemStatus 로 내보낸다 — 범례는 BoxLayer 가 그린
        // 그림이라 UIA 로 안 보인다. 앱 안 영상(FrameBoxes)과 HUD 오버레이 중 지금 그리는 쪽이 알린다. UI 테스트가 '검출 N'(HUD 는
        // 진단 값의 오버레이 박스 수)과 합을 맞춰 본다. 그리지 않는 속성이라 HUD 캡처에 새 화면을 만들지 않는다
        private void ShowClassCounts(string legendText) => AutomationProperties.SetItemStatus(Txt_DetectionCount, legendText);

        // 라벨에 붙은 추적 번호("#12 정지 · #15")도 같은 식으로 UIA ItemType 에 내보낸다 — 번호는 라벨 글자라 UIA 로 안 보인다.
        // UI 테스트가 박스마다 번호가 붙었는지·프레임이 넘어가도 이어지는지·멈춘 물체가 '정지'로 나오는지 본다
        private void ShowTrackMarks(string trackText) => AutomationProperties.SetItemType(Txt_DetectionCount, trackText);

        // ---------- 정지 ----------
        private async void Btn_Stop_Click(object sender, RoutedEventArgs e)
        {
            if (_switchingMode) return;
            _switchingMode = true;
            try
            {
                if (!ConfirmLeaveUnsaved("정지하면", "저장하지 않고 정지")) return;   // 구역 · 검수 저장이 실패한 채면 묻는다
                await TearDownSourceAsync();
                if (_closing) return;   // 내리는 사이 창을 닫았다 — 정리는 OnClosed 가 한다
                ResetToIdle("정지됨");
            }
            finally { _switchingMode = false; }
        }

        // ---------- 재생/일시정지 버튼 ----------
        private void Btn_PlayPause_Click(object sender, RoutedEventArgs e)
        {
            // 화면 HUD 모드는 캡처(카메라)·파일이 없으므로 별도로 허용
            if (_capture == null && _file == null && _mode != SourceMode.Screen) return;

            if (_isPlaying)
            {
                _playSignal.Reset();
                _isPlaying = false;
                // 재생 중 시크를 루프가 아직 꺼내지 않았으면 루프는 옛 위치의 프레임을 들고 멈춘다 — 슬라이더만 새 위치고 화면은 옛 프레임.
                // 멈춘 채 시크와 같이 그 위치 한 장을 보이게 한다 (파일이 아니면 RequestStepFrame 이 거른다)
                if (SeekPending) RequestStepFrame();
                Btn_PlayPause.Content = "재생";
                _overlay?.ClearBoxes();   // 멈춘 박스가 화면에 남지 않도록
                if (_mode == SourceMode.File && !_isUserDraggingSlider) UpdateTimeText(PausedTimeMs());   // 멈췄다 — 0.1초까지 (UpdateTimeText · 길이를 모르는 동안은 보이는 프레임의 시각)
            }
            else
            {
                // HUD: 정지 화면이면 새 프레임이 오지 않으므로, 마지막 화면으로 박스를 다시 그리게 한다
                if (_mode == SourceMode.Screen) Interlocked.Exchange(ref _hudForceRefresh, 1);
                // 끝까지 재생한 파일: 그대로 두면 EOF 를 한 번 더 읽고 곧바로 다시 멈춘다 → 처음부터
                if (_mode == SourceMode.File && _atEof)
                {
                    SeekToMs(0);
                    Txt_Status.Text = "처음부터 다시 재생";   // "재생 완료"가 남아 있지 않도록
                }
                // 검출이 계속 실패해 멈췄던 것(OnAnalysisStopped)을 다시 재생 — 알림을 거둔다. 또 실패하면 루프가 다시 멈추고 알린다
                if (_analysisStopped)
                {
                    _analysisStopped = false;
                    Txt_Status.Text = _mode == SourceMode.File ? $"파일: {System.IO.Path.GetFileName(_filePath)}" : _statusBeforeAnalysisStop;
                }
                if (!_replayActive) ClearReplayNote();   // 다시 보기가 끝나 멈췄던 것을 이어 재생 — 그 알림을 거둔다 (다시 보는 중의 일시정지·재개면 둔다)
                _playSignal.Set();
                _isPlaying = true;
                Btn_PlayPause.Content = "일시정지";
            }
            UpdateRoiUi();   // 구역 편집은 멈춘 파일에서만
        }

        // ---------- 모드에 따른 UI 상태 ----------
        private void ApplyModeToUi()
        {
            bool file = _mode == SourceMode.File;
            bool camera = _mode == SourceMode.Camera;
            bool screen = _mode == SourceMode.Screen;
            bool active = file || camera || screen;

            // 화면 HUD 는 앱 안에 영상을 그리지 않으므로 안내문을 계속 보여준다
            PlaceholderText.Visibility = (active && !screen) ? Visibility.Collapsed : Visibility.Visible;

            // 지금 소스 버튼을 켜 두고, 상태바 점은 소스가 있으면 초록 (색은 App.xaml)
            Ui.SetIsActive(Btn_LoadVideo, file);
            Ui.SetIsActive(Btn_StartCamera, camera);
            Ui.SetIsActive(Btn_Screen, screen);
            StatusDot.SetResourceReference(TextBlock.ForegroundProperty, active ? "OkBrush" : "MutedTextBrush");
            // 상태바 FPS 칸 폭: HUD 는 그 자리에 '대기 (화면 변화 없음)'·'캡처 끊김 …' 문구가 숫자와 번갈아 떠서 문구 폭, 파일·카메라는 숫자 폭으로 고정한다 —
            // 값이 바뀌어도 해상도·NPU 진행 글자가 안 밀리게. 숫자 폭으로만 두면 HUD 에서 대기 문구가 뜰 때마다 밀렸고, 문구 폭으로만 두면 평소 FPS 앞이 비었다
            Txt_InferenceFps.SetResourceReference(MinWidthProperty, screen ? "StatusFpsHudWidth" : "StatusFpsWidth");

            // SAHI 분석 중(_sahiBusy)엔 재생·SAHI 버튼과 슬라이더를 끈다 — 분석이 끝나면 SAHI 가 이 함수로 되돌린다
            Btn_PlayPause.IsEnabled = active && !_sahiBusy;
            Btn_Stop.IsEnabled = active;
            Btn_Sahi.IsEnabled = (file || camera) && !_sahiBusy;   // SAHI 는 표시 중인 프레임 기준이라 HUD 모드엔 미적용
            // 실제 재생 상태를 따른다 → 어디서 불러도 버튼 글자가 어긋나지 않는다
            // (예전엔 active 일 때만 "일시정지"로 덮어써서, 정지 후에도 "일시정지"가 남았다)
            Btn_PlayPause.Content = _isPlaying ? "일시정지" : "재생";

            // 슬라이더 / 시간 표시: 파일 모드에서만 의미 있음
            VideoSlider.Visibility = (camera || screen) ? Visibility.Hidden : Visibility.Visible;
            VideoSlider.IsEnabled = file && _durationMs > 0 && !_sahiBusy;

            if (camera || screen)
            {
                Txt_Time.Text = screen ? "● HUD" : "● LIVE";
                Txt_Time.SetResourceReference(TextBlock.ForegroundProperty, "DangerBrush");
            }
            else
            {
                Txt_Time.ClearValue(TextBlock.ForegroundProperty);   // 창 글자색으로
                if (!file) Txt_Time.Text = "00:00 / 00:00";
            }

            UpdateRoiUi();   // 구역 편집 가능 여부는 모드·SAHI 중 여부를 따른다
            UpdateEventPanel();   // 이벤트 로그 패널은 영상(파일)일 때만
        }

        // ---------- 제목 표시줄 ----------
        // 제목 표시줄과 창 테두리를 앱 색(App.xaml 의 BaseColor·WindowEdgeColor·TextColor)에 맞춘다 — 기본은 흰 제목 표시줄이라 어두운 창과 어긋났다.
        // 다크 모드는 Windows 10 20H1+, 색 지정은 Windows 11 부터 — 지원하지 않는 OS 에선 실패를 무시한다 (기본 모양 그대로)
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyTitleBarTheme(this, "BaseColor");
        }

        // 대화상자(UnsavedDialog)도 같은 모양으로 — 제목 표시줄 색만 그 창의 바탕색 키를 준다
        internal static void ApplyTitleBarTheme(Window w, string captionColorKey)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            int dark = 1;
            _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            SetDwmColor(w, hwnd, DWMWA_CAPTION_COLOR, captionColorKey);
            SetDwmColor(w, hwnd, DWMWA_BORDER_COLOR, "WindowEdgeColor");
            SetDwmColor(w, hwnd, DWMWA_TEXT_COLOR, "TextColor");
        }

        private static void SetDwmColor(Window w, IntPtr hwnd, int attribute, string colorKey)
        {
            if (w.TryFindResource(colorKey) is not Color c) return;
            int colorRef = c.R | (c.G << 8) | (c.B << 16);   // COLORREF = 0x00BBGGRR
            _ = DwmSetWindowAttribute(hwnd, attribute, ref colorRef, sizeof(int));
        }

        // ---------- 슬라이더 (파일 모드 전용) ----------
        // 썸을 끄는 동안(_isUserDraggingSlider)은 재생 루프가 슬라이더 값을 덮어쓰지 않고, 한 장 보기는 놓을 때 한 번만 한다.
        // 실제 seek 는 ValueChanged 에서 처리.
        // 드래그의 시작·끝은 마우스 이벤트가 아니라 썸의 DragStarted/DragCompleted 로 잡는다. 썸은 놓을 때뿐 아니라 버튼을 누른 채
        // 캡처를 잃어도(Alt+Tab, 다른 창·대화상자가 캡처를 가져감, 슬라이더가 꺼짐 등) 스스로 드래그를 취소하며 DragCompleted(Canceled)
        // 를 올린다. 예전엔 PreviewMouseLeftButtonUp 과 LostMouseCapture(버튼이 떼어졌을 때만)로 끝냈는데, 썸을 잡은 채 Alt+Tab 하면
        // 버튼이 눌린 채 캡처를 잃어 걸러지고 앱 밖에서 놓으면 MouseUp 도 오지 않아 깃발이 남았다 — 재생 중엔 진행 표시가 멈추고,
        // 멈춘 채 시크해도 한 장 보기가 안 나왔다 (이슈 #8).
        // 트랙 클릭은 드래그가 아니다: IsMoveToPointEnabled 면 Slider 가 누른 곳으로 값을 옮기고 그 PreviewMouseLeftButtonDown 을
        // 처리됨으로 표시해(XAML 로 단 Preview 핸들러에도 오지 않는다) 썸이 드래그를 시작하지 않는다 → ValueChanged 가 바로 한 장 보기를 요청한다
        private void VideoSlider_DragStarted(object sender, DragStartedEventArgs e) => _isUserDraggingSlider = true;

        private void VideoSlider_DragCompleted(object sender, DragCompletedEventArgs e) => EndSliderDrag();

        private void EndSliderDrag()
        {
            _isUserDraggingSlider = false;
            // 일시정지 중이면 놓은 위치의 프레임을 한 장 보인다 (끄는 동안은 매번 하지 않는다 — 시크 1회가 100ms 대라 무겁다)
            if (SeekPending) RequestStepFrame();
        }

        // 안전망: 창을 떠나면 끄던 드래그를 끝낸다. 보통은 그 전에 썸이 캡처를 잃고 DragCompleted 로 끝나 있지만, 캡처를 쥔 채
        // 비활성화되면 썸의 드래그도 같이 끝내야 깃발과 어긋나지 않는다(깃발만 내리면 끄는 동안 값마다 한 장 보기를 요청하고 재생 루프가 썸을 되돌린다).
        // CancelDrag 를 바로 부르지 않고 캡처부터 놓는다 — CancelDrag 안의 ReleaseMouseCapture 가 썸의 캡처 잃음 처리에서
        // CancelDrag 를 한 번 더 불러 DragCompleted 가 두 번 온다 (EndSliderDrag 는 두 번 불러도 되지만 군더더기)
        private void Window_Deactivated(object? sender, EventArgs e)
        {
            if (!_isUserDraggingSlider) return;
            // Track 은 전체 이름으로 — 같은 네임스페이스의 추적기 Track(Tracker.cs)이 using 보다 먼저 잡힌다
            var thumb = (VideoSlider.Template?.FindName("PART_Track", VideoSlider) as System.Windows.Controls.Primitives.Track)?.Thumb;
            if (thumb?.IsMouseCaptured == true) thumb.ReleaseMouseCapture();   // → 썸이 CancelDrag → DragCompleted(Canceled) → EndSliderDrag
            else thumb?.CancelDrag();                                           // 캡처 없이 드래그 중이면 바로 취소 (드래그가 아니면 아무 일 없음)
            if (_isUserDraggingSlider) EndSliderDrag();                         // 썸을 못 찾았거나 드래그 끝을 놓쳐 남은 깃발
        }

        private void VideoSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_mode != SourceMode.File) return;

            // 재생 루프가 진행 표시용으로 바꾼 값이면 무시
            if (_isPlaybackUpdatingSlider) return;

            // 사용자 조작(클릭/드래그/키보드) → 즉시 해당 시간대로 이동
            SeekToMs(VideoSlider.Value);
            UpdateTimeText(VideoSlider.Value);
            // 일시정지 중이면 그 위치 프레임을 한 장 보인다 (안 그러면 화면도 SAHI 대상도 옛 프레임에 남는다).
            // 드래그 중이면 놓을 때 한다. 트랙 클릭·키보드·UIA SetValue 는 드래그가 아니라 여기로만 온다
            if (!_isUserDraggingSlider) RequestStepFrame();
        }

        // ---------- 종료 ----------
        // 닫기가 정해지면 앱 종료를 OnClosed 끝으로 미룬다. 기본(OnLastWindowClose)이면 마지막 창이 닫힐 때 WPF 가 종료를 OnClosed 보다 먼저 걸어 두어,
        // 재생 중에 닫으면 OnClosed 가 루프를 기다리는(await) 사이 디스패처가 끝나고 그 뒤 정리(VLM 모델 내리기 · 세션 해제 등)가 하나도 돌지 않은 채
        // 프로세스가 끝났다(2026-12-12 리뷰 — 작은 WPF 재현으로 확인: await 뒤 줄이 찍히지 않는다). 그래서 종료는 OnClosed 의 finally 가 직접 건다
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            // 구역 · 검수 저장이 실패한 채면 한 번 더 써 보고, 그래도 안 되면 묻는다 — [취소]면 닫지 않는다 (종료 방식도 그대로 둔다)
            if (!e.Cancel && !ConfirmLeaveUnsaved("창을 닫으면", "저장하지 않고 닫기")) e.Cancel = true;
            if (e.Cancel) return;
            _closing = true;   // 앞 소스를 내리는(await) 중이던 전환 버튼이 깨어나 닫히는 창에 새 소스를 세우지 않게 (각 버튼 처리)
            if (Application.Current is { } app) app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        // 창을 닫기로 정했다 (UI 스레드만). 소스 전환 버튼은 앞 소스를 내린 뒤(await) 이것을 보고 그만둔다 — 예전엔 내리기를 기다리던 버튼이 창 정리(OnClosed)와 같이 깨어나
        // 닫히는 창에 오버레이·HUD 루프를 세웠고, 그 루프는 OnClosed 가 멈추지 못했다(정리가 기다린 것은 옛 루프 — 2026-12-19 셋째 리뷰 High 1)
        private bool _closing;

        protected override async void OnClosed(EventArgs e)
        {
            int exitCode = 0;
            _loadGeneration++;   // 아직 도는 길이 분석 · 정밀 분석 등이 닫힌 창에 결과를 쓰지 않게 (소스를 바꿀 때와 같다)
            try
            {
                FlushReview();   // 검수 저장이 실패한 채면 닫기 전에 한 번 더 쓴다 — OnClosing 이 묻고 왔으니 보통은 할 일이 없다 (묻지 않고 닫히는 길의 마지막 시도)
                BeginLeavingSource();   // TearDownSourceAsync 와 같다 — 닫는 동안 고친 것은 저장 실패를 물을 곳이 없다
                await StopPlaybackAsync();
                DisposeCapture();
                CloseOverlay();
                FlushRoi();              // 구역도 (FlushReview 와 같은 마지막 시도 — 뷰 목록도 함께 쓰니 등록부를 놓기 전에, 루프가 멈춘 뒤에)
                DisposeViewRegistry();   // 뷰 등록부의 OpenCV 자원 (TearDownSourceAsync 는 ClearRoi 에서 — 정리 단계는 둘 다에)
                ShutdownVlm();          // VLM 작업을 끝내고 올린 모델을 내린다 (MainWindow.Vlm.cs — 루프가 멈춘 뒤라 새 일은 없다)
                _deviceTimer?.Stop();   // NPU 준비 경과 표시 (MainWindow.Npu.cs)

                // SAHI 는 Task.Run 에서 돌고 위 StopPlaybackAsync 가 기다려 주지 않는다. 분석 중에 창을 닫으면
                // 추론 도중 세션이 해제될 수 있으므로, 추론과 같은 락을 잡아 진행 중인 추론이 끝난 뒤 해제한다
                // (다음 타일은 _yolo 가 null 이라 예외 → Btn_Sahi_Click 의 catch 가 받는다)
                lock (_yoloLock)
                {
                    _yolo?.Dispose();
                    _yolo = null;
                    _inferenceClosed = true;   // 아직 도는 NPU 준비가 끝나도 _yolo 를 되살리지 않는다 (MainWindow.Npu.cs)
                    _letterbox.Dispose();      // 늦게 온 검출은 _yolo 가 null 이라 레터박스 버퍼에 닿기 전에 예외로 끝난다 (YoloLetterbox.Detect)
                }

                _playSignal.Dispose();

                base.OnClosed(e);
#if DEBUG
                exitCode = TestFaults.ClosedExitCode();   // 시험용: 정리가 끝까지 돌았으면 77 (DETECTVIEW_TEST_FAULTS=close-log — Test-FileDetectFault 7)
#endif
            }
            finally
            {
                // 정리가 중간에 던져도 앱은 끝낸다 (OnClosing 이 자동 종료를 껐다)
                Application.Current?.Shutdown(exitCode);
            }
        }
    }
}

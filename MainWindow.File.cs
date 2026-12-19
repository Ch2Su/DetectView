using Microsoft.Win32;
using OpenCvSharp;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace DetectView
{
    /// <summary>
    /// 동영상 파일 열기. 화면녹화 webm 처럼 메타데이터(FPS·프레임 수)가 거짓인 VFR 파일은
    /// 재생부터 시작하고 길이는 백그라운드에서 확정한다.
    /// </summary>
    public partial class MainWindow
    {
        private async void Btn_LoadVideo_Click(object sender, RoutedEventArgs e)
        {
            if (_switchingMode) return;   // 다른 모드 전환이 진행 중 (MainWindow.xaml.cs)
            if (_yolo == null)
            {
                MessageBox.Show("YOLO 모델이 준비되지 않았습니다.");
                return;
            }

            var dlg = new OpenFileDialog
            {
                Filter = "Video files (*.mp4;*.avi;*.mkv;*.webm)|*.mp4;*.avi;*.mkv;*.webm|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;   // 취소면 전환 표시를 남기지 않도록 대화상자 뒤에서 잠근다

            _switchingMode = true;
            try
            {
                if (!ConfirmLeaveUnsaved("다른 영상을 열면", "저장하지 않고 열기")) return;   // 구역 · 검수 저장이 실패한 채면 묻는다 (MainWindow.xaml.cs)
                await TearDownSourceAsync();
                if (_closing) return;   // 내리는 사이 창을 닫았다 — 새 소스를 세우지 않는다 (MainWindow.xaml.cs OnClosing)
                OpenVideoFile(dlg.FileName);
            }
            finally { _switchingMode = false; }
        }

        // 이전 소스는 이미 내렸다. 못 열면 소스 없음 상태로 둔다 (옛 모드가 남지 않게)
        private void OpenVideoFile(string path)
        {
            try
            {
                // 파일 읽기(열기 · 메타데이터 판정 · 시크 · 프레임 시각)는 VideoFileReader 가 맡는다 — 메타데이터를 못 믿는 파일을 어떻게 다루는지는 그쪽 생성자 주석
                var file = VideoFileReader.Open(path);
                if (file == null)
                {
                    ResetToIdle("영상을 열 수 없습니다");
                    MessageBox.Show("영상을 열 수 없습니다.");
                    return;
                }

                _file = file;
                _mode = SourceMode.File;
                _filePath = path;
                // 안전망: 드래그 끝을 어떤 이유로 놓쳐 '끄는 중' 표시가 남았어도 다음 파일까지 끌고 가지 않는다
                // (남으면 재생 중 진행 표시가 멈추고 멈춘 채 시크해도 한 장 보기가 안 나온다 — MainWindow.xaml.cs 슬라이더 절)
                _isUserDraggingSlider = false;
                int gen = ++_loadGeneration;

                string fileName = path;
                string shortName = System.IO.Path.GetFileName(fileName);

                if (file.MetaReliable)
                {
                    // mp4 등: 분석 불필요, 즉시 재생
                    _durationMs = file.MetaDurationMs;

                    VideoSlider.Maximum = _durationMs > 0 ? _durationMs : 1;
                    VideoSlider.Value = 0;
                    ApplyModeToUi();
                    Txt_Status.Text = $"파일: {shortName}";
                }
                else
                {
                    // 의심스러운 메타데이터(화면녹화 fps=1000 등): 재생은 즉시 시작하고
                    // 길이/슬라이더는 백그라운드 분석 완료 후 활성화 (대기 시간 제거)
                    _durationMs = 0;

                    VideoSlider.Maximum = 1;
                    VideoSlider.Value = 0;
                    ApplyModeToUi();      // _durationMs==0 → 슬라이더 비활성
                    Txt_Status.Text = AnalyzingStatus(shortName);

                    _ = AnalyzeAsync(fileName, file.MetaFps, file.MetaFrameCount, gen);
                }

                // 이전 파일의 시크 요청, 위의 슬라이더 초기화(Value=0)가 남긴 요청을 버린다
                _pendingSeekMs = double.NaN;
                _replayPending = null;   // 이전 파일에서 누른 다시 보기 (MainWindow.Replay.cs)
                _replayActive = false;
                _replayNote = null;
                _atEof = false;
                _analysisStopped = false;
                _frameFailNote = null;
                _endFailNote = null;

                // 영상 옆 구역 파일(<영상>.roi.json)을 읽는다 (재생 시작 전에 — 시작하면 편집이 꺼진다). 못 읽으면 사유를 상태바에
                string? roiWarning = LoadRoi(path, file.FrameWidth, file.FrameHeight);
                // 영상 옆 검수 파일(<영상>.label.json — MainWindow.Review.cs)도. 못 읽으면 사유를 (구역 사유가 있으면 이어서)
                string? reviewWarning = LoadReview(path);
                // 앞 영상의 구역·검수를 저장하지 못한 채 내렸으면 그 사유가 먼저 (TearDownSourceAsync 의 ClearRoi · ClearReview — MainWindow.xaml.cs AddDropNote)
                string? dropped = TakeDropNote();
                if (dropped != null || roiWarning != null || reviewWarning != null)
                    Txt_Status.Text = string.Join(" · ", new[] { dropped, roiWarning, reviewWarning }.Where(s => s != null));

                StartPlayback();
            }
            catch (Exception ex)
            {
                DisposeCapture();
                ResetToIdle("영상 로드 실패");
                MessageBox.Show($"영상 로드 실패:\n{ex.Message}");
            }
        }

        // 의심스러운 메타데이터(fps=1000 등) 파일을 백그라운드로 분석해 길이/슬라이더를 확정.
        //  - 프레임 seek가 일관적이면(mp4 변환본 등) 메타데이터를 그대로 사용 → 느린 스캔 생략
        //  - 일관적이지 않으면(화면녹화 webm) grab-scan으로 실제 프레임 수/길이 측정
        private async Task AnalyzeAsync(string path, double fps, double frameCount, int gen)
        {
            bool consistent = await Task.Run(() => VideoFileReader.ProbeSeekConsistent(path, fps, frameCount));
            if (gen != _loadGeneration || _mode != SourceMode.File) return;

            string shortName = System.IO.Path.GetFileName(path);
            double durationMs;

            if (consistent)
            {
                // 메타데이터 신뢰 가능 → 스캔 불필요 (빠름)
                durationMs = frameCount / fps * 1000.0;
            }
            else
            {
                // 메타데이터 불일치 → 실제 프레임 수/길이 측정 (느릴 수 있음). 그새 다른 소스로 바꾸면 중간에 멈춘다
                // (예전엔 끝까지 훑은 뒤에야 결과를 버려, 긴 파일이면 수 초~15초 동안 파일·디스크를 붙잡았다)
                var (f, d) = await Task.Run(() => VideoFileReader.ScanFrames(path, () => gen != Volatile.Read(ref _loadGeneration)));
                if (gen != _loadGeneration || _mode != SourceMode.File) return;
                if (f <= 0 || d <= 0)
                {
                    SetStatusAfterAnalysis(shortName, $"파일: {shortName} (길이 분석 실패, 재생만 가능)");
                    return;
                }
                durationMs = d;
            }

            // 이 경로의 파일은 열 때부터 grab 으로 시크하고 위치는 PosMsec 이라(VideoFileReader) 여기서 구한 것은 슬라이더 길이에만 쓰인다 —
            // 탐침이 우연히 통과한 fps=1000 녹화도 frameCount/fps 가 컨테이너 길이라 맞다
#if DEBUG
            await TestFaults.ScanLateAsync(() => _isPlaying);   // 시험용: 길이 분석이 재생을 멈춘 뒤에 끝나는 긴 녹화처럼 (DETECTVIEW_TEST_FAULTS=scan-late)
            if (gen != _loadGeneration || _mode != SourceMode.File) return;
#endif
            _durationMs = durationMs;

            SetSliderMaximum(_durationMs);
            ApplyModeToUi();   // 슬라이더를 켠다 (SAHI 분석 중이면 끝날 때까지 꺼 둔다 — 직접 켜면 분석 중에 살아났다)
            SetStatusAfterAnalysis(shortName, $"파일: {shortName}");
        }

        // [UI] 메타데이터를 믿고 연 파일이 재생 중 VFR 로 드러났다(재생 루프가 프레임의 PTS 와 번호로 센 시각이 어긋나는 걸 봤다 — 루프는 이미 위치를 PTS 로,
        // 시크를 grab 으로 바꿨다). 길이만 실측으로 다시 잰다 — frameCount/fps 는 실제 길이가 아닐 수 있다(OpenCV 의 fps 가 평균이 아니면 짧거나 길다).
        // 재는 동안 슬라이더는 옛 길이로 쓸 수 있고, 그새 다른 소스로 바꾸면 중간에 멈춘다 (2026-11-28 ChatGPT 리뷰 5번)
        private async Task OnVfrDetectedAsync(int gen)
        {
            if (gen != _loadGeneration || _mode != SourceMode.File || _filePath == null) return;
            string path = _filePath;
            string shortName = System.IO.Path.GetFileName(path);
            if (Txt_Status.Text == $"파일: {shortName}") Txt_Status.Text = AnalyzingStatus(shortName);
#if DEBUG
            await TestFaults.VfrScanLateAsync(() => _atEof);   // 시험용: 재는 동안 파일 끝에 닿는 긴 파일처럼 (DETECTVIEW_TEST_FAULTS=vfr-scan-late)
            await TestFaults.StepReadScanAsync();              // 시험용: 멈춘 채 옮긴 한 장을 읽는 사이에 길이가 바뀌게 (DETECTVIEW_TEST_FAULTS=step-read-late)
            if (gen != _loadGeneration || _mode != SourceMode.File) return;
#endif
            var (f, d) = await Task.Run(() => VideoFileReader.ScanFrames(path, () => gen != Volatile.Read(ref _loadGeneration)));
            if (gen != _loadGeneration || _mode != SourceMode.File) return;
            if (f > 0 && d > 0)
            {
                _durationMs = d;
                SetSliderMaximum(_durationMs);
                ApplyModeToUi();
            }
            SetStatusAfterAnalysis(shortName, $"파일: {shortName}");
        }

        // [UI] 길이 분석이 잰 길이로 슬라이더 최댓값을 바꾼다. 최댓값이 줄어 값이 넘치면 WPF 가 값도 따라 줄여 ValueChanged 를 낸다 — 사용자가 옮긴 것이 아니라
        // 코드가 바꾼 값이라 _isPlaybackUpdatingSlider 로 감싼다(CLAUDE.md '파일 재생 · 시크'). 예전엔 VFR 로 드러난 긴 파일을 다시 재는 사이 끝에 닿으면
        // 그 바뀜을 시크로 받아 '재생 완료'가 풀리고, 재생하면 처음부터가 아니라 그 끝을 다시 읽었다(2026-12-19 셋째 리뷰 — Test-VfrPlayback 결함 vfr-scan-late)
        // 멈춰 있으면 엄지를 보이는 프레임 자리(끝이면 끝)로 옮기고 시각 표시도 고친다(재생 중이면 루프가 다음 프레임에) — 길이를 모르는 동안 슬라이더는 0~1 이라 값이 0·1 에 붙어 있어,
        // 예전엔 멈춘 채 길이 분석이 끝나면 시각이 00:00.0 으로 바뀌고 엄지는 처음에 남았다([정밀 분석] · 다시 보기 끝 · 분석 중단으로 멈춘 화면도 — 2026-12-19 넷째 리뷰 33번)
        // 보일 프레임을 만드는 중이면(_stepping — 시크는 꺼냈다 · 한 장 보기 요청 _stepRequest) 옮기지 않는다: 그 프레임이 나오며 엄지 · 시각을 맞춘다. 멈춘 채 옮긴 한 장을
        // 읽는 사이(VFR 을 멀리 grab 으로 따라가면 수 초) 끝나면, 예전엔 엄지가 보이던 프레임(옮기기 전) 자리로 돌아가 한 장이 나올 때까지 그쪽을 가리켰다 (다섯째 리뷰 '봐 줄 것' ②)
        private void SetSliderMaximum(double max)
        {
            bool paused = !_isPlaying && !_isUserDraggingSlider && !SeekPending && !_stepping && Volatile.Read(ref _stepRequest) == 0;
            _isPlaybackUpdatingSlider = true;
            VideoSlider.Maximum = max;
            if (paused && (_atEof || !double.IsNaN(_shownFrameMs))) VideoSlider.Value = _atEof ? max : Math.Min(_shownFrameMs, max);
            _isPlaybackUpdatingSlider = false;
            if (paused) UpdateTimeText(PausedTimeMs());
        }

        private static string AnalyzingStatus(string shortName) => $"분석 중(재생 가능): {shortName}";

        // 길이 분석이 끝났을 때의 상태 문구 — 분석이 띄운 '분석 중…' 문구일 때만 바꾼다. 그사이 뜬 다른 알림은 그대로 둔다:
        // 예전엔 늘 덮어써서, 메타데이터를 못 믿는 영상(VFR)을 열 때 구역 파일을 읽지 못한 사유(LoadRoi)가 분석이 끝나는 0.1초~수 초 뒤 사라졌다 (2026-11-25 Gemini 리뷰 6-6)
        private void SetStatusAfterAnalysis(string shortName, string text)
        {
            if (Txt_Status.Text == AnalyzingStatus(shortName)) Txt_Status.Text = text;
        }
    }
}

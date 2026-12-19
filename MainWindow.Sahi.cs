using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DetectView
{
    /// <summary>SAHI 정밀 분석 — 현재 프레임 1장을 타일로 나눠 검출 후 병합해 표시 (on-demand).</summary>
    public partial class MainWindow
    {
        // SAHI 정밀 분석용: 가장 최근 표시된 원본 프레임(BGR) 보관 (재생 루프가 버퍼를 맞바꿔 채움)
        private Mat? _lastFrame;
        // 그 프레임의 영상 시각(ms, 파일만 의미 있음). _lastFrameLock 안에서 _lastFrame 과 같이 바꾼다 — SAHI 가 분석한 위치를 상태 문구에 보인다
        private double _lastFramePosMs;
        private readonly Lock _lastFrameLock = new();
        // SAHI 분석 중 (UI 스레드 전용). ApplyModeToUi 가 이걸 보고 재생·SAHI 버튼과 슬라이더를 끈다
        private bool _sahiBusy;

        // 현재 표시 중인 프레임을 타일로 나눠 정밀 검출 (재생은 멈춘 상태에서 1회 실행)
        private async void Btn_Sahi_Click(object sender, RoutedEventArgs e)
        {
            if (_yolo == null || _mode == SourceMode.None || _sahiBusy) return;

            // 재생 중이면 일시정지 (프레임 고정 + _yolo 단독 사용 보장)
            if (_isPlaying)
            {
                _playSignal.Reset();
                _isPlaying = false;
                Btn_PlayPause.Content = "재생";
            }

            // 끝날 때까지 SAHI·재생 버튼과 슬라이더를 끈다 (두 번 눌러 겹치지 않게). 슬라이더를 켜 두면 분석 중 시크한 한 장이
            // 화면에 나온 뒤 옛 프레임의 SAHI 결과가 그 위를 덮었다. 되돌리기는 ApplyModeToUi 한 곳 (finally)
            _sahiBusy = true;
            ApplyModeToUi();
            int gen = _loadGeneration;
            int stops = _analysisStops;
            Mat? snap = null;
            try
            {
                // 방금 시크했거나 재생 루프가 시크한 위치를 읽는 중이면 그 프레임이 화면에 나올 때까지 기다린다 — 안 그러면
                // 슬라이더 위치가 아닌 옛 프레임을 분석한다 (시크가 아직 대기 중이면 여기서 한 장 보기를 요청한다)
                if (SeekPending) RequestStepFrame();
                bool ready = await WaitForStepFrameAsync(gen, 10_000);
                if (gen != _loadGeneration) return;   // 기다리는 사이 정지·다른 소스로 바꿨다
                if (!ready)
                {
                    // 길이 없는 긴 파일을 되감는 중 등 — 엉뚱한 프레임을 분석하느니 알리고 그만둔다
                    Txt_Status.Text = "시크한 위치를 아직 읽는 중 — 잠시 뒤 다시 누르세요";
                    return;
                }

                double posMs;
                stops = _analysisStops;   // 이 뒤에 '분석 중단'이 오면 아래 결과는 버린다 — 그 전에 왔으면 되돌린 자리의 프레임을 분석한다
                lock (_lastFrameLock)
                {
                    if (_lastFrame != null && !_lastFrame.Empty())
                        snap = _lastFrame.Clone();
                    posMs = _lastFramePosMs;
                }
                if (snap == null)
                {
                    MessageBox.Show("분석할 프레임이 없습니다.");
                    return;
                }

                Txt_Status.Text = "정밀 분석(SAHI) 중...";
                var (image, dets, redone) = await Task.Run(() => RunSahi(snap, gen));
                // 분석 중 다른 파일·카메라·HUD 로 바꿨거나 정지했으면 옛 프레임 결과를 덮어쓰지 않는다
                if (gen != _loadGeneration) return;
                // 분석하는 사이 재생 루프가 '분석 중단'으로 실패가 시작된 자리로 되돌렸다(누를 때 루프가 열 번째 실패를 처리 중이었다) — 화면·슬라이더는 이미 그 자리라
                // 옛 프레임의 결과로 덮지 않고 '분석 중단' 알림을 둔다. 예전엔 결과가 뒤에 나와 화면·상태바는 옛 프레임, 슬라이더는 되돌린 자리로 어긋났다
                // (2026-12-19 셋째 리뷰 — Test-FileDetectFault 12)
                if (stops != _analysisStops) return;
                MainImage.Source = image;
                FrameBoxes.Show(dets, image.PixelWidth, image.PixelHeight, "검출 · SAHI");   // 범례 머리에 SAHI 결과임을 (상태바 '(SAHI)'와 같이)
                int count = dets.Count;
                Txt_DetectionCount.Text = $"검출 {count} (SAHI)";
                // 파일이면 분석한 프레임의 위치도 보인다 — 어느 장면을 분석했는지 (UI 테스트도 이걸로 시크한 위치를 분석했는지 본다)
                string again = redone ? " — 분석 중 추론 장치가 바뀌어 다시 분석했습니다" : "";
                Txt_Status.Text = _mode == SourceMode.File
                    ? $"정밀 분석 완료: {count}개 ({FormatTime(posMs, Math.Max(_durationMs, posMs) >= 3_600_000, tenths: true)}){again}"
                    : $"정밀 분석 완료: {count}개{again}";
            }
            catch (OperationCanceledException)
            {
                // 분석 중 다른 소스로 바꿔 타일 루프를 멈췄다 — 새 모드의 상태 문구를 덮지 않는다
            }
            catch (Exception ex)
            {
                // '분석 중단' 알림이 떠 있으면 덮지 않는다(위와 같다). 그사이 소스를 바꿨거나 창을 닫는 중이면(_loadGeneration) 새 모드의 문구도 덮지 않는다 — 취소로 끝난 위 길과 같다 (2026-12-19 다섯째 리뷰 LM5)
                if (stops == _analysisStops && gen == _loadGeneration) Txt_Status.Text = "정밀 분석 실패";
                Debug.WriteLine(ex);
            }
            finally
            {
                snap?.Dispose();
                // 분석 중(await) 사용자가 정지·HUD 등으로 모드를 바꿨을 수 있으므로 현재 모드 기준으로 복원한다.
                // (직접 IsEnabled 를 켜면 HUD 모드에서도 SAHI 버튼이 살아나는 등 어긋난다)
                _sahiBusy = false;
                ApplyModeToUi();
            }
        }

        // 분석하는 사이 추론 장치가 바뀌면 처음부터 다시 하는 횟수 — 그래도 또 바뀌면 마지막 결과를 낸다
        private const int SahiSwapRetries = 2;

        // 전체 프레임 1회 + 모델 입력 크기 타일(겹침 30%) 추론 → 좌표 역변환 → 같은 라벨끼리 합쳐 병합 → 영상과 박스 반환
        // gen 이 바뀌면(정지·다른 소스) 남은 추론을 돌리지 않고 OperationCanceledException — 결과는 어차피 버려진다.
        // redone = 분석하는 사이 추론 장치가 바뀌어(SwapYolo — 고른 장치 · 켠 뒤 TensorRT 로의 자동 전환) 처음부터 다시 했다. 검출은 타일마다 그때의 장치(_yolo)로 하니
        // 그대로 두면 한 결과에 두 장치의 검출이 섞인다 (2026-12-18 리뷰 25번 — Test-NpuSwitch 4b). 분석 내내 _yoloLock 을 쥐지 않는 까닭: 그동안 UI 스레드의
        // 장치 전환(SwapYolo)이 멈춘다(타일 수 × 추론 — NPU 면 1초 넘게). _yolo 를 한 번 받아 두고 쓰지도 않는다(옛 세션은 바꾼 뒤 백그라운드에서 해제된다)
        private (BitmapSource image, List<Det> dets, bool redone) RunSahi(Mat frameBgr, int gen)
        {
            for (int attempt = 0; ; attempt++)
            {
                var merged = DetectSahi(frameBgr, gen, out bool swapped);
                if (swapped && attempt < SahiSwapRetries) continue;
                // 박스는 영상에 그리지 않는다 — 화면에선 재생 때와 같은 BoxLayer 가 그 위에 그린다
                return (MatToBitmapSource(frameBgr), merged, attempt > 0);
            }
        }

        // swapped = 시작할 때와 끝날 때 추론 장치가 다르다(_yoloSwaps)
        private List<Det> DetectSahi(Mat frameBgr, int gen, out bool swapped)
        {
            int w = frameBgr.Width, h = frameBgr.Height;
            // 타일 = 모델 입력 크기 — 타일이 배율 1 로 들어가야 작은 물체를 원래 크기로 보는 SAHI 의 뜻이 산다.
            // 예전엔 640 정사각형으로 박아 뒀다(모델이 640×640 이던 때). 16:9 영상용 640×384 모델(2026-11-06)에 640×640 타일을 넣으면 0.6배로 줄어든다
            int tileW, tileH, swaps;
            object? started;   // 시험용 결함이 '장치가 바뀌었나'를 본다 (아래 Detected)
            lock (_yoloLock) { (tileW, tileH) = YoloLetterbox.InputSize(_yolo!); swaps = _yoloSwaps; started = _yolo; }   // NPU 세션도 같은 크기(짝은 같은 모델을 양자화한 것)
            int detected = 0;
            // 시험용: 검출 한 번 뒤 추론 장치가 바뀔 때까지 기다린다 (DETECTVIEW_TEST_FAULTS=sahi-wait-swap — Debug 만)
            void Detected()
            {
                if (++detected != 1) return;
                TestFaults.SahiDetected(() => { lock (_yoloLock) return !ReferenceEquals(_yolo, started); });
#if DEBUG
                // 시험용: 분석하는 사이 재생 루프가 '분석 중단'(1초 자리로 되돌림)을 알린 것처럼 (DETECTVIEW_TEST_FAULTS=sahi-analysis-stop)
                if (TestFaults.SahiAnalysisStop()) Dispatcher.Invoke(() => OnAnalysisStopped(1000, "시험용 결함: 검출이 계속 실패 (sahi-analysis-stop)"));
#endif
            }
            const double overlap = 0.3;   // 겹침↑ → 객체가 최소 한 타일엔 온전히 들어오도록
            int stepX = Math.Max(1, (int)(tileW * (1 - overlap)));
            int stepY = Math.Max(1, (int)(tileH * (1 - overlap)));

            var all = new List<(Det D, bool Cut)>();
            // 원본 SAHI(perform_standard_pred)처럼 전체 프레임 검출도 함께 넣는다 — 겹침(640 이면 192px, 384 면 116px)보다 큰 물체는 어느 타일에도
            // 온전히 들어오지 않아 타일 검출로는 조각뿐이다. 프레임이 타일 하나 크기 이하면 타일 검출과 같으니 건너뛴다
            if (w > tileW || h > tileH)
            {
                if (gen != Volatile.Read(ref _loadGeneration)) throw new OperationCanceledException();
                foreach (var d in DetectTile(frameBgr, 0, 0)) all.Add((d, false));
                Detected();
            }
            foreach (int oy in Sahi.TileOrigins(h, tileH, stepY))
                foreach (int ox in Sahi.TileOrigins(w, tileW, stepX))
                {
                    if (gen != Volatile.Read(ref _loadGeneration)) throw new OperationCanceledException();
                    int tw = Math.Min(tileW, w - ox);
                    int th = Math.Min(tileH, h - oy);
                    using var roi = new Mat(frameBgr, new OpenCvSharp.Rect(ox, oy, tw, th));
                    // 타일 안쪽 경계에 닿은 박스는 물체가 잘렸을 수 있다 — 병합에서 그런 조각이 낀 묶음만 합친다
                    foreach (var d in DetectTile(roi, ox, oy)) all.Add((d, Sahi.TouchesInnerEdge(d, ox, oy, tw, th, w, h)));
                    Detected();
                }

            // 같은 라벨끼리 IoU(0.45)·IoS(0.6)로 묶고, 타일 경계에 잘린 조각이 낀 묶음만 합집합으로 합친다(나머지는 신뢰도 높은 박스 그대로).
            // 지우기만 하던 때(MergeNms)는 잘린 박스의 신뢰도가 더 높으면 온전한 박스가 지워졌고(test5 44.75초), 원본 SAHI 처럼 모두 합치면(MergeNmm)
            // 타일마다 몇 px 씩 다른 박스가 겹쳐 test4 박스의 40% 가 부풀고 옆 차들이 한 박스로 묶였다
            // (2026-10-30 실측·사용자 결정, experiments/TrackerCheck sahi). 병합은 같은 라벨끼리만이라, 같은 자리 car/truck 같은 중복은
            // 그 뒤 화면 재생과 같은 규칙(DuplicateBoxes)으로 뺀다
            lock (_yoloLock) swapped = _yoloSwaps != swaps;
            return DuplicateBoxes.Remove(Sahi.MergeCutPieces(all, iouThreshold: 0.45, iosThreshold: 0.6));
        }

        private static BitmapSource MatToBitmapSource(Mat bgr)
        {
            using var bgra = new Mat();
            Cv2.CvtColor(bgr, bgra, ColorConversionCodes.BGR2BGRA);
            int stride = (int)bgra.Step();
            int h = bgra.Height;

            var bs = BitmapSource.Create(bgra.Width, h, 96, 96, PixelFormats.Bgra32, null, bgra.Data, h * stride, stride);
            bs.Freeze();
            return bs;
        }
    }
}

using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace DetectView
{
    /// <summary>파일/카메라 공용 재생 루프, 시크, 재생 종료·카메라 유실 처리.</summary>
    public partial class MainWindow
    {
        // .NET 9 의 System.Threading.Lock 사용
        private readonly Lock _captureLock = new();
        private VideoCapture? _capture;   // 카메라
        // 파일 — 열기 · 시크 · 프레임 시각(PTS) · VFR 알아보기는 VideoFileReader 가 맡는다(2026-12-13 이 파일에서 꺼냄). _capture 와 같은 락(_captureLock)으로 지킨다
        private VideoFileReader? _file;

        // 파일 길이(ms) — 슬라이더·시간 표시용 (UI 스레드 전용). 0 = 아직 모름(길이 분석 중) 또는 파일이 아님
        private double _durationMs;
        // 시크 요청 — 목표 위치와 [다시 보기]가 실은 구간(없으면 null)을 한 묶음으로 (참조 교체). null = 요청 없음.
        // 시크 1회가 100ms 이상 걸리므로 UI 스레드는 요청만 기록하고, 재생 루프가 최신 요청 1건만 적용한다.
        // 예전엔 위치(_pendingSeekMs)와 구간(_replayPending)을 따로 넘겨, 루프가 시크를 파일에 건 뒤 구간을 꺼내기 전에 온 새 [다시 보기]의 구간이
        // 옛 시크에 실려 가고 새 시크는 구간 없이 꺼내져 다시 보기를 그만둔 것으로 쳤다 (2026-12-21 일곱째 리뷰 51번 — Test-FileDetectFault 9h, 결함 replay-seek-late)
        private sealed record SeekRequest(double Ms, ReplayRange? Replay);
        private SeekRequest? _pendingSeek;
        private bool _isUserDraggingSlider;
        private bool _isPlaybackUpdatingSlider;
        // 파일 끝까지 재생해 멈춘 상태 (UI 스레드 전용). 이 상태에서 재생을 누르면 처음부터 다시 튼다
        private bool _atEof;
        private string? _filePath;
        // 일시정지 중 시크한 위치를 한 장 보여 달라는 요청 (UI → 재생 루프, Interlocked 1/0). 재생 신호 _playSignal 과 따로 둔다 —
        // 한 장 보인 뒤 루프가 _playSignal.Reset() 을 부르게 짜면, 그사이 눌린 '재생'의 Set() 을 덮어써 재생이 멈춘다
        // (Test-FilePlayback 이 시크 직후 곧바로 재생을 누른다)
        private int _stepRequest;
        // 화면에 보일 프레임을 처리 중 (재생 루프가 쓰고 SAHI 가 읽는다) — SAHI 가 화면에 나오기 전·뒤가 엇갈린 프레임을 분석하거나 결과가 덮이지 않게 끝나길 기다린다.
        // 한 장 보기·시크는 요청을 꺼내기 **전에** 세우고(꺼낸 뒤 세우면 그 틈엔 요청도 처리 중도 없는 것으로 보인다), 재생 중 프레임은 '들고 있기' 문에서
        // 멈췄는지 보기 **전에** 세운다(PlaybackLoop). 루프 맨 위에서 내린다
        private volatile bool _stepping;

        // ---------- 재생 시작/정지 ----------
        private void StartPlayback()
        {
            _cts = new CancellationTokenSource();
            _playSignal.Set();
            _isPlaying = true;
            Btn_PlayPause.Content = "일시정지";
            UpdateRoiUi();

            var token = _cts.Token;
            _playbackTask = Task.Run(() => PlaybackLoop(token), token);
        }

        private async Task StopPlaybackAsync()
        {
#if DEBUG
            await TestFaults.StopLateAsync();   // 시험용: 소스를 내리는 틈을 늘린다 (DETECTVIEW_TEST_FAULTS=stop-late)
#endif
            _cts?.Cancel();
            _playSignal.Set(); // Wait()에서 깨어나 종료 가능하게

            if (_playbackTask != null)
            {
                try { await _playbackTask; }
                catch (OperationCanceledException) { /* 정상 종료 */ }
                catch (Exception ex) { Debug.WriteLine(ex); }
                _playbackTask = null;
            }

            _cts?.Dispose();
            _cts = null;
            _isPlaying = false;
        }

        private void DisposeCapture()
        {
            lock (_captureLock)
            {
                _capture?.Dispose();
                _capture = null;
                _file?.Dispose();
                _file = null;
                // 그 파일로 가려던 시크 요청(다시 보기 구간 포함)도 같이 버린다 — 예전엔 파일을 열 때(OpenVideoFile)만 비워서
                // 시크 직후 카메라·HUD 로 바꾸면 꺼낼 루프가 없는 요청이 다음 파일을 열 때까지 남았다(읽는 곳이 모두 파일 모드를 봐서 해는 없었다).
                // 꺼내는 쪽(ApplyPendingSeek)과 같은 _captureLock 안이라, 내린 파일에 시크를 거는 틈도 없다
                Interlocked.Exchange(ref _pendingSeek, null);
            }
            lock (_lastFrameLock)
            {
                _lastFrame?.Dispose();
                _lastFrame = null;
            }
        }

        // 시크 요청만 기록한다 (실제 시크는 재생 루프의 ApplyPendingSeek).
        // 드래그 중 요청이 여러 번 와도 마지막 값만 남으므로 UI 가 막히지 않는다.
        // replay: [다시 보기]가 이 시크에 싣는 구간. 그 밖의 시크(슬라이더 · 끝 뒤 처음부터 · 분석 중단의 되돌리기)는 요청을 통째로 바꿔 루프가 아직 꺼내지 않은 구간을 걷는다 —
        // 예전엔 [다시 보기] 직후 루프가 그 시크를 꺼내기 전에 다른 곳으로 옮기면 구간이 새 시크에 실려 가, 옮긴 자리에서 '다시 보기 끝'으로 멈추거나 그 자리부터 구간 끝까지
        // 이벤트를 로그에 쌓지 않았다(2026-12-18 리뷰 10번 — Test-FileDetectFault 9). 루프가 이미 꺼낸 구간은 루프가 다음 시크에서 그만두고 알린다
        private void SeekToMs(double ms, ReplayRange? replay = null)
        {
            if (_file == null || _mode != SourceMode.File) return;
            var prev = Interlocked.Exchange(ref _pendingSeek, new SeekRequest(Math.Max(0, ms), replay));
            if (replay == null && prev?.Replay != null) OnReplayCancelled();
            if (_atEof)
            {
                _atEof = false;   // 사용자가 위치를 옮겼으면 재생 시 그 위치부터 튼다
                // '재생 완료'도 되돌린다 — 예전엔 그 위치부터 재생하는 내내 남았다. 끝 알림의 사유(툴팁)는 글자가 바뀌며 비워진다(생성자)
                Txt_Status.Text = $"파일: {System.IO.Path.GetFileName(_filePath)}";
            }
        }

        // 슬라이더가 요청한 시크가 아직 적용되지 않았는지 (재생 루프·UI 어느 쪽에서 읽어도 된다)
        private bool SeekPending => Volatile.Read(ref _pendingSeek) != null;

        // 아직 꺼내지 않은 시크에 [다시 보기]의 구간이 실려 있다 — 루프가 다시 보기를 그만둔 알림을 보내려는데 이것이 참이면 알림은 그 새 다시 보기의 것이라 두고
        // 다음 반복이 그것을 시작한다 (2026-12-19 다섯째 리뷰 MH2)
        private bool ReplayQueued => Volatile.Read(ref _pendingSeek)?.Replay != null;

        // [UI] 아직 꺼내지 않은 시크에서 다시 보기 구간만 걷는다(시크는 그대로) — 걷었으면 참. 꺼내는 쪽(루프)과 겨루니 바꾸기 전 값과 견줘 바꾼다
        private bool DropQueuedReplay()
        {
            while (Volatile.Read(ref _pendingSeek) is { Replay: not null } q)
                if (ReferenceEquals(Interlocked.CompareExchange(ref _pendingSeek, q with { Replay = null }, q), q)) return true;
            return false;
        }

        // [UI] 일시정지 중이면 지금 시크 위치의 프레임을 한 장 디코딩·검출해 보이게 한다 (파일 전용).
        // 예전엔 일시정지 중 시크하면 요청만 쌓이고 화면은 그대로라, 그 상태로 SAHI 를 누르면 슬라이더 위치가 아닌 옛 프레임을 분석했다
        private void RequestStepFrame()
        {
            if (_mode != SourceMode.File || _isPlaying || _file == null) return;
            Interlocked.Exchange(ref _stepRequest, 1);
        }

        // [UI] 한 장 보기·시크로 얻는 프레임이 화면에 나올 때까지 기다린다 (SAHI 가 지금 위치의 프레임을 쓰게).
        // 길이 없는 webm 을 되감거나 VFR 을 멀리 정밀화하면 수 초 걸릴 수 있어 넉넉히 기다리고, 그래도 안 끝나거나 소스가 바뀌면 false.
        // (예전엔 1초 뒤 그냥 넘어가 옛 프레임을 분석했고, 늦게 나온 프레임과 SAHI 결과가 서로 덮었다)
        // 시크 대기도 본다: 재생 중이던 루프는 남은 한 장 보기 요청을 지운 뒤(루프 맨 위) 시크를 꺼낼 때에야 _stepping 을 세워서,
        // 그 사이에 보면 요청도 처리 중도 없는 것으로 보였다. ApplyPendingSeek 는 _stepping 을 세운 뒤 시크를 꺼내므로 SeekPending 을 먼저 읽는다.
        // 파일일 때만 본다 — 시크 요청은 소스를 내릴 때(DisposeCapture) 비우지만, 혹시 남아도 꺼낼 루프가 없는 카메라·HUD 에서 기다리지 않게.
        // 재생 중 '들고 있기' 문을 지난 프레임도 _stepping 으로 기다린다 — 안 그러면 그 프레임이 SAHI 결과 뒤에 나가 결과를 덮었다(2026-12-12)
        private async Task<bool> WaitForStepFrameAsync(int gen, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while ((_mode == SourceMode.File && SeekPending) || Volatile.Read(ref _stepRequest) == 1 || _stepping)
            {
                if (gen != _loadGeneration || sw.ElapsedMilliseconds > timeoutMs) return false;
                await Task.Delay(25);
            }
            return true;
        }

        // [재생 루프, _captureLock 안에서 호출] 대기 중인 시크 요청을 꺼내 파일에 건다 (어떻게 가는지 — 프레임 시크 · grab 따라가기 · 다시 열기 — 는 VideoFileReader.Seek).
        // 시크를 걸었으면 true (재생 시계를 새 위치에 다시 맞춰야 한다)
        private SeekRequest? ApplyPendingSeek(VideoFileReader file)
        {
            if (!SeekPending) return null;
            // 요청을 꺼내기 전에 '보일 프레임을 만드는 중'으로 표시한다. 꺼낸 뒤 세우면 그 틈에 SAHI 가 시크 대기도 처리 중도 없는 것으로 보고
            // 시크 전 프레임을 분석했다. 루프 맨 위에서 다시 내린다 (꺼내는 쪽은 이 루프뿐이라 아래 Exchange 는 null 이 아니다)
            _stepping = true;
            var req = Interlocked.Exchange(ref _pendingSeek, null);
            if (req == null) return null;
            file.Seek(req.Ms);
            // 시험용: 시크를 건 뒤 그 프레임을 보이기 전 틈을 늘린다 — 그사이 새 [다시 보기]가 온다 (DETECTVIEW_TEST_FAULTS=replay-seek-late)
            TestFaults.ReplaySeekLate(req.Replay != null, () => SeekPending);
            return req;
        }

        // [재생 루프] 프레임을 보일 시각까지 기다린다. 취소되면 false.
        // VFR 화면녹화는 한 프레임이 수 초씩 이어질 수 있어, 그동안 들어온 시크·일시정지에 바로 반응하도록
        // 짧게 나눠 기다리고, 그런 요청이 오면 기다림을 끝낸다
        private async Task<bool> WaitUntilDueAsync(double waitMs, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            while (true)
            {
                double left = waitMs - sw.Elapsed.TotalMilliseconds;
                // Task.Delay 는 1ms 미만을 0 으로 잘라 곧바로 끝나므로, 그대로 두면 남은 시간 동안 헛돈다 → 1ms 이내면 그냥 보인다
                if (left < 1) return true;
                if (SeekPending || !_playSignal.IsSet) return true;
                try { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(left, 50)), ct); }
                catch (OperationCanceledException) { return false; }
            }
        }

        private void UpdateTimeText(double posMs)
        {
            // 1시간이 넘는 영상은 시를 붙인다 — mm 은 분 성분(0~59)뿐이라 65분이 "05:00"으로 보였다
            bool hours = Math.Max(_durationMs, posMs) >= 3_600_000;
            // 멈췄으면(일시정지·슬라이더를 놓음·한 장 보기·끝) 0.1초까지 — 로그(00:05.2)와 보고 있는 장면을 견주게. 재생 중엔 초까지만(0.1초가 계속 바뀌면 산만하다)
            // (2026-12-01 시안 '작은 개선' d, 사용자 선택)
            bool tenths = !_isPlaying;
            string curStr = FormatTime(Math.Max(0, posMs), hours, tenths);
            string totStr = _durationMs > 0 ? FormatTime(_durationMs, hours, tenths) : "--:--";
            Txt_Time.Text = $"{curStr} / {totStr}";
        }

        private static string FormatTime(double ms, bool hours, bool tenths = false)
        {
            var t = TimeSpan.FromMilliseconds(ms);
            string s = hours ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : t.ToString(@"mm\:ss");
            return tenths ? $"{s}.{t.Milliseconds / 100}" : s;   // 0.1초는 버림 — 로그 시각(EventListItem.Time)과 같게
        }

        // ---------- 백그라운드 재생 루프 ----------
        private async Task PlaybackLoop(CancellationToken ct)
        {
            bool isCamera = _mode == SourceMode.Camera;
            var sw = new Stopwatch();
            int cameraFailures = 0;
            int inferFails = 0;            // 이어서 실패한 검출(ProcessFrame) 수 — InferFailLimit 에 닿으면 멈추고 알린다
            double inferFailFromMs = 0;    // 그 연속 실패가 시작된 프레임의 영상 시각 (파일)
            // 이번 재생에서 검출 실패로 건너뛴 프레임 (파일) — 끝에 닿으면 '재생 완료' 뒤에 수 · 처음 실패한 시각을 붙인다(사유는 툴팁)
            // (2026-12-18 둘째 리뷰 18번, 사용자 선택 '건너뛴 장 수 모두' — 예전엔 열 번 안쪽으로 이어진 실패는 중간이든 끝이든 알림 없이 '재생 완료'였다).
            // 시크로는 비우지 않고(옮기기 전에 건너뛴 것도 건너뛴 것이다) 파일을 열 때 · 끝을 알린 뒤 처음 읽은 프레임에서 새로 센다 — 끝에 다시 닿으면(멈춘 채 끝을 또 읽음) 같은 수를 다시 알린다.
            // 분석 중단(열 번)의 프레임은 뺀다 — 그 자리로 되돌려 다시 분석한다
            int skippedFrames = 0;
            double skippedFromMs = 0;
            string? skippedWhy = null;     // 마지막 실패의 사유
            bool endReported = false;

            // 재생 시계 (파일 전용): 영상 시각(posMs)이 벽시계와 같은 속도로 흐르도록 "이 프레임이 보일 시각"까지 기다린다.
            // 예전엔 프레임마다 (1/fps − 처리 시간)만큼 기다렸는데, Task.Delay 가 15.6ms 단위로 올림돼 그 오차가
            // 매 프레임 쌓였다 → 30fps mp4 가 0.82배속. 게다가 fps 를 루프 시작 때 한 번만 읽어서, 분석 전 임시값
            // 30fps 로 시작하는 VFR(60fps 녹화 등)은 끝까지 30fps 로 돌아 0.41배속이었다 (2026-09-23 실측).
            // 절대 시각 기준이면 올림 오차는 다음 프레임에서 상쇄되고, VFR 도 실제 타임스탬프대로 재생된다
            var clock = Stopwatch.StartNew();
            double clockOriginMs = 0;
            double mediaOriginMs = double.NaN;   // NaN = 다음 프레임을 "지금" 보이는 것으로 시계를 다시 맞춘다

            // 디코딩 버퍼. 화면에 내보낼 때 _lastFrame(SAHI용)과 맞바꿔 다음 Read 에 재사용한다
            // → 매 프레임 복제(Clone)도, 새 버퍼 할당도 없다
            var frame = new Mat();
            // 멀리 가는 시크(grab 따라가기)를 중간에 멈출 조건 — 새 시크가 왔거나 정지·종료 (VideoFileReader.Read)
            Func<bool> readInterrupted = () => SeekPending || ct.IsCancellationRequested;

            // 검출 뒤의 분석 단계(화면 전환 감지 → 화면 식별·자세 지켜보기 → 추적기 → 구역 이벤트 → 유고 규칙)는 AnalysisPipeline 한곳에 있다 — 실험 도구 TrackerCheck 도 같은 것을 쓴다.
            // 이 루프에서만 부른다(락 없음). 소스를 열 때마다 이 루프가 새로 시작해 번호도 새로 센다. 화면 전환 감지·구역·유고는 파일 전용이다(카메라는 추적기만 —
            // 웹캠은 가까이서 큰 동작만 해도 한 프레임이 크게 바뀌어 번호가 깜빡일 수 있는데 이 PC 에선 실측할 수 없다. PTZ 소스로 확인한 뒤 켠다).
            // 시크하면 앞뒤 화면이 이어지지 않으므로 다음에 표시할 프레임에서 비운다(resetTracker) — 뒤로 가는 시각은 추적기가 저절로 비우지만
            // 앞으로 가는 시크는 안 비운다(정지 트랙을 10초 붙들어, 시크 앞뒤의 다른 물체가 같은 번호를 받을 수 있다). 카메라는 멈췄다 재개해도 비운다
            var views = isCamera ? null : _viewRegistry;
            using var pipeline = new AnalysisPipeline(file: !isCamera, views);
            bool resetTracker = false;
            // 이 파일에서 프레임을 한 장이라도 꺼냈는가 — 처음부터 읽다 곧바로 끝나면(프레임 없는 파일 · 디코딩 못 하는 코덱) '재생 완료'가 아니라 못 읽었다고 알린다
            bool anyFrame = false;

            // 후보 장면 다시 보기 (MainWindow.Replay.cs): replay = 지금 다시 보는 구간, replayArm = 방금 꺼낸 시크에 실려 온 구간(그 프레임을 보일 때 시작한다).
            // 다시 보는 동안의 이벤트는 로그에 넣지 않는다 — 파이프라인에 '조용한 프레임'으로 넘기면 그동안 쌓인 감지 상태의 끝 행까지 걸러 준다
            ReplayRange? replay = null, replayArm = null;
            // 화면에 새 프레임을 내보내지 않고 선언된 유고 후보를 끝낸다 — 멈춘 채 구역을 고쳤을 때(편집은 멈춘 채일 때만 된다)와 시크한 곳에 프레임이 없을 때(파일 끝).
            // 예전엔 다음 프레임이 나올 때에야(재개·다음 시크) 끝내서, 그때까지 화면의 빨간 박스·헤더의 '⚠ 유고 후보 N'·풀리지 않은 로그 행이 남았고 그대로 [CSV 저장]하면
            // 해소 행 없이 저장됐다(2026-11-25 Gemini 리뷰 6-3). 감지기는 이 루프만 쓰므로 여기(루프)서 비우고 표시만 UI 로 보낸다
            async Task EndIncidentsOffFrameAsync(string reason)
            {
                var ends = pipeline.EndIncidentsOffFrame(reason, out bool log);   // log 가 거짓 = 다시 보는 동안 선언된 후보 — 시작 행이 로그에 없으니 끝 행도 넣지 않고 표시만 걷는다
                if (ends.Count == 0) return;
                await Dispatcher.InvokeAsync(() =>
                {
                    if (ct.IsCancellationRequested) return;
                    if (log) AddZoneEvents(ends);
                    ShowIncidentCount(0, 0);
                    // 박스는 그대로, 빨간 강조·라벨의 '유고 후보'만 걷는다. 검출 없이 그려 두던 후보 박스(Det.Held)가 걷혔으면 검출 수 칸도 남은 박스 수로
                    // (그런 박스는 검출한 프레임에만 있다 — 칸이 '검출 N' 꼴일 때다)
                    if (FrameBoxes.ClearIncidents() > 0) Txt_DetectionCount.Text = $"검출 {FrameBoxes.Dets.Count}";
                });
            }
            // 시크에 실려 온 다시 보기 구간(replayArm)을 보이지 못하고 버렸다 — UI 에 그만뒀다고 알린다. 예전엔 grab 시크를 따라가는 사이 다른 곳으로 옮기면(superseded)
            // 구간만 버리고 알리지 않아, 상태바엔 '다시 보기 — … 로그에 쌓지 않음'이 남은 채 평소대로 기록됐고 재생 버튼으로도 걷히지 않았다(2026-12-19 셋째 리뷰를 보다 찾음 —
            // Test-FileDetectFault 9b). 그새 새 [다시 보기]가 구간을 실었으면(시크 요청에 실린 구간 — 루프가 이 디스패치를 기다리니 아직 안 꺼냈다) 알림은 그것의 것이라 두고
            async Task DropReplayArmAsync()
            {
                if (replayArm == null) return;
                replayArm = null;
                await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested && !ReplayQueued) OnReplayCancelled(); });
            }
            // 프레임을 읽어 검출 · 분석 · 표시하는 본 루프 — 정지 · 종료(취소)와 캡처 유실에서만 끝난다. 예상 못 한 예외는 아래에서 받아 멈춘 것으로 되돌린 뒤 다시 들어온다
            async Task RunFramesAsync()
            {
                while (!ct.IsCancellationRequested)
                {
                    // 멈췄다 재개하면 멈춘 동안 흐른 벽시계 시간만큼 늦은 것으로 보여 몰아서 재생하게 되므로 다시 맞춘다
                    if (!_playSignal.IsSet) { mediaOriginMs = double.NaN; if (isCamera) resetTracker = true; }
                    // 일시정지 중엔 50ms 마다 깨어 '한 장 보기' 요청을 본다 (파일). 재생 중이면 남은 요청은 버린다 — 재생이 새 위치를 보인다
                    _stepping = false;
                    bool step = false;
                    try
                    {
                        while (!_playSignal.Wait(50, ct))
                        {
                            if (isCamera) continue;
                            // 멈춘 채 구역을 고쳤다 — 재개를 기다리지 않고 감지기를 비우고 선언된 유고 후보를 끝낸다 (EndIncidentsOffFrameAsync).
                            // 한 장 보기보다 먼저 본다: 같이 와도 해소 사유가 '시크'가 아니라 '구역 변경'으로 남는다
                            if (Interlocked.Exchange(ref _zoneEventsReset, 0) == 1) { pipeline.ResetZoneEvents(); await EndIncidentsOffFrameAsync("구역 변경"); }
                            if (Volatile.Read(ref _stepRequest) == 1)
                            {
                                // 처리 중 표시를 요청을 꺼내기 전에 세운다 — 꺼낸 뒤 세우면 그 틈에 SAHI 가 요청도 처리 중도 없는 것으로 보고
                                // 한 장 보기 전의 프레임을 집었다 (꺼내는 쪽은 이 루프뿐이라 읽은 1 이 그대로 꺼내진다)
                                _stepping = true;
                                Interlocked.Exchange(ref _stepRequest, 0);
                                step = true;
                                break;
                            }
                        }
                    }
                    catch (OperationCanceledException) { break; }
                    if (ct.IsCancellationRequested) break;
                    if (!step) Interlocked.Exchange(ref _stepRequest, 0);

                    sw.Restart();

                    double posMs = 0;
                    bool ended = false;
                    bool captureGone = false;
                    bool seeked = false;   // 이 프레임은 시크로 얻은 것 — 멈췄어도 들고 있지 않고 보인다 (아래)
                    bool vfrFound = false;   // 메타데이터를 믿은 파일이 이 프레임에서 VFR 로 드러났다
                    bool reseek = false;     // 그게 시크 직후라 grab 으로 다시 시크한다
                    bool superseded = false; // grab 정밀화 도중 새 시크·정지가 와서 멈췄다 — 옛 목표로 가던 중간 프레임은 보이지도 검출하지도 않는다
                    ReplayRange? armDropped = null;   // 새 시크를 꺼내며 앞 시크에 실려 온 구간을 덮었다(보이기 전에 다시 옮김 — 분석 중단의 되돌리기 등) — 락 밖에서 알린다

                    // ★ lock 안에서는 await 금지 → 결과만 플래그로 받음
                    lock (_captureLock)
                    {
                        if (isCamera)
                        {
                            if (_capture == null) captureGone = true;
                            else if (!(_capture.Read(frame) && !frame.Empty())) ended = true;
                        }
                        else if (_file is not { } file)
                        {
                            captureGone = true;
                        }
                        else
                        {
                            TestFaults.FileSeek(SeekPending);   // 시험용: 시크를 꺼내기 전에 쉰다 (Debug 빌드 + DETECTVIEW_TEST_FAULTS=file-seek-late 일 때만)
                            TestFaults.HoldFirstRead(anyFrame, () => SeekPending);   // 시험용: 첫 프레임 전에 시크를 기다린다 (DETECTVIEW_TEST_FAULTS=vfr-reseek-late)
                            if (ApplyPendingSeek(file) is { } req)
                            {
                                mediaOriginMs = double.NaN; seeked = true; resetTracker = true;
                                // 연속 검출 실패는 이어 재생한 프레임끼리만 센다 — 옮긴 자리에서 새로 센다(파일 끝도 — 아래 EOF). 예전엔 끝에서 몇 번 실패한 뒤 옮겨 재생하면
                                // 그 수에 이어 세어 열 번을 채우기 전에 멈추고, 첫 실패 위치(옮기기 전 자리)로 되돌아갔다 (2026-12-18 — Test-FileDetectFault 6 라)
                                inferFails = 0;
                                var prevArm = replayArm;
                                replayArm = req.Replay;   // 다시 보기([다시 보기] 버튼)가 실린 시크인가 — 이 프레임을 보일 때 시작한다
                                if (prevArm != null && replayArm == null) armDropped = prevArm;
                            }
                            // 한 장 보기인데 꺼낼 시크가 없으면 앞 반복이 이미 꺼내 보인 시크에 남은 요청이다 (요청은 시크를 걸 때만 한다 —
                            // 루프 맨 위에서 요청을 지운 뒤 시크를 꺼내기 전에 일시정지·SAHI·멈춘 채 시크가 들어오면 남는다).
                            // 그대로 읽으면 시크 위치 다음 프레임으로 한 장 더 나가 멈춘다(VFR 녹화면 수 초 뒤) → 읽지 않고 위로 돌아간다
                            else if (step) continue;

                            // 프레임과 그 영상 시각(PTS — VFR 도 실제 타임스탬프). 시크 직후면 목표까지 따라간 프레임이다
                            TestFaults.StepRead(step);   // 시험용: 한 장 보기의 읽기를 늦춘다 — VFR 을 멀리 따라가는 동안처럼 (DETECTVIEW_TEST_FAULTS=step-read-late)
                            var read = file.Read(frame, readInterrupted);
#if DEBUG
                            // 시험용: 다시 보기의 시크에서 메타데이터를 믿은 파일이 VFR 로 드러난 것처럼 — 선 곳으로 다시 시크한다 (DETECTVIEW_TEST_FAULTS=replay-vfr-reseek)
                            if (replayArm != null && seeked && !read.Ended && TestFaults.ReplayFakeVfr()) read = read with { VfrFound = true, ReseekMs = read.PosMs };
#endif
                            ended = read.Ended;
                            posMs = read.PosMs;
                            superseded = read.Superseded;
#if DEBUG
                            // 시험용: 다시 보기의 시크를 grab 으로 오래 따라가는 파일처럼 — 그사이 옮기면 이 읽기는 '멈춤' (DETECTVIEW_TEST_FAULTS=replay-seek-slow)
                            if (replayArm != null && !read.Ended && TestFaults.ReplaySeekInterrupted(readInterrupted)) superseded = true;
#endif
                            if (read.VfrFound)
                            {
                                // 메타데이터를 믿고 연 파일이 VFR 로 드러났다 — 읽는 쪽은 이미 위치를 PTS 로, 시크를 grab 으로 바꿨다. 길이는 아래에서 다시 잰다(OnVfrDetectedAsync)
                                vfrFound = true;
                                if (!double.IsNaN(read.ReseekMs))
                                {
                                    // 그게 시크 직후다: 프레임 시크가 선 곳은 목표가 아니다 — grab 경로로 목표에 다시 간다 (멈춘 채 시크였으면 한 장 보기도 다시).
                                    // 그새 사용자가 다른 곳으로 옮겼으면 그 시크가 이긴다 — 비어 있을 때만 건다(예전엔 덮어써 사용자가 옮긴 자리가 사라졌다 — 2026-12-19 셋째 리뷰).
                                    // 그땐 옛 목표로 가던 이 프레임을 버리고(superseded) 실려 온 다시 보기도 그만둔다
                                    TestFaults.VfrReseekLate(() => !_playSignal.IsSet);   // 시험용: 이 틈에 일시정지 · [정밀 분석]이 오게 (DETECTVIEW_TEST_FAULTS=vfr-reseek-late)
                                    TestFaults.ReplayVfrReseekLate(() => ReplayQueued);   // 시험용: 이 틈에 새 [다시 보기]가 오게 (replay-vfr-reseek)
                                    // 실려 온 다시 보기는 구간을 다시 거는 시크에 같이 싣는다 — 한 요청이라 그사이 UI 가 '시크가 기다리는데 구간이 없다'로 읽을 틈(다섯째 리뷰 LM6)도,
                                    // 그새 새 [다시 보기]가 놓은 구간을 덮을 틈(여섯째 리뷰 41번 — Test-FileDetectFault 9f)도 없다
                                    if (Interlocked.CompareExchange(ref _pendingSeek, new SeekRequest(read.ReseekMs, replayArm), null) == null)
                                    {
                                        // 멈춰 있으면 한 장 보기도 다시 건다 — 멈춘 채 옮긴 시크(step)만이 아니다: 재생 중 옮긴 시크를 꺼낸 뒤 이 프레임을 읽는 사이 일시정지 · [정밀 분석]이 오면
                                        // 누를 때 시크 대기가 없어 그쪽은 한 장 보기를 걸지 않는다. 예전엔 여기서 step 만 봐서 루프가 시크만 다시 걸어 둔 채 멈춰, 화면은 옮기기 전에 머물고
                                        // [정밀 분석]은 10초 기다리다 그만뒀다 (2026-12-19 다섯째 리뷰 MH3 — Test-VfrPlayback 결함 vfr-reseek-late).
                                        // 재생 신호를 본다(_isPlaying 이 아니라): 멈추는 쪽은 신호를 내린(Reset — 원자 연산) 뒤 시크 대기를 보고, 여기는 시크를 건(CompareExchange) 뒤 신호를 본다 —
                                        // 둘 중 하나는 꼭 상대를 봐서 한 장 보기가 빠지지 않는다(둘 다 걸어도 한 번이다)
                                        if (step || !_playSignal.IsSet) Interlocked.Exchange(ref _stepRequest, 1);
                                        replayArm = null;   // 다시 보기는 다시 거는 시크에 실었다 — 그 시크를 꺼낼 때 다시 꺼낸다
                                        reseek = true;
                                    }
                                    else
                                    {
                                        // 사용자가 옮긴 시크(또는 새 [다시 보기])가 이겼다 — 실려 온 다시 보기는 아래 superseded 가 그만둔다
                                        superseded = true;
                                    }
                                }
                            }
                        }
                    }

                    if (captureGone) break;
                    if (armDropped != null) await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested && !ReplayQueued) OnReplayCancelled(); });
                    if (vfrFound)
                    {
                        vfrFound = false;
                        int vfrGen = Volatile.Read(ref _loadGeneration);
                        _ = Dispatcher.InvokeAsync(() => _ = OnVfrDetectedAsync(vfrGen));
                    }
                    if (reseek) continue;   // 이 프레임은 버리고 다음 반복이 grab 으로 시크한다
                    // 새 시크가 왔다 — 다음 반복이 그것을 꺼낸다(멈춘 채면 그 시크가 건 한 장 보기로). 정지면 루프가 끝난다.
                    // 실려 온 다시 보기(replayArm)는 버린다: 사용자가 그 뒤 다른 곳으로 옮겼다 (다시 누른 다시 보기면 새로 실려 온다)
                    if (superseded) { await DropReplayArmAsync(); continue; }

                    if (ended)
                    {
                        if (isCamera)
                        {
                            // 카메라는 일시적으로 빈 프레임이 올 수 있음 → 잠시 후 재시도
                            if (++cameraFailures > 60)
                            {
                                cameraFailures = 0;
                                // 루프는 유지하고 일시정지 상태로 전환 (복구 가능)
                                await Dispatcher.InvokeAsync(OnCameraLost);
                            }
                            else
                            {
                                try { await Task.Delay(10, ct); }
                                catch (OperationCanceledException) { break; }
                            }
                            continue;
                        }

                        // 파일 EOF: 루프를 끝내지 않고 일시정지 상태로 전환
                        // → 슬라이더로 seek 후 재생 버튼으로 재개 가능.
                        // 시크한 곳에 프레임이 없었으면(끝으로 시크) 화면엔 시크 전 프레임이 남는다 — 추적기·감지기는 다음에 나올 프레임에서 비우되(resetTracker 가 남아 있다)
                        // 선언된 유고 후보는 지금 끝낸다: 예전엔 '재생 완료' 뒤에도 빨간 박스·헤더 표시·열린 로그 행이 남았다 (끝까지 재생해서 닿은 EOF 는 그대로 둔다 — 마지막 프레임의 상태다)
                        if (resetTracker) await EndIncidentsOffFrameAsync("시크");
                        await DropReplayArmAsync();   // 다시 보기의 시크가 선 곳에 프레임이 없었다 — 시작하지 못한 다시 보기다
                        // 다시 보던 중에 끝에 닿았다: 끝으로 옮겨 닿았으면(시크) 다시 보기를 그만둔 것이고, 재생해 닿았으면 구간 끝이 파일 끝과 겹친 것이다 —
                        // 끝 프레임은 영상 길이보다 앞이라 구간 끝(길이로 자른다)에 못 닿는다. 그땐 보통 다시 보기 끝처럼 판정 줄을 띄운다(2026-12-18 둘째 리뷰 20번, 사용자 선택 —
                        // 예전엔 그만둔 것으로 쳐 판정 줄 없이 '재생 완료'였다). 감지 상태는 어느 쪽이든 다음 프레임에서 비운다
                        bool replayAtEnd = false;
                        if (replay != null)
                        {
                            replay = null;
                            if (resetTracker)
                            {
                                // 그새 새 [다시 보기]가 구간을 실었으면(시크 요청에 실린 구간 — 루프가 이 디스패치를 기다리니 아직 안 꺼냈다) 알림은 두고 다음 반복이 그것을 시작한다 —
                                // 예전엔 여기서 그만둔 알림이 새 다시 보기의 알림과 판정 줄 대상(_replayItem)을 지웠다 (2026-12-19 다섯째 리뷰 MH2 — Test-FileDetectFault 9e)
                                TestFaults.ReplayCancelLate(() => ReplayQueued);   // 시험용: 이 틈에 새 [다시 보기]가 오게 (DETECTVIEW_TEST_FAULTS=replay-cancel-late)
                                await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested && !ReplayQueued) OnReplayCancelled(); });
                            }
                            else replayAtEnd = true;
                        }
                        // 이 파일에서 프레임을 한 장도 못 꺼낸 채 끝났으면 '재생 완료'가 아니다 (2026-12-12 GPT-6.3 Astra 리뷰 P2). 끝 뒤 다시 재생(처음으로 시크)해도 같은 알림 —
                        // 시크로 갈리게 하면 두 번째부터 '재생 완료'가 됐다. 열자마자 첫 프레임을 읽기 전에 끝으로 시크한 경우만 이 문구로 잘못 나오는데, 루프가 곧바로 첫 프레임을 읽어 닿기 어렵다
                        inferFails = 0;   // 끝에 닿았다 — 연속 실패는 여기서 끊긴다 (위 시크와 같다)
                        bool endShown = true;
                        if (!anyFrame && !isCamera) await Dispatcher.InvokeAsync(OnNoFrames);
                        else
                        {
                            int skipped = skippedFrames;
                            double skipFrom = skippedFromMs;
                            string? skipWhy = skippedWhy;
                            TestFaults.FileEndLate(() => SeekPending);   // 시험용: 끝 알림을 보내기 전 틈을 늘린다 (DETECTVIEW_TEST_FAULTS=file-end-late)
                            endShown = await Dispatcher.InvokeAsync(() => OnVideoEnded(skipped, skipFrom, skipWhy, replayAtEnd));
                        }
                        // 끝을 읽은 사이 사용자가 옮겼다 — 끝을 알리지 않았으니 그 시크를 꺼내 이어 재생한다(건너뛴 수도 이어 센다 — 끝을 알린 뒤에만 새로)
                        if (!endShown) continue;
                        endReported = true;
                        continue;
                    }
                    cameraFailures = 0;
                    anyFrame = true;
                    if (endReported) { endReported = false; skippedFrames = 0; }   // 끝을 알린 뒤 처음 읽은 프레임 — 건너뛴 수를 새로 센다

                    int width = frame.Width;
                    int height = frame.Height;

                    BitmapSource? resultImage;
                    List<Det> dets;
                    string? detectFailWhy = null;   // 멈춘 채 옮긴 한 장의 검출이 실패했다 — 박스 없이 보이되 나머지(시크 뒤 정리·화면 식별·구역 표시)는 같은 길로 (아래 catch)
                    try
                    {
                        if (!isCamera) TestFaults.FileDetect(posMs, step);   // 시험용 검출 예외 (Debug 빌드 + DETECTVIEW_TEST_FAULTS=file-detect-once · file-detect-fail · file-detect-step 일 때만)
                        if (!isCamera) TestFaults.FileDetectSeek(posMs, seeked, step, () => !_playSignal.IsSet);   // 시험용: 재생 중 옮긴 프레임의 검출이 일시정지 뒤 실패 (file-detect-seek)
                        resultImage = ProcessFrame(frame, out dets);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"프레임 처리 오류: {ex.Message}");
                        if (ct.IsCancellationRequested) break;   // 창을 닫으며 추론 세션을 내린 것 — 실패로 세지 않는다
                        // 한두 프레임은 건너뛰고 다음 프레임을 보인다. 이어서 실패하면(장치 제거·드라이버 오류 등) 멈추고 상태바에 위치·사유를 띄운다 —
                        // 예전엔 디버그 출력만 남기고 표시·기다림 없이 다음 프레임으로 넘어가, 마지막으로 그린 화면이 남은 채 파일 끝까지 내달려
                        // '재생 완료'로 끝났다(2026-11-28 ChatGPT 리뷰 6번). 파일은 실패가 시작된 곳으로 되돌려 둔다 — 다시 재생하면 그 구간부터 분석한다
                        // 옮긴 프레임(seeked)도 건너뛰지 않는다 — 재생 중 옮긴 프레임을 검출하는 사이 일시정지하면 다음 프레임이 안 와서, 건너뛰면 화면 · [정밀 분석]의 대상이
                        // 옮기기 전 프레임에 남고 시각 표시만 새 위치였다(검출이 되면 옮긴 프레임은 들고 있기 문도 지나 늘 보인다 — 실패해도 같게. 2026-12-20 여섯째 리뷰 40번,
                        // Test-FileDetectFault 4b). 재생 중이면 그 한 장을 박스 없이 보이고 이어 간다 — 건너뛴 장으로도 연속 실패로도 세지 않는다(시크에서 새로 센다)
                        if (!step && !seeked)
                        {
                            if (inferFails++ == 0) inferFailFromMs = posMs;
                            if (!isCamera)
                            {
                                if (skippedFrames++ == 0) skippedFromMs = posMs;
                                skippedWhy = ex.Message;
                            }
                            if (inferFails >= InferFailLimit)
                            {
                                int failed = inferFails;
                                inferFails = 0;
                                double at = inferFailFromMs;
                                string why = ex.Message;
                                TestFaults.AnalysisStopLate(() => SeekPending);   // 시험용: 알림을 보내기 전 틈을 늘린다 (DETECTVIEW_TEST_FAULTS=analysis-stop-late)
                                bool stopped = await Dispatcher.InvokeAsync(() => OnAnalysisStopped(at, why));
                                // 멈췄으면 이 열 장은 그 자리로 되돌려 다시 분석한다 — 건너뛴 것이 아니다. 알리기 전에 사용자가 옮겨 멈추지 않았으면 건너뛴 장으로 남는다
                                if (stopped && !isCamera) skippedFrames -= failed;
                                continue;
                            }
                            // 재생 중 프레임은 그대로 건너뛴다 — 곧 다음 프레임이 오고, 한 프레임만 박스 없이 보이면 깜박인다
                            continue;
                        }
                        // 멈춘 채 옮긴 한 장의 실패는 연속 실패 수에 넣지 않는다 — 예전엔 재생 중 실패처럼 세어, 실패하는 자리로 한 장씩 열 번 옮기면 분석을 멈추고
                        // 첫 한 장의 자리로 되돌렸다(사용자가 마지막으로 옮긴 위치가 취소됨 — 2026-12-12 리뷰, Test-FileDetectFault 6). 다시 재생해 실패가 이어지면 그때부터 센다
                        // 멈춘 채 옮긴 한 장은 검출 없이라도 그 위치의 프레임을 보인다 (2026-11-28 GPT-6.2 Astra 리뷰 2번). 예전엔 재생 중처럼 건너뛰어 화면과 [정밀 분석]의 대상(_lastFrame)이
                        // 옮기기 전 프레임에 남고 시각 표시만 새 위치였다 — 멈춰 있으니 다음 프레임도 안 와서 SAHI 가 옛 프레임을 분석했다(첫 프레임 전이면 '분석할 프레임이 없습니다' 창).
                        // 그 한 장도 아래의 같은 길로 내보낸다 — 시크 뒤 정리(유고 '시크' 해소)·화면 식별·구역 표시는 검출과 상관없다. 처음엔 그림만 따로 보내
                        // 영상·시각만 새 위치이고 뷰('V1 · 1개')·구역·'⚠ 유고 후보'·구역 편집은 옮기기 전 화면의 것으로 남아, 다른 화면으로 옮겼으면 그 화면을 보며 그린 구역이
                        // 옛 뷰에 저장될 수 있었다(2026-12-01 리뷰 1번). 검출이 없었으니 추적기·구역 이벤트·유고 판정에는 넣지 않는다(아래 AnalysisInput.Detected — 빈 목록은 '없다'가 아니라 '못 봤다')
                        try { resultImage = FrameBitmap(frame); }
                        catch (Exception ex2) { Debug.WriteLine($"한 장 보기 그림 오류: {ex2.Message}"); continue; }
                        dets = [];
                        detectFailWhy = ex.Message;
                    }
                    if (detectFailWhy == null) inferFails = 0;
                    if (ct.IsCancellationRequested) break;

                    if (detectFailWhy == null)
                    {
                        var procElapsed = sw.Elapsed;
                        double instFps = procElapsed.TotalSeconds > 0 ? 1.0 / procElapsed.TotalSeconds : 0;
                        _smoothedFps = _smoothedFps <= 0 ? instFps : _smoothedFps * 0.85 + instFps * 0.15;
                    }
                    double fpsToShow = _smoothedFps;

                    // 파일은 원본 속도로 재생 (이 프레임이 보일 시각까지 기다렸다 표시), 카메라는 가능한 빠르게(지연 최소화).
                    // 한 장 보기(일시정지 중 시크)는 기다리지도, 들고 있지도 않고 곧바로 보인다
                    if (!isCamera && !step)
                    {
                        double nowMs = clock.Elapsed.TotalMilliseconds;
                        if (double.IsNaN(mediaOriginMs) || posMs < mediaOriginMs)
                        {
                            clockOriginMs = nowMs;
                            mediaOriginMs = posMs;
                        }
                        double waitMs = (posMs - mediaOriginMs) - (nowMs - clockOriginMs);
                        if (waitMs < -250)
                        {
                            // 처리가 영상보다 느려 많이 밀렸다: 따라잡으려 몰아서 재생하지 말고 지금을 새 기준으로 삼는다
                            clockOriginMs = nowMs;
                            mediaOriginMs = posMs;
                        }
                        else if (waitMs > 0 && !await WaitUntilDueAsync(waitMs, ct)) break;

                        // 기다리는 사이(또는 처리 중) 일시정지·SAHI 로 멈췄으면 이 프레임은 아직 화면에 나갈 때가 아니다.
                        // 지금 보이면 멈춘 화면이 다음 프레임(VFR 녹화는 수 초 뒤일 수 있음)으로 넘어가고, SAHI 는 화면에 없던
                        // 프레임을 분석한다 → 재개될 때까지 들고 있다가 보인다 (_lastFrame 도 아직 바꾸지 않았다).
                        // 단 시크로 얻은 프레임은 들고 있지 않는다 — 사용자가 옮긴 위치라 멈췄어도 보여야 하고, SAHI 도 이걸 기다린다
                        // (예전엔 재생 중 시크를 처리하는 사이 멈추면 화면은 시크 전 프레임에 남고 SAHI 는 시크 전 프레임을 분석했다)
                        // 멈췄는지 보기 **전에** '보일 프레임을 만드는 중'(_stepping)을 세운다. SAHI 는 _playSignal 을 내린 **뒤에** _stepping 을 읽으므로
                        // (내리기도 아래 울타리도 전체 울타리) 둘 중 하나는 꼭 상대를 본다 — 루프가 멈춘 것을 보면 들고 있고, SAHI 가 _stepping 을 보면
                        // 이 프레임이 화면에 나온 뒤(루프 맨 위에서 내린 뒤) 분석한다. 예전엔 이 문을 막 지난 프레임이 SAHI 결과보다 늦게 나가 결과를 덮었다
                        // (화면은 다음 프레임 · 검출 수 칸은 번호 붙은 재생 값 — 2026-12-12 Run-All 의 Test-FilePlayback, Test-FileDetectFault 8 이 file-show-late 로 늘 재현)
                        bool dropHeld = false, abort = false;
                        while (!seeked)   // 시크로 얻은 프레임은 ApplyPendingSeek 가 _stepping 을 이미 세웠다
                        {
                            _stepping = true;
                            Interlocked.MemoryBarrier();   // volatile 쓰기 뒤 다른 곳 읽기는 앞당겨질 수 있다 — 세운 것이 '멈췄나' 읽기보다 먼저 보이게
                            if (_playSignal.IsSet) break;
                            _stepping = false;   // 들고 있는 동안은 보일 프레임이 아니다 — 그사이 누른 SAHI 는 기다리지 않고 지금 화면(_lastFrame)을 분석한다
                            // 들고 있는 동안에도 한 장 보기(멈춘 채 시크) 요청을 본다 — 그냥 Wait(ct) 하면 SAHI 로 멈춘 뒤의 시크가 화면에 안 나온다
                            try
                            {
                                while (!_playSignal.Wait(50, ct))
                                {
                                    // 프레임을 든 채 멈춘 사이 구역을 고쳤으면 여기서도 곧바로 (루프 맨 위의 대기와 같다)
                                    if (Interlocked.Exchange(ref _zoneEventsReset, 0) == 1) { pipeline.ResetZoneEvents(); await EndIncidentsOffFrameAsync("구역 변경"); }
                                    if (Volatile.Read(ref _stepRequest) == 1) break;
                                }
                            }
                            catch (OperationCanceledException) { abort = true; break; }
                            if (ct.IsCancellationRequested) { abort = true; break; }
                            // 멈춘 사이 위치를 옮겼다 → 옛 위치의 이 프레임은 버린다 (한 장 보기는 위로 돌아가 새 위치에서 읽는다)
                            if (SeekPending || !_playSignal.IsSet) { dropHeld = true; break; }
                            clockOriginMs = clock.Elapsed.TotalMilliseconds;
                            mediaOriginMs = posMs;
                            // 재개됐다 — 위로 돌아가 다시 세우고 본다 (재개 직후에 누른 SAHI 와도 같은 짝맞춤이 필요하다)
                        }
                        if (abort) break;
                        if (dropHeld) continue;
                        TestFaults.FileShow(posMs);   // 시험용: 문을 지난 프레임을 0.6초 늦게 내보낸다 (Debug + DETECTVIEW_TEST_FAULTS=file-show-late)
                    }
                    else if (isCamera)
                    {
                        // 카메라도 같은 짝맞춤 — 멈춘 뒤엔 이 프레임을 버린다(들고 있을 까닭이 없다: 재개하면 새 프레임이 온다. 맨 위에서 _stepping 을 내린다).
                        // 한 장 보기(step)는 파일뿐이고 _stepping 을 이미 세웠다
                        _stepping = true;
                        Interlocked.MemoryBarrier();
                        if (!_playSignal.IsSet) continue;
                    }

                    // 방금 내보낼 프레임 (ProcessFrame 은 frame 에 그리지 않으므로 깨끗함) — 분석 단계 · VLM 그림이 읽는다. [정밀 분석]의 대상(_lastFrame)과는
                    // 화면에 내보내는 디스패치에서 맞바꾼다(아래 — 복제 대신 버퍼를 맞바꾸고, 이전 보관 버퍼는 다음 Read 에 재사용)
                    Mat shown = frame;

                    // 화면에 내보낼 프레임에만 분석 단계를 돌린다 — 위에서 버린 프레임(일시정지 중 옮긴 위치의 옛 프레임)을 넣으면 시각이 어긋난다.
                    // 시각: 파일은 영상 시각(VFR 도 실제 타임스탬프), 카메라는 이 루프의 벽시계
                    bool replayCancelled = false;   // 다시 보는 중에 다른 곳으로 옮겼다 — 이 프레임을 보인 뒤 UI 에 알린다
                    List<VlmJob>? vlmJobs = null;   // VLM 설명이 켜져 있으면 이 프레임의 유고 후보 그림 (MainWindow.Vlm.cs)
                    bool restart = resetTracker;
                    if (resetTracker)
                    {
                        // 다시 보기: 이 시크가 구간을 싣고 왔으면 여기서 시작하고, 아니면(다른 곳으로 옮겼다) 하던 다시 보기를 그만둔다
                        if (replayArm != null) { replay = replayArm; replayArm = null; }
                        else if (replay != null) { replay = null; replayCancelled = true; }
                        resetTracker = false;
                    }
                    bool zonesChanged = Interlocked.Exchange(ref _zoneEventsReset, 0) == 1;   // 구역을 읽었거나 고쳤다
                    if (!isCamera) TestFaults.FileLoop(posMs, () => SeekPending);   // 시험용: 루프가 받아 두지 않는 자리의 예외 (Debug 빌드 + DETECTVIEW_TEST_FAULTS=file-loop-throw 일 때만)
                    // 검출에 실패한 한 장(detectFailWhy)도 같은 길로 — 추적기·감지기에만 넣지 않는다(빈 목록은 '없다'가 아니라 '못 봤다')
                    var analysis = pipeline.Step(new AnalysisInput(shown, dets, posMs, isCamera ? clock.Elapsed.TotalMilliseconds : posMs, _zoneShapes,
                        Restart: restart, ZonesChanged: zonesChanged, Quiet: replay != null, Detected: detectFailWhy == null));
                    dets = analysis.Dets;
                    List<ZoneEvent>? frameEvents = analysis.Events;
                    // VLM 설명: 유고 후보가 나온 이 프레임의 그림 영역만 떼어 둔다 — 행을 넣는 디스패치 뒤에 큐에 넣고 기다리지 않는다
                    // (다시 보는 동안의 선언은 로그에 없다 — 붙일 행이 없다)
                    // 세대 번호는 켜짐을 보기 전에 읽는다 — 끄는 쪽은 _vlmOn 을 내린 뒤 세대를 올리니, 켜짐을 본 뒤 끈 것이면 이 번호가 옛 세대라 일이 버려진다.
                    // 예전엔 켜짐을 본 뒤 그림을 떼면서 읽어, 그 사이 끄면 새 세대로 일을 만들어 끈 VLM 이 그 행에 '분석 중' → 설명까지 붙였다
                    // (2026-12-21 일곱째 리뷰 52번 — Test-VlmAnnotation 7, 결함 vlm-off-late)
                    int vlmEpoch = Volatile.Read(ref _vlmEpoch);
                    if (analysis.IncidentEvents != null && _vlmOn && replay == null)
                    {
                        // 시험용: 켜진 것을 본 직후 사용자가 끈 것처럼 (DETECTVIEW_TEST_FAULTS=vlm-off-late)
                        TestFaults.VlmOffLate(() => Dispatcher.Invoke(() => { if (_vlmOn) Btn_EventVlm_Click(Btn_EventVlm, new System.Windows.RoutedEventArgs()); }));
                        try { vlmJobs = PrepareVlmJobs(shown, analysis.IncidentEvents, analysis.Tracked, vlmEpoch); }
                        catch (Exception ex) { Debug.WriteLine($"VLM 그림 오류: {ex.Message}"); }
                    }
                    var badgeNow = analysis.Badge;
                    string badgeTextNow = analysis.BadgeText;
                    int viewShow = analysis.ViewNow;
                    int incidentNow = analysis.LaneIncidents, shoulderNow = analysis.ShoulderIncidents;
                    int trackSessionNow = analysis.TrackSession;
                    bool replayingNow = replay != null;

                    try
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (ct.IsCancellationRequested) return;

                            MainImage.Source = resultImage;
                            // [정밀 분석]의 대상도 지금 화면에 나온 이 프레임으로. 예전엔 루프가 분석 단계 앞에서 바꿔, 그 뒤(분석 단계 · VLM 그림 · 이 디스패치 앞)에서
                            // 예외가 나면 화면엔 나온 적 없는 프레임을 분석하고 그 시각을 적었다 (2026-12-18 리뷰 15번 — Test-FileDetectFault 10b).
                            // 맞바꾼 버퍼는 루프의 다음 Read 가 쓴다(루프는 이 디스패치를 기다린다). 내보내지 못하면 맞바꾸지 않으니 frame 이 그대로 이 프레임이고 다음 Read 가 덮는다
                            lock (_lastFrameLock)
                            {
                                (_lastFrame, frame) = (shown, _lastFrame ?? new Mat());
                                _lastFramePosMs = posMs;
                            }
                            FrameBoxes.Show(dets, width, height);   // 영상과 같은 디스패치에서 — 박스가 다른 프레임 위에 남지 않게
                            ShowSceneBadge(badgeNow, badgeTextNow);
                            if (views != null) ShowCurrentView(viewShow);   // 구역 패널·그림이 이 뷰의 구역으로 — 프레임과 같은 디스패치에서
                            // 검수: 보이는 프레임의 시각 · 저장된 사용자 표시를 지나면 그 행 (MainWindow.Review.cs). 뷰를 바꾼 **뒤에** — 행의 구역은 보이는 구역(이 프레임의 뷰)에서
                            // 찾는다. 예전엔 앞에서 불러, 다른 화면에서 옮겨 오면 떠나온 화면의 구역으로 찾아 행에 구역이 비었다 (2026-12-18 리뷰 19번 — Test-Incident 9a-2)
                            // 이 프레임의 이벤트 행보다 앞에 — 후보 행에 검수를 이을 때(AttachReviewTo) 이 프레임의 차량 · 추적 구간을 쓴다
                            if (!isCamera) NoteShownFrame(posMs, viewShow, trackSessionNow, replayingNow, jumped: restart);
                            if (frameEvents != null) AddZoneEvents(frameEvents, vlmJobs);   // 이벤트 로그 — 이 프레임과 같은 디스패치에서 (VLM 에 보낼 행은 '분석 중')
                            ShowIncidentCount(incidentNow, shoulderNow);
                            if (detectFailWhy == null) ExpireFrameFailNote();   // 검출한 프레임이 나왔다 — 앞서 박스 없이 보인 한 장 등의 알림을 걷는다

                            // 시크가 대기 중이면 이 프레임은 이전 위치의 것 → 진행 표시를 되돌리지 않는다
                            if (_mode == SourceMode.File && !_isUserDraggingSlider && !SeekPending)
                            {
                                if (_durationMs > 0)
                                {
                                    _isPlaybackUpdatingSlider = true;
                                    VideoSlider.Value = Math.Min(posMs, VideoSlider.Maximum);
                                    _isPlaybackUpdatingSlider = false;
                                }
                                UpdateTimeText(posMs);
                            }

                            Txt_Resolution.Text = $"{width}×{height}";
                            if (detectFailWhy != null) { ShowFrameFailNote(posMs, detectFailWhy); return; }   // 박스 없이 보인 한 장 — FPS 는 그대로, 검출 수 칸·상태바에 알림
                            Txt_InferenceFps.Text = $"{fpsToShow:F1} FPS";
                            Txt_DetectionCount.Text = $"검출 {dets.Count}";
                        });
                    }
                    finally
                    {
                        // VLM 일은 행이 생긴 뒤에 큐에 넣는다 (결과가 와도 붙일 행이 없는 일이 없게). 소스를 내리는 중이면 버린다.
                        // 위 표시 코드가 던져도(바깥 고리가 받는다) 넣는다 — 예전엔 건너뛰어 이미 넣은 행이 '분석 중'에 남고 그림 복제가 샜다(행이 없으면 결과는 붙을 곳 없이 버려진다)
                        if (vlmJobs != null)
                        {
                            if (ct.IsCancellationRequested) foreach (var job in vlmJobs) job.Dispose();
                            else EnqueueVlmJobs(vlmJobs);
                        }
                    }

                    // 다시 보기: 구간 끝(선언 2초 뒤)에 닿았으면 이 프레임에서 멈춘다. 감지 상태는 남긴다 — 멈춘 화면엔 다시 본 판정이 그대로 보이고,
                    // 이어 재생하거나 옮기면 그 프레임에서 조용히 비운다(위). 다른 곳으로 옮겨 그만뒀으면 UI 에 알린다
                    // 새 시크가 기다리면(구간 끝에서 다른 후보의 [다시 보기] · 슬라이더) 끝으로 치지 않는다 — 다음 읽기가 그 시크를 꺼내 새 다시 보기로 잇거나 그만둔다(위).
                    // 이 확인과 끝 알림 사이에 온 시크는 OnReplayEnded 가 본다 (2026-12-19 넷째 리뷰 30번)
                    if (replay != null && !isCamera && posMs >= replay.EndMs && !SeekPending)
                    {
                        replay = null;
                        _playSignal.Reset();
                        TestFaults.ReplayEndLate(() => SeekPending);   // 시험용: 끝 알림을 보내기 전 틈을 늘린다 (DETECTVIEW_TEST_FAULTS=replay-end-late)
                        double endAt = posMs;
                        await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested) OnReplayEnded(endAt); });
                    }
                    if (replayCancelled)
                    {
                        // 그새 새 [다시 보기]가 구간을 실었으면(시크 요청에 실린 구간 — 루프가 이 디스패치를 기다리니 아직 안 꺼냈다) 알림은 두고 다음 반복이 그것을 시작한다 —
                        // 예전엔 옮긴 프레임을 처리하는 사이 누른 새 다시 보기의 알림과 판정 줄 대상(_replayItem)을 이 알림이 지웠다 (2026-12-19 다섯째 리뷰 MH2 — Test-FileDetectFault 9d)
                        TestFaults.ReplayCancelLate(() => ReplayQueued);   // 시험용: 이 틈에 새 [다시 보기]가 오게 (DETECTVIEW_TEST_FAULTS=replay-cancel-late)
                        await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested && !ReplayQueued) OnReplayCancelled(); });
                    }
                }
            }

            try
            {
                while (!ct.IsCancellationRequested)
                {
                    try
                    {
                        await RunFramesAsync();
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException && !ct.IsCancellationRequested)
                    {
                        // 루프가 받아 두지 않은 자리의 예외 (파일 읽기 · 분석 단계 · UI 로 보낸 표시 코드 등 — 2026-12-18 리뷰 11번). 예전엔 여기서 루프(작업)가 조용히 끝나
                        // 버튼은 '일시정지'인 채 화면이 멈췄고 재생을 눌러도 다시 돌지 않았다(예외는 정지할 때 디버그 출력에만 — Test-FileDetectFault 10).
                        // 루프를 끝내지 않는다(EOF · 카메라 유실과 같은 원칙): 재생을 멈춘 것으로 되돌리고 사유를 알린 뒤 대기로 돌아간다 — 재생을 누르면 다음 프레임부터 이어 간다.
                        // 어디서 끊겼는지 모르니 선언된 유고 후보는 지금 끝내고 분석 상태는 다음에 보일 프레임에서 새로 센다
                        Debug.WriteLine($"재생 루프 예외: {ex}");
                        _playSignal.Reset();
                        _stepping = false;
                        resetTracker = true;
                        bool wasReplay = replay != null || replayArm != null;
                        replay = null;
                        replayArm = null;
                        mediaOriginMs = double.NaN;
                        string why = ex.Message;
                        try
                        {
                            await EndIncidentsOffFrameAsync("재생 오류");
                            await Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested) OnPlaybackFault(why, wasReplay); });
                        }
                        catch (Exception ex2) when (ex2 is not OperationCanceledException) { Debug.WriteLine($"재생 루프 예외 알림 실패: {ex2.Message}"); }
                    }
                }
            }
            finally
            {
                frame.Dispose();
                _stepping = false;   // 처리 중에 루프가 끝났으면(정지·종료) 기다리던 SAHI 가 묶이지 않게
            }
        }

        private void OnVideoEnded()
        {
            _playSignal.Reset();
            _isPlaying = false;
            _atEof = true;
            Btn_PlayPause.Content = "재생";
            // 표시만 끝으로 옮긴다 (가드가 없으면 ValueChanged 가 불필요한 시크를 요청함)
            _isPlaybackUpdatingSlider = true;
            VideoSlider.Value = VideoSlider.Maximum;
            _isPlaybackUpdatingSlider = false;
            Txt_Status.Text = "재생 완료";
            UpdateTimeText(PausedTimeMs());   // 멈췄다 — 0.1초까지
            UpdateRoiUi();   // 끝까지 재생했으면 멈춘 것 — 구역을 편집할 수 있다
        }

        // [UI] 멈춘 화면의 시각 — 길이를 아는 파일은 슬라이더 값(멈춘 채 옮긴 자리 · 끝 포함), 길이를 모르는 동안은 보이는 프레임의 시각.
        // 길이를 모르는 동안 슬라이더는 0~1 이라 값이 0·1 에 붙어 있어, 예전엔 멈추거나 끝에 닿으면 시각 칸이 00:00.0 이었다 (2026-12-19 넷째 리뷰 33번)
        private double PausedTimeMs() => _durationMs > 0 || double.IsNaN(_shownFrameMs) ? VideoSlider.Value : _shownFrameMs;

        // [UI] 파일 끝에 닿았다. skipped: 이번 재생에서 검출 실패로 건너뛴 프레임 수(처음 실패 skipFromMs · 마지막 사유 skipWhy — 툴팁) — 있으면 '재생 완료' 뒤에 붙인다
        // (2026-12-18 둘째 리뷰 18번). replayEnded: 다시 보던 구간이 끝에 닿아 끝났다 — 보통 다시 보기 끝처럼 판정 줄을 띄운다(20번 — MainWindow.Replay.cs).
        // 거짓을 돌려주면 끝을 알리지 않은 것이다: 루프가 끝을 읽은 뒤 이 알림이 오기 전에 사용자가 옮겼다(새 시크가 기다린다) — 루프는 그 시크를 꺼내 이어 재생한다.
        // 예전엔 그 시크를 보지 않고 '재생 완료'로 끝에 멈춰, 재생하면 옮긴 자리가 아니라 처음부터였다 (2026-12-19 넷째 리뷰 31번)
        private bool OnVideoEnded(int skipped, double skipFromMs, string? skipWhy, bool replayEnded)
        {
            if (SeekPending)
            {
                // 다시 보던 구간이 끝에 닿은 채 옮겼으면 그 다시 보기는 그만둔 것이다 — 옮긴 것이 다른 후보의 [다시 보기]면 그 다시 보기가 시작된다
                if (replayEnded && !ReplayQueued) OnReplayCancelled();
                return false;
            }
            OnVideoEnded();
            string skipNote = skipped > 0
                ? $" — 검출 실패로 {skipped}장 건너뜀 (처음 {FormatTime(Math.Max(0, skipFromMs), Math.Max(_durationMs, skipFromMs) >= 3_600_000, tenths: true)})"
                : "";
            if (replayEnded) OnReplayEndedAtEnd(skipNote);
            else Txt_Status.Text += skipNote;
            if (skipped > 0) Txt_Status.ToolTip = skipWhy;   // 마지막 실패 사유의 전문 (UIA HelpText)
            return true;
        }

        // 연 파일의 처음부터 프레임을 하나도 못 읽었다(프레임 없는 파일 · 디코딩 못 하는 코덱 — 열기는 됐다). 끝에 닿은 것처럼 멈추되 '재생 완료'라 하지 않는다
        private void OnNoFrames()
        {
            OnVideoEnded();
            Txt_Status.Text = $"프레임을 읽지 못했습니다 — 영상이 비었거나 디코딩할 수 없습니다: {System.IO.Path.GetFileName(_filePath)}";
        }

        // 검출이 이만큼 이어서 실패하면 재생을 멈추고 알린다 (30fps 로 0.33초) — 한두 번의 실패는 그 프레임만 건너뛴다
        private const int InferFailLimit = 10;
        // 검출이 이어서 실패해 멈춘 상태 (UI 스레드 전용) — 다시 재생할 때 상태바의 알림을 거둔다(카메라는 멈추기 전 문구로 되돌린다)
        private bool _analysisStopped;
        private string _statusBeforeAnalysisStop = "";

        // [UI] 재생 루프가 검출이 계속 실패해 멈춰 달라고 했다. 파일은 실패가 시작된 위치로 되돌리고(멈춘 채 시크 — 그 위치 한 장 보기)
        // 상태바에 그 위치와 사유를 띄운다. 다시 재생하면 그 구간부터 분석한다 — 그사이 장치를 바꾸거나(추론 장치) 일시적인 실패였다면 이어 간다.
        // 멈췄으면 참. 루프가 열 번째 실패를 본 뒤 이 알림 전에 사용자가 옮겼으면(시크가 기다린다) 멈추지 않는다 — 그 시크를 꺼내 옮긴 자리에서 이어 분석하고
        // 상태바엔 실패만 알린다. 예전엔 그 시크를 덮어써 실패한 자리로 되돌리고 멈춰, 사용자가 옮긴 자리가 사라졌다
        // (2026-12-21 일곱째 리뷰 53번 — Test-FileDetectFault 6 마, 결함 analysis-stop-late. OnVideoEnded 의 SeekPending 확인과 같은 꼴).
        // 그 알림도 실패 알림의 자리를 쓴다(ShowFailNote) — 처음엔 글자만 써서 옮긴 자리에서 정상으로 검출돼도 파일 끝까지 남고 새 [다시 보기] 알림까지 덮었다.
        // 옮긴 자리의 첫 프레임은 곧(수십 ms) 나오니 읽을 시간은 둔 뒤 걷는다 (2026-12-24 코드 리뷰 1번)
        private bool OnAnalysisStopped(double atMs, string why)
        {
            if (_mode is not (SourceMode.File or SourceMode.Camera)) return false;
            string shortWhy = ShortWhy(why);
            if (_mode == SourceMode.File && SeekPending)
            {
                ShowFailNote($"검출이 계속 실패했습니다 ({FormatTime(Math.Max(0, atMs), Math.Max(_durationMs, atMs) >= 3_600_000, tenths: true)} 부터): {shortWhy} — 옮긴 자리에서 다시 분석합니다",
                             why, holdMs: FailNoteHoldMs);
                return false;
            }
            _analysisStops++;   // 그사이 돌던 [정밀 분석]이 옛 프레임의 결과로 덮지 않게 (MainWindow.Sahi.cs)
            _playSignal.Reset();
            _isPlaying = false;
            if (!_analysisStopped) _statusBeforeAnalysisStop = Txt_Status.Text;
            _analysisStopped = true;
            Btn_PlayPause.Content = "재생";
            if (_mode == SourceMode.File)
            {
                Txt_Status.Text = $"분석 중단 — {FormatTime(Math.Max(0, atMs), Math.Max(_durationMs, atMs) >= 3_600_000, tenths: true)} 부터 검출이 계속 실패했습니다: {shortWhy}";
                _isPlaybackUpdatingSlider = true;
                VideoSlider.Value = Math.Min(Math.Max(0, atMs), VideoSlider.Maximum);
                _isPlaybackUpdatingSlider = false;
                UpdateTimeText(atMs);
                SeekToMs(atMs);
                RequestStepFrame();
            }
            else Txt_Status.Text = $"분석 중단 — 검출이 계속 실패했습니다: {shortWhy}";
            Txt_Status.ToolTip = why;   // 잘린 사유의 전문 (UIA HelpText)
            UpdateRoiUi();   // 멈췄다 — 파일이면 구역을 편집할 수 있다
            return true;
        }

        private int _analysisStops;   // '분석 중단'을 알린 수 (UI 스레드만) — [정밀 분석]이 분석하는 사이 왔는지 본다

        // 상태바의 실패 알림 (UI 스레드 전용) — 검출하지 못해 박스 없이 보인 한 장 · 재생 중 오류 · 계속 실패하는 사이 옮김. 다음에 검출한 프레임이 걷어 앞 문구로
        // 되돌린다(ExpireFrameFailNote). 실패를 알리고 재생이 이어지는 자리를 더할 땐 글자만 쓰지 말고 ShowFailNote 로 — 글자만 쓰면 걷을 곳이 없어 남는다.
        // '분석 중단'은 따로다(_analysisStopped — 다시 재생할 때 걷는다)
        private string? _frameFailNote;
        private string _statusBeforeFrameFail = "";
        private const int FailNoteHoldMs = 3000;   // 재생이 이어지는 알림을 검출한 프레임이 나와도 두는 시간 — 바로 걷으면 읽을 틈이 없다
        private long _failNoteHoldUntil;           // 이때(Environment.TickCount64)까지는 두고, 0 이면 다음 프레임이 걷는다
        private bool _failNoteKeepOnce;            // 다음에 보일 프레임 하나는 걷지 않는다 — 재생 오류로 멈추며 보이는 옮긴 자리의 한 장 (OnPlaybackFault)

        private static string ShortWhy(string why) => why.Length > 160 ? why[..160] + "…" : why;

        // [UI] 실패 알림을 띄운다 — why 는 잘린 사유의 전문(툴팁 · UIA HelpText). 걷을 때 되돌릴 앞 문구는 실패 알림이 이미 떠 있으면 처음 것 그대로 둔다
        private void ShowFailNote(string note, string why, int holdMs = 0, bool keepOnce = false)
        {
            if (_frameFailNote == null || Txt_Status.Text != _frameFailNote) _statusBeforeFrameFail = Txt_Status.Text;
            _frameFailNote = note;
            _failNoteHoldUntil = holdMs > 0 ? Environment.TickCount64 + holdMs : 0;
            _failNoteKeepOnce = keepOnce;
            Txt_Status.Text = note;
            Txt_Status.ToolTip = why;
        }

        // [UI] 검출에 실패한 한 장 보기 프레임을 박스 없이 보였다 — 영상·뷰·구역·유고 표시·시각은 재생 루프가 검출한 프레임과 같은 디스패치에서 바꾸고
        // 여기선 검출 수 칸과 상태바 알림만 (2026-12-01 — 예전 ShowUndetectedFrame 은 그림·시각만 바꿔 뷰·구역 표시가 옮기기 전 화면의 것으로 남았다)
        private void ShowFrameFailNote(double posMs, string why)
        {
            Txt_DetectionCount.Text = "검출 실패";
            if (_analysisStopped) return;   // '분석 중단' 알림(그 알림이 되돌린 위치의 한 장이 또 실패한 것)을 덮지 않는다
            ShowFailNote($"{FormatTime(Math.Max(0, posMs), Math.Max(_durationMs, posMs) >= 3_600_000, tenths: true)} 프레임을 검출하지 못해 박스 없이 보입니다: {ShortWhy(why)}", why);
        }

        // [UI] 검출한 프레임이 화면에 나왔다 — 실패 알림을 걷는다. 단 읽을 시간을 준 알림(FailNoteHoldMs)과 재생 오류로 멈추며 보인 한 장에서는 둔다
        private void ExpireFrameFailNote()
        {
            bool keep = _failNoteKeepOnce || Environment.TickCount64 < _failNoteHoldUntil;
            _failNoteKeepOnce = false;
            if (!keep) ClearFrameFailNote();
        }

        // [UI] 실패 알림을 걷는다 — 아직 상태바에 그대로면 그 전 문구로 되돌린다 (그사이 다른 문구로 바뀌었으면 건드리지 않는다). 툴팁은 글자가 바뀌며 비워진다(생성자)
        private void ClearFrameFailNote()
        {
            if (_frameFailNote == null) return;
            if (Txt_Status.Text == _frameFailNote) Txt_Status.Text = _statusBeforeFrameFail;
            _frameFailNote = null;
        }

        // [UI] 진행 문구(from — '분석 중(재생 가능)' · '모델을 내리는 중…')의 일이 끝났다. 상태바에 그대로 떠 있으면 to 로 바꾸고, 다시 보기 · 실패 알림이 걷힐 때 되돌리려고
        // 받아 둔 '앞 문구'에 든 것도 바꾼다 — 예전엔 떠 있는 글자만 바꿔, 그 알림이 걷히면 끝난 일의 진행 문구가 되살아나 남았다 (2026-12-24 코드 리뷰 7번 —
        // Test-VfrPlayback 결함 scan-late). 그 밖의 문구가 떠 있으면 덮지 않는다
        private void FinishStatus(string from, string to)
        {
            if (Txt_Status.Text == from) Txt_Status.Text = to;
            if (_statusBeforeReplay == from) _statusBeforeReplay = to;
            if (_statusBeforeFrameFail == from) _statusBeforeFrameFail = to;
        }

        // [UI] 재생 루프가 예상 못 한 예외를 받았다 — 루프는 살아서 대기로 돌아가 있다. 재생을 멈춘 것으로 되돌리고 사유를 알린다(전문은 툴팁).
        // 알림은 검출하지 못한 한 장의 것과 같은 자리를 쓴다 — 다음에 검출한 프레임이 나오면 걷혀 앞 문구로 돌아온다(ExpireFrameFailNote)
        private void OnPlaybackFault(string why, bool wasReplay)
        {
            // 루프가 아직 꺼내지 않은 다시 보기 구간도 걷는다 — 남기면 다음 재생이 그 시크와 함께 꺼내 알림 없이 다시 보기를 시작했다 (2026-12-19 셋째 리뷰)
            if (DropQueuedReplay()) wasReplay = true;
            if (wasReplay || _replayActive) OnReplayCancelled();
            // 루프가 이미 내렸지만 이 알림이 오기 전에 재생을 눌렀을 수 있다 — 버튼을 '재생'으로 두는 이상 신호도 내린다(어긋나면 버튼은 멈춤인데 루프가 돈다)
            _playSignal.Reset();
            _isPlaying = false;
            Btn_PlayPause.Content = "재생";
            // 오류가 난 순간 옮겨 둔 시크를 루프가 아직 꺼내지 않았으면 그 위치의 한 장을 보인다 — 일시정지 버튼과 같다. 예전엔 슬라이더 · 시각은 새 자리인데 화면은 옛 프레임에
            // 멈춰 있고 놓친 사고 표시도 막혔다(2026-12-24 코드 리뷰 5번 — Test-FileDetectFault 10c, 결함 file-loop-seek). 그 한 장이 방금 띄운 알림을 걷지 않게 한 번 넘긴다
            bool step = SeekPending;
            if (step) RequestStepFrame();
            ShowFailNote($"재생 중 오류로 멈췄습니다: {ShortWhy(why)} — 재생을 누르면 이어서 봅니다", why, keepOnce: step);
            UpdateRoiUi();   // 멈췄다 — 파일이면 구역을 편집할 수 있다
        }

        private void OnCameraLost()
        {
            _playSignal.Reset();
            _isPlaying = false;
            Btn_PlayPause.Content = "재생";
            Txt_Status.Text = "카메라 연결이 끊어졌습니다";
        }
    }
}

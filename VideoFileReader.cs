using OpenCvSharp;
using System;
using System.Linq;

namespace DetectView
{
    /// <summary>프레임 한 장을 읽은 결과 (<see cref="VideoFileReader.Read"/>).</summary>
    /// <param name="Ended">프레임이 없다 — 파일 끝이거나 디코딩 실패(한 번 더 읽어도 안 됨).</param>
    /// <param name="PosMs">읽은 프레임의 영상 시각(ms).</param>
    /// <param name="Superseded">grab 으로 시크 목표를 따라가던 중 멈췄다(새 시크·정지) — frame 은 옛 목표로 가던 중간 것이라 보이지도 검출하지도 않는다.</param>
    /// <param name="VfrFound">메타데이터를 믿고 연 파일이 이 프레임에서 VFR 로 드러났다 — 길이를 실측으로 다시 재야 한다.</param>
    /// <param name="ReseekMs">그게 시크 직후라 선 곳이 목표가 아니다 — 이 프레임은 버리고 이 목표로 시크를 다시 건다(NaN = 없음).</param>
    public readonly record struct FrameRead(bool Ended, double PosMs, bool Superseded, bool VfrFound, double ReseekMs);

    /// <summary>
    /// 영상 파일 하나를 읽는다 — 열기(AV1 하드웨어 디코딩) · 메타데이터를 믿을지 판정 · 시크(프레임 시크 / grab 따라가기 / 뒤로는 다시 열기) · 프레임의 영상 시각(PTS) · 재생 중 VFR 알아보기.
    /// 2026-12-13 재생 루프(MainWindow.Playback.cs)와 파일 열기(MainWindow.File.cs)에서 꺼냈다 — WPF 를 모르고, 실험 도구 TrackerCheck 도 같은 것을 쓴다(시크 셀프 테스트 ⑮ · tracks).
    /// 까닭·실측은 docs/playback.md 'VFR 판정 · 시크 전략' · 'AV1'.
    /// 락이 없다 — <see cref="Seek"/>·<see cref="Read"/>·Dispose 는 부르는 쪽이 한 번에 하나만 부른다(앱은 _captureLock 안에서).
    /// 시크 '요청'을 꺼내는 일(_pendingSeekMs · _stepping 의 순서 — SAHI 와의 짝맞춤)은 재생 루프에 남아 있다. 여기는 꺼낸 목표로 가는 일만 한다
    /// </summary>
    public sealed class VideoFileReader : IDisposable
    {
        private VideoCapture _capture;
        private readonly bool _hardware;

        // 메타데이터를 믿는 파일(CFR 판정)의 fps · 프레임 수 — 프레임 시크와 '번호로 센 시각'에만 쓴다. 메타데이터를 못 믿는 파일은 쓰지 않는다(위치는 PTS, 시크는 grab)
        private readonly double _fps;
        private readonly int _totalFrames;
        private int _currentFrameIdx;
        // 가변 프레임레이트(화면녹화 webm 등): 위치를 POS_MSEC 로 추적
        private bool _vfr;
        // 프레임 시크(Set(PosFrames))를 쓰면 안 되는 파일 — 메타데이터를 믿을 수 없는 파일 전부:
        // 길이가 없어 FRAME_COUNT 가 쓰레기값이거나, fps 가 실제 속도가 아닌 경우(타임베이스 값 1000 등).
        // 이런 파일은 grab 으로만 이동하고, 뒤로 갈 땐 다시 연다 (Seek)
        private bool _seekByGrab;
        private double _seekRefineTargetMs = -1;  // grab 으로 따라갈 시크 목표(ms). -1=없음
        // 마지막 시크 목표(ms). 메타데이터를 믿던 파일이 시크 직후 VFR 로 드러나면 grab 경로로 이 목표에 다시 간다
        private double _lastSeekTargetMs;
        // 마지막으로 읽은 프레임의 영상 시각. EOF 뒤엔 캡처의 PosMsec 를 믿을 수 없어
        // (되감을지 판단에 쓰면 "처음부터 다시"가 안 됐다) 직접 기억한다
        private double _lastPosMs;
        private bool _passedFrame;   // 지금 캡처에서 _lastPosMs 의 프레임을 꺼냈다(grab 포함) — 그 시각으로 시크하면 다시 열어야 한다 (Seek)
        // 메타데이터를 믿은 파일(CFR 판정)의 프레임 시각 확인 — 앞 프레임의 PTS(시크·열기 뒤 -1)와, PTS 가 번호로 센 시각과 이어서 어긋난 프레임 수
        private double _cfrLastPts = -1;
        private int _vfrSuspect;
        // 방금 시크했다 — 다음 Read 한 번이 '시크로 얻은 프레임'이다 (그 Read 가 끝나면 내린다, 프레임을 못 읽었어도)
        private bool _seeked;

        public string Path { get; }
        /// <summary>컨테이너가 말하는 fps · 프레임 수 그대로(거짓일 수 있다) — 길이 분석(<see cref="ProbeSeekConsistent"/>)에 넘긴다.</summary>
        public double MetaFps { get; }
        public double MetaFrameCount { get; }
        /// <summary>메타데이터를 믿는다(CFR 로 보고 프레임 시크를 쓴다) — 열 때의 판정. 재생 중 VFR 로 드러나도 이 값은 그대로다(<see cref="Vfr"/> 가 바뀐다).</summary>
        public bool MetaReliable { get; }
        /// <summary>메타데이터로 센 길이(ms) — 믿는 파일만, 아니면 0(길이는 분석 뒤에 안다).</summary>
        public double MetaDurationMs => MetaReliable ? _totalFrames / _fps * 1000.0 : 0;
        public double FrameWidth { get; }
        public double FrameHeight { get; }
        /// <summary>위치를 PTS 로만 센다 — 메타데이터를 못 믿는 파일이거나, 믿고 열었다가 재생 중 VFR 로 드러났다.</summary>
        public bool Vfr => _vfr;
        public bool SeekByGrab => _seekByGrab;

        private VideoFileReader(VideoCapture capture, string path, bool hardware)
        {
            _capture = capture;
            _hardware = hardware;
            Path = path;
            MetaFps = capture.Get(VideoCaptureProperties.Fps);
            MetaFrameCount = capture.Get(VideoCaptureProperties.FrameCount);
            FrameWidth = capture.Get(VideoCaptureProperties.FrameWidth);
            FrameHeight = capture.Get(VideoCaptureProperties.FrameHeight);

            // 메타데이터 신뢰성 판단: fps가 정상 범위이고 프레임 수가 있으면 그대로 사용(CFR/mp4)
            MetaReliable = MetaFps > 0 && MetaFps <= 240 && !double.IsNaN(MetaFps) && MetaFrameCount > 0;
            // 메타데이터를 못 믿는 파일은 모두 프레임 시크(Set(PosFrames)) 없이 grab 으로만 이동한다 (Seek).
            //  - 길이 정보가 없으면(FRAME_COUNT ≤ 0·NaN) OpenCV 프레임 시크가 스트림을 망가뜨린다 (2026-09-23 실측)
            //  - 길이는 있어도 fps 가 실제 속도가 아닌 파일(타임베이스 값 1000 이 fps 로 읽히는 VFR 녹화 등): OpenCV 는 넘긴
            //    프레임 번호를 자기 fps 로 시각에 바꿔 그 앞 키프레임으로 간 뒤, 키프레임 시각을 그 fps 의 프레임 번호로 놓고
            //    실제 프레임 한 장마다 1씩 세며 따라간다 → 어느 단위로 번호를 넘겨도 목표 시각에 서지 않는다.
            //    분석 뒤 실측 평균 fps 로 번호를 만들면 '처음부터 N번째 프레임'에 서서, 프레임이 드문 정지 구간
            //    뒤에선 목표를 지나친다 — 따라가기는 앞으로만 가므로 되돌아오지 못한다
            //    (2026-10-31 tests/ui/media/vfr_fps1000_dur.webm — FPS=1000·FRAME_COUNT=24007, 실제 550장·평균 22.9fps:
            //     16초 → 18.06초, 13초 → 15.76초, 9초 → 12.51초에 섰다. grab 으로는 16.009·13.024·9.015초, 시크 한 번 3~39 ms).
            //    분석의 시크 탐침(ProbeSeekConsistent)이 통과해 fps 1000 을 그대로 쓰면 (목표 − 키프레임) ms 만큼의 '프레임'을
            //    따라가 측정 9번 중 7번은 파일 끝까지 갔다. 키프레임이 목표 바로 앞이면 탐침 한 번은 우연히 맞을 수 있으므로
            //    탐침 결과와 상관없이 grab 으로 간다 (탐침은 길이를 어떻게 구할지만 정한다)
            _seekByGrab = !MetaReliable;
            _vfr = !MetaReliable;          // 위치는 POS_MSEC로 추적(mp4·webm 모두 read 중엔 정확)
            _fps = MetaReliable ? MetaFps : 30.0;
            _totalFrames = MetaReliable ? (int)MetaFrameCount : 0;
        }

        /// <summary>
        /// 파일을 연다. 못 열면 null. <paramref name="hardware"/> 가 거짓이면 AV1 도 소프트웨어로 푼다 — 실험 도구가 GPU·드라이버와 상관없이 같은 화소를 얻으려고(앱은 늘 참).
        /// </summary>
        public static VideoFileReader? Open(string path, bool hardware = true)
        {
            var cap = OpenCapture(path, hardware);
            if (!cap.IsOpened())
            {
                cap.Dispose();
                return null;
            }
            try { return new VideoFileReader(cap, path, hardware); }
            catch
            {
                cap.Dispose();
                throw;
            }
        }

        /// <summary>
        /// 영상 파일을 연다 — AV1 이면 하드웨어 디코딩(D3D11)으로. 파일을 여는 곳(재생·탐침·길이 분석·시크용 다시 열기)은 모두 이것을 쓴다(같은 파일을 서로 다른 디코더로 읽지 않게).
        /// AV1 의 소프트웨어 디코딩은 1080p60 에 프레임당 17~30 ms 라(60fps 예산 16.7 ms) AV1 로 녹화한 mkv 가 0.4~0.65배속으로 돌았다(2026-12-06 실측 —
        /// 그때 판 4.13 의 FFmpeg 4.4 는 AV1 하드웨어 디코더가 아예 없었고, 5.1 의 소프트웨어도 17~23 ms). 하드웨어는 5~6 ms 이고 시각(PTS)·프레임 시크 위치는 소프트웨어와 같다
        /// (화소는 평균 1단계쯤 다르다 — 색 변환 경로). 다른 코덱은 그대로 소프트웨어다: 작은 H.264 는 하드웨어가 오히려 느리고(test4 1.4 → 2.2 ms),
        /// 디코딩 결과가 바뀌면 검출도 달라져 지난 실측과 견줄 수 없게 된다. GPU 가 AV1 을 못 풀면 OpenCV 가 가속 없이 열어 준다(HwAcceleration 0) — 그땐 처음 연 것을 그대로 쓴다
        /// </summary>
        public static VideoCapture OpenCapture(string path, bool hardware = true)
        {
            var cap = new VideoCapture(path);
            if (!hardware || !cap.IsOpened()) return cap;
            int fourcc = (int)cap.Get(VideoCaptureProperties.FourCC);
            string codec = string.Concat(Enumerable.Range(0, 4).Select(i => (char)((fourcc >> (8 * i)) & 0xFF))).ToUpperInvariant();
            if (codec != "AV01") return cap;

            VideoCapture? hw = null;
            try
            {
                hw = new VideoCapture(path, VideoCaptureAPIs.FFMPEG, [(int)VideoCaptureProperties.HwAcceleration, (int)VideoAccelerationType.Any]);
                if (hw.IsOpened() && hw.Get(VideoCaptureProperties.HwAcceleration) > 0)
                {
                    cap.Dispose();
                    return hw;
                }
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"하드웨어 디코딩으로 열기 실패: {ex.Message}"); }
            hw?.Dispose();
            return cap;
        }

        /// <summary>
        /// 목표 시각으로 간다 — 다음 <see cref="Read"/> 가 그 위치의 프레임을 준다.
        /// 메타데이터를 믿는 파일(CFR/mp4)은 PosFrames 사용(가장 안정적) — 메타데이터를 못 믿는 파일(VFR 경로)은 예외(_seekByGrab, 아래).
        /// grab 경로는 목표 시각까지 따라잡도록 _seekRefineTargetMs 를 남긴다 (프레임 시크 쪽의 _vfr 따라가기는 지금은 _seekByGrab 과 같은
        /// 조건이라 쓰이지 않지만, VFR 에 프레임 시크를 다시 쓰게 되더라도 키프레임 스냅을 따라잡도록 남겨 둔다). 캡처를 새로 열어 바꿀 수 있다
        /// </summary>
        public void Seek(double ms)
        {
            _seeked = true;
            _lastSeekTargetMs = Math.Max(0, ms);   // 프레임 시크가 VFR 에서 엉뚱한 곳에 섰으면 grab 으로 다시 간다 (Read 의 VFR 알아보기)

            if (_seekByGrab)
            {
                // 길이 정보가 없는 파일(브라우저 MediaRecorder 로 녹화한 webm 이 대표적)은 FRAME_COUNT 가 음수 쓰레기값이고,
                // OpenCV 가 시크 목표를 그 값으로 잘라 스트림이 망가진다: Set(PosFrames) 는 true 를 돌려주지만
                // 이후 Read 가 곧바로 실패해 EOF 로 보인다 (2026-09-23 실측). 길이는 있어도 fps 가 실제 속도가 아닌 파일
                // (타임베이스 값 1000 등)은 OpenCV 가 프레임을 그 fps 단위로 세어 엉뚱한 곳에 선다 (생성자 주석, 2026-10-31 실측).
                // 그래서 프레임 시크를 아예 쓰지 않는다 — 앞으로는 Read 의 따라가기(grab)로 가고, 뒤로는 파일을 다시 열어
                // 처음부터 따라간다 (길면 느리지만 정확. fps=1000 파일엔 옛 프레임 시크도 목표 시각의 3% 쯤 되는 앞쪽 키프레임부터
                // 프레임을 하나씩 디코딩했으므로 되감기 비용은 비슷하고, 앞으로 갈 땐 지금 위치부터라 오히려 덜 든다)
                // 지금 선 프레임(_lastPosMs)은 이미 지나갔다 — 다음 Read 는 그 뒤 프레임을 준다. 그래서 그 프레임의 시각(따라가기와 같은 여유 1 ms 까지)으로 가는 것도 되감기다:
                // 예전엔 '목표 < 지금 위치'일 때만 다시 열어, 보이는 프레임의 시각으로 다시 시크하면 다음 프레임(화면 녹화는 수 초 뒤일 수 있다)이 나오고
                // 마지막 프레임에선 끝(EOF)이 됐다(2026-12-18 리뷰 7번 — 셀프 테스트 ⑮ 16). 다시 연 뒤엔 읽은 프레임이 없으니(_passedFrame) 이어 온 시크가 또 열지 않는다
                if (_passedFrame ? ms <= _lastPosMs + 1.0 : ms < _lastPosMs)
                {
                    // 다시 열지 못하면(파일이 옮겨졌거나 지워짐 등) 지금 캡처로 계속한다.
                    // 예외가 재생 루프 밖으로 나가면 재생이 영구히 죽으므로 여기서 받는다
                    VideoCapture? reopened = null;
                    try { reopened = OpenCapture(Path, _hardware); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"시크용 다시 열기 실패: {ex.Message}"); }
                    if (reopened != null && reopened.IsOpened()) { _capture.Dispose(); _capture = reopened; _passedFrame = false; }
                    else reopened?.Dispose();
                }
                _seekRefineTargetMs = ms;
                return;
            }

            int frame = _fps > 0 ? (int)Math.Round(ms / 1000.0 * _fps) : 0;
            if (_totalFrames > 0 && frame > _totalFrames - 1) frame = _totalFrames - 1;
            if (frame < 0) frame = 0;

            _capture.Set(VideoCaptureProperties.PosFrames, frame);
            _currentFrameIdx = frame;
            _seekRefineTargetMs = _vfr ? ms : -1;
        }

        /// <summary>
        /// 다음 프레임을 <paramref name="frame"/> 에 읽고 그 영상 시각을 돌려준다. 시크 직후면 목표 시각까지 따라간다(grab 경로).
        /// <paramref name="interrupted"/> 가 참이 되면(새 시크·정지) 멀리 가는 따라가기를 그 자리에서 멈춘다(<see cref="FrameRead.Superseded"/>).
        /// </summary>
        public FrameRead Read(Mat frame, Func<bool> interrupted)
        {
            bool seeked = _seeked;   // 이 프레임은 시크로 얻은 것
            _seeked = false;
            double posMs = 0;
            bool ended = false, superseded = false, vfrFound = false;
            double reseekMs = double.NaN;

            bool ok = _capture.Read(frame) && !frame.Empty();
            // 시킹 직후 일시적 디코드 실패를 한 번 더 시도로 흡수
            if (!ok) ok = _capture.Read(frame) && !frame.Empty();

            if (!ok)
                ended = true;
            else if (_vfr)
            {
                posMs = _capture.Get(VideoCaptureProperties.PosMsec);  // VFR: 실제 타임스탬프

                // 시크 따라가기: 키프레임 스냅 지점(또는 지금 위치·파일 처음)에서 목표 시각까지
                // 디코딩 없이 grab()으로 따라잡은 뒤 마지막 프레임만 디코딩
                double target = _seekRefineTargetMs;
                if (target >= 0)
                {
                    bool grabbed = false;
                    int stalled = 0;
                    while (posMs + 1.0 < target)
                    {
                        // 멀리 가는 grab 은 수 초 걸릴 수 있다 (메타데이터를 못 믿는 파일(_seekByGrab)은 뒤로 갈 때 처음부터 따라간다).
                        // 그 사이 새 시크(슬라이더를 끄는 중)가 오면 여기서 멈추고 부르는 쪽이 새 목표로 간다 —
                        // 옛 목표까지 다 따라가지 않도록. 정지·종료도 마찬가지 (StopPlaybackAsync 가 끝까지 기다리게 된다)
                        if (interrupted()) { superseded = true; break; }
                        if (!_capture.Grab()) break;
                        grabbed = true;
                        double next = _capture.Get(VideoCaptureProperties.PosMsec);
                        // 시각이 늘지 않는 스트림(타임스탬프 없음 등)에서 끝없이 돌지 않게 한다. 횟수로 자르면
                        // (예전 20만 회) 긴 파일(60fps 55분 이상)에서 처음부터 따라가는 시크가 중간에 멈춰 엉뚱한 곳에 선다
                        stalled = next > posMs ? 0 : stalled + 1;
                        posMs = next;
                        if (stalled > 1000) break;
                    }
                    // grab 을 안 했으면 frame 은 이미 Read 가 디코딩한 그 프레임이다 (다시 변환할 필요 없음).
                    // 멈췄으면(superseded) 디코딩하지 않는다 — 예전엔 중간 프레임을 디코딩해 보이고 검출까지 한 뒤에야 새 시크로 갔다(2026-12-12 리뷰).
                    // 위치(_lastPosMs)는 따라간 곳 그대로 둔다 — 다음 시크가 앞으로 갈지 다시 열지를 그것으로 정한다
                    if (grabbed && !superseded && (!_capture.Retrieve(frame) || frame.Empty()))   // 참을 돌려주고도 빈 프레임일 수 있다 — 빈 것은 못 푼 것과 같다
                    {
                        // grab 한 프레임을 못 풀었다 — 그대로 두면 앞서 Read 가 푼 키프레임을 목표 시각으로 보인다. 다음 프레임을 한 번 더 읽고
                        // (위의 '한 번 더 시도'와 같다) 그것도 안 되면 끝으로 본다. 처음부터 끝으로 보지 않는 건 디코드가 한 번 삐끗한 곳을 '재생 완료'로 멈추지 않으려고
                        if (_capture.Read(frame) && !frame.Empty()) posMs = _capture.Get(VideoCaptureProperties.PosMsec);
                        else ended = true;
                    }
                    _seekRefineTargetMs = -1;
                }
                _lastPosMs = posMs;
                _passedFrame = true;
            }
            else
            {
                // 메타데이터를 믿은 파일(CFR 판정): 위치는 프레임의 실제 표시 시각(PTS — 앞 프레임보다 늘었을 때만 믿는다, 아니면 번호로 센 시각).
                // 고정 간격 파일은 둘이 같다(2026-11-28 실측: test1~6 · 사고 영상 6개 모두 어긋남 0 ms). 평균 fps·프레임 수는 정상인데 간격이
                // 일정하지 않은 파일(VFR — 휴대폰·NVR 녹화, 정지 구간이 드문 화면 녹화)은 번호로 센 시각이 실제와 몇 초씩 어긋나
                // 이벤트·CSV 시각이 틀렸고, 프레임 시크도 엉뚱한 곳에 섰다(OpenCV 는 프레임을 fps 간격으로 센다 — docs/playback.md).
                // 그래서 PTS 가 번호로 센 시각과 이어서(시크 직후는 한 번) 어긋나면 VFR 로 보고 메타데이터를 못 믿는 파일의 경로로 넘긴다:
                // 위치는 PTS(_vfr), 시크는 grab(_seekByGrab), 길이는 부르는 쪽이 실측으로 다시 잰다(VfrFound) — 2026-11-28 ChatGPT 리뷰 5번
                if (seeked) _cfrLastPts = -1;
                int currentFrameIdx = _currentFrameIdx++;
                double idxMs = currentFrameIdx / _fps * 1000.0;
                double pts = _capture.Get(VideoCaptureProperties.PosMsec);
                bool ptsOk = pts >= 0 && pts > _cfrLastPts;
                posMs = ptsOk ? pts : idxMs;
                if (ptsOk) _cfrLastPts = pts;
                _vfrSuspect = ptsOk && Math.Abs(pts - idxMs) > Math.Max(100.0, 2500.0 / _fps) ? _vfrSuspect + 1 : 0;
                if (_vfrSuspect >= (seeked ? 1 : 3))
                {
                    _vfrSuspect = 0;
                    _vfr = true;
                    _seekByGrab = true;
                    _lastPosMs = posMs;
                    _passedFrame = true;
                    vfrFound = true;
                    // 프레임 시크가 선 곳은 목표가 아니다 — 부르는 쪽이 grab 경로로 목표에 다시 간다
                    if (seeked) reseekMs = _lastSeekTargetMs;
                }
            }
            return new FrameRead(ended, posMs, superseded, vfrFound, reseekMs);
        }

        // 보고된 frameCount의 중간 지점으로 프레임 seek 했을 때 타임스탬프가 일관적인지 확인.
        // 일관적이면 frameCount/fps 메타데이터를 신뢰할 수 있어 느린 grab-scan을 생략한다.
        public static bool ProbeSeekConsistent(string path, double fps, double frameCount)
        {
            if (frameCount <= 0 || fps <= 0) return false;
            try
            {
                using var p = OpenCapture(path);
                if (!p.IsOpened()) return false;

                int target = (int)(frameCount / 2);
                p.Set(VideoCaptureProperties.PosFrames, target);
                if (!p.Grab()) return false;

                double actual = p.Get(VideoCaptureProperties.PosMsec);
                double expected = target / fps * 1000.0;
                return Math.Abs(actual - expected) <= Math.Max(2000.0, expected * 0.1);
            }
            catch
            {
                return false;
            }
        }

        // VFR/메타데이터 불량 파일: grab()으로 디코딩 없이 끝까지 훑어
        // 실제 총 프레임 수와 길이(ms)를 실측한다. (demux만 하므로 비교적 빠름)
        // stale 이 true 가 되면(다른 소스로 바뀜) 중간에 그만둔다 — 결과는 어차피 버려진다
        public static (int frames, double durationMs) ScanFrames(string path, Func<bool> stale)
        {
            try
            {
                using var scan = OpenCapture(path);
                if (!scan.IsOpened()) return (0, 0);

                int count = 0;
                double last = 0;
                while (scan.Grab())
                {
                    count++;
                    double m = scan.Get(VideoCaptureProperties.PosMsec);
                    if (m > last) last = m;
                    if ((count & 255) == 0 && stale()) return (0, 0);
                }
                return (count, last);
            }
            catch
            {
                return (0, 0);
            }
        }

        public void Dispose() => _capture.Dispose();
    }
}

using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using OpenCvSharp;
using DetectView;

// ⑮ 파일 읽기 (VideoFileReader — 2026-12-13 재생 루프·파일 열기에서 꺼냈다). 예전엔 시크가 선 자리·프레임 시각·VFR 알아보기를 UI 테스트(Test-FilePlayback · Test-VfrPlayback)로만 볼 수 있었다.
// 기준은 OpenCV 로 처음부터 그냥 읽은 것(프레임마다 PosMsec 와 화소 MD5)이다 — 읽는 쪽이 시크로 준 프레임이 '그 시각에 처음부터 읽어 갔으면 나왔을 프레임'과 화소까지 같은지 본다.
// 영상: 고정 간격은 그 자리에서 만들고(mp4v 30fps 120장), 메타데이터를 못 믿는 세 종류와 프레임 없는 파일은 저장소의 tests/ui/media 표본(docs/playback.md 'VFR 판정 · 시크 전략')을 쓴다. GPU·모델 없음.
// 보지 않는 것: AV1 하드웨어 디코딩(표본이 없다), 시크 요청을 꺼내는 순서·SAHI 와의 짝맞춤(재생 루프에 남아 있다 — UI 테스트가 본다)
//   readseek <영상> [초 ...]   한 영상의 판정과 시크가 선 자리를 기준과 견줘 찍는다(손으로 볼 때)
static class ReaderCheck
{
    private readonly record struct Ref(double Ms, string Hash);
    private static readonly Func<bool> Never = () => false;
    private static byte[] _buf = [];

    private static string Hash(Mat m)
    {
        int len = checked((int)(m.Total() * m.ElemSize()));
        if (_buf.Length < len) _buf = new byte[len];
        Marshal.Copy(m.Data, _buf, 0, len);
        return Convert.ToHexString(MD5.HashData(_buf.AsSpan(0, len)));
    }

    // 기준: 읽는 쪽을 거치지 않고 OpenCV 로 처음부터 끝까지 (앱과 같은 소프트웨어 디코더 — 표본에 AV1 은 없다)
    private static List<Ref> Reference(string path)
    {
        var list = new List<Ref>();
        using var cap = new VideoCapture(path);
        using var frame = new Mat();
        while (cap.Read(frame) && !frame.Empty()) list.Add(new Ref(cap.Get(VideoCaptureProperties.PosMsec), Hash(frame)));
        return list;
    }

    // grab 으로 가는 시크가 서야 할 프레임: start 부터 '시각 + 1 ms ≥ 목표'인 첫 프레임 (없으면 마지막)
    private static int GrabTarget(List<Ref> rf, int start, double targetMs)
    {
        int i = Math.Min(start, rf.Count - 1);
        while (i < rf.Count - 1 && rf[i].Ms + 1.0 < targetMs) i++;
        return i;
    }

    private static int IndexOf(List<Ref> rf, string hash, double ms)
    {
        for (int i = 0; i < rf.Count; i++) if (rf[i].Hash == hash && Math.Abs(rf[i].Ms - ms) < 0.5) return i;
        return -1;
    }

    private static string Sec(double ms) => (ms / 1000).ToString("0.000", CultureInfo.InvariantCulture);

    public static void SelfTest(Action<bool, string> check)
    {
        Console.WriteLine("⑮ 파일 읽기 (VideoFileReader — 시크가 선 자리 · 프레임 시각 · VFR 알아보기, 2026-12-13)");
        string media = Path.Combine(RepoPaths.Root, "tests", "ui", "media");
        string dir = Path.Combine(Path.GetTempPath(), "reader-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        using var frame = new Mat();
        try
        {
            // ---------- 고정 간격(CFR) — 메타데이터를 믿고 프레임 시크 ----------
            string cfr = Path.Combine(dir, "cfr.mp4");
            MakeCfr(cfr, 120, 30);
            var rc = Reference(cfr);
            check(rc.Count == 120 && rc.Select(r => r.Hash).Distinct().Count() == 120, $"(준비) 고정 간격 영상 120장이 서로 다른 프레임으로 읽힌다 — {rc.Count}장");
            using (var r = VideoFileReader.Open(cfr)!)
            {
                check(r.MetaReliable && !r.Vfr && !r.SeekByGrab && Math.Abs(r.MetaDurationMs - 4000) < 1 && r.FrameWidth == 320 && r.FrameHeight == 240,
                    $"1) 고정 간격: 메타데이터를 믿는다 — fps {r.MetaFps:0.##} · {r.MetaFrameCount:0}장 · 길이 {Sec(r.MetaDurationMs)}초 · {r.FrameWidth:0}×{r.FrameHeight:0}");
                int n = 0, bad = 0; bool vfr = false;
                FrameRead fr;
                while (!(fr = r.Read(frame, Never)).Ended)
                {
                    if (n >= rc.Count || Hash(frame) != rc[n].Hash || Math.Abs(fr.PosMs - rc[n].Ms) > 0.5) bad++;
                    vfr |= fr.VfrFound;
                    n++;
                }
                check(n == rc.Count && bad == 0 && !vfr, $"2) 고정 간격: 처음부터 읽은 {n}장의 화소·시각이 기준과 같고 VFR 로 보지 않는다 (어긋남 {bad})");

                // 끝에 닿은 뒤 처음으로 (EOF 뒤 재생) → 앞 · 뒤 · 끝 바로 앞
                var notes = new List<string>(); bool ok = true;
                foreach (double t in new[] { 0.0, 2000, 500, 3900, 1234 })
                {
                    r.Seek(t);
                    fr = r.Read(frame, Never);
                    int want = Math.Clamp((int)Math.Round(t / 1000 * 30), 0, rc.Count - 1);
                    int got = fr.Ended ? -1 : IndexOf(rc, Hash(frame), fr.PosMs);
                    var next = r.Read(frame, Never);
                    int gotNext = next.Ended ? -1 : IndexOf(rc, Hash(frame), next.PosMs);
                    ok &= got == want && gotNext == want + 1 && !fr.VfrFound && !fr.Superseded;
                    notes.Add($"{Sec(t)}→{got}(+{gotNext - got})");
                }
                check(ok, $"3) 고정 간격: 시크(끝 뒤 처음으로 · 앞 · 뒤)가 그 번호의 프레임에 서고 이어 읽으면 다음 프레임 — {string.Join(" · ", notes)}");

                r.Seek(10_000);
                fr = r.Read(frame, Never);
                int last = fr.Ended ? -1 : IndexOf(rc, Hash(frame), fr.PosMs);
                var after = r.Read(frame, Never);
                check(last == rc.Count - 1 && after.Ended, $"4) 고정 간격: 끝 너머로 시크하면 마지막 프레임에 서고 그다음은 끝 — 프레임 {last} · 다음 {(after.Ended ? "끝" : "프레임")}");
            }

            // ---------- 길이 정보 없는 webm — 위치는 PTS, 시크는 grab (뒤로는 다시 열기) ----------
            string nodur = Path.Combine(media, "vfr60_nodur.webm");
            var rn = Reference(nodur);
            using (var r = VideoFileReader.Open(nodur)!)
            {
                check(!r.MetaReliable && r.Vfr && r.SeekByGrab && r.MetaDurationMs == 0 && rn.Count == 1200,
                    $"5) 길이 없는 webm: 메타데이터를 믿지 않는다 — FRAME_COUNT {r.MetaFrameCount:0.###e0} · 실제 {rn.Count}장");
                int n = 0, bad = 0;
                FrameRead fr;
                while (!(fr = r.Read(frame, Never)).Ended)
                {
                    if (n >= rn.Count || Hash(frame) != rn[n].Hash || Math.Abs(fr.PosMs - rn[n].Ms) > 0.5) bad++;
                    n++;
                }
                check(n == rn.Count && bad == 0, $"6) 길이 없는 webm: 처음부터 읽은 {n}장이 기준과 같다 (어긋남 {bad})");

                var notes = new List<string>(); bool ok = true;
                int at = rn.Count - 1;   // 지금 선 프레임 (끝까지 읽었다)
                foreach (double t in new[] { 0.0, 5000, 2000, 12_300, 12_400, 30 })
                {
                    bool back = t < rn[at].Ms;
                    r.Seek(t);
                    fr = r.Read(frame, Never);
                    int want = GrabTarget(rn, back ? 0 : at + 1, t);
                    int got = fr.Ended ? -1 : IndexOf(rn, Hash(frame), fr.PosMs);
                    ok &= got == want && !fr.Superseded && !fr.VfrFound;
                    notes.Add($"{Sec(t)}→{(got < 0 ? "끝" : Sec(rn[got].Ms))}{(back ? "(다시 엶)" : "")}");
                    if (got >= 0) at = got;
                }
                check(ok, $"7) 길이 없는 webm: 시크(끝 뒤 처음으로 · 앞 · 뒤 · 앞)가 '목표 − 1 ms 이상인 첫 프레임'에 서고 화소가 기준과 같다 — {string.Join(" · ", notes)}");

                // 멀리 가는 따라가기 도중 새 시크가 왔다 — 100장 따라간 곳에서 멈추고, 그 뒤 새 목표로는 제대로 간다
                r.Seek(0); r.Read(frame, Never);
                int calls = 0;
                r.Seek(15_000);
                fr = r.Read(frame, () => ++calls > 100);
                r.Seek(3000);   // 따라간 곳(1 + 100장째)보다 뒤라 다시 열지 않고 이어 간다
                var fr2 = r.Read(frame, Never);
                int got2 = fr2.Ended ? -1 : IndexOf(rn, Hash(frame), fr2.PosMs);
                check(fr.Superseded && !fr.Ended && got2 == GrabTarget(rn, 102, 3000),
                    $"8) 길이 없는 webm: 따라가던 중 멈추면 '멈췄다'고 알리고({Sec(fr.PosMs)}초에서), 새 목표 3초엔 제대로 선다 — {(got2 < 0 ? "끝" : Sec(rn[got2].Ms))}초");

                var (sf, sd) = VideoFileReader.ScanFrames(nodur, Never);
                check(sf == rn.Count && Math.Abs(sd - rn[^1].Ms) < 0.5 && !VideoFileReader.ProbeSeekConsistent(nodur, r.MetaFps, r.MetaFrameCount),
                    $"9) 길이 없는 webm: 길이 분석(grab 스캔)이 {sf}장 · {Sec(sd)}초 — 기준과 같고, 시크 탐침은 통과하지 않는다");
                (sf, sd) = VideoFileReader.ScanFrames(nodur, () => true);
                check(sf == 0 && sd == 0, "10) 길이 분석은 소스가 바뀌면(stale) 중간에 그만두고 결과를 내지 않는다");
            }

            // ---------- 길이는 있지만 fps 가 타임베이스 값(1000) ----------
            string f1000 = Path.Combine(media, "vfr_fps1000_dur.webm");
            var r1 = Reference(f1000);
            using (var r = VideoFileReader.Open(f1000)!)
            {
                var notes = new List<string>(); bool ok = !r.MetaReliable && r.SeekByGrab;
                int at = -1;
                foreach (double t in new[] { 16_000.0, 13_000, 9000 })
                {
                    bool back = at >= 0 && t < r1[at].Ms;
                    r.Seek(t);
                    var fr = r.Read(frame, Never);
                    int want = GrabTarget(r1, back ? 0 : at + 1, t);
                    int got = fr.Ended ? -1 : IndexOf(r1, Hash(frame), fr.PosMs);
                    ok &= got == want;
                    notes.Add($"{Sec(t)}→{(got < 0 ? "끝" : Sec(r1[got].Ms))}");
                    if (got >= 0) at = got;
                }
                check(ok, $"11) fps=1000 webm(FPS {r.MetaFps:0} · FRAME_COUNT {r.MetaFrameCount:0} · 실제 {r1.Count}장): 프레임 시크 없이 grab 으로 목표에 선다 — {string.Join(" · ", notes)}");
            }

            // ---------- 평균 fps·프레임 수는 정상인데 간격이 일정하지 않음 — 믿고 열었다가 재생 중 VFR 로 드러난다 ----------
            string cfrmeta = Path.Combine(media, "vfr_cfrmeta.mp4");
            var rm = Reference(cfrmeta);
            using (var r = VideoFileReader.Open(cfrmeta)!)
            {
                bool reliableAtOpen = r.MetaReliable && !r.Vfr;
                int n = 0, bad = 0, foundAt = -1, founds = 0; bool reseek = false;
                FrameRead fr;
                while (!(fr = r.Read(frame, Never)).Ended)
                {
                    if (n >= rm.Count || Hash(frame) != rm[n].Hash || Math.Abs(fr.PosMs - rm[n].Ms) > 0.5) bad++;
                    if (fr.VfrFound) { founds++; if (foundAt < 0) foundAt = n; reseek |= !double.IsNaN(fr.ReseekMs); }
                    n++;
                }
                check(reliableAtOpen && founds == 1 && !reseek && r.Vfr && r.SeekByGrab && r.MetaReliable && n == rm.Count && bad == 0,
                    $"12) 간격이 고르지 않은 mp4: 믿고 열었다가 {foundAt + 1}번째 프레임({(foundAt < 0 ? "-" : Sec(rm[foundAt].Ms))}초)에서 VFR 로 알아본다(한 번) — 그 앞뒤 {n}장의 시각은 모두 PTS (어긋남 {bad})");
            }
            using (var r = VideoFileReader.Open(cfrmeta)!)
            {
                // 연 직후(아직 CFR 로 믿는 채) 9.2초로 시크 — 프레임 시크는 엉뚱한 곳에 선다. 그 한 장에서 VFR 로 알아보고 같은 목표로 다시 가라고 알린다
                r.Seek(9200);
                var fr = r.Read(frame, Never);
                double stoodMs = fr.PosMs;
                bool told = fr.VfrFound && fr.ReseekMs == 9200 && r.SeekByGrab;
                r.Seek(told ? fr.ReseekMs : 9200);
                var fr2 = r.Read(frame, Never);
                int got = fr2.Ended ? -1 : IndexOf(rm, Hash(frame), fr2.PosMs);
                check(told && got == GrabTarget(rm, 0, 9200) && !fr2.VfrFound,
                    $"13) 간격이 고르지 않은 mp4: 시크 직후 한 장({Sec(stoodMs)}초에 섰다)에서 알아보고 다시 시크하라 알린다 → grab 으로 {(got < 0 ? "끝" : Sec(rm[got].Ms))}초에 선다");
            }

            // ---------- 프레임 없는 파일 ----------
            string noframes = Path.Combine(media, "noframes.avi");
            using (var r = VideoFileReader.Open(noframes))
            {
                bool ended = r != null && r.Read(frame, Never).Ended;
                check(ended, $"14) 프레임 없는 파일: 열리되 첫 읽기가 '끝'이다 (앱은 '재생 완료' 대신 못 읽었다고 알린다) — {(r == null ? "열리지 않음" : "열림")}");
            }
            check(VideoFileReader.Open(Path.Combine(dir, "없는파일.mp4")) == null, "15) 없는 파일은 null (예외 없음)");

            // ---------- 지금 보이는 프레임의 시각으로 다시 시크 (2026-12-18 리뷰 7번) ----------
            // 예전엔 '목표 < 지금 위치'일 때만 다시 열어, 같은 시각이면 다음 프레임(화면 녹화는 수 초 뒤일 수 있다)이 나오고 마지막 프레임에선 끝(EOF)이 됐다
            {
                var notes = new List<string>(); bool ok = true;
                foreach (var (path, rf, t) in new (string, List<Ref>, double)[] { (nodur, rn, 5000.0), (cfrmeta, rm, 9500.0), (f1000, r1, 16_009.0) })
                {
                    using var r = VideoFileReader.Open(path)!;
                    int At(FrameRead fr) => fr.Ended ? -1 : IndexOf(rf, Hash(frame), fr.PosMs);
                    string Name(int i) => i < 0 ? "끝" : Sec(rf[i].Ms);
                    for (int k = 0; k < 40; k++) r.Read(frame, Never);   // 재생하다 시크한다 — 간격이 고르지 않은 mp4 는 그사이 VFR 로 드러난다
                    r.Seek(t);
                    var a = r.Read(frame, Never);
                    int ia = At(a);
                    var again = new List<int>();
                    for (int k = 0; k < 3 && ia >= 0; k++) { r.Seek(rf[ia].Ms); again.Add(At(r.Read(frame, Never))); }
                    r.Seek(rf[^1].Ms);
                    int last1 = At(r.Read(frame, Never));
                    r.Seek(rf[^1].Ms);
                    int last2 = At(r.Read(frame, Never));
                    ok &= r.SeekByGrab && ia >= 0 && again.Count == 3 && again.All(i => i == ia) && last1 == rf.Count - 1 && last2 == rf.Count - 1;
                    notes.Add($"{Path.GetFileName(path)} {Name(ia)} → {string.Join(" → ", again.Select(Name))} · 마지막 {Name(last1)} → {Name(last2)}");
                }
                check(ok, $"16) 지금 프레임의 시각으로 거듭 시크해도 같은 프레임(마지막 프레임도 끝이 아니라 그 프레임): {string.Join(" / ", notes)}");
            }
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    // 고정 간격 합성 영상: 프레임마다 밝기 띠와 움직이는 네모가 달라 손실 압축 뒤에도 서로 다른 프레임으로 읽힌다
    private static void MakeCfr(string path, int frames, double fps)
    {
        const int W = 320, H = 240;
        using var writer = new VideoWriter(path, VideoWriter.FourCC('m', 'p', '4', 'v'), fps, new Size(W, H));
        if (!writer.IsOpened()) throw new InvalidOperationException("합성 영상을 쓸 수 없습니다(mp4v)");
        using var img = new Mat(H, W, MatType.CV_8UC3);
        for (int i = 0; i < frames; i++)
        {
            img.SetTo(new Scalar(40 + i, 90, 200 - i));
            Cv2.Rectangle(img, new Rect(10 + i * 2, 60 + (i % 7) * 8, 48, 48), new Scalar(255, 255 - i * 2, i * 2), -1);
            Cv2.Rectangle(img, new Rect(0, H - 24, (i + 1) * W / frames, 24), new Scalar(255, 255, 255), -1);
            writer.Write(img);
        }
    }

    // readseek <영상> [초 ...]
    public static int Run(string[] args)
    {
        if (args.Length < 1) { Console.WriteLine("사용법: readseek <영상> [초 ...]"); return 2; }
        var rf = Reference(args[0]);
        using var r = VideoFileReader.Open(args[0]);
        if (r == null) { Console.WriteLine("열 수 없습니다"); return 1; }
        Console.WriteLine($"{Path.GetFileName(args[0])}: FPS {r.MetaFps:0.###} · FRAME_COUNT {r.MetaFrameCount:0.###} · {r.FrameWidth:0}×{r.FrameHeight:0} · 메타데이터 {(r.MetaReliable ? "믿음" : "못 믿음")} · " +
                          $"기준 {rf.Count}장 · 끝 {(rf.Count > 0 ? Sec(rf[^1].Ms) : "-")}초");
        using var frame = new Mat();
        foreach (string a in args.Skip(1))
        {
            double t = double.Parse(a, CultureInfo.InvariantCulture) * 1000;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            r.Seek(t);
            var fr = r.Read(frame, Never);
            if (fr.VfrFound && !double.IsNaN(fr.ReseekMs))
            {
                Console.WriteLine($"  {Sec(t)}초: 프레임 시크가 {Sec(fr.PosMs)}초에 섰다 — VFR 로 알아보고 grab 으로 다시");
                r.Seek(fr.ReseekMs);
                fr = r.Read(frame, Never);
            }
            int got = fr.Ended ? -1 : IndexOf(rf, Hash(frame), fr.PosMs);
            Console.WriteLine($"  {Sec(t)}초 → {(fr.Ended ? "끝" : $"{Sec(fr.PosMs)}초")} · 기준 프레임 {(got < 0 ? "없음" : got.ToString())} · {sw.Elapsed.TotalMilliseconds:0} ms{(r.Vfr ? " · grab" : "")}");
        }
        return 0;
    }
}

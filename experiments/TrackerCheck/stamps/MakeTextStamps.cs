#:package OpenCvSharp4@4.13.0.20260302
#:package OpenCvSharp4.runtime.win@4.13.0.20260302
// 셀프 테스트 합성 장면의 덧씌운 글자를 '도장'으로 굽는다 — OpenCV 4.13 의 PutText 가 그린 그대로.
//   dotnet run MakeTextStamps.cs            (이 폴더에서 — text_stamps.bin 을 다시 만든다. 내용이 같으면 바이트까지 같다)
//
// 왜: OpenCV 5 는 PutText 의 글꼴 엔진이 바뀌어 같은 인자로도 글자가 다르게(더 굵고 크게) 그려진다(2026-12-06 실측 — 같은 글자의 바탕 아닌 화소 1433 → 2462).
// 셀프 테스트 ⑫·⑬ 의 장면은 4.x 의 글자 모양에 맞춰 조건을 잡은 것이라(글자만으로 맞는 인라이어 수 등) 글자가 바뀌면 시험하려던 상황이 달라진다 —
// 앱 코드는 PutText 를 쓰지 않는다. 그래서 글자는 OpenCV 판과 무관하게 여기서 구운 도장을 찍는다(TextStamps.Apply).
//
// 도장 = 화소마다 '바탕 값(0~255) → 그린 뒤 값' 표. 안티에일리어싱은 바탕과 섞이고(겹친 획은 여러 번) 반올림이 끼어 알파 한 장으로는 화소까지 같게 못 만든다.
// 글자 색이 검정·흰색뿐이라 세 채널이 같은 표를 쓴다. 표가 항등인 화소는 넣지 않고, 같은 표는 한 번만 넣는다.
// 글자·자리·크기를 바꾸려면 아래 Stamps 를 고치고 다시 굽는다(이 파일은 4.13 을 직접 참조한다 — 저장소의 판과 무관).
using System.IO.Compression;
using OpenCvSharp;

var stamps = new (string Name, int W, int H, Action<Mat> Draw)[]
{
    // PoseCheck.Render 의 overlay — 검은 테두리(굵기 7) 위에 흰 글자(굵기 2), 안티에일리어싱
    ("pose-overlay", 960, 540, img =>
    {
        var texts = new (string, Point, double)[] { ("BRANCH 07", new(36, 60), 1.3), ("v DAEGU", new(26, 375), 1.3), ("GWANGJU 12.8 ^", new(706, 345), 1.1), ("LINE 90  BRIDGE 3", new(226, 510), 1.4) };
        foreach (var (s, p, sc) in texts)
        {
            Cv2.PutText(img, s, p, HersheyFonts.HersheySimplex, sc, Scalar.Black, 7, LineTypes.AntiAlias);
            Cv2.PutText(img, s, p, HersheyFonts.HersheySimplex, sc, Scalar.White, 2, LineTypes.AntiAlias);
        }
    }),
    // ViewsCheck.Scene 의 고정 글자 (1280×720)
    ("views-scene", 1280, 720, img =>
    {
        Cv2.PutText(img, "CCTV 01  NORTH", new Point(30, 50), HersheyFonts.HersheySimplex, 1.2, Scalar.White, 3);
        Cv2.PutText(img, "2026-11-03 10:00:00", new Point(1280 - 430, 720 - 30), HersheyFonts.HersheySimplex, 1.0, Scalar.White, 2);
    }),
};

using var ms = new MemoryStream();
using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
{
    w.Write("TST1"u8);
    w.Write(stamps.Length);
    foreach (var (name, W, H, draw) in stamps)
    {
        // 바탕 값 v 마다 한 번 그려 화소별 결과를 모은다
        var outv = new byte[256][];
        for (int v = 0; v < 256; v++)
        {
            using var img = new Mat(H, W, MatType.CV_8UC3, new Scalar(v, v, v));
            draw(img);
            var bgr = new byte[W * H * 3];
            System.Runtime.InteropServices.Marshal.Copy(img.Data, bgr, 0, bgr.Length);
            var one = new byte[W * H];
            for (int i = 0; i < one.Length; i++)
            {
                if (bgr[i * 3] != bgr[i * 3 + 1] || bgr[i * 3] != bgr[i * 3 + 2]) throw new InvalidOperationException($"{name}: 채널마다 결과가 다르다 (v={v}, 화소 {i})");
                one[i] = bgr[i * 3];
            }
            outv[v] = one;
        }
        var tables = new List<byte[]>();
        var index = new Dictionary<string, int>();
        var pix = new List<(int Off, int Table)>();
        for (int i = 0; i < W * H; i++)
        {
            var t = new byte[256];
            bool identity = true;
            for (int v = 0; v < 256; v++) { t[v] = outv[v][i]; identity &= t[v] == v; }
            if (identity) continue;
            string key = Convert.ToBase64String(t);
            if (!index.TryGetValue(key, out int ti)) { ti = tables.Count; tables.Add(t); index[key] = ti; }
            pix.Add((i, ti));
        }
        w.Write(name); w.Write(W); w.Write(H);
        w.Write(tables.Count); foreach (var t in tables) w.Write(t);
        w.Write(pix.Count); foreach (var (off, ti) in pix) { w.Write(off); w.Write(ti); }
        Console.WriteLine($"{name}: {W}x{H} · 바뀌는 화소 {pix.Count} · 표 {tables.Count}");
    }
}
string outPath = Path.Combine(AppContext.GetData("EntryPointFileDirectoryPath") as string ?? Directory.GetCurrentDirectory(), "text_stamps.bin");
using (var f = File.Create(outPath))
using (var gz = new GZipStream(f, CompressionLevel.SmallestSize))
    gz.Write(ms.GetBuffer(), 0, (int)ms.Length);
Console.WriteLine($"{outPath}: {new FileInfo(outPath).Length:N0} 바이트 (풀면 {ms.Length:N0}) — OpenCV {Cv2.GetVersionString()}");

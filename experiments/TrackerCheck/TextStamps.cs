using System.IO.Compression;
using System.Reflection;
using OpenCvSharp;

/// <summary>
/// 셀프 테스트 합성 장면의 덧씌운 글자 — PutText 로 그리지 않고 OpenCV 4.13 이 그린 결과를 구워 둔 '도장'을 찍는다.
/// OpenCV 5 는 PutText 의 글꼴 엔진이 바뀌어 같은 인자로도 글자 모양이 달라지고(더 굵고 크다), ⑫·⑬ 의 장면 조건(글자만으로 맞는 인라이어 수 등)이
/// 그 모양에 기대고 있어 글자가 바뀌면 시험하려던 상황이 달라진다(2026-12-06 — 5.1 로 올리자 ⑬ 다섯이 실패. 앱 코드는 PutText 를 쓰지 않는다).
/// 도장은 화소마다 '바탕 값 → 그린 뒤 값' 표라 어떤 바탕 위에서도 4.13 의 PutText 와 화소까지 같다. 굽는 도구·형식은 stamps/MakeTextStamps.cs
/// </summary>
static class TextStamps
{
    private sealed record Stamp(int W, int H, byte[][] Tables, int[] Offsets, int[] TableOf);

    private static readonly Lazy<Dictionary<string, Stamp>> All = new(Load);

    private static Dictionary<string, Stamp> Load()
    {
        using var res = Assembly.GetExecutingAssembly().GetManifestResourceStream("text_stamps.bin")
                        ?? throw new InvalidOperationException("포함 리소스 text_stamps.bin 이 없습니다 (TrackerCheck.csproj)");
        using var gz = new GZipStream(res, CompressionMode.Decompress);
        using var r = new BinaryReader(gz);
        if (!r.ReadBytes(4).AsSpan().SequenceEqual("TST1"u8)) throw new InvalidDataException("text_stamps.bin 형식이 다릅니다");
        var all = new Dictionary<string, Stamp>();
        int n = r.ReadInt32();
        for (int s = 0; s < n; s++)
        {
            string name = r.ReadString();
            int w = r.ReadInt32(), h = r.ReadInt32();
            var tables = new byte[r.ReadInt32()][];
            for (int i = 0; i < tables.Length; i++) tables[i] = r.ReadBytes(256);
            int count = r.ReadInt32();
            var off = new int[count]; var tab = new int[count];
            for (int i = 0; i < count; i++) { off[i] = r.ReadInt32(); tab[i] = r.ReadInt32(); }
            all[name] = new Stamp(w, h, tables, off, tab);
        }
        return all;
    }

    /// <summary>img(8비트 3채널, 도장과 같은 크기)에 도장을 찍는다 — 구울 때의 PutText 호출들을 그 자리에서 한 것과 같다</summary>
    public static unsafe void Apply(Mat img, string name)
    {
        var st = All.Value[name];
        if (img.Type() != MatType.CV_8UC3 || img.Width != st.W || img.Height != st.H)
            throw new ArgumentException($"도장 {name} 은 {st.W}×{st.H} 8비트 3채널용입니다 (받은 것: {img.Width}×{img.Height} {img.Type()})");
        byte* data = (byte*)img.Data;
        long step = img.Step();
        for (int i = 0; i < st.Offsets.Length; i++)
        {
            int o = st.Offsets[i];
            byte* p = data + (o / st.W) * step + (o % st.W) * 3;
            byte[] t = st.Tables[st.TableOf[i]];
            p[0] = t[p[0]]; p[1] = t[p[1]]; p[2] = t[p[2]];
        }
    }
}

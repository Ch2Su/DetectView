using System.Globalization;
using System.Text;
using OpenCvSharp;
using YoloDotNet;
using DetectView;
using Tracker = DetectView.Tracker;   // OpenCvSharp.Tracker 와 겹친다

// tracks: 영상 하나를 앱의 파일 재생 루프와 같은 분석 단계(AnalysisPipeline — 검출 → 같은 자리 중복 제거 → 화면 전환 감지 · 뷰 지켜보기 → 추적기)로 돌려 프레임마다 추적된 박스를 JSONL 로 남긴다.
// experiments/PixelRule/track_tokens.py 가 이것을 차마다 궤적 토큰으로 바꾼다 — 돌발 영상(라벨링 도구가 받는 30초 클립)이 쌓이면 '돌발인가'를 좌표로 배우게 하려는 준비다.
// 앱과 다른 점: 구역이 없어 구역 이벤트 · 유고 규칙은 아무것도 내지 않는다(임의의 카메라엔 구역이 없다 — 있으면 파이썬 쪽이 <영상>.roi.json 을 읽는다), 영상은 앱과 같은 VideoFileReader 로 읽되(프레임 시각이 같다) 늘 소프트웨어로 푼다(AV1 하드웨어 디코딩 없음 — GPU·드라이버와 상관없이 같은 화소),
// 뷰 등록부는 빈 채로 시작한다(구역 파일의 뷰를 읽지 않는다 — 여기서 쓰는 것은 '언제 추적기에 넣지 않고 언제 비우는가'뿐).
//   첫 줄:   {"video":"test4.mp4","fw":1280,"fh":720,"fps":30,"from_ms":0,"to_ms":null,"model":"…"}
//   프레임:  {"f":0,"ms":0,"seg":0,"state":"ok","dets":[[id,"truck",0.91,x,y,w,h,1],…]}
//            state: ok = 추적기에 넣었다 · moving = 화면이 움직이는 중(박스에 번호 없음 — id 0) · blank = 검게 끊긴 구간. seg 는 추적기를 비울 때마다(화면 전환) 는다
// 사용: tracks <영상> <출력.jsonl> [From=초] [To=초] [Model=경로.onnx] [Gpu=순번]      Model 을 안 주면 저장소의 best.onnx(앱 모델), Gpu 를 안 주면 앱이 고르는 장
//       frame <영상> <출력.png> <초>      그 시각의 프레임 한 장(그림 그대로) — track_tokens.py sheet 가 그 위에 트랙 번호를 그린다(정답 점을 찍을 차를 고르려고)
internal static class TrackExport
{
    public static int Run(string[] args, Func<string?, int?, Yolo> openModel, Func<Yolo, Mat, List<Det>> detect)
    {
        var paths = args.Where(a => !a.Contains('=')).ToArray();
        if (paths.Length < 2)
        {
            Console.WriteLine("사용법: tracks <영상> <출력.jsonl> [From=초] [To=초] [Model=경로.onnx] [Gpu=순번]");
            return 2;
        }
        double Opt(string key, double fallback)
        {
            string? v = args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
            return v == null ? fallback : double.Parse(v[(key.Length + 1)..], CultureInfo.InvariantCulture) * 1000;
        }
        string? Text(string key) => args.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase))?[(key.Length + 1)..];
        string? model = Text("Model");
        int? gpu = Text("Gpu") is string g ? int.Parse(g, CultureInfo.InvariantCulture) : null;
        if (model != null && !File.Exists(model)) throw new FileNotFoundException(model);   // 틀린 경로로 앱 모델을 재고 있는 줄 모르게
        double fromMs = Opt("From", 0), toMs = Opt("To", double.PositiveInfinity);

        using var reader = VideoFileReader.Open(paths[0], hardware: false) ?? throw new FileNotFoundException(paths[0]);
        int fw = (int)reader.FrameWidth, fh = (int)reader.FrameHeight;
        Func<bool> never = () => false;
        using var yolo = openModel(model, gpu);
        var meta = yolo.OnnxModel?.CustomMetaData;

        using var views = new ViewRegistry();
        double nowMs = 0;
        // 뷰 처리 오류는 앱처럼 알리고 이어 간다. 추적기 오류는 앱은 넘기지만(재생을 잇는다) 여기선 멈춘다 — 조용히 번호 없는 박스를 적지 않게
        using var pipeline = new AnalysisPipeline(file: true, views)
        {
            OnError = (what, ex) => { if (what == "뷰 처리") Console.WriteLine($"뷰 처리 오류 {nowMs / 1000:0.00}초: {ex.Message}"); else throw new InvalidOperationException($"{what} 오류 {nowMs / 1000:0.00}초", ex); },
            OnNote = _ => { },
        };
        ZoneShape[] noZones = [];
        using var frame = new Mat();
        using var bgra = new Mat();
        var inv = CultureInfo.InvariantCulture;
        int n = 0, written = 0, seg = 0, moving = 0, blank = 0, boxes = 0;
        var ids = new HashSet<int>();
        var sw = System.Diagnostics.Stopwatch.StartNew();

        using (var w = new StreamWriter(paths[1], false, new UTF8Encoding(false)) { NewLine = "\n" })
        {
            w.WriteLine(string.Create(inv, $"{{\"video\":{Json(Path.GetFileName(paths[0]))},\"fw\":{fw},\"fh\":{fh},\"fps\":{reader.MetaFps:R},\"from_ms\":{fromMs:R}," +
                                           $"\"to_ms\":{(double.IsInfinity(toMs) ? "null" : toMs.ToString("R", inv))},\"model\":{Json($"{meta?.GetValueOrDefault("description")} · {meta?.GetValueOrDefault("date")}")}}}"));
            // 시작 위치까지는 디코딩만 한다(Set(PosFrames) 는 메타데이터를 못 믿는 파일에서 스트림을 망가뜨린다 — 루트 CLAUDE.md '파일 재생 · 시크')
            for (; ; n++)
            {
                var read = reader.Read(frame, never);
                if (read.Ended) break;
                double ms = read.PosMs;   // 앱 재생 루프와 같은 시각 (같은 코드)
                if (ms < fromMs) continue;
                if (ms > toMs) break;

                Cv2.CvtColor(frame, bgra, ColorConversionCodes.BGR2BGRA);
                List<Det> dets = DuplicateBoxes.Remove(detect(yolo, bgra));

                // 앱 재생 루프와 같은 분석 단계: 움직이는 중이면 추적기에 넣지 않고, 전환이면 비운 뒤 넣는다
                nowMs = ms;
                var step = pipeline.Step(new AnalysisInput(frame, dets, ms, ms, noZones));
                dets = step.Dets;
                if (step.ViewChanged) seg++;
                string state = "ok";
                if (!step.Fed)
                {
                    state = step.Badge == SceneBadgeKind.Blank ? "blank" : "moving";
                    if (state == "blank") blank++; else moving++;
                }

                var sb = new StringBuilder();
                sb.Append(inv, $"{{\"f\":{n},\"ms\":{ms:R},\"seg\":{seg},\"state\":\"{state}\",\"dets\":[");
                for (int i = 0; i < dets.Count; i++)
                {
                    Det d = dets[i];
                    if (i > 0) sb.Append(',');
                    sb.Append(inv, $"[{d.TrackId},\"{d.Label}\",{d.Conf:0.###},{d.X:0.##},{d.Y:0.##},{d.W:0.##},{d.H:0.##},{(d.Stationary ? 1 : 0)}]");
                    if (d.TrackId > 0) ids.Add(d.TrackId);
                }
                sb.Append("]}");
                w.WriteLine(sb.ToString());
                written++;
                boxes += dets.Count;
            }
        }
        Console.WriteLine($"{Path.GetFileName(paths[0])}: {fw}×{fh} · 프레임 {written}장({fromMs / 1000:0.#}초~) · 박스 {boxes}개 · 트랙 {ids.Count}개 · 구간 {seg + 1}개 · " +
                          $"움직임 {moving}장 · 끊김 {blank}장 · {sw.Elapsed.TotalSeconds:F1}초");
        return written > 0 ? 0 : 1;
    }

    public static int Frame(string[] args)
    {
        if (args.Length < 3 || !double.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
        {
            Console.WriteLine("사용법: frame <영상> <출력.png> <초>");
            return 2;
        }
        using var reader = VideoFileReader.Open(args[0], hardware: false) ?? throw new FileNotFoundException(args[0]);
        using var frame = new Mat();
        using var kept = new Mat();
        double at = double.NaN;
        // tracks 와 같은 시각으로 센다 — 시크하지 않고 읽어 가며 찾는다
        while (true)
        {
            var read = reader.Read(frame, () => false);
            if (read.Ended) break;
            at = read.PosMs;
            frame.CopyTo(kept);
            if (at >= sec * 1000) break;
        }
        if (kept.Empty()) return 1;
        Cv2.ImWrite(args[1], kept);
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(args[1])}: {at / 1000:0.00}초"));
        return 0;
    }

    private static string Json(string s) => System.Text.Json.JsonSerializer.Serialize(s, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

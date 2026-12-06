# 런타임 · 패키지 — 실측과 경과

> CLAUDE.md 에서 옮긴 글이다(2026-11-10 — 세션마다 읽히지 않게 내용은 글자 그대로 옮기고, CLAUDE.md 에는 규칙·금지 사항과 가리키는 줄만 남겼다).
> 본문의 '위'·'아래'·'○번'·'○○ 절'이 가리키는 곳은 이 문서나 CLAUDE.md, 또는 다른 `docs/` 문서다 — CLAUDE.md 의 '자세한 문서' 표에서 찾는다(예: '아래 3번' = CLAUDE.md '절대 건드리면 안 되는 것들' 3번). 새로 알게 된 실측·경과는 여기에 더한다.

## Windows ML 런타임 교체 전후 비교

- 교체 전후 비교(2026-10-24, 단일 파일 배포본, test1.mp4 재생 처리 FPS 5회 중앙): 기존 DirectML 1.23 **98.5 / 98.6** vs Windows ML **99.1** — 차이 없음. exe 119.4 → 126.4 MB. UI 테스트 3종 통과
- **검출 결과는 비트 단위로 같다**: test1~5 각 40프레임(200장)·검출 2538개가 좌표·신뢰도까지 완전히 일치(결과 CSV 해시 동일). 같은 런타임 두 번 실행도 완전히 같다(DirectML 결정적).
  `experiments/RuntimeParity/`(같은 소스를 `Old/`·`WinML/` 로 두 번 빌드) — 런타임을 다시 바꿀 때 같은 방법으로 확인한다.
  참고로 옛 조합은 `DirectML.dll` 을 배포하지 않고 **OS 의 `System32\DirectML.dll`(1.15.6)** 을 썼다. Windows ML 은 자기 것(1.15.4)을 exe 에 넣는다

## Windows ML 2.6.93 · SkiaSharp 4 로 올림 (2026-12-06 — 사용자 "라이브러리 최신으로")

- `dotnet list package --outdated` 로 본 앱에서 밀린 것은 둘이었다: `Microsoft.Windows.AI.MachineLearning` 2.4.89 → **2.6.93**, `SkiaSharp` 3.119.2 → **4.159.0**(주 버전).
  YoloDotNet 4.2.0 · Vortice 3.8.3 · DirectShowLib.Standard 2.1.0 · OpenCvSharp5 5.1.0.20261125 는 이미 최신. 실험 프로젝트 다섯도 같은 판으로(`RuntimeParity/Old` 는 SkiaSharp 만 —
  옛 런타임 `Microsoft.ML.OnnxRuntime.*` 1.23 은 '교체 전' 기준이라 그대로 둔다)
- Windows ML 2.6.93 의 `onnxruntime.dll` 은 **1.30.1**(1.30.1.20261030.2.1ef9e54 · 24,267,472 바이트 — 그 전 1.27.20260711.1 · 22.0 MB), `DirectML.dll` 은 1.15.4 그대로.
  TensorRT for RTX EP 는 카탈로그에서 2.50.53.0 이 들어왔다(NpuBench `--gpu-only --trt` 로 엔진 만들기·추론 확인 — 8클래스 640×384 DirectML 6.4 ms · TensorRT FP32 3.9 ms).
  NPU·TensorRT 컴파일 캐시 키의 ORT 조각이 바뀌어 첫 전환은 한 번 다시 컴파일한다(키가 그렇게 짜여 있다 — docs/npu.md)
- **YoloDotNet 4.2.0 은 SkiaSharp 3.119.1 을 참조해 컴파일됐다** — 4.x 와 이진 호환인지는 빌드로는 모른다(앱은 `YoloLetterbox` 가 만든 `SKBitmap` 을 넘기고 YoloDotNet 이 그 화소를 읽는다).
  확인: RuntimeParity(WinML) test1~5 200프레임 검출 2,731개 CSV 가 올리기 전과 **바이트까지 같다**(MD5 `8c112e22…`), `TrackerCheck selftest` 141 통과(출력이 시간 [INFO] 빼고 줄까지 같다),
  Debug `Run-All` 353 모두 통과. YoloDotNet 이 SkiaSharp 4 를 쓰는 판을 내면 그때 다시 본다

## OpenCvSharp 판

지금 판은 **OpenCvSharp5 5.1.0.20261125** 짝이다(판은 `Directory.Build.props` 한 곳 — CLAUDE.md '절대 건드리면 안 되는 것들' 1번). 2026-12-06 `OpenCvSharp4` 4.13.0.20260302 에서 올렸다 — 아래 '5.1 로 올림'.
그 아래 문단은 4.13 때의 경과다.

### 5.1 로 올림 (2026-12-06 — AV1 하드웨어 디코딩, 사용자 결정)

**왜**: 1080p60 AV1 mkv(녹화 프로그램이 만든 것으로 보인다)가 0.4~0.65배속으로 돌았다. 4.13 의 `opencv_videoio_ffmpeg4130_64.dll` 은 FFmpeg 4.4.6 + libaom-av1(소프트웨어)이고
하드웨어 디코더는 h264·hevc·vp9 것만 들어 있다(DLL 안의 이름으로 확인 — `HwAcceleration` 을 줘도 AV1 은 0). 디코딩만 프레임당 24.8~29.7 ms(60fps 예산 16.7 ms).
4.14.0.20261127 과 5.1.0.20261125 는 AV1 을 D3D11 로 푼다(5.0~5.8 ms). 4.14 는 소스 수정 없이 빌드되고 셀프 테스트도 그대로 통과했지만 사용자가 5 를 골랐다. 재생 쪽 실측은 docs/playback.md 'AV1'.

**바뀐 API**(패키지 이름 `OpenCvSharp4` → `OpenCvSharp5`, 이름공간은 그대로 `OpenCvSharp`):
- `OpenCvSharp.Features2D.SIFT` → `OpenCvSharp.SIFT`
- `InputArray` 가 구조체 — 마스크 없음은 `null` 이 아니라 `default`(`DetectAndCompute(gray, default, …)`)
- `Cv2.ImEncode` 의 인자가 `params` 가 아니라 배열(`[new ImageEncodingParam(…)]`)
- 새 `Mat` 을 돌려주는 `Mat.Resize(크기, fx, fy, 보간)` 과 `Mat.SaveImage` 가 없다 → `Cv2.Resize` · `Cv2.ImWrite` (실험 프로젝트만 썼다)
- 하드웨어 디코딩으로 열 때 `HwDevice`(어댑터 순번)는 `VideoAccelerationType.D3D11` 과만 쓸 수 있다 — `Any` 와 같이 주면 열리지 않는다

**4.13 과 견준 것**(같은 소스를 두 판으로 빌드해 출력·해시를 대조 — 임시 폴더에서):
- 디코딩·시크: test1~5 · `vfr60_nodur.webm` · `vfr_cfrmeta.mp4` · `vfr_fps1000_dur.webm` 의 프레임별 시각(PTS)·화소 해시, 프레임 시크 다섯 곳(선 위치·시각·화소), grab 으로 센 프레임 수·끝 시각이 **모두 같다**.
  test6(1620×1080) 만 화소가 다르다(시각·시크는 같다) — 채널 값의 약 21% 가 달라지고 평균 0.22 · 최대 12~16 단계. 폭이 16의 배수가 아닌 영상의 YUV→BGR 변환 경로가 새 FFmpeg(avcodec 63)에서 달라진 것으로 보인다(원인은 확인 안 함)
- 검출: RuntimeParity(WinML 쪽) test1~5 200프레임 검출 2,731개 CSV 가 **바이트까지 같다**
- 영상 처리 단계별(test4 프레임): 흑백 변환 · 축소(Area·Linear) · GaussianBlur · JPEG 인코딩(바이트)·디코딩 · ORB(특징점·기술자) · SIFT · KnnMatch · RANSAC 인라이어 수 · Circle·Line·Rectangle · Randn · ConvertTo 는 같다.
  **다른 것**: `PutText`(글꼴 엔진이 바뀜 — 같은 글자의 바탕 아닌 화소 1433 → 2462) · `WarpAffine`(회전·확대 — 정수 이동은 같다) · `FindHomography` 가 돌려주는 행렬(소수 6~8째 자리, 인라이어 수는 같다) ·
  ROI 에 제자리로 하는 `AddWeighted` 일부(셀프 테스트 '연기 같은 띠' 장면의 프레임 3장)
- 앱 코드가 쓰는 것 가운데 달라진 건 `FindHomography` 하나다 → 문턱 바로 옆의 판정이 갈릴 수 있다. 셀프 테스트 ⑬ 25('무늬가 한 줄인 장면의 느린 팬')가 그 예: 같은 프레임(47.5초)을 4.13 은 Moving, 5.1 은 Still 로 봐
  둘째 움직임을 2초 늦게(49.5초) 잡는다 — 통과 조건(첫 움직임 40초 안 · 새 뷰)은 그대로 만족한다. 그 밖의 셀프 테스트 출력은 4.13 과 줄까지 같다(시간 재는 [INFO] 한 줄 빼고)
- 셀프 테스트의 합성 글자: 그대로 두면 ⑬ 다섯이 실패했다(글자가 굵고 커져 '글자만으로 맞는 인라이어'가 바뀜 — 예: 인라이어 29 → 136). 앱 결함이 아니라 시험 장면이 달라진 것이라,
  글자는 4.13 의 `PutText` 결과를 구운 도장(`experiments/TrackerCheck/stamps/text_stamps.bin` — 화소마다 '바탕 값 → 결과' 표, 251 KB)을 찍게 했다(`TextStamps.cs`). 굽는 도구 `stamps/MakeTextStamps.cs` 는 4.13 을 직접 참조한다
- 크기: `OpenCvSharpExtern.dll` 87.7 MB · `opencv_videoio_ffmpeg510_64.dll` 41.2 MB(4.13 은 ffmpeg 28.6 MB). 단일 파일 exe 132.7 → 147.0 MB(임시 폴더 Release publish)

### 4.13 때 (2026-10-31)

  초기 커밋부터 관리 20260526 + 네이티브 20260302 로 어긋나 있었다 — 관리 DLL 의 P/Invoke 진입점 2879개 중 117개(`aruco_*`·`saliency_*`·`shape_*`·`ximgproc_*` 등)가 네이티브에 없었고
  시그니처가 바뀐 것도 10개(LineSegmentDetector·MergeDebevec·MergeMertens) 있었다. 빌드는 되고 부르는 순간 터진다.
  runtime.win 에 20260526 판이 없어 관리 쪽을 내렸다(2026-10-31, 이슈 #9): 네이티브 DLL(`OpenCvSharpExtern.dll`·`opencv_videoio_ffmpeg4130_64.dll`)은 바이트 단위로 그대로,
  앱 컴파일 결과(IL·MemberRef 750개)도 같고, test1~5·`vfr60_nodur.webm` 7,696 프레임의 디코딩·시크·CvtColor·그리기와 RuntimeParity 검출 CSV(2538개)도 옛 짝과 완전히 같았다.
  참고(10-31 평가만, 채택 안 함): 20260627 짝은 네이티브를 다시 빌드해 contrib 13개가 빠졌고(bioinspired·ccalib·dpm·stereo·videostab 등) 관리 쪽 AssemblyVersion 이 4.0.0.0 이다.

## 중복 박스 필터

규칙(`DuplicateBoxes`)은 CLAUDE.md '절대 건드리면 안 되는 것들' 3번.

- 실측(2026-10-25, `experiments/TrackerCheck` 의 `dedup`): 프레임 검출 test4 18795 → **17892개(−4.8%)** (같은 라벨 IoU>0.7 553 · 같은 라벨 범위만 다름 294 ·
  차량 라벨 다름 56), test5 5451 → **5289개(−3.0%)**. 목표 정지 차량(test4 덤프트럭·test5 갓길 화물차) 자리에 박스가 둘 이상인 프레임 1·2 → 0.
  SAHI(15프레임에 1장) 병합 결과 test4 2054 → 2028, test5 468 → 427 — 빠진 것은 모두 남은 박스의 중복이고 새로 생긴 박스 없음.
  앱으로 test4 를 1.1·4.9·23.9초에서 멈춰(SAHI 포함) 눈으로 봤을 때 겹친 라벨이 사라지고 빠진 차 없음
- **NMS 를 넣어 내보낸 모델(Ultralytics `nms=True`)로 바꿔도 이 필터는 그대로 필요하다** (2026-11-05, 2단계 학습 YOLO26s 로 test1~5 모든 프레임 — `experiments/RfDetrBench` README 'YOLO 남은 여지'):
  같은 클래스 IoU>0.7 쌍은 180~553 → 0~6 으로 거의 없어지지만, 클래스별 NMS 가 못 지우는 같은 자리 car+truck·범위만 다른 중복은 영상 5개 중 4개에서 늘고(test4 1,027 → 1,577쌍) 박스도 5~10% 많다.
  그 모델 자체도 권하지 않았다 — 시험 분할 AP 가 오히려 0.003~0.005 낮고(작은 물체·AR100 손해) `NonMaxSuppression` 이 DirectML 에 없어 CPU 로 가 `session.Run` 이 1 ms 느리다

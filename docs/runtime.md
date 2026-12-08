# 런타임 · 패키지 — 실측과 경과

규칙(무엇을 넣지 말 것 · 판을 어디서 바꾸는지 · 중복 박스 규칙)은 CLAUDE.md '절대 건드리면 안 되는 것들' 1번 · 3번에 있다. 여기는 그 근거가 된 실측이다.

## Windows ML 런타임

- **교체**(2026-10-24, 노트북 · YOLO26s): 옛 `Microsoft.ML.OnnxRuntime.DirectML` 1.23 조합 → Windows ML. 재생 처리 FPS 는 차이 없고(98.5 / 98.6 vs 99.1), **검출 결과는 비트 단위로 같다** —
  test1~5 각 40프레임(200장)의 검출이 좌표·신뢰도까지 완전히 일치(결과 CSV 해시 동일). 같은 런타임을 두 번 돌려도 완전히 같다(DirectML 결정적).
  도구는 `experiments/RuntimeParity/`(같은 소스를 `Old/`·`WinML/` 로 두 번 빌드) — 런타임을 다시 바꿀 때 같은 방법으로 확인한다.
  옛 조합은 OS 의 `System32\DirectML.dll`(1.15.6)을 썼고 Windows ML 은 자기 것(1.15.4)을 exe 에 넣는다
- **2.6.93 · SkiaSharp 4 로 올림**(2026-12-06, 데스크탑): `Microsoft.Windows.AI.MachineLearning` 2.4.89 → 2.6.93, `SkiaSharp` 3.119.2 → 4.159.0. 실험 프로젝트 다섯도 같은 판으로
  (`RuntimeParity/Old` 의 옛 런타임 `Microsoft.ML.OnnxRuntime.*` 1.23 은 '교체 전' 기준이라 그대로 둔다).
  `onnxruntime.dll` 은 **1.30.1**(24,267,472 바이트), `DirectML.dll` 은 1.15.4 그대로, TensorRT for RTX EP 는 카탈로그에서 2.50.53.0.
  NPU·TensorRT 캐시 키의 ORT 조각이 바뀌어 첫 전환은 한 번 다시 컴파일한다(docs/npu.md)
- **YoloDotNet 4.2.0 은 SkiaSharp 3.119.1 을 참조해 컴파일됐다** — 4.x 와 이진 호환인지는 빌드로는 모른다(앱은 `YoloLetterbox` 가 만든 `SKBitmap` 을 넘기고 YoloDotNet 이 그 화소를 읽는다).
  확인(12-06): RuntimeParity(WinML) test1~5 200프레임 검출 2,731개 CSV 가 올리기 전과 **바이트까지 같다**, `TrackerCheck selftest` 출력이 시간 [INFO] 빼고 줄까지 같다, Debug `Run-All` 모두 통과.
  YoloDotNet 이 SkiaSharp 4 를 쓰는 판을 내면 그때 다시 본다

## OpenCvSharp 판

지금 판은 **OpenCvSharp5 5.1.0.20261125** 짝이다(판은 `Directory.Build.props` 한 곳). 2026-12-06 `OpenCvSharp4` 4.13.0.20260302 에서 올렸다.

**왜 올렸나**: 1080p60 AV1 녹화가 0.4~0.65배속으로 돌았다. 4.13 의 FFmpeg(4.4.6)는 AV1 을 libaom 소프트웨어로만 풀어 디코딩만 프레임당 24.8~29.7 ms(60fps 예산 16.7 ms)였다 —
하드웨어 디코더는 h264·hevc·vp9 것만 들어 있었다. 4.14.0.20261127 과 5.1.0.20261125 는 AV1 을 D3D11 로 푼다(5.0~5.8 ms). 4.14 도 소스 수정 없이 됐지만 사용자가 5 를 골랐다. 재생 쪽 실측은 docs/playback.md 'AV1'.

**바뀐 API**(패키지 이름 `OpenCvSharp4` → `OpenCvSharp5`, 이름공간은 그대로 `OpenCvSharp`):
- `OpenCvSharp.Features2D.SIFT` → `OpenCvSharp.SIFT`
- `InputArray` 가 구조체 — 마스크 없음은 `null` 이 아니라 `default`(`DetectAndCompute(gray, default, …)`)
- `Cv2.ImEncode` 의 인자가 `params` 가 아니라 배열(`[new ImageEncodingParam(…)]`)
- 새 `Mat` 을 돌려주는 `Mat.Resize(크기, fx, fy, 보간)` 과 `Mat.SaveImage` 가 없다 → `Cv2.Resize` · `Cv2.ImWrite`(실험 프로젝트만 썼다)
- 하드웨어 디코딩으로 열 때 `HwDevice`(어댑터 순번)는 `VideoAccelerationType.D3D11` 과만 쓸 수 있다 — `Any` 와 같이 주면 열리지 않는다

**4.13 과 견준 것**(같은 소스를 두 판으로 빌드해 출력·해시를 대조):
- 디코딩·시크: test1~5 · `vfr60_nodur.webm` · `vfr_cfrmeta.mp4` · `vfr_fps1000_dur.webm` 의 프레임별 시각(PTS)·화소 해시, 프레임 시크 다섯 곳, grab 으로 센 프레임 수·끝 시각이 **모두 같다**.
  test6(1620×1080)만 화소가 다르다(시각·시크는 같다) — 채널 값의 약 21% 가 달라지고 평균 0.22 · 최대 12~16 단계. 폭이 16의 배수가 아닌 영상의 YUV→BGR 변환이 새 FFmpeg 에서 달라진 것으로 보인다(원인은 확인 안 함)
- 검출: RuntimeParity(WinML) test1~5 200프레임 검출 2,731개 CSV 가 **바이트까지 같다**
- 영상 처리 단계별(test4 프레임): 흑백 변환 · 축소(Area·Linear) · GaussianBlur · JPEG 인코딩·디코딩 · ORB(특징점·기술자) · SIFT · KnnMatch · RANSAC 인라이어 수 · Circle·Line·Rectangle · Randn · ConvertTo 는 같다.
  **다른 것**: `PutText`(글꼴 엔진이 바뀜 — 같은 글자의 바탕 아닌 화소 1433 → 2462) · `WarpAffine`(회전·확대 — 정수 이동은 같다) · `FindHomography` 가 돌려주는 행렬(소수 6~8째 자리, 인라이어 수는 같다) ·
  ROI 에 제자리로 하는 `AddWeighted` 일부
- 앱 코드가 쓰는 것 가운데 달라진 건 `FindHomography` 하나다 → 문턱 바로 옆의 판정이 갈릴 수 있다. 셀프 테스트 ⑬ 25('무늬가 한 줄인 장면의 느린 팬')가 그 예: 같은 프레임(47.5초)을 4.13 은 Moving, 5.1 은 Still 로 봐
  둘째 움직임을 2초 늦게(49.5초) 잡는다 — 통과 조건(첫 움직임 40초 안 · 새 뷰)은 그대로 만족한다. 그 밖의 셀프 테스트 출력은 4.13 과 줄까지 같다
- 셀프 테스트의 합성 글자: 그대로 두면 ⑬ 다섯이 실패했다(글자가 굵고 커져 '글자만으로 맞는 인라이어'가 바뀜 — 예: 29 → 136). 앱 결함이 아니라 시험 장면이 달라진 것이라,
  글자는 4.13 의 `PutText` 결과를 구운 도장(`experiments/TrackerCheck/stamps/text_stamps.bin` — 화소마다 '바탕 값 → 결과' 표)을 찍게 했다(`TextStamps.cs`). 굽는 도구 `stamps/MakeTextStamps.cs` 는 4.13 을 직접 참조한다
- 크기: `OpenCvSharpExtern.dll` 87.7 MB · `opencv_videoio_ffmpeg510_64.dll` 41.2 MB(4.13 은 ffmpeg 28.6 MB). 단일 파일 exe 132.7 → 147.0 MB

**두 패키지의 날짜 판이 어긋나면**(4.13 때 실제로 그랬다 — 관리 20260526 + 네이티브 20260302): 관리 DLL 의 P/Invoke 진입점 2879개 중 117개가 네이티브에 없고 시그니처가 바뀐 것도 10개 있었다.
빌드는 되고 부르는 순간 터진다. 그래서 판을 `Directory.Build.props` 한 곳에 두고, 올릴 땐 그 날짜의 runtime.win 이 NuGet 에 있는지 먼저 본다

## 중복 박스 필터

규칙(`DuplicateBoxes`)은 CLAUDE.md '절대 건드리면 안 되는 것들' 3번. (아래는 모두 노트북 · YOLO26s 640×640 때 실측 — 규칙의 근거로 남긴다)

- 왜 필요한가(2026-10-24): test4 916 프레임 중 466 프레임에 같은 묶음 IoU>0.7 쌍이 있었다 — 대부분 **같은 클래스 IoU≈1.0**, 그 밖에 범위만 다른 중복(짐칸·탑승자 포함/제외, IoU 0.5~0.7)과 같은 자리 car+truck.
  라벨이 겹쳐 그려지고 상태바·HUD·SAHI 검출 수가 부풀었다
- 필터 전후(2026-10-25, `experiments/TrackerCheck` 의 `dedup`): 프레임 검출 test4 18795 → **17892개(−4.8%)**(같은 라벨 IoU>0.7 553 · 같은 라벨 범위만 다름 294 · 차량 라벨 다름 56),
  test5 5451 → **5289개(−3.0%)**. 목표 정지 차량(test4 덤프트럭·test5 갓길 화물차) 자리에 박스가 둘 이상인 프레임 1·2 → 0.
  SAHI(15프레임에 1장) 병합 결과 test4 2054 → 2028, test5 468 → 427 — 빠진 것은 모두 남은 박스의 중복이고 새로 생긴 박스 없음
- SAHI 는 **타일 병합 뒤에** 뺀다: 타일마다 먼저 빼면 병합 입력이 바뀌어 중복 아닌 박스가 빠지거나(test4 20.0초 원거리 car, test5 44.75초 타일 경계에 걸린 탱크로리 아랫부분)
  병합이 지웠던 박스가 되살아났다(test5 29.25초). 병합 결과 위에서 빼면 다른 타일에서 나온 car/truck 중복(병합은 같은 라벨끼리만)도 빠진다
- **NMS 를 넣어 내보낸 모델(Ultralytics `nms=True`)로 바꿔도 이 필터는 그대로 필요하다**(2026-11-05, `experiments/RfDetrBench` README 'YOLO 남은 여지'):
  같은 클래스 IoU>0.7 쌍은 180~553 → 0~6 으로 거의 없어지지만, 클래스별 NMS 가 못 지우는 같은 자리 car+truck·범위만 다른 중복은 영상 5개 중 4개에서 늘고(test4 1,027 → 1,577쌍) 박스도 5~10% 많다.
  그 모델 자체도 권하지 않았다 — 시험 분할 AP 가 오히려 0.003~0.005 낮고 `NonMaxSuppression` 이 DirectML 에 없어 CPU 로 가 `session.Run` 이 1 ms 느리다

## SAHI 병합 방식 비교

규칙(`Sahi.MergeCutPieces` — 경계에 닿은 조각만 합집합)은 CLAUDE.md 'SAHI'. 근거(2026-10-30, 노트북 · YOLO26s, `experiments/TrackerCheck sahi [Variant=nmm]` — 15프레임에 1장):
- 지우기만 하는 병합(`MergeNms`)은 어느 쪽을 남길지를 신뢰도로만 정해, 잘린 박스의 신뢰도가 더 높으면 온전한 박스가 지워졌다 — test5 44.75초 탱크로리(잘린 truck 0.83 이 온전한 0.67 을 지움).
  경계 조각을 합치면 온전한 박스(113×200)가 된다
- 원본 SAHI 처럼 **모든** 묶음을 합집합으로(`MergeNmm`, GREEDYNMM)는 기각: 타일·전체 프레임 검출이 같은 물체에 몇 px 씩 다른 박스를 내서 test4 박스 2,028개 중 817개가 1~4px 부풀었고(넓이 1.05~1.4배),
  신뢰도 낮은 큰 박스가 옆 차 둘을 한 박스로 묶었다(62장 중 약 15곳). 경계 조각만 합치면 같은 비교에서 바뀐 박스가 205개로 줄고
  (대부분 전체 프레임 검출이 더 높은 신뢰도로 같은 차를 대신한 것 — 예: 타일 car 0.71 → 전체 truck 0.95) 옆 차 묶임은 없었다

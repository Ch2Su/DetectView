# 빌드 · 배포 — 이력과 실측

> CLAUDE.md 에서 옮긴 글이다(2026-11-10 — 세션마다 읽히지 않게 내용은 글자 그대로 옮기고, CLAUDE.md 에는 규칙·금지 사항과 가리키는 줄만 남겼다).
> 본문의 '위'·'아래'·'○번'·'○○ 절'이 가리키는 곳은 이 문서나 CLAUDE.md, 또는 다른 `docs/` 문서다 — CLAUDE.md 의 '자세한 문서' 표에서 찾는다(예: '아래 3번' = CLAUDE.md '절대 건드리면 안 되는 것들' 3번). 새로 알게 된 실측·경과는 여기에 더한다.

## 배포 이력

- 결과: `DetectView.exe` 126.4 MB (2026-10-24, Windows ML 런타임. 이전 DirectML 1.23 은 119.4 MB. 2026-10-30·10-31·11-01 다시 배포도 같은 크기 — 11-01 은 세 번: 이슈 수정판 `53db7ed`, 화면 개편판 `c274575`, 클래스별 검출 수 범례판 `fb06cf9` · 11-02 추적기 연결·라벨/꺾쇠·상태바판 `3939f40` · 11-03 관심 구역·화면 전환 감지·구역 이벤트 로그·유고 규칙·화면 식별판 `10f7b31` · 같은 날 폴더 이전·이름 정리판 — 위 '이름' · 11-05 YOLO 쌍선형 레터박스·NPU 짝 재보정판 `f863585` · 11-06 YOLO26m 640×384 판 `a378a58` — 이때는 사용자 승인으로 배포 폴더 모델도 바꿨다, 아래 · 11-07 VLM 설명판 `4c05f5f` 132,590,495 바이트 — exe 만 옮김 · 11-08 8클래스 모델판 `79a041a` 132,590,524 바이트 — 이때도 사용자 승인으로 배포 폴더 모델을 바꿨다, 아래 · 같은 날 TensorRT 판 `b8d4ee0` 132,596,048 바이트 — 배포 폴더에 FP16 짝 `best.fp16.onnx` 를 더함 · 11-21 자세 지켜보기판 `2f62426` 132,712,868 바이트 — 데스크탑·SDK 11.0.100 으로 만든 첫 배포,
  루트 `best.onnx`(11-08 14:51)가 배포 폴더 것(13:50 — 내용은 같음, MD5 `AB56CED7…`)보다 새로워 임시 폴더로 만들고 exe 만 옮김, `Run-All -ExeDir publish` 263 항목 통과 · 11-25 자세 지켜보기 고침판 `d52de03`(앱 코드는 `16f8d3d` 와 같음) 132,724,932 바이트 —
  같은 까닭으로 임시 폴더로 만들고 exe 만 옮김, `Run-All -ExeDir publish` 271 항목 통과 — 11-21 보다 `Test-ScreenHud` 가 8 많은 것은 화면에 검출할 물체가 있어 [INFO] 로 건너뛴 항목이 없어서 · 11-26 Gemini 리뷰 반영판 `81e6348`(앱 코드는 `6c67588` 과 같음) 132,726,391 바이트 — 같은 까닭으로 임시 폴더로 만들고 exe 만 옮김, `Run-All -ExeDir publish` 269 항목 통과(`Test-ScreenHud` 는 화면에 물체가 없어 [INFO] 로 건너뛴 항목이 있다. 첫 실행에서 `Test-Roi` 의 실제 마우스 끌기 단계가 3건 실패 — 그 파일만 다시 돌려 33 항목 모두 통과) · 11-28 ChatGPT 리뷰 반영판 `74a0810` 132,727,819 바이트 —
  같은 까닭으로 임시 폴더로 만들고 exe 만 옮김(옛 exe 는 스크래치에 보관), `Run-All -ExeDir publish` 279 항목 통과(+10 은 `Test-VfrPlayback` 의 새 VFR mp4 검사, `Test-FileDetectFault` 는 결함 주입이 Debug 전용이라 [INFO] 로 건너뜀) · 11-29 GPT-6.2 Astra 리뷰 반영판 `e4a1a93` 132,728,702 바이트 — 같은 까닭으로 임시 폴더로 만들고 exe 만 옮김(옛 exe 는 스크래치에 보관), `Run-All -ExeDir publish` 280 항목 통과(+1 은 `Test-Incident` 의 [비우기] 검사) · 12-01 셋째 리뷰 반영판 `77751ba`(코드 두 항목 + 사용자가 시안에서 고른 화면 개선 — 끝난 행 · 후보 라벨 · 후보 행 바탕 · 다시 보기 · 0건 까닭 · 0.1초)
  132,731,402 바이트 — 같은 까닭으로 임시 폴더로 만들고 exe 만 옮김(옛 exe 는 스크래치에 보관), `Run-All -ExeDir publish` 288 항목 통과(4분 — +8 은 `Test-Incident` 의 다시 보기 4 · `Test-ZoneEvents` 의 0건 까닭 4) · 배포 폴더 `best.onnx` 는 MD5 `AB56CED7…` 그대로). 테스트 영상(`test1~4.mp4`)은 같은 폴더에 있어도 덮어쓰지 않는다
- 2026-12-06 밤 **OpenCvSharp5 5.1 · AV1 하드웨어 디코딩판 `819b247`** — `DetectView.exe` **147,026,775 바이트**(140.2 MB. 그 전 132,731,402 — OpenCV 5 네이티브 `OpenCvSharpExtern.dll` 87.7 MB · `opencv_videoio_ffmpeg510_64.dll` 41.2 MB 로 커졌다).
  같은 까닭(루트 `best.onnx` 가 배포 폴더 것보다 새로움)으로 임시 폴더로 만들고 exe 만 옮겼다(옛 exe 는 보관하지 않았다 — `77751ba` 를 빌드하면 같은 파일). 배포 폴더 `best.onnx` 는 MD5 `AB56CED7…` 그대로.
  `Run-All -ExeDir publish` 287 통과 · 1 실패(`Test-Roi` 의 '앱 창이 맨 앞' — 실제 마우스를 쓰는 테스트라 실행 중 다른 창이 앞에 왔다) → `Test-Roi` 만 다시 돌려 모두 통과.
  배포본으로 AV1 1080p60 mkv 둘: 0.92~0.97배속(63~65 FPS) · 0.75~0.79배속(53~59 FPS) — 4.13 판 배포본은 0.50~0.65 · 0.40~0.45 (docs/playback.md 'AV1')
- 2026-12-06 늦은 밤 **10클래스 1280×736 · TensorRT 기본판 `faf0df0`**(Windows ML 2.6.93 · SkiaSharp 4.159.0 `bdbbff6` 포함) — `DetectView.exe` **148,211,469 바이트**(141.3 MB).
  사용자 승인("배포하기")으로 배포 폴더 모델도 바꿨다 — 옛 8클래스와 짝 둘은 `best.yolo26m-1108.*` 로 이름을 바꿔 보관하고 루트의 `best.onnx`·`best.npu.onnx`·`best.fp16.onnx` 를 복사(아래 '배포 폴더의 모델').
  exe 는 임시 폴더로 만들어 옮겼다(옛 `819b247` exe 는 스크래치에 보관). 띄우면 제목이 `… 1280×736 (2026-12-06 학습) — NVIDIA GeForce RTX 5060 Ti (DirectML)` → 수 초 뒤 `(TensorRT · FP16)`,
  프로세스 모듈 `onnxruntime.dll` 1.30.1 · `DirectML.dll` 1.15.4. 스마트 앱 컨트롤에 막히지 않았다. `Run-All -ExeDir publish` **292 항목 모두 통과**(+5 — `Test-NpuSwitch` 5) 기본 장치 등)

## 배포 폴더의 모델

- **`publish\best.onnx` 는 루트의 것과 다를 수 있고, 사용자가 수시로 바꾼다** (YOLO26s ↔ YOLO26x(COCO 80클래스),
  데이터셋이 다른 7클래스 모델 등 — 2026-09-23 한 세션 안에서도 바뀌었다). 건드리지 말 것.
  2026-11-06 엔 사용자 승인으로 루트와 같은 YOLO26m 640×384(`94A26C12…`)로 바꿨다 — 그 전 YOLO26s(09-17, `87D0E1CB…`)와 그 짝은
  `publish\best.yolo26s-0917.onnx` · `best.yolo26s-0917.npu.onnx` 로 이름을 바꿔 옆에 두었다(앱은 `best.onnx`·`best.npu.onnx` 만 읽는다. `Test-NpuSwitch` 의 '다른 모델의 짝'이 이것을 쓴다).
  2026-11-08 루트를 8클래스 YOLO26m(`AB56CED7…`)으로 바꾸고 같은 날 사용자 승인("배포하기")으로 배포 폴더도 같은 모델·짝(`546567CB…` — 루트 짝과 바이트까지 같다)으로 바꿨다.
  그 전 7클래스 YOLO26m(11-05, `94A26C12…`)과 짝(`BD18D32C…`)은 `publish\best.yolo26m-1105.onnx` · `best.yolo26m-1105.npu.onnx` 로 이름을 바꿔 보관했다.
  2026-12-06 루트를 10클래스 YOLO26m 1280×736(`A828ADCA…`)으로 바꾸고 같은 날 사용자 승인("배포하기")으로 배포 폴더도 같은 모델·짝(NPU `70E5D956…` · FP16 `CFEDE35C…` — 루트 짝과 바이트까지 같다)으로 바꿨다.
  그 전 8클래스 YOLO26m 640×384(11-08, `AB56CED7…`)와 짝 둘(NPU `546567CB…` · FP16 `D7D760DC…`)은 `publish\best.yolo26m-1108.onnx` · `.npu.onnx` · `.fp16.onnx` 로 이름을 바꿔 보관했다
  **성능을 재거나 비교하기 전엔 그 순간 어떤 모델인지 확인한다** — 앱이 떠 있으면 창 제목에 보이고(아래),
  아니면 파일 끝의 Ultralytics 메타데이터를 읽는다:
  `uv run --no-project --python 3.12 python -c "import re,sys;f=open(sys.argv[1],'rb');f.seek(-65536,2);t=f.read().decode('utf-8','ignore');[print(k,'=',v.strip()[:80]) for k,v in re.findall(r'(description|names|date|imgsz)\x12.?([^\x00-\x08\x0e-\x1f]+)',t)]" publish/best.onnx`
  (`imgsz` 가 `[384, 640]` 이면 16:9 영상용 640×384 판 — 같은 가중치의 640×640 판과 이름·날짜가 같을 수 있다. 지금(12-06~) 루트·배포 모델은 `[736, 1280]`)

## 앱용 ONNX 내보내기

- **앱용 ONNX 를 새로 내보낼 땐 end-to-end(`[1,300,6]`)인지 본다** — Ultralytics 8.4.142(11-08 모델을 내보낸 판 — 라벨링 도구는 12-06 엔 8.4.228)의 `export(format="onnx")` 기본값은 NMS 전 원출력 `[1,84,8400]`(메타데이터 `end2end False`)이다.
  `nms=False`(또는 `end2end=True`)를 줄 것. 11-08 의 루트 `best.onnx`(8클래스 YOLO26m 640×384 — 그 전 7클래스 판도)는 8.4.142 에서 `nms=False` 로 내보낸 end-to-end 였다(지금 12-06 10클래스 1280×736 은 8.4.228 에서 `nms=False, max_det=300` — 아래 '10클래스')
  (`experiments/RfDetrBench/step2/export_trained.py yolo <best.pt> <이름> --imgsz 384 640` — 그 README 끝 '8클래스'). 그 전 YOLO26s 는 8.4.31 기본값으로 end-to-end 였다 (2026-11-04 실측 — `experiments/RfDetrBench` README. 원출력 꼴을 앱이 어떻게 처리하는지는 확인 안 함 — 아래 3번의 전제가 깨진다).
  같은 판의 **val 도 `nms` 를 안 주면 one-to-many 출력 + NMS 로 잰다**(학습 중 검증·`best.pt` 고르기도) — 학습 로그의 mAP 는 앱이 쓰는 end-to-end 출력보다 0.007~0.010 높게 나온다(2026-11-05 실측). 앱과 같은 걸 재려면 val 에 `nms=False`.
  그 몫은 val 의 NMS 가 **multi-label**(한 박스가 여러 클래스로 남음)이라서다 — `nms=True` 로 내보낸 ONNX(박스마다 최고 클래스 하나)는 앱 경로에서 end-to-end 보다 AP 가 0.003~0.005 **낮다**(같은 날 — 아래 3번·"RF-DETR 검토")
- **10클래스 YOLO26m 1280×736 (2026-12-06 — 사용자 "새로 학습한 클래스 10개의 모델을 적용", 입력 크기·기본 장치도 사용자가 골랐다)**:
  라벨링 도구(`C:\local_auto_labeling` — 데스크탑으로 옮겨 왔다)의 운영 가중치 `models/best_y26m_10cls_split1.pt`(sha256 `678edce4…` — 12-06 실제 DB 첫 분할 train 334 · val 72 · test 72 로
  COCO 출발 · **imgsz 1280** · batch 5 · 100 epoch, 그 저장소 docs/experiments.md '새 데이터 첫 분할·첫 학습'). 클래스 = 8클래스 + `responder`(8, 출동 차량) · `cone`(9, 라바콘).
  - 내보내기: 가중치를 스크래치로 복사해 Ultralytics **8.4.228**(그 도구의 지금 판 — 그 `.venv` 는 건드리지 않고 `uv run --no-project --python 3.12 --with "ultralytics==8.4.228" --with onnx --with onnxslim --with onnxruntime`)로
    `YOLO(pt).export(format="onnx", imgsz=[736, 1280], nms=False, max_det=300)` → 82.0 MB(81,964,953 바이트), MD5 `A828ADCA…`, 입력 `[1,3,736,1280]` · 출력 `[1,300,6]` · opset 18 · 노드 418개 · `end2end True`.
    **`max_det=300` 이 없으면 출력이 `[1,1000,6]`** — 그 도구가 12-03 `predict.max_det` 을 올리며 가중치 인자에 1000 이 남았다. 메타데이터 `date` 는 내보낸 때(12-06 22:15)라 창 제목의 학습일도 그 날짜다
  - **입력 크기를 고른 근거**(test 72장, 앱처럼 end-to-end — `val(split="test", rect=True, nms=False, batch=1)`, CPU. mAP50-95, 8클래스가 다 가진 8클래스의 평균):

    | 모델 @ 입력 | 공통 8클래스 | responder | cone |
    |---|---|---|---|
    | 8클래스(그때까지 앱) @ 640 | 0.454 | – | – |
    | 10클래스 @ 640 | 0.366 | 0.176 | 0.039 |
    | **10클래스 @ 1280** | **0.508** | 0.231 | 0.207 |
    | (참고) 8클래스 @ 1280 | 0.557 | – | – |

    1280 으로 학습한 모델이라 640 에서 크게 떨어진다. 그 도구의 `test_baseline`(가릴 영역 빼고 채점, 1280)으로는 공통 8클래스 0.621 대 8클래스 0.663 — 숫자는 채점 방식이 달라 위 표와 견주지 않는다.
    라벨이 옛 8클래스 모델의 자동 라벨을 고친 것이라 그 모델에 유리하게 잰다(그 문서의 '치우침'). test 72장 · responder 7 · cone 13 박스라 흔들림이 크다
  - 속도(NpuBench `--gpu-only --trt`, `session.Run`): 640×384 DirectML 6.6 ms · TensorRT FP32 3.9 ms, **1280×736 DirectML 20.4~20.6 ms · TensorRT FP32 12.9~13.2 · FP16 6.1 ms**
    (FP16 검출은 DirectML 대비 재현율 99.8% · 정밀도 99.8%). 앱 재생(Debug): DirectML 로는 처리 약 36 FPS 라 30fps test4 는 1.00배속이지만 60fps 는 test5 0.56 · test6 0.51 · AV1 녹화 0.48 · 0.41배속,
    TensorRT 로는 test5 1.00 · test6 0.96 · AV1 0.89 · 0.70 → **사용자 결정으로 켤 때 TensorRT 를 쓸 수 있으면 TensorRT 로 바꾼다**(docs/npu.md 'TensorRT')
  - 짝: `tools\Make-NpuModel.ps1`(90초, 21.7 MB — 보정 입력도 1280×736) · `tools\Make-Fp16Model.ps1`(41.1 MB). 데스크탑엔 NPU 가 없어 NPU 짝은 만들기만 했다(정확도 미확인 → 2026-12-08 노트북에서 확인: NPU 76.5 ms · GPU 대비 90.7% / 97.7% — docs/npu.md)
  - 두 도구 스크립트엔 Zone.Identifier(내려받은 파일 표시)가 붙어 있어 `pwsh -File` 은 RemoteSigned 에 막힌다 — 표시는 사용자 몫이라 그대로 두고 PowerShell 도구 안에서 돌렸다

## 창 제목 만드는 법

실행 시 창 제목 `DetectView — <모델> <입력 가로×세로> (<학습일> 학습) — <GPU 이름> (DirectML)` 의 각 부분:

  모델 이름은 ONNX 메타데이터 `description`("Ultralytics YOLO26m model …")에서, 입력 크기는 ONNX 입력 꼴에서, 학습일은 `date` 에서 뽑는다(`DescribeModel`).
  입력 크기는 2026-11-06 더했다 — 같은 가중치의 640×640 판과 640×384 판은 이름·학습일이 같은데 속도가 31% 다르다.
  `date` 는 Ultralytics 가 **내보낸 때**를 쓴다(지금 모델은 12-06 학습 · 같은 날 22:15 내보냄 · 그 전 8클래스 판은 11-08 학습을 마치고 같은 날 내보냄 · 7클래스 판은 11-05 — 배포 YOLO26s 도 학습한 날 내보냈다)
  YoloDotNet 의 `ModelInfo` 에는 s/x 크기가 없어서 쓰지 않는다. 메타데이터가 없는 모델이면 `ModelInfo` 로 대신한다

# NpuBench — best.onnx 를 AMD NPU 로 돌려 본 실험 (2026-10-24)

본 앱(DetectView)과 따로 빌드하는 콘솔 프로젝트다. 만들 때(2026-10-24 오전)는 본 앱이 ONNX Runtime DirectML 1.23 이라
Windows ML(자체 `onnxruntime.dll` 1.27)과 한 프로세스에 섞을 수 없어서 따로 뒀다. 지금은 본 앱도 Windows ML 런타임이다
(CLAUDE.md "절대 건드리면 안 되는 것들" 1번). NPU 용 짝 모델은 `tools\Make-NpuModel.ps1` 로 만든다 (아래 "결과 2", "재현").
2026-11-08 부터 `--trt` 로 같은 카탈로그의 **NVIDIA TensorRT for RTX** EP 도 잰다 (아래 "결과 6").

## 환경 (결과 1·2 때 — 노트북, 2026-11-17 전 개발 PC)

모델·EP 판은 결과마다 다르다(각 절). 데스크탑(RTX 5060 Ti · NPU 없음 — 11-17 부터 개발 PC)에서 잰 것은 '결과 6b', 결과 7 은 다시 노트북이다.

| 항목 | 값 |
|---|---|
| CPU / NPU | AMD Ryzen AI 5 340, 내장 XDNA 2 NPU (`NPU Compute Accelerator Device`, 드라이버 32.0.20102.4480) |
| GPU (기준) | NVIDIA GeForce RTX 5060 Laptop — DirectML |
| OS | Windows 11 빌드 26300 |
| 런타임 | Windows ML `Microsoft.Windows.AI.MachineLearning` 2.4.89 (ONNX Runtime 1.27.1, self-contained) |
| NPU EP | VitisAI EP 1.8.75 (`Microsoft.WinML.AMD.NPU.EP.Framework.2`, EP 카탈로그가 내려받음). 2026-10-30 에 1.8.80 으로 바뀌었다 — 이 문서의 수치는 1.8.75 기준 |
| 모델 | 루트 `best.onnx` — YOLO26s 7클래스, 2026-09-11 학습, 입력 `[1,3,640,640]`, 출력 `[1,300,6]` |
| 프레임 | `publish/test1~5.mp4` 각 20장 = 100장 (영상 안 (i+0.5)/20 위치). 양자화 보정은 i/20 위치 100장 — 서로 겹치지 않음 |

모든 백엔드에 **같은 입력 텐서**를 넣고 `session.Run` 시간만 잰다. 전처리·후처리는 빼고 잰다.
일치도는 GPU 결과를 기준으로 한다: 신뢰도 ≥ 0.3(본 앱 `ConfidenceThreshold`), 같은 클래스, IoU ≥ 0.5 를 IoU 큰 순으로 1:1 로 짝짓는다.
전처리(평가 입력·양자화 보정 모두)는 오전엔 Ultralytics 식(선형 보간·회색 114 여백)이었고, 오후부터 **본 앱 YoloDotNet 과 같게**
(비율 유지·가운데·Nearest·검은 여백) 바꿨다 — 앱이 NPU 모델에 넣을 입력이 바로 그것이라서. 2026-11-05 본 앱이 쌍선형으로 바꿔 여기도 쌍선형이다(결과 3).

## 결과 1 — 방식 비교 (오전, Ultralytics 식 전처리)

| 백엔드 · 모델 | 추론 평균 / p95 | 첫 세션 (컴파일) | 재생성 (캐시) | GPU 대비 재현율 / 정밀도 | 신뢰도 차 평균 |
|---|---|---|---|---|---|
| **GPU** DirectML · FP32 | **6.0 / 6.7 ms** | 0.8 s | 0.7 s | (기준) | — |
| **NPU** · A16W8 | **15.4 / 15.8 ms** | 57 s | 0.8 s | **92.3% / 95.3%** | 0.062 |
| NPU · A8W8 채널별 + Percentile | 12.5 / 13.4 ms | 66 s | 0.6 s | 79.5% / 96.5% | 0.141 |
| NPU · A8W8 Percentile | 12.2 / 13.1 ms | 65 s | 0.6 s | 72.2% / 95.2% | 0.138 |
| NPU · A8W8 MinMax | 11.8 / 12.7 ms | 55 s | 0.6 s | 14.5% / 100% | 0.408 |
| NPU · FP32 (EP 가 BF16 으로 자동 변환) | — | **실패** (1.5시간 뒤 종료) | — | — | — |
| CPU · A16W8 (참고) | 128 ms | 0.2 s | 0.2 s | 93.5% / 94.3% | 0.053 |

- **NPU 에 올라간 비율**: 양자화 모델은 모두 노드 1460개 중 **NPU 1424개**다. CPU 29개는 end-to-end 꼬리(TopK·GatherElements·Tile 등, 1회 1.0~1.2 ms)이고, 경계 Q/DQ 7개도 CPU 에서 돈다
  (`XLNX_ONNX_EP_REPORT_FILE` 보고서의 `deviceStat` 와 ORT 프로파일이 같은 결과).
  FP32 분할 분석에서도 384개 연산 중 368개, 연산량으로는 100% 를 NPU 에 올리려 했다
- **A16W8 영상별** (GPU 대비 재현율 / 정밀도): test4 97.4/92.1 · test5 97.4/100 · test1 87.9/96.9 · test2 94.0/97.6 · test3 85.4/96.1.
  작은 물체(640 입력 기준 32×32 미만)는 93.0% 를 잡았다. **놓친 103개와 더 잡은 60개는 모두 반대쪽에서 신뢰도 0.05~0.3 이었다** (임계값 0.3 근처에서 오간 것뿐)
- **NPU 실행 자체의 오차**: 같은 A16W8 모델을 CPU 로 돌린 결과와 비교하면 재현율 96.7%, 정밀도 99.1%, 신뢰도 차 0.018 이다. 정확도 손실의 대부분은 양자화에서 나온다
- 1회당 CPU 시간: NPU 0.8~3.4 ms, GPU 0.6~0.9 ms (실행마다 흔들림이 크다), CPU 추론 약 510 ms (여러 코어 사용)
- 전력은 재지 않았다

### 해석
- 속도는 **GPU 가 약 2.5배 빠르다** (6.0 vs 15.4 ms). NPU 의 이점은 속도가 아니라 GPU 를 비워 두는 것과 배터리다.
  그래도 15.4 ms ≈ 65 FPS 라서 실시간 HUD 에는 충분하다(그때 YOLO26s 640×640 · 노트북 — 10클래스 1280×736 짝은 76.5 ms 라 모자란다, 결과 7)
- 여기 GPU 6.0 ms 는 `session.Run` 만 잰 값이다. docs/screen-hud.md 성능 표의 "추론 ~11 ms"는 YoloDotNet(ORT 1.23) 경로 전체라 직접 비교할 수 없다
- 정확도는 A16W8 이 실용 수준이다. A8W8 은 이 모델에서 신뢰도가 체계적으로 떨어진다

## 결과 2 — 짝 모델 `best.npu.onnx` (오후, 앱과 같은 전처리)

`tools\Make-NpuModel.ps1` 로 만든 모델. 보정은 test1~5 각 20장(i/20 위치), 평가는 다른 100장((i+0.5)/20 위치).

| NPU 모델 | 추론 평균 / p95 | 첫 세션 (컴파일) | 재생성 | GPU 대비 재현율 / 정밀도 | 신뢰도 차 | 작은 물체 |
|---|---|---|---|---|---|---|
| 루트 `best.npu.onnx` · **A16W8 채널별 (기본)** | **16.3 / 16.9 ms** | 80 s | 1.2 s | **96.0% / 99.1%** | 0.018 | 95.8% |
| 루트 · A16W8 텐서별 | 16.1 / 16.7 ms | 69 s | 1.0 s | 92.0% / 96.5% | 0.054 | 92.4% |
| 배포 모델(09-17 visible)의 짝 · **A16W8 채널별** | **15.5 / 16.1 ms** | 51 s | 0.6 s | **95.8% / 98.7%** | 0.025 | 94.8% |
| 배포 모델의 짝 · A16W8 텐서별 | 16.0 / 16.8 ms | 54 s | 0.6 s | 89.8% / 95.9% | 0.066 | 88.3% |

- GPU(DirectML, FP32)는 같은 실행들에서 6.1~6.5 ms.
- **가중치를 채널별 스케일로 양자화하면 속도는 그대로이고 정확도만 오른다**. 놓친 박스가 절반 이하로 준다.
  CPU 로 돌린 같은 모델은 GPU 대비 98.9% / 99.0%(루트)였다 — 이제 남은 차이의 대부분은 양자화가 아니라 NPU 실행 쪽에서 나온다 (원인은 확인 안 함)
- 영상별 (채널별, 재현율 / 정밀도):
  - 루트: test4 96.0/99.3 · test5 100/100 · test1 92.0/99.2 · test2 97.5/98.1 · test3 95.5/99.7
  - 배포: test4 95.2/98.9 · test5 97.1/100 · test1 96.0/98.2 · test2 95.1/99.4 · test3 97.2/97.8
  - 배포 모델의 test5(갓길 정차 기준 영상)는 텐서별이면 82.9% / 87.9% 였다
- 어긋난 박스는 이번에도 거의 전부 반대쪽에서 신뢰도 0.05~0.3 이었다 (루트 52/52, 배포 53/53)
- 오전(Ultralytics 식 전처리) A16W8 텐서별 92.3% / 95.3% 와 오후 92.0% / 96.5% 가 비슷하다 — 전처리를 앱에 맞춘 것 자체로는 정확도가 크게 변하지 않았다

## 결과 3 — 앱이 쌍선형으로 줄인 뒤 (2026-11-05, 루트 모델 · VitisAI EP 1.8.80)

본 앱이 YOLO 입력을 YoloDotNet 기본값 Nearest 에서 쌍선형으로 바꿨다(CLAUDE.md '화면 HUD' 의 '입력 축소' — 지금은 앱도 `YoloLetterbox.cs` 에서 이 README 와 같은 OpenCV `INTER_LINEAR` 레터박스를 만든다). 평가 입력(`Letterbox`)과
양자화 보정(`tools/npu_quantize.py`)을 `INTER_LINEAR` 로 바꿔 짝을 다시 만들었다 — 루트 `best.npu.onnx` MD5 `46098AE1…` → `0B58A84E…`, 메타데이터에 `npu_resize = linear`.
옛 스크립트로 옛 짝을 다시 만들면 바이트 단위로 같아서(MD5 일치), 새 짝의 차이는 보정 입력의 축소 방식만의 것이다. 두 짝을 **같은 쌍선형 평가 입력**에서 견줬다 (GPU 기준 검출 1318개):

| NPU 모델 | 추론 평균 / p95 | 첫 세션 (컴파일) | GPU 대비 재현율 / 정밀도 | 신뢰도 차 | 작은 물체 | 놓친 / 더 잡은 |
|---|---|---|---|---|---|---|
| **새 짝 — 쌍선형 보정** (`0B58A84E…`) | 15.2 / 15.7 ms | 51 s | **97.5% / 98.5%** | 0.018 | 97.3% | 33 / 19 |
| 옛 짝 — Nearest 보정 (`46098AE1…`) | 15.2 / 15.7 ms | 51 s | 97.1% / 98.5% | 0.021 | 96.8% | 38 / 19 |
| (참고) CPU 로 돌린 새 짝 · 옛 짝 | 104 · 102 ms | — | 98.9% / 98.4% · 98.8% / 98.3% | 0.010 | 99.1% · 99.0% | |

처음 잰 두 실행(09:26~09:32)은 다른 세션의 GPU 평가와 겹쳐 옛 짝의 컴파일 75 s · CPU 145 ms · GPU p95 18 ms 로 나왔다 — 위 시간은 컴파일 캐시를 비우고 따로 다시 잰 값이다.
정확도 열은 두 번 모두 숫자까지 같았다(결정적).

- 보정을 쌍선형으로 바꾼 몫은 작지만 같은 쪽이다(재현율 +0.4%p, 작은 물체 +0.5%p) — 옛 짝을 쌍선형 앱에서 그대로 써도 크게 틀리진 않는다(배포 폴더의 짝이 그렇다 — 다음 배포 때 다시 만든다)
- 결과 2(96.0% / 99.1%)와 직접 견주지 말 것 — 평가 입력이 Nearest 에서 쌍선형으로 바뀌어 GPU 기준 검출부터 다르다(결과 2 의 GPU 기준과 같은 프레임이지만 다른 입력)
- 어긋난 박스는 이번에도 모두 반대쪽에서 신뢰도 0.3 바로 아래였다(놓친 33/33 · 더 잡은 19/19)
- GPU(DirectML, FP32) 중앙 6.2 ms · NPU 15.1 ms — 두 짝이 같다. 축소 방식과 상관없다(입력 텐서만 다르다)

## 결과 4 — YOLO26m 640×384 짝 (2026-11-06, 새 루트 모델 · VitisAI EP 1.8.80)

루트 모델을 YOLO26m 640×384(16:9 영상용 — CLAUDE.md "RF-DETR 검토" 3단계)로 바꾸고 같은 도구로 짝을 만들었다: 보정 test1~5 100장을 640×384 로(도구가 모델 입력 크기를 읽는다),
노드 418개 중 머리 뒤 디코딩 35개는 실수로 둠, 43초, 21.4 MB, MD5 `BD18D32C…`. 이 벤치는 이날부터 입력 크기를 기준 모델에서 읽는다
(그 전엔 640×640 상수였다 — NPU 모델의 입력 크기가 기준과 다르면 멈춘다). 전원 연결, 다른 GPU 작업 없이:

| 백엔드 | 추론 평균 / 중앙 / p95 | 첫 세션 (컴파일) | GPU 대비 재현율 / 정밀도 | 신뢰도 차 | 작은 물체 | 놓친 / 더 잡은 |
|---|---|---|---|---|---|---|
| GPU (DirectML, FP32) | 8.91 / 8.82 / 9.69 ms | 2.8 s | (기준 검출 1367개) | | | |
| **NPU (VitisAI, 짝)** | 20.41 / 20.37 / 20.92 ms | 64 s | **96.1% / 97.8%** | 0.025 | 94.7% | 53 / 29 |
| (참고) CPU 로 돌린 같은 짝 | 198 / 198 / 203 ms | — | 98.8% / 97.5% | 0.016 | 98.2% | 17 / 35 |

- GPU 가 2.3배 빠르다(YOLO26s 640×640 은 6.2 vs 15.1 ms — 2.4배). NPU 는 YOLO26s 짝보다 5 ms 느리다 — 모델이 크고(파일 36 → 78 MB) 입력은 0.6배
- NPU 일치도는 YOLO26s 짝(결과 3 — 97.5% / 98.5%)보다 조금 낮다. 양자화 자체(CPU 로 돌린 짝 98.8% / 97.5%)보다 NPU 실행 몫(같은 짝의 NPU vs CPU 96.1% / 99.1%)이 크다.
  어긋난 박스는 이번에도 반대쪽에서 신뢰도 0.3 바로 아래였다(놓친 53/53 · 더 잡은 28/29)
- 결과 3 과 같은 프레임 100장이지만 모델이 달라 GPU 기준 검출부터 다르다(1318 → 1367개) — 직접 견주지 말 것

## 결과 5 — 8클래스 YOLO26m 640×384 짝 (2026-11-08, 새 루트 모델 · VitisAI EP 1.8.80)

루트 모델을 라벨링 도구의 8클래스 YOLO26m(pickup 추가 — CLAUDE.md "RF-DETR 검토")으로 바꾸고 같은 도구로 짝을 만들었다: 보정 test1~5 100장 640×384,
머리 뒤 디코딩 35개 실수로 둠, 29초, 21.4 MB, MD5 `546567CB…`. 전원 연결, 다른 GPU 작업 없이:

| 백엔드 | 추론 평균 / 중앙 / p95 | 첫 세션 (컴파일) | GPU 대비 재현율 / 정밀도 | 신뢰도 차 | 작은 물체 | 놓친 / 더 잡은 |
|---|---|---|---|---|---|---|
| GPU (DirectML, FP32) | 8.93 / 8.89 / 9.44 ms | 2.4 s | (기준 검출 1361개) | | | |
| **NPU (VitisAI, 짝)** | 20.36 / 20.35 / 20.75 ms | 64 s | **96.5% / 98.6%** | 0.023 | 95.8% | 47 / 18 |
| (참고) CPU 로 돌린 같은 짝 | 159 / 160 / 173 ms | — | — | | | |

- 속도는 7클래스 판(결과 4)과 같다 — 구조가 같고 머리의 클래스 수만 다르다(GPU 2.3배 빠름)
- NPU 일치도는 7클래스 짝(96.1% / 97.8%)과 비슷하고, 같은 짝의 NPU vs CPU 는 97.1% / 99.2%. 어긋난 박스는 이번에도 모두 반대쪽에서 신뢰도 0.3 바로 아래였다(놓친 47/47 · 더 잡은 18/18)

## 결과 6 — NVIDIA TensorRT for RTX (2026-11-08, `--trt` — 앱 런타임 그대로)

사용자 질문: TensorRT 를 실험해 볼까. **Windows ML 카탈로그에 NVIDIA TensorRT for RTX EP 가 이미 깔려 있었다**(`Microsoft.WinML.NVIDIA.TRT-RTX.EP.Framework.2` 2.30.51 —
VitisAI 와 같은 `EnsureAndRegisterCertifiedAsync` 로 들어온다). 그래서 새 NuGet 없이 앱과 같은 ONNX Runtime(Windows ML 1.27)에서 `NvTensorRTRTXExecutionProvider` 장치(NVIDIA 0x2D19)를 골라 잰다.
옵션은 `enable_cuda_graph`(EP 기본값 켬)와 `nv_runtime_cache_path`(JIT 로 만든 커널 캐시 — `out/trt_cache`) 둘.
모델은 루트 8클래스 YOLO26m 640×384(FP32)와 그 FP16 판 — FP16 은 `onnxruntime.transformers` 의 `convert_float_to_float16(keep_io_types=True)` 로 만든 40.9 MB
(입출력은 FP32 그대로. 이 FP16 판은 DirectML 이 그래프 융합에서 못 연다 — `experiments/RfDetrBench` README '1단계', 그래서 DirectML FP16 칸은 없다).
같은 프레임 100장(test1~5 × 20)을 **네 번** 돌렸다(첫 번째는 엔진을 처음 만든 실행). 전원 연결 · 균형 조정 · 다른 GPU 작업 없이 (`--gpu-only` — CPU·NPU 는 뺐다):

| 백엔드 | `session.Run` 중앙 (실행 네 번) | 네 번의 중앙 | 1회당 CPU 시간 | 세션 생성 (처음 · 캐시 뒤) | DirectML 대비 검출 (재현율 / 정밀도 · 평균 IoU) |
|---|---|---|---|---|---|
| DirectML FP32 — 지금 앱 | 9.94 · 10.15 · 10.08 · 9.38 ms | **10.0 ms** | 0.8~1.3 ms | 1.2 · 0.9 s | (기준 검출 1361개) |
| TensorRT RTX FP32 (CUDA 그래프 켬) | 6.71 · 6.48 · 6.90 · 5.79 ms | **6.6 ms** | 5.6~7.0 ms | 9.6 · 1.5~2.1 s | 99.9% / 99.9% · 0.999 |
| TensorRT RTX FP32 (CUDA 그래프 끔) | 7.52 · 8.73 · 6.60 · 6.32 ms | 7.1 ms | 5.8~7.8 ms | (캐시) 1.5~2.4 s | 99.9% / 99.9% · 0.999 |
| **TensorRT RTX FP16** (CUDA 그래프 켬) | 2.78 · 4.01 · 2.90 · 2.50 ms | **2.8 ms** | 2.3~3.4 ms | 10.3 · 1.6~3.1 s | 99.6% / 99.9% · 0.989 |

- **빠르다** — FP32 그대로도 DirectML 의 1.5배, FP16 이면 3.5배. 그래프 전체가 TensorRT 노드 하나로 돈다(CPU 로 넘어간 노드 없음 — DirectML 은 `Mod` 하나가 CPU)
- **검출은 사실상 같다** — FP32 는 1361개 중 1359개가 짝지어지고 신뢰도 차 평균 0.001. FP16 은 박스가 조금 흔들려(평균 IoU 0.989) 임계값 바로 아래로 내려간 5개를 놓쳤다
- **같은 입력이면 출력이 비트까지 같다**(세션 안에서 세 번 — 네 판 모두). 앱 HUD 의 '결과가 같으면 다시 그리지 않음'(`BoxLayer.LooksSame`)이 그대로 된다
- **대가 1 — 추론하는 동안 CPU 코어 하나가 기다리며 돈다**: '같은 입력 100회'의 1회당 CPU 시간이 추론 시간과 거의 같다(DirectML 은 1 ms 안팎). EP 옵션엔 기다리는 방식을 바꾸는 것이 없다
- **대가 2 — 처음 한 번 엔진을 만든다**: 새 모델의 첫 세션 약 10초, 그 뒤엔 커널 캐시로 1.5~3초(DirectML 1초). EP 문맥 모델(`_ctx.onnx` — 미리 컴파일)로 더 줄일 수 있다고 한다(재 보지 않음)
- **대가 3** — FP16 은 파일이 하나 더 든다(NPU 짝처럼 41 MB, DirectML 로는 못 돈다). NVIDIA RTX(Ampere 이후) 전용 — 다른 GPU 는 DirectML 그대로
- CUDA 그래프는 이 모델에선 켜는 편이 조금 빠르다(6.6 vs 7.1 ms — 실행마다 흔들림이 차이만큼 크다)
- **판단**: 앱 런타임 그대로 TensorRT 를 쓸 수 있고 FP16 이면 추론이 10 → 3 ms 로 준다. 그때 앱(노트북 · 8클래스 640×384)은 속도에 쫓기지 않지만(파일 재생 처리 약 77 FPS, 영상은 30·60fps),
  GPU 를 VLM 과 나눠 쓸 때의 여유와 HUD 박스 지연(약 1/FPS)이 준다. 넣는다면 NPU 처럼 '추론 장치'에 'GPU (TensorRT)'를 더하는 길이다 —
  `WindowsMlExecutionProvider` 가 TensorRT 장치로 세션을 만들고, FP16 짝 모델 확인·첫 세션 준비(백그라운드)·`SwapYolo` 는 NPU 경로를 따른다
  → **같은 날 사용자 요청으로 그렇게 앱에 넣었다**(`MainWindow.Trt.cs` · FP16 짝 도구 `tools\Make-Fp16Model.ps1` — docs/npu.md 'TensorRT')

```powershell
# FP16 판 만들기 (저장소 루트, CPU 3초 — out/ 는 gitignore)
uv run --no-project --python 3.12 --with onnxruntime --with onnx --with sympy python -c "import onnx; from onnxruntime.transformers.onnx_model import OnnxModel as M; m = M(onnx.load('best.onnx')); m.convert_float_to_float16(keep_io_types=True, use_symbolic_shape_infer=True); m.save_model_to_file('experiments/NpuBench/out/best.fp16.onnx')"
# DirectML · TensorRT(CUDA 그래프 켬·끔) · TensorRT FP16 (worktree 면 publish 연결을 먼저 — CLAUDE.md '빌드 · 배포')
experiments\NpuBench\bin\Release\net10.0-windows10.0.26100.0\win-x64\NpuBench.exe --trt --trt-fp16 experiments\NpuBench\out\best.fp16.onnx --gpu-only
```

## 결과 6b — 데스크탑 · 10클래스 YOLO26m 1280×736 (2026-12-06, `--gpu-only --trt`)

루트 모델을 1280×736 10클래스로 바꾸며 데스크탑(RTX 5060 Ti — NPU 없음)에서 잰 `session.Run`. 자세한 건 docs/build-deploy.md '10클래스 YOLO26m 1280×736':

| 백엔드 | `session.Run` |
|---|---|
| DirectML FP32 | 20.4~20.6 ms (같은 날 640×384 는 6.6 ms) |
| TensorRT RTX FP32 | 12.9~13.2 ms (640×384 는 3.9 ms) |
| **TensorRT RTX FP16** | **6.1 ms** — 검출은 DirectML 대비 재현율 99.8% · 정밀도 99.8% |

## 결과 7 — 10클래스 YOLO26m 1280×736 짝 (2026-12-08, 노트북 · VitisAI EP 1.8.80 → 2.1000.81)

12-06 데스크탑(NPU 없음)에서 만든 짝(`tools\Make-NpuModel.ps1` — 보정 입력 1280×736, 90초, 21.7 MB, MD5 `70E5D956…`)을 노트북에서 처음 NPU 로 돌렸다.
노트북에 새로 clone 한 저장소의 Debug 빌드, 앱 소스는 고치지 않음. 60장 · 전원 연결. 노트북에 테스트 영상(test1~5)이 없어 1080p60 화면 녹화 셋(1920×1080 · 60fps)으로 쟀다 — 일치도를 test1~5 로 잰 지난 기록과 바로 견주지 말 것.

| 백엔드 | 추론 평균 / 중앙 / p95 | 첫 세션 (컴파일) | GPU 대비 재현율 / 정밀도 |
|---|---|---|---|
| GPU (DirectML, FP32 — RTX 5060 Laptop) | 29.5 / 29.3 / 32.1 ms | 0.9 s | (기준 검출 648개) |
| **NPU (VitisAI, 짝 A16W8)** | **76.5 / 76.4 / 77.6 ms** | 92 s (1.8.80) · 102 s (2.1000.81) | **90.7% / 97.7%** |
| (참고) CPU 로 돌린 같은 짝 | 799 ms | 0.4 s | 93.2% / 95.4% |

- NPU 는 GPU 보다 2.6배 느리다. 640×384 짝(결과 5 — 20.4 ms)의 3.7배 — 입력 화소가 3.8배라 거의 비례
- 같은 짝의 NPU vs CPU: 94.2% / 99.0%. 놓친 박스 60개 모두 신뢰도 0.3 바로 아래(결과 4·5 와 같은 꼴)
- 노드 배치: VitisAI 그래프 하나(76 ms) + CPU 28개(end-to-end 꼬리, 약 2 ms) — 640×384 때와 같은 꼴
- 첫 측정 뒤 Windows ML 카탈로그가 EP 를 새로 깔았다(VitisAI 2.1000.81 · TensorRT for RTX 2.50.53 · AMD GPU 2.2611.67). 새 EP 로 다시 재도 검출은 개수까지 같고 시간도 같다(첫 컴파일만 92 → 102초)
- 앱에선 재생 처리 약 12 FPS — 이 모델은 NPU 로 원본 속도를 못 낸다(docs/npu.md · docs/testing.md 'Test-NpuSwitch')

## 알게 된 것 (함정)

1. **FP32 모델을 그대로 넣으면 실패한다.** EP 가 BF16 으로 바꿔(VAIML) 분할 분석까지는 하지만, NPU 커널 빌드(aiecompiler 의 Peano)가
   `-load-vfs C:\PROGRA~1\WindowsApps\` 처럼 **잘린 경로**로 DLL 을 찾다가 실패한다. 그 뒤 EP 가 프로세스를 끝낸다(종료 코드 255, 약 1.5시간 뒤).
   Windows ML 이 MSIX 로 설치한 EP 경로 문제로 보이며 코드로는 우회하지 못했다. 그래서 양자화(QDQ) 모델을 쓴다 — 이쪽은 다른 컴파일러(X2, `AMD_AIE2P_4x8`)를 쓰고 1분 안에 끝난다(640×640 때 — 1280×736 짝은 92~102초, 결과 7).
   NpuBench 는 NPU 모델 메타데이터에 `npu_quant` 가 없으면 NPU 단계를 건너뛴다 — 이 경로를 일부러 볼 때만 `--allow-fp32-npu` (이슈 #6, 아래 "재현")
2. **`cache_key` 를 꼭 모델 파일 해시로 줘야 한다.** 기본 키는 그래프 구조만 보는 듯하다. 그래서 가중치·스케일만 다른 양자화 변형끼리 같은 키가 나오고,
   **처음 컴파일한 모델을 그대로 재사용**한다. 실측: a8w8-pct 를 넣어도 a8w8 결과가 나왔고, a16w8 은 INT8 로 컴파일된 옛 모델에 16비트가 들어가
   `Not support data type. from: (0,16) to (0,8)` 로 종료됐다. 본 앱에 넣을 때도 모델을 바꾸면(CLAUDE.md: 사용자가 수시로 바꾼다) 같은 일이 생긴다.
   같은 이유로 버전도 키에 넣는다: NpuBench 의 키는 `{NPU 모델 MD5}_{VitisAI EP 패키지 버전}_{ONNX Runtime 버전}`(예: `46098AE1…_1.8.80.0_1.27.1`,
   실행 때 `[EP 장치]` 끝에 캐시 유무와 함께 찍힌다)이다 — EP 가 Windows Update 로 바뀌거나 런타임을 올리면 키가 바뀌어 다시 컴파일한다(이슈 #5).
   키가 MD5 뿐이던 때의 `out/vaip_cache/<MD5>` 폴더는 더 쓰이지 않으니 지워도 된다 (그래서 바꾼 뒤 첫 실행은 NPU 를 한 번 다시 컴파일한다)
3. **A8W8 은 MinMax 보정이면 망가진다** (신뢰도 −0.4). Percentile(99.999%) 보정이 가장 효과가 컸고(14% → 71%), 채널별 가중치가 조금 더 올렸다(→ 80%).
   YOLO 에는 AMD 도 A16W8 을 권한다. 16비트 Q/DQ 는 opset < 21 이라 `com.microsoft` 도메인으로 나가는데, VitisAI EP 가 그대로 받는다
4. 검출 머리의 **디코딩 꼬리 35개 노드는 실수로 둔다** (박스 좌표 0~640 과 확률 0~1 이 한 텐서에 섞임). 머리 안의 `Sigmoid`·`Mul` 대부분은 Conv 뒤 SiLU 라서 같이 빼면 NPU 구간이 끊긴다 (`tools/npu_quantize.py` `decode_tail`, 머리 모듈은 `/model.N/` 의 최대 N 으로 자동으로 찾는다)
5. ORT `quant_pre_process` 는 `skip_symbolic_shape=True` 가 필요하다. 기호 형상 추론이 TopK 에서 죽는다
6. EP 카탈로그 첫 `EnsureAndRegisterCertifiedAsync` 는 EP 를 내려받느라 **8분** 걸렸다. 그 뒤로는 5초다
7. ORT C# 프로파일링은 `ProfileOutputPathPrefix` 를 `EnableProfiling` **보다 먼저** 지정해야 한다. 반대로 하면 작업 디렉터리에 떨어진다
8. NPU 세션의 `EndProfiling` 은 VitisAI 쪽 이벤트가 없다는 오류 로그를 남기지만, 무해하다 (CPU·VitisAI 노드 배치는 정상 기록)
9. AMD Quark 0.13 의 ONNX 양자화기는 불러올 때 torch 를 요구해서 쓰지 않았다. ORT 양자화기로 충분했다
10. **A16W8 에도 가중치 채널별 스케일을 쓴다** — 텐서별보다 GPU 대비 재현율이 4~6%p 오르고 속도는 같다 (결과 2). VitisAI EP 가 INT16 활성값 + 채널별 INT8 가중치를 그대로 컴파일한다(노드 배치는 텐서별과 같음)
11. 보정 전처리는 앱(YoloDotNet `ResizeImageProportional`)과 같게 한다: 크기 `(int)(w·s + 0.5)`, 가운데, 쌍선형(`INTER_LINEAR` — 2026-11-05 부터, 결과 3), 검은 여백(`SKColors.Empty`).
    그 전엔 앱이 Nearest 라 `INTER_NEAREST_EXACT`(OpenCvSharp 에선 이름이 없어 `(InterpolationFlags)6`)로 맞췄다 — OpenCV 의 `INTER_NEAREST` 는 화소 중심을 맞추지 않아 Skia 와 한 칸씩 어긋난다.
    **다만 `NEAREST_EXACT` 도 Skia 의 Nearest 와 똑같지는 않았다**(데이터셋 시험 분할 973장 중 540장이 달랐다, `TrackerCheck testsplit` — 정확히 2배 축소면 Skia 는 2×2 묶음의 왼쪽 위,
    `NEAREST_EXACT` 는 오른쪽 아래 화소를 고른다, `TrackerCheck inputbench`. 테스트 영상 1280×720 이 바로 2배 축소라 10-24~11-05 의 Nearest 평가 입력은 앱과 한 화소씩 어긋나 있었다).
    쌍선형은 Skia 와 OpenCV 가 화소마다 많아야 1 다르다
12. 양자화는 결정적이다 — 같은 원본·보정 데이터·방식이면 결과 파일이 바이트 단위로 같았다(MD5 일치). 그래서 여기서 잰 숫자가 저장소의 `best.npu.onnx` 에 그대로 해당한다

## 재현

```powershell
# 1) 짝 모델 만들기 (python 은 PATH 에 없다 → uv 가 격리 환경을 만든다. 약 30~40초 — 1280×736 짝은 90초)
pwsh tools\Make-NpuModel.ps1                                    # 루트 best.onnx → best.npu.onnx
pwsh tools\Make-NpuModel.ps1 -Model publish\best.onnx   # 배포 폴더 모델 → 그 옆 best.npu.onnx
# 2) 측정까지 한 번에 (GPU → CPU → NPU 순. NPU 첫 컴파일 약 1분 — 1280×736 짝은 92~102초, 결과 7)
pwsh tools\Make-NpuModel.ps1 -Model publish\best.onnx -Bench
# (선택) 방식 변형을 CPU 에서 먼저 걸러 보기 — 기준 FP32(CPU) 대비. 기준은 --ref (기본: 루트 best.onnx)
uv run --no-project --python 3.12 --with onnxruntime==1.23.2 --with onnx --with numpy --with opencv-python-headless tools\npu_quantize.py --model best.onnx --out experiments\NpuBench\out\best.a8w8.onnx --mode a8w8
uv run --no-project --python 3.12 --with onnxruntime==1.23.2 --with onnx --with numpy --with opencv-python-headless experiments\NpuBench\screen.py best.npu.onnx experiments\NpuBench\out\best.a8w8.onnx
uv run --no-project --python 3.12 --with onnxruntime==1.23.2 --with onnx --with numpy --with opencv-python-headless experiments\NpuBench\screen.py --ref publish\best.onnx publish\best.npu.onnx
```

`screen.py` 는 변형마다 원본 MD5(`npu_source_md5`)를 `--ref` 파일의 MD5 와 맞대어 보고, 다르거나 없으면 그 변형을 **건너뛴다**(종료 코드 1).
같은 폴더·루트·배포 폴더의 `best.onnx` 가운데 원본이 있으면 `--ref` 로 줄 경로를 알려 준다. 예전엔 기준이 루트 고정이라 배포 폴더 모델로 만든
변형도 경고 없이 다른 원본과 비교한 숫자가 나왔다(클래스 구성이 다르면 같은 번호가 다른 물체 — 이슈 #6).

NpuBench 를 직접 돌릴 땐 `NpuBench.exe [기준 FP32 모델] [NPU 모델] [영상당 프레임 수] [--allow-fp32-npu] [--allow-mismatch] [--trt] [--trt-fp16 <모델>] [--gpu-only]`
(`--help` 로 설명). 기준 모델의 기본값은 루트 `best.onnx`, NPU 모델의 기본값은 **기준 옆 `<이름>.npu.onnx`**(`Make-NpuModel.ps1` 이 만드는 짝)이고,
그게 없으면 NPU 는 건너뛰고 GPU·CPU(기준 FP32)만 잰다. 벤치 전에 — EP 준비(처음엔 수 분)보다도 먼저 — NPU 모델의 메타데이터를
앱의 `CheckNpuModel` 과 같은 규칙으로 본다 (이슈 #6. 예전엔 NPU 모델 기본값이 기준 자체라 생략하면 FP32 가 NPU 로 갔다):
- `npu_quant` 가 없으면(FP32) NPU 단계를 건너뛴다. GPU·CPU 는 그대로 잰다 (함정 1). 일부러 넣으려면 `--allow-fp32-npu`
- `npu_source_md5` 가 기준 모델 MD5 와 다르거나 없으면 아무것도 재지 않고 멈춘다(종료 코드 1). 원본으로 보이는 모델이 있으면 알려 준다.
  일부러 다른 모델과 비교하려면 `--allow-mismatch` (그 숫자엔 양자화 영향과 모델 차이가 섞인다)

NPU 노드 배치 보고서가 필요하면 그 전에 `$env:XLNX_ONNX_EP_REPORT_FILE = 'vitisai_ep_report.json'`.
산출물(실험 모델·NPU 컴파일 캐시·프로파일·로그)은 `out/`(gitignore)에 쌓인다. 실패한 BF16 캐시 196 MB 등 전체 400 MB 남짓이고, 지워도 된다.

## 본 앱에 넣기 (끝 — CLAUDE.md "NPU")

- ~~ONNX Runtime 통일~~ — 끝(2026-10-24). 본 앱 런타임을 Windows ML 로 바꾸고 YoloDotNet 공급자를 직접 뒀다(`WindowsMlExecutionProvider.cs`).
  전처리·`[1,300,6]` 해석·그리기는 YoloDotNet 이 그대로 하고, NPU 는 같은 공급자에 VitisAI 장치를 넘기면 된다
- ~~짝 모델 도구~~ — 끝(2026-10-24). `tools\Make-NpuModel.ps1` → `best.npu.onnx`(메타데이터 `npu_source_md5` 로 원본과 짝 확인). 루트 것은 git 으로 추적한다
- ~~본 앱 전환~~ — 끝(2026-10-24, NPU 3~5단계). 툴바 "추론"에서 고르면 짝 확인 → VitisAI 만 준비 → 백그라운드 컴파일(그동안 GPU) → 교체.
  앱도 `cache_key` 를 NPU 모델 MD5 와 버전으로 직접 준다 (`MainWindow.Npu.cs`. NpuBench 의 키는 위 함정 2)
- 모델을 바꿀 때마다 짝을 다시 만들어야 한다 (도구 30~40초 + NPU 첫 컴파일 1분 — 1280×736 짝은 90초 + 92~102초, 결과 7)
- 정확도를 더 올릴 후보: Quark A16W8 + AdaRound, 보정 프레임 늘리기·다양화

# 추론 장치 — NPU · TensorRT

> 왼쪽 패널 "추론 장치"(GPU · TensorRT · NPU)를 고치기 전에 읽는다. 규칙 요약은 CLAUDE.md "추론 장치", 실험 표·재현 명령은 `experiments/NpuBench/README.md`(아래 '결과 N'·'함정 N').
> 실측엔 날짜와 PC 를 붙였다 — **데스크탑**(RTX 5060 Ti · NPU 없음)과 **노트북**(Ryzen AI 5 340 · RTX 5060 Laptop · AMD NPU) 값을 섞어 견주지 말 것. NPU 는 노트북에서만 잴 수 있다.
> 2026-12-08 지금 모델(10클래스 YOLO26m 1280×736) 기준으로 줄였다 — 옛 모델의 실측·고친 버그의 경과는 git 기록(`75780b9` 의 이 파일).

## 장치 셋

| 장치 | 실행 공급자(EP) | 읽는 모델 | 캐시 (`%LOCALAPPDATA%\DetectView\` 아래) | 창 제목 끝 |
|---|---|---|---|---|
| GPU | DirectML | `best.onnx` (FP32) | – | `<GPU 이름> (DirectML)` |
| TensorRT | `NvTensorRTRTXExecutionProvider` (NVIDIA TensorRT for RTX) | `best.fp16.onnx` | `trt_cache\<키>` | `<GPU 이름> (TensorRT · FP16)` |
| NPU | `VitisAIExecutionProvider` (AMD Ryzen AI) | `best.npu.onnx` | `npu_cache` (`cache_key` = 키) | `AMD NPU (VitisAI · a16w8-pc)` |

가속 장치 둘의 EP 는 **Windows ML EP 카탈로그**로 들어온다 — 새 NuGet 이 없다(CLAUDE.md '절대 건드리면 안 되는 것들' 1번). 카탈로그는 그 PC 에 맞는 EP 만 준다(TensorRT 는 NVIDIA RTX 30 이후, VitisAI 는 AMD NPU).
셋 다 같은 `WindowsMlExecutionProvider` 에 EP 장치만 바꿔 넘기고 입력(`YoloLetterbox`)·출력 해석은 같다. 가속 장치는 **짝 모델이 지금 `best.onnx` 의 짝일 때만** 쓴다.

### 어느 GPU 에서 도는가 (2026-12-18)

GPU(DirectML)와 TensorRT 는 **앱이 고른 어댑터 한 장**에서 돈다(`SelectBestGpu` → `GpuAdapters.Best` — 같은 GPU 가 두 장이면 DXGI 순번이 앞선 장 = 바탕화면이 있는 GPU 0).
EP 장치는 그 어댑터와 **LUID 가 같은 것**을 고른다(`WindowsMlExecutionProvider.PickFor` — 장치의 하드웨어 메타데이터 `LUID` · `DxgiAdapterNumber` 를 읽는다):
① LUID 가 같은 장치 ② LUID 를 못 읽은 장치 가운데 DXGI 순번·PCI ID 가 같은 것 ③ PCI ID 가 같은 첫 장치(예전 동작 — 어느 장인지는 모른다).
TensorRT 는 고른 장에 장치가 없으면(NVIDIA RTX 가 아닌 장을 골랐을 때) 첫 TensorRT 장치로 간다.
두 메타데이터는 따로 읽는다(`KeyOf` → `ParseLuid` · `ParseAdapterNumber` — 한쪽 값이 없거나 꼴이 낯설어도 다른 쪽으로 맞춘다). LUID 는 10진수(부호 없는 꼴 · 부호 있는 꼴 —
HighPart 가 음수면 합친 값이 음수로 적힐 수 있다)와 `0x` 16진수를 받는다(2026-12-19 리뷰 — 데스크탑에선 부호 없는 작은 10진수였다(아래 '확인'의 71503 등). 음수 · 16진수로 주는 런타임은 확인 안 함)

- **까닭**: Windows ML 의 EP 장치 목록은 DXGI 열거 순서가 아니고, 같은 GPU 두 장은 PCI 벤더·장치 ID 도 같다. 'ID 가 같은 첫 장치'(DirectML) · '첫 GPU 장치'(TensorRT)를 쓰던 때,
  데스크탑(RTX 5060 Ti 두 장)에서 목록이 어댑터 1 부터 나온 날 추론이 GPU 1 에서 돌았다(12-18. 12-05 실측 땐 GPU 0 이었다 — 순서는 부팅·드라이버에 따라 달라지는 것으로 보인다).
  앱은 자기가 GPU 0 에 있다고 보고 VLM 을 GPU 1 로 보내므로([vlm-annotation.md](vlm-annotation.md) '올릴 GPU') 둘이 한 장에 올랐다
- **실측**(데스크탑 12-18 · Debug 빌드 · test6 재생 중 · VLM 4B 는 GPU 1 · 요청은 앱과 같은 것 세 번):

  | | 앱 프로세스의 전용 GPU 메모리 · 엔진 사용률 (GPU 0 / GPU 1) | 재생 중 VLM 요청 한 번 | 처리 FPS 중앙 (최소) |
  |---|---|---|---|
  | DirectML — 고치기 전 | 185 MiB · 12% / **710 MiB · 61%** | 2.74~2.76초 | 35.7 (21.2) |
  | DirectML — 고친 뒤 | **894 MiB · 61%** / 0 · 0% | 1.66~1.98초 | 35.6 (33.9) |
  | TensorRT — 고치기 전 | 304 MiB · 7% / **280 MiB · 34%** | 2.18~2.20초 | 74.5 (51.8) |
  | TensorRT — 고친 뒤 | **464 MiB · 36%** / 0 · 0% | 1.69~1.90초 | 76.4 (69.1) |

  앱이 쉴 때 같은 요청은 1.58~1.95초다. 재생 없이 띄우기만 해도 갈린다 — 고치기 전 130 + 181~184 MiB 로 두 장에 나뉘고 고친 뒤 한 장에 311~316 MiB(다른 장 0)
- **확인**: `TrackerCheck gpu`(만든 목록으로 규칙 + 이 PC 의 DirectML 장치가 고른 어댑터와 같은 LUID 인지 — 옛 방식은 그날 장치 LUID 71503 ≠ 어댑터 58555 로 실패) ·
  `Test-NpuSwitch` 5(같은 GPU 가 두 장인 PC 에서 앱의 GPU 메모리가 한 장에만 — 고치기 전 배포본은 둘 다 실패). 목록이 DXGI 순서로 나오는 날엔 옛 코드도 통과한다
- 하이브리드 노트북(AMD 내장 + NVIDIA)에선 확인하지 않았다 — 거긴 PCI ID 가 달라 예전 방식으로도 맞았고, LUID 가 같은 장치가 없으면 ③ 으로 내려가 예전과 같다

## 앱의 장치 전환 (`MainWindow.Npu.cs` — TensorRT 쪽은 `MainWindow.Trt.cs`)

### 켤 때 · 기본 장치

- 모델은 **늘 GPU(DirectML)로 먼저 연다**. 그 뒤 `InitInferenceDeviceAsync` 가 스레드 풀에서 TensorRT·NPU 를 쓸 수 있는지만 본다(짝 모델은 장치마다 따로, EP 카탈로그 조회는 한 번 — 컴파일·엔진 만들기는 고를 때).
  쓸 수 없는 콤보(`InferenceSelector`) 항목은 막히고 **사유가 항목·콤보 툴팁**에 나온다(`ShowOnDisabled`). GPU 모델 로드가 실패했으면(`_yolo == null`) 확인 없이 둘 다 닫는다
- **기본 장치** (2026-12-06 사용자 결정): 인자 없이 켜면 확인 뒤 **TensorRT 를 쓸 수 있을 때 TensorRT 로 바꾼다** — 고른 장치·지금 장치가 GPU 이고 준비 중인 것이 없을 때만
  (확인하는 동안 TensorRT·NPU 항목은 막혀 있어 사용자가 고를 수 있는 건 지금 장치인 GPU 뿐이다 — 조건은 그 밖의 길을 막는 안전망).
  엔진을 만드는 동안은 DirectML 이 돌고, 실패하면 GPU 에 머문다. 까닭: 지금 모델은 DirectML 로 60fps 영상이 0.4~0.56배속, TensorRT 로 0.7~1.0배속이다(docs/build-deploy.md '10클래스 YOLO26m 1280×736')
- `--gpu` 면 DirectML 에 머문다 — **UI 테스트는 `--gpu` 로 띄운다**(`Start-DetectView -Device GPU` 기본 — 지난 기록과 같은 장치. 기본 장치는 `Test-NpuSwitch` 5)·`Test-VfrPlayback` 이 `-Device Default` 로 본다).
  `--npu` 면 확인 뒤 NPU 를 고른다(바로가기용 — 자동 테스트 없음). 확인에서 못 쓴다고 나왔으면 준비를 다시 돌리지 않고 GPU 에 머물며 상태바 '추론 장치 전환 실패'(툴팁에 NPU 의 사유)

### 상태 기계

- 상태(UI 스레드 전용): `_onDevice`(지금 도는 장치) · `_wantDevice`(고른 장치 — 준비가 끝났을 때 이걸 보고 바꿀지 버릴지 정한다) · `_prepDevice`(준비 중인 가속 장치) · `_gpuBusy`(GPU 로 되돌리는 중). `_inferenceClosed` 만 `_yoloLock` 안에서 읽고 쓴다
- 가속 장치 준비(`SwitchToAsync`)는 **모두 스레드 풀에서** 하고 그동안 지금 장치가 그대로 검출한다. UI 스레드는 단계 문구만 맡는다 — EP 카탈로그 조회(`FindAllProviders`)가 한 번에 3.8~11초(노트북 10-31)라 UI 스레드에서 하면 창이 멈춘다
  (`Test-NpuSwitch` 가 준비 중 창 응답을 잰다 — 선 250 ms)
- **준비는 한 번에 하나** — 네이티브 컴파일·엔진 만들기는 중간에 못 끊는다. 도중에 GPU 를 고르면 의향만 바꾸고 끝났을 때 결과를 버린다(남은 캐시로 다음엔 수 초). 같은 장치를 다시 고르면 진행 중인 것을 기다린다(같은 캐시 키로 둘이 겹치지 않게).
  다른 가속 장치를 고르면 `<장치> 준비 대기 — <앞 장치> 준비가 끝나면 시작` 을 띄웠다가 앞 준비가 끝난 뒤 시작한다(창이 닫혔으면 시작하지 않는다)
- GPU 로 되돌리기(`SwitchToGpuAsync`)는 GPU 세션을 새로 만든다(노트북 10-24: 0.5초 안팎). 그사이 가속 장치를 다시 고르면 그 GPU 세션을 버린다
- 실패하면 지금 장치에 머문다. **실패한 준비는 고른 장치가 아직 그 장치일 때만(`_wantDevice == target`) 의향을 되돌리고 실패 문구를 남긴다** — 무조건 되돌리면 그사이 GPU 로 물렸는데도 실패 문구가 뜨고,
  '준비 대기' 중이던 다른 장치가 시작도 못 하고 사라진다(2026-11-25 — `Test-NpuSwitch` 4), Debug 결함 주입 `trt-prep-fail`). `SwitchToGpuAsync` 의 catch 도 같다
- `_yolo` 교체는 `SwapYolo` — 락 안에서 바꾸고 옛 것은 백그라운드로 해제한다(세션 해제가 0.5초쯤이라 UI 스레드에서 하면 멈칫한다 — 버리는 세션도 같다). 창이 먼저 닫혔으면 새 인스턴스를 버린다.
  옛 세션 · 버리는 세션의 해제는 **`DisposeYoloAside` — 백그라운드에서 `_yoloLock` 을 쥐고** 한다. 락 없이 해제하던 때, 해제하는 동안 새 세션으로 추론하면 TensorRT 가
  `NvTensorRTRTX EP execution context enqueue failed` 로 실패했다(2026-12-18 데스크탑 — 정밀 분석 중 TensorRT 로 바꾸면 `정밀 분석 실패`: 락 없이 6번 중 3번 ·
  해제를 3초 늦추면 8번 모두 · 락 안에서 해제하면 14번 모두 통과. 재생 중이면 한 프레임 검출 실패, HUD 면 `검출 오류` 깜빡임으로 지나갔을 것이다 — 그쪽은 재 보지 않았다).
  대가: 바꾼 직후 추론이 해제 시간(0.5초쯤)만큼 한 번 기다린다. 그래서 UI 스레드에선 이 락을 잡지 않는다(전환 끝의 `_inferenceClosed` 읽기도 락 없이 — 모두 UI 스레드).
  해제 예외는 그 작업 안에서 받아 Debug 로 남긴다(관찰되지 않는 예외가 되지 않게).
  새로 만든 세션은 `_yolo` 에 넣거나 `SwapYolo` 로 넘기기 전까지 만든 쪽 책임이다 — 공급자를 만든 뒤 `Yolo` 생성이 던지면 공급자를(`NewYolo`), 세션을 만든 뒤 제목 만들기(`DescribeModel`)가
  던지면 세션을(`DisposeIfThrows`) 같은 `DisposeYoloAside` 로 놓는다(2026-12-19 리뷰 — 예전엔 아무도 해제하지 않았다). GPU 제목(`GpuTitle`)은 던지지 않고 모델 설명을 뺀 제목으로 대신한다(docs/build-deploy.md '창 제목')
  바꾼 수(`_yoloSwaps`)도 같은 락 안에서 센다 — [정밀 분석]이 분석하는 사이 장치가 바뀌었으면 처음부터 다시 한다(docs/playback.md '멈춘 채 시크 — 한 장 보기 · SAHI 의 시크 대기' 의 끝 — `Test-NpuSwitch` 4b, Debug 결함 주입 `sahi-wait-swap`)

### 준비 단계 (`PrepareNpuYoloAsync` · `PrepareTrtYoloAsync` — 길이 같다)

1. **짝 확인**(`CheckNpuModel` · `CheckTrtModel`): 파일이 있고 · 짝 표시(NPU `npu_quant` · TensorRT `fp16_source_md5`)가 있고 · 적힌 원본 MD5(`npu_source_md5` · `fp16_source_md5`)가 지금 `best.onnx` 의 MD5 와 같은가.
   메타데이터는 CPU·그래프 최적화 끔 세션으로만 읽는다. 안 맞으면 컴파일 전에 거부하고 항목을 닫는다 — 배포 폴더의 `best.onnx` 가 수시로 바뀌어, 옛 짝이 남으면 엉뚱한 모델이 돌기 때문이다.
   **고를 땐 켤 때 확인한 결과를 다시 쓴다** — 확인할 때 찍은 두 파일(`best.onnx` · 짝)의 크기·수정 시각(`PairStamp`)이 그대로일 때만이고, 바뀌었으면(그사이 `Make-*.ps1` · 보관 모델 복사) 처음부터 다시 확인한다.
   도장은 확인을 시작하기 전에 찍는다(확인하는 사이 바뀌면 다음에 어긋나 다시 확인). 도장을 보지 않고 옛 확인을 쓰면 캐시 키(옛 짝의 MD5)가 새 파일과 어긋나 옛 컴파일·엔진 결과를 새 모델에 쓸 수 있다
   (`Test-NpuSwitch` 3b — 앱이 뜬 채 짝을 FP32 원본으로 바꾸고 TensorRT 를 고르면 막힌다). 켤 때 확인은 `best.onnx` 의 MD5 를 두 짝이 나눠 쓴다(예전엔 짝마다 따로 쟀다).
   데스크탑 실측(2026-12-14, 다섯 번): 켤 때 확인 NPU 짝 0.48~0.70초 · TensorRT 짝 0.47~0.56초(그 가운데 `best.onnx` 78 MB MD5 0.19~0.27초 · FP16 짝 메타데이터 읽기 0.14~0.24초 · FP16 짝 MD5 0.10초).
   켤 때 TensorRT 로 바꾸는 길이 늘 준비를 지나는데 예전엔 거기서 TensorRT 짝을 다시 확인해(0.43~0.57초) 그만큼 늦게 바뀌었다 — 고친 판(Debug)을 다섯 번 켜 보면 TensorRT 로 바뀌기까지 5.2~6.2초(셋은 5.2초), 계측을 넣은 옛 판은 6.3~8.6초(실행마다 흔들리는 값이다)
2. **EP 준비·등록**(`EnsureProviderReadyAsync`): **그 EP 만** `EnsureReadyAsync`(필요할 때만 내려받는다) → `TryRegister` → EP 장치 찾기. 카탈로그 전체 `EnsureAndRegisterCertifiedAsync` 는 쓰지 않는다(다른 EP 까지 내려받느라 노트북에서 8분).
   EP 의 WinRT 객체는 `Task.Run` 안에서만 쓰고 평범한 값(`NpuPrep` · `TrtPrep`)만 UI 로 돌려준다. 이미 받은 EP 도 새 프로세스에선 NotReady 라 프로세스의 첫 전환은 여기를 지난다
   (진행률 `Progress` 를 UI 스레드에서 만드는 까닭 · 기다린 뒤 `Task.Yield` 하는 까닭은 코드 주석)
3. **세션 생성** = NPU 컴파일 · TensorRT 엔진 만들기. EP 옵션은 NPU `cache_dir` · `cache_key` · `enable_cache_file_io_in_mem=0`(디스크에 남겨야 다음 실행에서 쓴다),
   TensorRT `nv_runtime_cache_path`(JIT 로 만든 커널 — 엔진마다 파일 하나, 지금 모델 7.3 MB) · `enable_cuda_graph=1`(EP 기본값).
   문구 '준비 중' / '컴파일 중'·'엔진 만드는 중'은 키 폴더에 **파일이 있는지**로 고른다 — 컴파일이 중단·실패하면 빈 키 폴더가 남는다
4. `SwapYolo` 로 바꿔 끼우고 제목을 바꾼다

### 표시 — `Test-NpuSwitch` 가 문구에 기댄다(바꾸면 테스트도)

- 진행은 **상태바 `Txt_Device`** 에 경과 초와 함께: `NPU 확인 중` → (`NPU 실행 공급자 내려받는 중 N%`) → `NPU 컴파일 중 (첫 실행 약 1분 반)` / 캐시가 있으면 `NPU 준비 중`. TensorRT 는 `TensorRT 확인 중` → `TensorRT 엔진 만드는 중 (첫 실행 약 10초)` / `TensorRT 준비 중`.
  되돌릴 땐 `GPU 로 되돌리는 중`, 실패하면 `추론 장치 전환 실패 (툴팁)`(다음에 장치를 고를 때까지). 상태바에 두는 까닭: HUD 캡처의 무시 영역이라 매초 바뀌어도 추론을 깨우지 않는다
- 콤보 툴팁은 `지금: …` · `GPU: …` · `TensorRT: …` · `NPU: …` 순(NPU 가 끝 줄). 준비한 뒤엔 항목 툴팁 끝에 `컴파일 캐시 키: …`(NPU) · `엔진 캐시 키: …`(TensorRT)가 붙는다 — 테스트가 이 줄로 키 폴더를 찾는다
- 쓸 수 없는 사유는 `NPU 를 쓸 수 없음: …` · `TensorRT 를 쓸 수 없음: …` 뒤에 붙는다(짝 없음 · 양자화 모델/FP16 짝 모델이 아님 · `best.onnx 가 바뀌어 … 와 짝이 안 맞음` · 실행 공급자가 없음 · 확인 실패).
  GPU 로드 실패 때만 접두어 없이 `GPU 모델 로드에 실패해 쓸 수 없음`
- TensorRT 제목의 GPU 이름은 고른 어댑터의 이름이다(장치가 다른 GPU 면 EP 장치의 PCI ID 로 DXGI 어댑터에서 찾는다 — EP 장치 정보엔 제조사뿐).
  같은 GPU 가 두 장이면 이름이 같아 제목으로는 어느 장인지 알 수 없다(위 '어느 GPU 에서 도는가')

## 캐시 키 (`CacheKeyFor` — 두 가속 장치 공용)

키 = **짝 모델 MD5 `_` EP 패키지 버전 `_` ONNX Runtime 파일 버전** — 셋 중 하나가 바뀌면 새 키로 한 번 다시 컴파일한다. 예(노트북 12-08, NPU): `70E5D9562D2EF1EA4A1A42EA0554B5C5_2.1000.81.0_1.30.1.20261030.2.1ef9e54`

- **직접 주는 까닭**: VitisAI 의 기본 키는 가중치·스케일이 달라도 같아 다른 모델에 옛 컴파일 결과를 재사용했다(틀린 결과·크래시 실측 — 함정 2). TensorRT EP 는 캐시를 엔진마다 나누지만 같은 일을 겪지 않게 폴더로도 가른다
- ORT 조각은 **이 프로세스에 올라온 `onnxruntime.dll` 의 파일 버전**이다(빌드 날짜·커밋 — 의미 버전만으로는 같은 번호로 다시 빌드한 ORT 를 못 가린다. 단일 파일 배포본은 `%TEMP%\.net\…` 에 풀린 것을 찾는다)
- 버전을 못 읽으면 대체 값(EP 라이브러리 파일의 시각·버전 · ORT 의미 버전)을 쓰고, 그것도 없으면 그 자리가 `unknown` 이 되며 툴팁에 '버전을 몰라 … 지우세요' 안내가 붙는다(전환은 계속 — `EpVersionForKey` · `OrtVersionForKey` · `KeyPart`)
- 키에 없는 것: 드라이버·NPU 펌웨어(ORT 장치 정보에 드라이버 버전이 없다) — 그것만 바뀌면 옛 컴파일 결과를 쓴다
- **EP 는 Windows ML 카탈로그가 알아서 올린다** — 2026-12-08 노트북에서 테스트 도중 VitisAI 1.8.80 → **2.1000.81** · TensorRT for RTX 2.30.51 → 2.50.53 · AMD GPU 1.8.65 → 2.2611.67 로 바뀌었다(데스크탑의 TensorRT EP 는 11-25 부터 2.50.53).
  그때마다 키가 바뀌어 첫 전환이 다시 컴파일한다. 새 VitisAI 로 다시 재도 검출은 개수까지 같고 시간도 같았다(첫 컴파일만 92 → 102초)
- **Claude 도구로 띄운 실행은 `%LOCALAPPDATA%` 가 Claude 앱 패키지 폴더로 돌려질 수 있다**(`%LOCALAPPDATA%\Packages\Claude_…\LocalCache\Local\DetectView\…`) — 캐시가 따로라 사용자가 직접 처음 띄울 때 한 번 더 컴파일한다(2026-10-30 확인)

## 짝 모델 만들기

| | NPU 짝 `<이름>.npu.onnx` | TensorRT 짝 `<이름>.fp16.onnx` |
|---|---|---|
| 도구 | `pwsh tools\Make-NpuModel.ps1 [-Model <경로>] [-Calib …] [-Bench]` (`tools/npu_quantize.py` · onnxruntime 1.23.2 고정) | `pwsh tools\Make-Fp16Model.ps1 [-Model <경로>] [-Bench]` (`tools/fp16_convert.py` · onnxruntime 1.31.1 고정) |
| 내용 | A16W8 · 가중치 채널별 QDQ (`a16w8-pc`) | `convert_float_to_float16(keep_io_types=True)` — 입출력은 FP32 |
| 메타데이터 | `npu_source_md5` · `npu_quant`(앱이 보는 둘) · `npu_calib` · `npu_resize` | 원본 것 그대로 + `fp16_source_md5`(앱이 본다) · `fp16_converter` |
| 걸리는 시간 | 1280×736 은 90초(640 급 30~40초) | 약 4초 |
| 지금 루트 짝 (12-06) | 20.7 MB · MD5 `70E5D956…` | 39.2 MB · MD5 `CFEDE35C…` |

- 원본 옆에 만든다(uv 로 돈다). **루트의 짝 둘은 git 으로 추적하고**, 빌드 출력엔 같이 복사되지만 **publish 에는 복사되지 않는다**(`CopyToPublishDirectory=Never` — 배포 폴더는 모델을 따로 바꿔 쓴다) → 배포 폴더 모델을 바꾸면 `-Model publish\best.onnx` 로 둘 다 다시 만든다
- 둘 다 결정적이다 — 같은 원본이면 바이트까지 같은 파일이 나온다
- 두 도구는 **결과가 원본과 같은 파일이면 시작하지 않고**(같은 경로 · 하드 링크 — `os.path.samefile`) 임시 파일에 다 쓴 뒤 바꿔 넣는다 — 예전 FP16 도구는 `-Out` 이 원본이면 덮어쓰고 확인이 '차이 0'으로 통과했다(2026-11-28)
- **NPU 보정 입력은 앱이 넣는 입력과 같게** 만든다(비율 유지·가운데·쌍선형·검은 여백, 크기는 모델 입력을 읽는다) — `YoloLetterbox` 의 규칙을 바꾸면 `tools/npu_quantize.py` 도 같이.
  보정 데이터 기본값은 `publish\test1~5.mp4` 각 20장, 다른 현장 영상을 쓸 모델이면 `-Calib` 로 그 영상·이미지 폴더를 준다
- 기본 방식이 A16W8·가중치 채널별인 까닭(노트북 10-24 · 그때 YOLO26s — 결과 1·2): GPU 검출 대비 재현율 / 정밀도가 채널별 96.0% / 99.1% · 텐서별 92.0% / 96.5% · A8W8 은 보정 방법에 따라 14~80%
- NpuBench 도 재기 전에 앱과 같은 규칙으로 짝을 본다 — `npu_quant` 가 없으면(FP32) NPU 단계를 건너뛰고, 원본 MD5 가 기준과 다르면 재지 않고 끝난다(일부러 볼 때만 `--allow-fp32-npu` · `--allow-mismatch`)

## NPU — AMD Ryzen AI (VitisAI EP, 노트북에서만)

- **지금 모델은 NPU 로 원본 속도를 못 낸다**(아래). NPU 의 이점은 속도가 아니라 GPU 를 비워 두는 것과 전력이다 — NPU 로 돌면 DirectML 세션을 놓아 이 프로세스의 NVIDIA 전용 메모리가 155 → 14~17 MB 로 준다(노트북 10-24 · 그때 YOLO26s)
- **FP32 를 NPU 에 넣지 말 것** — EP 의 BF16 자동 변환이 NPU 커널 빌드에서 잘린 경로(`C:\PROGRA~1\WindowsApps\`)로 실패하고 1.5시간 뒤 프로세스를 끝낸다(예외가 아니라 잡을 수도 없다 — 함정 1). 그래서 `npu_quant` 없는 모델을 컴파일 전에 거부한다
- 실패 경로 셋(짝 없음 · 다른 모델의 짝 · FP32 를 `best.npu.onnx` 이름으로)은 모두 컴파일 전에 거부하고 GPU 에 머문다(`Test-NpuSwitch` 3). NPU 전환 검사 2)는 NPU 와 짝이 있는 PC 에서만 돌고 데스크탑에선 [INFO] 로 건너뛴다

### 지금 모델의 실측 (2026-12-08, 노트북 — 결과 7)

10클래스 YOLO26m 1280×736 짝. NPU 드라이버 32.0.20102.4480 · 전원 연결 · `session.Run` 60장. 노트북에 test1~5 가 없어 1080p60 화면 녹화 셋으로 쟀다 — 일치도를 test1~5 로 잰 지난 기록과 바로 견주지 말 것.

- `session.Run`: GPU(DirectML FP32) 29.5 ms · **NPU 76.5 ms(2.6배 느림)** · CPU 로 돌린 같은 짝 799 ms. NPU 시간은 640×384 짝(20.4 ms — 그때 GPU 8.8~8.9 ms 로 2.3배, 노트북 11-06 · 11-08)의 3.7배다 — 입력 화소가 3.8배라 거의 비례한다
- 검출: GPU 대비 재현율 / 정밀도 **90.7% / 97.7%**(기준 648개), 같은 짝의 NPU vs CPU 94.2% / 99.0% — 놓친 박스 60개 모두 신뢰도 0.3 바로 아래. (640×384 짝은 test1~5 로 96.1% / 97.8% · 96.5% / 98.6% — 결과 4·5)
- 첫 컴파일 92초(VitisAI 1.8.80) · 102초(2.1000.81). 노드 배치는 VitisAI 그래프 하나(76 ms) + CPU 28개(end-to-end 꼬리, 약 2 ms)
- 앱 재생 처리 **약 12 FPS** — 60fps 녹화 0.19배속, 30fps 영상도 약 0.4배속(셈). 그래서 `Test-NpuSwitch` 의 NPU 배속 검사 셋은 NPU PC 에서 실패한다(앱 잘못이 아니다 — docs/testing.md 'Test-NpuSwitch')
- **배터리** (같은 녹화, 앱 재생 처리 FPS — 전원 → 배터리): TensorRT 65.5 → 53.9 · DirectML 28.4 → 20.8 · NPU 12.0 → 11.7 — 배터리에선 GPU 쪽만 느려진다. 그래서 `Test-NpuSwitch` 의 'TensorRT 재생 속도'가 배터리에서 0.78배속으로 실패했다(전원 연결 땐 0.92배속 통과)
- 캐시가 있을 때 고른 뒤 전환까지는 5~7초였다(노트북 · 그때 YOLO26s — 대부분 확인 단계, 그중 EP 카탈로그 조회가 4초 안팎). 지금 모델로 잰 값은 없다

## TensorRT — NVIDIA TensorRT for RTX (`MainWindow.Trt.cs`)

같은 NVIDIA GPU 를 DirectML 대신 TensorRT 로 쓴다. 2026-12-06 부터 쓸 수 있으면 기본 장치다(위 '기본 장치').

- **왜 FP16 짝인가**: TensorRT for RTX 는 모델에 적힌 정밀도대로 돈다(FP32 를 알아서 낮추지 않는다). `session.Run`(NpuBench):

  | | DirectML FP32 | TensorRT FP32 | **TensorRT FP16** | FP16 검출 (DirectML 대비 재현율 / 정밀도) |
  |---|---|---|---|---|
  | 데스크탑 · 지금 모델 1280×736 (12-06 — 결과 6b) | 20.4~20.6 ms | 12.9~13.2 ms | **6.1 ms** | 99.8% / 99.8% |
  | 노트북 · 그때 8클래스 640×384 (11-08 — 결과 6) | 10.0 ms | 6.6 ms | 2.8 ms | 99.6% / 99.9% |

  같은 입력이면 출력이 비트까지 같다(결과 6) — HUD 의 `BoxLayer.LooksSame` 이 그대로 된다. FP32 원본을 TensorRT 로 도는 길은 넣지 않았다(짝 하나로 단순하게)
- **FP16 짝은 DirectML 로 못 연다**(그래프 융합 `80070057`) — `best.onnx` 자리에 두면 앱이 뜨지 않는다(`Test-NpuSwitch` 의 '다른 모델' 후보에서도 짝은 뺀다)
- **대가**: `session.Run` 동안 그 스레드가 GPU 를 기다리며 돈다(1회당 CPU 시간 ≈ 추론 시간 — DirectML 은 1 ms 안팎. EP 옵션으로 못 바꾼다) · 첫 엔진 만들기 · 짝 파일 41 MB · NVIDIA RTX 전용
- **켜서 TensorRT 로 바뀌기까지** (데스크탑 · 지금 모델 · 배포본, 2026-12-08): 캐시 없는 첫 실행 9.1초(DirectML 제목 뒤 7.2초), 캐시가 있으면 5.3~5.4초(3.5~3.6초). 캐시 파일은 엔진 하나에 7.3 MB.
  노트북 11-08 · 640×384 는 콤보로 고른 뒤 16.9초, 캐시 뒤 6.7초였다 — 캐시 뒤 시간의 대부분은 확인 단계(①②)다
- `Test-NpuSwitch` 2b 가 보는 것: 창 응답 · 엔진 캐시 키 · 재생 속도 · 멈춘 프레임 두 곳의 검출이 GPU 와 같은지(두 곳인 까닭: 엔진이 옛 입력을 다시 쓰는 잘못을 가리려고) · SAHI(작업 스레드에서 같은 세션) · 재생 중 다시 고르면 캐시로 끊기지 않고 바뀌는지
- 지금 모델의 재생 배속(DirectML 대 TensorRT)은 docs/build-deploy.md '10클래스 YOLO26m 1280×736', HUD 실측은 docs/screen-hud.md

## 확인 안 한 것 · 한계

- 드라이버·NPU 펌웨어만 바뀌었을 때 옛 컴파일 결과를 써도 되는지(키에 없다) · ORT 가 바뀌면 컴파일 결과가 실제로 달라지는지(키에는 넣었다 — 견줘 본 적은 없다)
- `--npu` 로 켜는 길은 자동 테스트가 없다
- 지금 모델의 NPU 일치도는 화면 녹화 셋으로만 쟀다(test1~5 아님)
- TensorRT 의 EP 문맥 모델(`_ctx.onnx` — 미리 컴파일해 엔진 만들기를 더 줄인다고 한다)은 재 보지 않았다
- **데스크탑에선 NPU 를 확인할 수 없다** — NPU 쪽 코드·문구를 고치면 검증이 빈다(노트북에서 `Test-NpuSwitch`)
- DEEPX(`.dxnn`)는 DEEPX 칩 전용이라 여기선 못 쓴다

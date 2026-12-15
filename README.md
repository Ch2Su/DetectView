# DetectView

YOLO ONNX 모델로 **동영상 파일 · 웹캠 · 바탕화면**에서 실시간으로 물체를 검출하는 Windows 데스크톱 앱입니다.
WPF(.NET 10)로 만들었고, 추론은 Windows ML 의 ONNX Runtime 으로 **GPU(DirectML)** 에서 돌립니다. NVIDIA RTX GPU 에선 **TensorRT**, AMD Ryzen AI 에선 **NPU** 로도 돌릴 수 있습니다.
CCTV 영상에서 차로에 멈춰 선 차량(유고 후보)을 찾아 주는 기능도 들어 있습니다.

## 프로젝트 요약

- **무엇**: 동영상·웹캠·모니터 화면에서 사람과 차량을 실시간으로 검출하고, 도로 CCTV에서 차로에 5초 넘게 멈춘 차를 유고(사고·고장) 후보로 알려 주는 Windows 앱
- **구분**: 개인 프로젝트 (수업의 자유 주제 C# 과제로 시작해, 제출한 뒤 계속 발전시키는 중)
- **기간**: 2026-09 ~ 진행 중
- **기술**: C# · .NET 10 WPF, ONNX Runtime(Windows ML), DirectML · TensorRT · NPU, OpenCV
- **모델**: 직접 모으고 검수한 데이터로 파인튜닝한 YOLO26m 10클래스. 데이터와 학습은 [Local-Auto-Image-Labeling](https://github.com/Ch2Su/Local-Auto-Image-Labeling)에서 했습니다

### 결과

RTX 5060 Ti 데스크탑에서 잰 값입니다. 자세한 조건은 아래 [성능](#성능-참고)에 있습니다.

| 항목 | DirectML | TensorRT FP16 |
| --- | --- | --- |
| 추론 한 번 | 20.5 ms | 6.1 ms |
| 720p 영상 처리 | 33~38 FPS | 약 82 FPS |
| 화면 HUD (1080p) | 약 40 FPS | 약 104 FPS |

- 입력 축소 방식을 학습 때와 같게 맞추고 박스 좌표를 보정해 AP를 0.6555에서 0.6658로 올렸습니다 (당시 모델 YOLO26s, 시험 이미지 973장).
- 모델을 고를 때 같은 데이터로 YOLO26m과 RF-DETR-S를 학습해 비교했습니다. 16:9 영상에서 정확도(0.694 대 0.695)와 속도가 같아 기존 추론 경로를 그대로 쓰는 YOLO26m을 골랐습니다.
- 실제 앱을 조작하는 UI 자동화 테스트 438항목과 추적기 셀프 테스트 179항목으로 회귀를 확인합니다.

### 내 역할

개인 프로젝트입니다. 코드는 AI 코딩 에이전트(Claude Code)와 함께 작성했고 커밋 기록에 남아 있습니다. 제가 한 일은 다음과 같습니다.

- **방향과 결정**: 유고 감지를 목표로 정하고, 판정 규칙(차로 5초 정차, 정지선·갓길 구분), 모델 종류와 입력 크기(1280×736), 기본 추론 장치, 화면 구성을 골랐습니다.
- **데이터와 모델**: 영상을 모아 라벨링하고 모델을 학습시켰습니다.
- **측정과 검증**: 데스크탑과 NPU 노트북에서 속도와 검출 결과를 재고, 그 수치로 무엇을 기본값으로 할지 정했습니다.

### 한계

- 유고 감지의 운영 정확도는 재지 못했습니다. 영상 45개로 본 민감도 실험에서 문제 차량 23대 중 14대를 찾았고 오경보가 20건이었습니다. 정체 속의 사고와 차로 위의 사람은 찾지 못합니다.
- 지금 모델은 학습 이미지가 334장뿐입니다.
- NPU에서는 GPU보다 2.6배 느려 영상을 원래 속도로 재생하지 못합니다.

## 주요 기능

### 검출

- **동영상 파일** — mp4 · avi · mkv · webm 을 원본 속도로 재생하며 검출합니다. 메타데이터가 맞지 않는 화면 녹화(가변 프레임레이트) 파일도 정확한 위치로 시크합니다.
- **웹캠** — 연결된 카메라를 골라 실시간으로 검출합니다.
- **화면 HUD** — 모니터 화면을 캡처해 검출하고, 클릭이 통과하는 투명 오버레이로 그 위에 박스를 그립니다.
  캡처는 DXGI Desktop Duplication(안 되면 GDI)이고, 오버레이는 캡처에서 빠지므로 자기가 그린 박스를 다시 검출하지 않습니다. 화면이 그대로면 추론을 쉽니다.
- **표시** — 클래스 색 꺾쇠와 라벨(`CAR #12 정지 0.95`), 영상 왼쪽 위의 클래스별 개수 범례.
- **객체 추적** — 같은 물체에 같은 번호(`#12`)를 이어 붙이고, 1초 넘게 멈춘 물체엔 `정지`를 표시합니다.
- **정밀 분석(SAHI)** — 멈춘 프레임 한 장을 모델 입력 크기의 타일로 나눠 다시 검출하고 전체 프레임 검출과 합칩니다. 멀리 있는 작은 물체를 찾을 때 씁니다.

### 유고 감지 (동영상 파일)

- **관심 구역** — 영상을 멈춘 채 그 위에 다각형 구역을 그리고 유형(차로 · 갓길 · 정지선·대기 · 무시)을 붙입니다. 영상 옆 `<영상>.roi.json` 에 바로 저장되고, 다시 열면 돌아옵니다.
- **화면 전환 감지** — 카메라가 돌아가면 `화면 이동 중` 을 띄우고, 화면이 안정되면 번호를 새로 매깁니다. 스트림이 잠깐 검게 끊겼다 돌아온 것은 전환으로 보지 않습니다.
- **화면 식별(뷰)** — 회전하는 CCTV 가 지금 어느 자세(뷰)를 보고 있는지 알아봅니다(ORB 특징점 + 호모그래피). 구역은 그린 뷰에서만 쓰이고, 같은 뷰로 돌아오면 그 구역으로 감지를 이어 갑니다.
  천천히 하는 줌·팬으로 뷰를 벗어나는 것도 알아채고, 영상에 덧씌운 고정 글자(지명·방향 등)는 맞춤에서 뺍니다.
- **구역 진입·나감 로그** — 물체가 구역에 들고 날 때마다 영상 아래 이벤트 로그에 한 줄(`00:11.2 CAR #40 Z1 차로 진입`)이 쌓이고, [CSV 저장]으로 영상 옆 `<영상>.events.csv` 에 남깁니다.
- **유고 후보** — 차량이 차로 구역에 멈춘 채 5초 넘게 있으면 박스가 빨갛게(`TRUCK #14 유고 후보`) 바뀌고 로그에 행이 남습니다. 정지선·대기 구역의 정차와 줄지어 선 정체는 빼고 봅니다.
  갓길 구역에 멈춘 차는 한 단계 낮은 `갓길 정차`로 호박색 박스·행이 되고 머리줄에서 따로 셉니다.
  차가 다시 움직이면 `유고 해소`, 카메라가 돌아가 더 지켜볼 수 없으면 `관찰 끊김 — 확인 필요` 행이 남습니다. 후보 행의 [다시 보기]로 그 장면(멈추기 2초 전 ~ 후보가 된 2초 뒤)을 다시 볼 수 있습니다.
- **VLM 설명 (선택, 기본 꺼짐)** — 켜면 유고 후보마다 이 PC 의 로컬 VLM([Ollama](https://ollama.com) `qwen3.5:4b`)이 그 차 주변 그림을 보고 단서(출동 차량 · 경광등 · 차로 위 사람 · 앞에 선 차 …)와 한 줄 설명을 붙입니다.
  참고용이라 유고 판정은 바꾸지 않고, 그림은 PC 밖으로 나가지 않습니다.

## 요구 사항

| 항목 | 내용 |
|---|---|
| OS | Windows 11 x64 (Windows 10 은 확인하지 않았습니다) |
| GPU | DirectX 12 를 지원하는 GPU (DirectML) |
| 빌드 | [.NET 10 SDK](https://dotnet.microsoft.com/download) |
| TensorRT (선택) | NVIDIA RTX 30 시리즈 이후 GPU. 실행 공급자(TensorRT for RTX)는 Windows ML 이 필요할 때 내려받습니다 |
| NPU (선택) | AMD Ryzen AI NPU (XDNA 2). 실행 공급자(VitisAI)는 Windows ML 이 필요할 때 내려받습니다 |
| VLM 설명 (선택) | [Ollama](https://ollama.com) 와 `qwen3.5:4b` 모델 (GPU 메모리 약 4 GB) |
| 짝 모델 다시 만들기 (선택) | [uv](https://docs.astral.sh/uv/) — Python 을 따로 설치하지 않고 `tools/` 의 변환 스크립트를 돌립니다 |

NVIDIA GeForce RTX 5060 Ti 데스크탑과 RTX 5060 Laptop GPU · Ryzen AI 5 340(NPU) 노트북에서 확인했습니다.

## 빌드와 실행

```bash
dotnet build
```

`bin\Debug\net10.0-windows10.0.19041.0\DetectView.exe` 가 만들어지고, 모델(`best.onnx`)과 짝 모델(`best.fp16.onnx` · `best.npu.onnx`)이 그 옆에 복사됩니다.

배포용 단일 실행 파일:

```bash
dotnet publish DetectView.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

- 프로젝트 파일(`DetectView.csproj`)을 꼭 지정합니다. 빼면 폴더의 `.slnx` 가 잡혀 `NETSDK1194` 경고가 납니다.
- 결과는 `publish\DetectView.exe`(약 140 MB, .NET 런타임 포함)와 `best.onnx` 입니다. **모델은 exe 에 들어가지 않으니 같은 폴더에 둡니다.**
- 짝 모델은 publish 에 복사되지 않습니다. TensorRT · NPU 를 쓰려면 `best.fp16.onnx` · `best.npu.onnx` 도 exe 옆에 둡니다.
- 실행해서 창 제목 끝에 GPU 이름과 `(DirectML)` 이 보이면 GPU 초기화에 성공한 것입니다.
  예: `DetectView — YOLO26m 1280×736 (2026-12-06 학습) — NVIDIA GeForce RTX 5060 Ti (DirectML)`.
  TensorRT 를 쓸 수 있는 PC(NVIDIA RTX 30 이후 · `best.fp16.onnx` 있음)에선 곧이어 `(TensorRT · FP16)` 으로 바뀝니다

## 사용법

- **왼쪽 패널**
  - 소스: [파일 열기] · 카메라를 고르고 [카메라 시작] · 모니터를 고르고 [화면 HUD]
  - 분석: [정밀 분석(SAHI)] — 지금 보이는 한 장을 분석합니다. 재생 중이면 멈춥니다
  - 구역: 동영상을 일시정지한 뒤 [추가] → 영상 위를 클릭해 점을 찍고, 첫 점을 누르거나 Enter 로 닫습니다(Esc: 그만두기, 오른쪽 클릭: 한 점 취소).
    구역을 눌러 고른 뒤 점을 끌면 옮겨지고, 변 가운데 ○ 를 끌면 점이 늘고, 점을 고르고 Delete 를 누르면 지워집니다. 고른 구역은 유형을 바꾸거나 [지우기] 할 수 있습니다
  - 추론 장치: GPU / TensorRT / NPU
  - 맨 아래 [정지]
- **재생 줄** — 재생·일시정지, 위치 슬라이더(끌거나 눌러서 시크), 시간
- **이벤트 로그** — 영상 아래 접이식 패널. 구역 진입·나감과 유고 후보 행이 쌓이고(후보 행엔 [다시 보기]), [CSV 저장] · [비우기] · [VLM 설명](켜고 끄기)이 있습니다. 지금 화면에 구역이 없으면 헤더에 그 까닭이 뜹니다
- **상태바** — 상태 · 해상도 · FPS · 검출 수. 화면 HUD 중에 FPS 자리에 `대기 (화면 변화 없음)` 이 뜨면 화면이 그대로라 추론을 쉬는 중입니다
- **VLM 설명** 을 쓰려면 Ollama 를 설치하고 `ollama pull qwen3.5:4b` 로 모델을 받아 Ollama 를 띄워 둔 뒤 [VLM 설명]을 켭니다
- `DetectView.exe --npu` 로 시작하면 NPU 를 쓸 수 있는지 확인한 뒤 바로 NPU 로 바꿉니다. `--gpu` 로 시작하면 TensorRT 로 바꾸지 않고 GPU(DirectML)에 머뭅니다

### 문제 해결

**화면 HUD 가 `캡처 GDI (느림 — …)` 로 뜰 때** — 내장·외장 GPU 가 함께 있는 노트북에서는 프로세스가 어느 GPU 로 뜨느냐에 따라 화면 캡처(DXGI)가 안 될 수 있습니다.
상태바 안내대로 *설정 → 시스템 → 디스플레이 → 그래픽* 에서 `DetectView.exe` 를 '절전' 또는 '고성능'으로 지정하고 앱을 다시 시작하세요.
이 설정은 실행 파일 경로마다 따로라서, 자세한 단계와 지금 실행 중인 exe 경로는 상태바 툴팁에 있습니다.

## 모델

- `best.onnx` — Ultralytics **YOLO26m** 을 파인튜닝한 모델입니다(78 MB, 10클래스: person · car · motorcycle · truck · bus · scooter · bicycle · pickup · responder(출동 차량) · cone(라바콘)).
  입력은 16:9 영상에 맞춘 1280×736 고정이고(1280 으로 학습한 모델이라서다. 16:9 가 아닌 영상은 그만큼 작게 들어갑니다), 출력은 NMS 가 모델 안에 든 end-to-end `[1, 300, 6]` 입니다.
- 같은 형식의 다른 YOLO 모델로 바꿔 쓸 수 있습니다. 입력 크기는 모델에서 읽고, 창 제목의 모델 이름·입력 크기·학습일은 모델 메타데이터에서 읽습니다. 화면에는 위 10개 클래스만 보입니다.
  앱은 end-to-end 출력을 전제로 합니다. Ultralytics 8.4 로 YOLO26 을 내보낼 땐 `export(format="onnx", nms=False, max_det=300)` 처럼 `nms=False` 를 줘야 end-to-end 로 나옵니다(기본값은 NMS 전 원출력). 출력이 `[1, 300, 6]` 인지도 봅니다

### 추론 장치와 짝 모델

| 장치 | 모델 | 참고 |
|---|---|---|
| GPU (DirectML) | `best.onnx` | 모델을 처음 여는 장치. TensorRT 를 못 쓰면 이것으로 돕니다 |
| TensorRT | `best.fp16.onnx` (FP16, 입출력은 FP32) | 쓸 수 있으면 켤 때 자동으로 바꿉니다(기본). DirectML 보다 약 3배 빠릅니다 — 1280×736 모델은 DirectML 로는 60fps 영상이 제 속도를 못 냅니다. 켤 때 DirectML 로 먼저 뜬 뒤 몇 초 안에 바뀝니다(처음 한 번은 엔진을 만드느라 켜고 약 9초, 다음부터 약 5초). 추론하는 동안 CPU 코어 하나를 더 씁니다 |
| NPU | `best.npu.onnx` (A16W8 양자화) | 처음 한 번 1분 반쯤 컴파일합니다. GPU 를 비워 두지만, 1280×736 모델은 GPU 보다 2.6배 느려 원본 속도로 재생하지 못합니다 |

- 앱은 짝 모델에 적힌 원본 MD5 로 짝이 맞는지 확인하고, 맞지 않으면 그 장치를 막습니다.
- `best.onnx` 를 바꿨다면 짝 모델도 다시 만듭니다: `pwsh tools\Make-Fp16Model.ps1 -Model <best.onnx 경로>` · `pwsh tools\Make-NpuModel.ps1 -Model <best.onnx 경로> -Calib <보정용 영상·이미지 폴더>`

## 성능 (참고)

RTX 5060 Ti 데스크탑에서 지금 `best.onnx`(YOLO26m 1280×736, 10클래스)로 잰 값입니다(2026-12-06 · 처리 FPS 와 HUD 는 2026-12-08 배포본).

| 항목 | 값 |
|---|---|
| 추론 한 번 (`session.Run`) | DirectML 약 20.5 ms · TensorRT FP32 약 13 ms · TensorRT FP16(`best.fp16.onnx`) 6.1 ms |
| 파일 재생 (재생 속도 = 원본 대비) | 30fps 영상: DirectML 1.00배 · 60fps 영상: DirectML 0.5배 안팎 · TensorRT 0.7~1.0배(1080p60 AV1 녹화가 0.70 · 0.89, 나머지 0.96~1.00) |
| 파일 재생 처리 FPS (720p `test1.mp4`, 프레임 읽기 + 검출) | DirectML 33~38 FPS · TensorRT 약 82 FPS |
| 화면 HUD (1920×1080 모니터, 화면이 계속 바뀔 때) | DirectML 약 40 FPS · TensorRT 약 104 FPS (박스 지연 약 25 ms · 10 ms) |

- TensorRT FP16 의 검출은 DirectML 과 99.8% 같습니다.
- NPU 는 Ryzen AI 5 340 · RTX 5060 Laptop GPU 노트북에서 쟀습니다(2026-12-08): 추론 한 번 NPU 76.5 ms(같은 노트북의 DirectML 29.5 ms), 검출은 GPU 와 재현율 90.7% · 정밀도 97.7% 같습니다.
  앱에서 재생 처리가 약 12 FPS 라 60fps 영상은 0.19배, 30fps 영상도 약 0.4배 속도로 재생됩니다.

## 테스트

```bash
dotnet build
pwsh tests/ui/Run-All.ps1
```

- 실제 앱을 띄워 UI Automation 으로 조작하는 회귀 테스트입니다. 몇 분 동안 창이 여러 번 떴다 닫히고, 마우스를 움직이고, 바탕화면을 캡처합니다. 종료 코드 0 이면 모두 통과입니다.
- 테스트 영상(`publish\test1.mp4` · `test4.mp4` · `test5.mp4` · `test6.mp4`)은 사용 권리를 확인하지 못해 저장소에 들어 있지 않습니다. 가변 프레임레이트 표본만 `tests/ui/media` 에 있습니다.
  영상이 없으면 그 영상을 쓰는 테스트(또는 그 단계)는 `[INFO]` 로 건너뛰고, `Run-All` 이 끝에 건너뛴 곳을 모아 보여 줍니다. 건너뛰기만 있으면 종료 코드는 0 입니다.
  기대값이 영상 내용(멈춘 차의 위치·시각 등)에 맞춰져 있어 다른 영상을 `-Video` 로 넣으면 앱이 멀쩡해도 실패합니다.

  | 필요한 영상 | 테스트 |
  |---|---|
  | 없음 | `Test-VfrPlayback`(`tests/ui/media` 의 표본) · `Test-ScreenHud`(마지막 'HUD → 파일 전환' 단계만 `test1`) |
  | `test1.mp4` | `Test-FilePlayback` · `Test-NpuSwitch` · `Test-FileDetectFault`(5단계만 `test4`) |
  | `test4.mp4` | `Test-Tracking` · `Test-Roi` · `Test-Incident` · `Test-ShoulderStop` · `Test-VlmAnnotation` · `Test-ViewIdentity`(`test4` 조각을 이어 붙인 합성 영상) |
  | `test1` + `test4` | `Test-ZoneEvents` |
  | `test4` + `test5` | `Test-SceneChange` |
  | `test6.mp4` | `Test-CameraPose` |
- 배포본 검사: `pwsh tests/ui/Run-All.ps1 -ExeDir publish`
- 영상·GPU 없이 도는 추적기·유고 규칙 검증: `dotnet run --project experiments/TrackerCheck/TrackerCheck.csproj -c Release -- selftest`

## 폴더 구조

| 경로 | 내용 |
|---|---|
| 루트 `*.cs` · `*.xaml` | 앱. `MainWindow` 는 기능별 partial 파일(`MainWindow.<기능>.cs`)로 나뉩니다 |
| `tests/ui/` | UI 자동화 테스트 |
| `tools/` | 짝 모델 만들기 — TensorRT(`Make-Fp16Model.ps1`) · NPU(`Make-NpuModel.ps1`) |
| `experiments/` | 따로 빌드하는 실험 도구 — `TrackerCheck`(추적기·화면 식별 검증), `NpuBench`(NPU 정확도·속도), `RuntimeParity`(런타임 교체 전후 검출 비교), `RfDetrBench`(RF-DETR 와 YOLO 비교), `VlmCheck`(로컬 VLM 설명 실험), `PixelRule`(화소만 보는 모델에 유고 규칙을 가르쳐 보는 연구용 실험) |
| `CLAUDE.md` | 설계 결정과 고칠 때 주의할 점 |
| `docs/` | 기능별 자세한 설명과 실측 기록 |

## 개발 메모

- ONNX Runtime 은 Windows ML(`Microsoft.Windows.AI.MachineLearning`) 것 하나만 씁니다. `Microsoft.ML.OnnxRuntime.*` 같은 다른 ONNX Runtime 패키지를 넣으면 이름이 겹쳐 로드되지 않습니다.
- OpenCvSharp 의 관리·네이티브 두 패키지는 같은 판이어야 합니다. 판은 `Directory.Build.props` 한 곳에서만 바꿉니다.
- 화면 모양(색 · 글꼴 · 박스 · 상태바 칸 폭)은 `App.xaml` 한 곳에 있습니다.
- 버그와 개선 거리는 GitHub 이슈로 관리합니다.

## 라이선스

[GNU AGPL-3.0](LICENSE) — Copyright (C) 2026 Ch2Su

- 저장소에 든 모델(`best.onnx` · `best.npu.onnx` · `best.fp16.onnx`)은 Ultralytics YOLO26m 을 파인튜닝한 것입니다. Ultralytics 는 YOLO 로 학습한 모델과
  그 모델을 쓰는 프로젝트에 AGPL-3.0 을 요구해서([Ultralytics Licensing](https://www.ultralytics.com/license)) 프로젝트 전체를 AGPL-3.0 으로 공개합니다.
- 고친 판을 배포하거나 네트워크 서비스로 제공하면 그 소스도 AGPL-3.0 으로 공개해야 합니다.
- 저장소에 들어 있는 다른 사람의 코드(`WindowsMlExecutionProvider.cs` 의 바탕인 YoloDotNet)와 그 라이선스 전문은
  [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 에 있습니다.

빌드할 때 NuGet 으로 받는 외부 구성요소는 다음과 같습니다(저장소에는 들어 있지 않습니다). 빌드한 실행 파일을 배포할 땐 이 구성요소들의 고지도 함께 넣어야 합니다.

| 구성요소 | 판 | 라이선스 |
|---|---|---|
| [YoloDotNet](https://github.com/NickSwardh/YoloDotNet) | 4.2.0 | MIT |
| [OpenCvSharp5](https://github.com/shimat/opencvsharp) · runtime.win | 5.1.0.20261125 | Apache-2.0 |
| SkiaSharp | 4.159.0 | MIT |
| Vortice.DXGI · Vortice.Direct3D11 | 3.8.3 | MIT |
| [DirectShowLib.Standard](https://github.com/luthfiampas/DirectShowLib) | 2.1.0 | LGPL-2.1 |
| [Windows ML](https://github.com/microsoft/windowsml) (`Microsoft.Windows.AI.MachineLearning`) | 2.6.93 | Microsoft 소프트웨어 사용 조건 |

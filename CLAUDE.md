# CLAUDE.md — DetectView

WPF(.NET 10) 실시간 객체 검출 애플리케이션. YOLO ONNX 모델을 **DirectML(GPU)** 로 추론해
① 동영상 파일 ② 웹캠 ③ 바탕화면 실시간 캡처(투명 HUD 오버레이) 세 가지 소스를 처리한다.

## 이름 (2026-11-03 정리 — 이제 모두 `DetectView`)

| 항목 | 값 | 비고 |
|---|---|---|
| 폴더 | `C:\DetectView` | 2026-11-17 데스크탑으로 옮김(아래 "개발 PC"). 그 전 노트북에선 `E:\DetectView` — 그 앞은 `E:\VS_E\YOLO11_Test`(2026-11-03 옮김, 옛 폴더는 사용자가 백업한 뒤 지웠다 — 2026-11-04 무렵) |
| 프로젝트·솔루션 / 네임스페이스 / `AssemblyName` / 제품명 / 창 제목 | `DetectView` (`DetectView.csproj`·`DetectView.slnx`·`namespace DetectView`) | 예전엔 `YOLO11_Test` 였다 — 옛 이름은 git 기록(`old-history` 태그)과 클라우드에 백업한 옛 `old/` 안에만 남는다 |
| 배포 폴더 | `publish` | 예전 `publish_gpu_ver` |
| 모델 | YOLO**26m** 파인튜닝 ONNX, 입력 **1280×736**(16:9 영상용) (`best.onnx`, 78 MB, **10클래스** — 8클래스에 `responder`(출동 차량)·`cone`(라바콘)) | 2026-12-06 교체 — 라벨링 도구(지금 `C:\local_auto_labeling`)가 12-06 첫 분할로 **1280 에서 학습**한 10클래스 YOLO26m(`best_y26m_10cls_split1.pt` — 사용자 결정: 입력도 1280×736, 기본 장치 TensorRT — 아래 "추론 장치"). 그 전: YOLO26m 640×384 8클래스(11-08~, 배포 폴더엔 12-06 같은 날 넣고 이것은 `publish\best.yolo26m-1108.onnx` 로 보관) · 같은 YOLO26m 640×384 7클래스(11-06~, "RF-DETR 검토" 3단계) · YOLO26s 640×640(36 MB, 2026-09-11~ · 그 전엔 9.5 MB 모델). YOLO11 아님 |

원래 학교 과제로 시작해(제출 완료) 지금은 개인 취미 프로젝트다. CPU 추론 → GPU(DirectML) 전환이 끝난 상태.
**이 문서·`docs/`·메모의 옛 서술(날짜가 붙은 기록)에는 `YOLO11_Test`·`publish_gpu_ver` 대신 새 이름이 들어가 있다** — 이름만 일괄로 바꿨고 그때 폴더가 달랐다는 건 위 표가 말해 준다.
Windows 그래픽 설정(`HKCU\…\UserGpuPreferences`)은 exe 경로별이라 옛 `publish_gpu_ver\DetectView.exe` 의 `GpuPreference=0` 은 폴더를 옮긴 새 exe 에 없다 —
없으면 'Windows에서 결정'(0 과 같은 동작)이다. 필요하면 설정 → 디스플레이 → 그래픽에서 새 exe 를 다시 지정한다 (이 도구로는 건드리지 않는다). 하이브리드 GPU 인 노트북 얘기다 — 데스크탑은 하이브리드가 아니다(같은 RTX 5060 Ti 두 장 — 2026-12-05 확인).

## 개발 PC (2026-11-17 노트북 → 데스크탑)

- **지금: 데스크탑** `C:\DetectView` — Intel i5-14400F · **NVIDIA RTX 5060 Ti 두 장**(2026-12-05 확인 — GPU 0 PCIe x8 — 놀 때 1.5 GB 를 써 바탕화면이 여기로 보인다, GPU 1 x4. 그 전 기록·실측은 한 장 때다. 내장 그래픽 없음 → 하이브리드 GPU 아님) · **NPU 없음** · 배터리 없음 · 모니터 1대 2560×1440
- 그 전: 노트북 `E:\DetectView` — Ryzen AI 5 340 · Radeon 840M + RTX 5060 Laptop(하이브리드) · AMD NPU · 배터리.
  2026-12-08 노트북에 `C:\DetectView\repo` 로 새로 clone 해 NPU 를 확인했다(docs/npu.md) — 지금 노트북엔 E: 드라이브도 테스트 영상도 없다. 거기서 고친 테스트·문서는 올리지 않았다(사용자 결정 — 실측만 이 저장소 문서로 옮겼다)
  **이 문서·`docs/`·메모에서 2026-11-17 전의 '이 PC'·성능 실측·GPU 이름·`E:\` 경로는 모두 노트북 것이다** — 데스크탑에서 잰 값과 섞어 견주지 말 것(날짜가 붙은 옛 기록은 그때 사실이라 고치지 않는다)
- 데스크탑에선 확인할 수 없는 것: 하이브리드 GPU·DXGI 어댑터 함정("화면 HUD"), NPU(장치 목록에서 막히고 `Test-NpuSwitch` 의 NPU 쪽은 [INFO] 로 건너뛴다 — NPU 실패 경로 셋은
  툴팁 사유만 본다. 항목은 VitisAI 가 없어 어차피 막혀 있다). 그 코드·규칙은 그대로 둔다 — 그 영역을 고치면 검증이 비는 걸 알린다
- 데스크탑에 옮기지 않은 것: 옛 worktree(라벨링 도구는 2026-12-06 무렵 `C:\local_auto_labeling` 으로 옮겨 왔다 — 데스크탑 WSL 에 그 학습 환경·데이터셋도 있다. Ollama 모델은 이 PC 에서 새로 받았다 — 사용자 환경 변수 `OLLAMA_MODELS` = `E:\ollama\models`, 12-05 확인). `old-history` 태그 · `pre-push` 훅 · 로컬 브랜치는 같이 왔다
- 전역 Claude 설정(`~/.claude/settings.json` — graft 훅·자동 모드)은 아직 켜지 않았다(`settings.json.from-laptop` 으로만 있다 — 켜는 건 사용자). 그동안 `graft/` 의 `.md` 카드는
  갱신되지 않는다(아래 '코드 인덱스' — 데스크탑에선 2026-11-11 노트북 빌드 그대로). graft 도구(ask·grep·callers·skeleton)는 쿼리마다 그래프를 새로 읽으니 그것만 믿는다
- .NET SDK 가 10.0.404 · 11.0.100 둘이고 `global.json` 이 없어 빌드는 SDK 11 로 돈다(TFM 은 그대로 net10.0). 이전 경과·그날 검증은 docs/testing.md 의 2026-11-17 기록
- **스마트 앱 컨트롤이 켜졌다**(2026-11-22 08:06 부터 — 평가 모드에서 바뀐 것으로 보인다): 새로 빌드한 서명 없는 exe·dll 이 '응용 프로그램 제어 정책에서 이 파일을 차단했습니다'(0x800711C7)로 막힐 수 있다
  (파일마다 판정이 달라 같은 코드도 어떤 빌드는 통과). 그날 UI 테스트는 못 돌렸고(`DetectView.exe` 가 막힘) TrackerCheck 는 통과한 빌드로만 돌렸다(docs/testing.md 2026-11-22). 보안 설정은 사용자 몫 — 도구로 끄거나 우회하지 않는다.
  켜져 있는 동안 TrackerCheck 는 빌드마다 새 폴더에(`-o experiments\TrackerCheck\bin\<이름>` — 저장소 안이어야 `FindRepoRoot` 가 찾는다) 둔다 — 통과한 빌드를 덮어쓰면 잃는다(빌드는 결정적이라 같은 소스로 다시 만들면 같은 파일)

## 빌드 · 배포

```bash
dotnet publish DetectView.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

- 프로젝트 파일(`DetectView.csproj`)을 꼭 지정한다. 생략하면 폴더의 `.slnx` 가 잡혀 `NETSDK1194`(솔루션 + `--output`) 경고가 난다
- 결과: `DetectView.exe` 한 파일 141.3 MB(148,211,469 바이트 — 12-06 10클래스·TensorRT 기본판 `faf0df0`. 그 전 `819b247` 147,026,775 · `77751ba` 132,731,402 — OpenCV 5 네이티브가 커졌다. 판별 배포 이력은 docs/build-deploy.md). 테스트 영상(`test*.mp4`)은 같은 폴더에 있어도 덮어쓰지 않는다
- publish 뒤에는 배포본으로 UI 테스트를 돌린다: `pwsh tests\ui\Run-All.ps1 -ExeDir publish`
- **`publish\best.onnx` 는 루트의 것과 다를 수 있고, 사용자가 수시로 바꾼다. 건드리지 말 것** (바꾼 경과와 옆에 보관한 옛 모델 이름은 docs/build-deploy.md — 12-06 부터 루트와 같은 10클래스 YOLO26m 1280×736 이다. 옛 8클래스는 옆에 `best.yolo26m-1108.*` 로 보관).
  **성능을 재거나 비교하기 전엔 그 순간 어떤 모델인지 확인한다** — 앱이 떠 있으면 창 제목에 보이고, 아니면 파일 끝의 Ultralytics 메타데이터를 읽는다(한 줄 명령은 docs/build-deploy.md)
- 배포 폴더 모델을 바꾸면 짝 둘도 다시 만든다: NPU `pwsh tools\Make-NpuModel.ps1 -Model publish\best.onnx` (→ 그 옆 `best.npu.onnx`) ·
  TensorRT `pwsh tools\Make-Fp16Model.ps1 -Model publish\best.onnx` (→ 그 옆 `best.fp16.onnx`, 2026-11-08 — 아래 "추론 장치").
  두 도구는 결과가 원본과 같은 파일(같은 경로·하드 링크)이면 멈추고 임시 파일에 다 쓴 뒤 옮긴다(2026-11-28 — 예전 FP16 도구는 `-Out` 이 원본이면 덮어쓰고 '차이 0'으로 통과했다)
- **앱용 ONNX 를 새로 내보낼 땐 end-to-end(`[1,300,6]`)인지 본다** — Ultralytics 8.4.142(라벨링 도구가 쓰는 판)의 `export(format="onnx")` 기본값은 NMS 전 원출력 `[1,84,8400]` 이다.
  `nms=False`(또는 `end2end=True`)를 줄 것. val 도 `nms=False` 를 줘야 앱과 같은 걸 잰다(안 주면 mAP 가 0.007~0.010 높게 나온다). 내보내기 명령·실측은 docs/build-deploy.md.
  **`max_det=300` 도 준다**(2026-12-06 — 라벨링 도구의 12-06 가중치엔 그 도구의 `max_det` 1000 이 박혀 있어 그냥 내보내면 `[1,1000,6]`). **입력 크기는 학습 크기를 따른다** — 1280 으로 학습한 10클래스를 640×384 로 내보내면
  test 공통 8클래스 mAP50-95 가 0.508 → 0.366 으로 떨어지고 라바콘은 0.21 → 0.04 였다(그때 8클래스@640 0.454 — docs/build-deploy.md)
- publish 는 `best.onnx` 를 `PreserveNewest` 로 복사한다 → **루트 `best.onnx` 가 배포 폴더의 것보다 새로우면 덮어쓴다**.
  **worktree 에서 배포하면 거의 늘 그렇다**(루트 `best.onnx` 의 시각이 체크아웃한 때다) — 그땐 임시 폴더로 `-o` 를 주고 `DetectView.exe` 만 배포 폴더로 옮긴다(2026-11-05).
  worktree 에서 UI 테스트를 돌릴 때도 테스트가 `<저장소>\publish\test*.mp4` 를 찾으니 worktree 에 `publish` → 본 checkout 의 `publish`(지금 `C:\DetectView\publish`) 연결(junction)을 두고, 끝나면 링크만 지운다
- `best.onnx` 는 단일 파일 exe에 포함되지 않는다. **exe 옆에 같이 놓아야** 실행된다.
  경로는 작업 디렉터리가 아니라 `AppContext.BaseDirectory`(exe 폴더) 기준이다. 예전엔 상대 경로라 바로가기의 "시작 위치"나
  다른 폴더에서 실행하면 모델을 못 찾고 엉뚱하게 "GPU 드라이버 확인" 오류를 냈다 (2026-09-23 수정, 실측 확인)
- `.csproj` 의 `ExcludeSymbolsFromPublish` 타깃이 publish 출력에서 pdb(~92 MB, exe 밖에 따로 생기던 것)와 `.lib` 를 뺀다. 배포물은 `DetectView.exe` + `best.onnx` 뿐이다.
- 실행 시 창 제목이 `DetectView — <모델> <입력 가로×세로> (<학습일> 학습) — <GPU 이름> (DirectML)` 로 바뀌면 GPU 초기화 성공이다.
  예: `DetectView — YOLO26m 1280×736 (2026-12-06 학습) — NVIDIA GeForce RTX 5060 Ti (DirectML)`(노트북에선 `… RTX 5060 Laptop GPU`). 스모크 테스트는 이걸로 확인하면 된다.
  12-06 부터는 그 뒤 TensorRT 를 쓸 수 있으면 수 초~10초 안에 `… (TensorRT · FP16)` 로 다시 바뀐다(`--gpu` 로 띄우면 DirectML 그대로 — 아래 "추론 장치")
  제목을 만드는 법(`DescribeModel` — 이름·입력 크기·학습일을 어디서 뽑는지)은 docs/build-deploy.md

## 파일 구조

파일별 역할 표는 [docs/files.md](docs/files.md) 에 있다(실험 프로젝트는 `experiments/CLAUDE.md` — 그 폴더의 파일을 다룰 때 읽힌다).
`MainWindow` 는 partial class 로 기능별 분할돼 있다(`MainWindow.<기능>.cs` — 솔루션 탐색기에서는 `MainWindow.xaml` 아래에 묶여 보임). 코드 위치는 graft 로 찾는다.
표에만 적혀 있던 규칙 셋은 여기에도 둔다(나머지 설명은 그 표):
- 남의 코드·파일을 가져오면 `THIRD-PARTY-NOTICES.md` 에 더한다(저장소 라이선스는 GNU AGPL-3.0 — `LICENSE`)
- `README.md`(GitHub 첫 화면)는 화면이 크게 바뀌면 같이 고친다. 스크린샷은 영상 사용 권리를 확인하지 못해 뺐다 — 다시 넣으려면 권리가 분명한 영상으로
- graft 훅은 전역 `~/.claude/settings.json` 에만 둔다(프로젝트에도 있으면 훅이 두 번 돈다). graft 가 저장소에 만들어 넣던 상태줄(`.claude/helpers/graft-statusline.cjs`)·스킬(`.claude/skills/graft/`)과
  그 상태줄을 부르던 `.claude/settings.json` 의 `statusLine`·`subagentStatusLine` 도 2026-11-28 뺐다(사용자 결정). graft 를 이 저장소에 다시 설치해 프로젝트 훅·`graft-hooks.cjs`·이것들이 돌아오면 다시 뺀다

## 자세한 문서 (`docs/` — 세션마다 자동으로 읽히지 않는다)

CLAUDE.md 가 매 세션 컨텍스트를 너무 많이 차지해서(13만 자) 2026-11-05 긴 설명·실측·지난 기록을 `docs/` 로 글자 그대로 옮겼다.
아래 절 가운데 링크가 있는 것은 요약과 꼭 지킬 규칙만 남겼으니 **그 영역을 고치기 전엔 해당 문서를 읽는다**.

| 문서 | 내용 |
|---|---|
| `docs/playback.md` | 파일 재생 · 시크 — VFR 판정 · 시크 전략 · 재생 시계 · 멈춘 채 시크·한 장 보기 · EOF |
| `docs/screen-hud.md` | 화면 HUD — 오버레이 · DXGI/GDI 캡처 · 하이브리드 GPU · 캡처 복구 · 상태바 칸 · 새 화면 고리 · 지연 처리 · 성능 실측 · 입력 축소 |
| `docs/incident-detection.md` | 유고 감지 — 추적기 · 관심 구역 · 화면 전환 감지 · 구역 진입·나감 이벤트 · 유고 규칙 · 화면 식별 |
| `docs/npu.md` | 추론 장치 — NPU · TensorRT: 장치 전환 · 짝 모델 · 캐시 키 · 실측 |
| `docs/ui-design.md` | 화면 디자인 — 배치 · `App.xaml` · 박스 그리기 · 클래스별 개수 범례 |
| `docs/rf-detr.md` | RF-DETR 검토 — 단계별 결과(실험 자체는 `experiments/RfDetrBench/README.md`) |
| `docs/vlm-annotation.md` | VLM 설명 — 유고 후보에 로컬 VLM 단서·설명을 붙인다(2026-11-07 구현 — 화면 '두 줄 행'): 흐름·크롭·단서 표시·실패·GPU 공유 실측·실험과의 대조·진짜 Ollama 확인 |
| `docs/testing.md` | UI 테스트 — 파일별 설명 · 지난 전체 통과 기록 · 테스트가 확인하지 않는 것 |
| `docs/files.md` | 파일 구조 — 파일별 역할 표(2026-11-10 CLAUDE.md 에서 옮김) |
| `docs/build-deploy.md` | 빌드 · 배포 — 배포 이력 · 배포 폴더 모델을 바꾼 경과 · ONNX 내보내기 실측 · 창 제목 만드는 법 |
| `docs/runtime.md` | 런타임 교체 전후 비교 · OpenCvSharp 판을 맞춘 경과 · 중복 박스 필터 실측 |
| `docs/repo-history.md` | 공개 저장소 경과 — 첫 커밋 · 옛 기록 보관 · 공개 정리 |

새로 알게 된 실측·경과는 해당 `docs/` 문서에 쓰고, CLAUDE.md 에는 모든 세션이 알아야 할 규칙·함정만 더한다.

## 절대 건드리면 안 되는 것들 (실제로 한 번씩 터졌던 부분)

### 1. ONNX Runtime 은 Windows ML 것 하나만 (2026-10-24 `spike/windows-ml-runtime` 에서 교체)
```xml
<PackageReference Include="Microsoft.Windows.AI.MachineLearning" Version="2.6.93" />
```
- Windows ML 은 `Microsoft.ML.OnnxRuntime.dll`(관리 어셈블리, **버전 0.0.0.0**, 서명 `f27f157f0a5b7bb6`)과 `onnxruntime.dll`(1.30 — 2026-12-06 Windows ML 2.4.89(ORT 1.27)에서 올림)·`DirectML.dll` 을 가져온다.
  `Microsoft.ML.OnnxRuntime.*` 나 `YoloDotNet.ExecutionProvider.*` 패키지를 넣으면 **이름이 겹친다**. 그 공급자들은 ORT 1.23.0.0 에 묶여 컴파일돼서 0.0.0.0 으로는 로드조차 안 된다
- 그래서 실행 공급자는 직접 둔다: `WindowsMlExecutionProvider.cs` — YoloDotNet `IExecutionProvider` 구현 (YoloDotNet 의 DirectML 공급자 MIT 소스 바탕).
  YoloDotNet 본체는 ORT 를 참조하지 않고 세션을 리플렉션으로 읽는다(`ParseOnnx`). GPU 는 Windows ML 에 들어 있는 DirectML 로 돈다 (EP 카탈로그 다운로드 없음).
  원본과 다른 점 두 가지(2026-10-25): FP16 출력 버퍼를 **모든 차원의 곱**으로 잡는다(원본은 앞 두 차원만 곱해 분할 마스크 같은 4차원 출력에서 범위를 넘음 — 지금 모델은 FP32 라 해당 없음),
  생성자에서 세션을 만든 뒤 실패하면 세션을 해제하고 넘긴다
- **TensorRT 도 이 런타임으로 쓴다** — Windows ML EP 카탈로그에 NVIDIA TensorRT for RTX EP(`NvTensorRTRTXExecutionProvider`)가 VitisAI 처럼 들어온다.
  TensorRT 를 쓰겠다고 `Microsoft.ML.OnnxRuntime.Gpu` 류 패키지를 넣지 말 것(위 이름 겹침). 2026-11-08 실측: 같은 모델 FP32 6.6 ms · FP16 2.8 ms(DirectML 10.0 ms), 검출은 사실상 같고
  같은 입력이면 비트까지 같다. 대가는 추론 동안 CPU 코어 하나가 돌고, 첫 엔진 만들기 약 10초(`experiments/NpuBench` README 결과 6).
  같은 날 앱의 '추론 장치'에 TensorRT 로 넣었다 — 아래 "추론 장치"
- DirectML 장치는 DXGI 어댑터의 **PCI 벤더·장치 ID 로** 맞춘다(`SelectBestGpu` → `FindDmlDevice`). 하이브리드인 노트북은 DirectML 장치가 AMD·NVIDIA 둘이다(데스크탑은 12-05 부터 같은 NVIDIA 두 장 — 벤더·장치 ID 가 같은데 앱은 GPU 0(바탕화면이 있는 장)에서 돈다: 그날 GPU 별 사용률로 확인, VlmCheck 결과 16 ②). 못 찾으면 첫 DirectML 장치로 돌고 제목에 `<벤더> GPU` 로 드러난다
- 검증법: 출력의 `runtimes\win-x64\native\onnxruntime.dll` 이 **23.1 MB · 파일 버전 1.30.1**, `DirectML.dll` 17.8 MB(1.15.4 — 2.6.93 에서도 그대로). 실행 중 프로세스 모듈에 이 둘이 올라와 있어야 한다
- TFM 은 `net10.0-windows10.0.19041.0` (Windows ML 의 WinRT API 때문에 SDK 버전 필요). **22621 이상으로 올리지 말 것** — `Vortice.DXGI` 가 그 TFM 전용 빌드로 바뀐다. Debug 출력도 `bin\Debug\net10.0-windows10.0.19041.0\` 로 바뀌었다
- 교체 전후 속도는 차이가 없고 **검출 결과는 비트 단위로 같다**(실측은 docs/runtime.md) — 런타임을 다시 바꿀 땐 `experiments/RuntimeParity/`(같은 소스를 `Old/`·`WinML/` 로 두 번 빌드)로 같은 방법으로 확인한다
- 이전 조합(`Microsoft.ML.OnnxRuntime.DirectML`/`.Managed`/`ExcludeAssets` 세 줄, `onnxruntime.dll` 16.4 MB 검증)은 `main` 기록에 있다.
  그때의 교훈은 그대로다: 코드에서 쓰지도 않던 `YoloSharp` 6.1.0 이 `Microsoft.ML.OnnxRuntime >= 1.23.2` 를 끌어와 CPU판으로 되돌려놨었다. **ONNX 관련 패키지를 추가할 때 이 충돌을 먼저 의심할 것.**
- 미사용 패키지(`Compunet.ScreenCapture`, `SixLabors.ImageSharp`, `OpenCvSharp4.Extensions`/`.WpfExtensions`/`.Windows`)는 2026-09-11 제거했다. `Vortice.Direct3D11` 은 DXGI 캡처용으로 추가(`Vortice.DXGI` 와 같은 3.8.3 으로 맞출 것).
- `SkiaSharp` 는 4.159.0 인데 YoloDotNet 4.2.0 은 3.119.1 을 참조해 컴파일됐다(2026-12-06 — 빌드로는 이진 호환을 모른다: RuntimeParity 검출 CSV 가 바이트까지 같은 것으로 확인, docs/runtime.md).
  SkiaSharp·YoloDotNet 을 바꿀 땐 RuntimeParity(WinML)로 같은지 먼저 본다
- OpenCvSharp 두 패키지(관리 `OpenCvSharp5`·네이티브 `OpenCvSharp5.runtime.win`)는 **같은 날짜 판**이어야 한다. 판은 저장소 루트 **`Directory.Build.props` 의 `OpenCvSharpVersion` 한 곳**이고,
  본 앱과 실험 프로젝트 다섯(NpuBench·TrackerCheck·RfDetrBench·RuntimeParity/Old·WinML)의 두 `PackageReference` 가 모두 그 값을 쓴다. 지금 판은 **5.1.0.20261125**(두 nuspec 이 같은 원본 커밋 shimat/opencvsharp `579d40f` 을 가리키는 짝 —
  2026-12-06 `OpenCvSharp4` 4.13.0.20260302 에서 올렸다: AV1 하드웨어 디코딩 때문, 사용자 결정. 4.x 의 `OpenCvSharp4` 패키지를 다시 섞지 말 것).
  (4.13 때 두 판이 어긋나 있던 경과, 5.1 로 올리며 바뀐 API·달라진 것·검증은 docs/runtime.md 'OpenCvSharp 판')
  **OpenCV 5 에서 결과가 달라진 함수**(12-06 실측): `PutText`(글꼴 엔진이 바뀌어 글자 모양이 다르다)·`WarpAffine`(정수 이동이 아닌 변환)·`FindHomography`(행렬이 소수 6~8째 자리에서 다르다 — 인라이어 수는 같다)·
  `AddWeighted` 일부. 앱은 `FindHomography` 만 쓴다(문턱 바로 옆 판정이 갈릴 수 있다 — 셀프 테스트 ⑬ 25 가 둘째 움직임을 2초 늦게 잡는다). 앱이 쓰는 나머지(흑백 변환·축소·ORB·SIFT·매칭·JPEG)는 4.13 과 비트까지 같고,
  셀프 테스트의 합성 글자는 4.13 이 그린 대로 구운 도장을 찍는다(`experiments/TrackerCheck/TextStamps.cs` — 장면에 글자를 새로 그릴 땐 `PutText` 대신 도장을 굽는다). 디코딩·시크는 test1~5 · VFR 표본 셋이 4.13 과 같고 test6(1620×1080)만 화소가 조금 다르다(시각·시크는 같다)
  **판은 `Directory.Build.props` 에서만 바꾼다** — `dotnet add package` 로 한쪽만 올리면 그 줄의 `$(OpenCvSharpVersion)` 이 숫자로 덮여 다시 어긋난다(속성이 비면 복원이 NU1015 로 멈춘다).
  바꿀 땐 ① NuGet 에 그 날짜의 runtime.win 이 있는지 먼저 보고 ② 네이티브가 바뀌면 아래 "파일 재생 · 시크"의 OpenCV 동작·검출 결과(RuntimeParity)·UI 테스트를 다시 본다.
  `Directory.Build.props` 는 MSBuild 가 위로 올라가며 처음 찾은 하나만 읽어서 `.claude\worktrees\` 의 빌드(예전엔 `old\*.csproj` 도)도 가져간다 — 지금은 속성 하나라 무해하지만 타깃을 넣으면 그 빌드들에도 걸린다

### 2. `TargetClasses` 의 `"scooter"`·`"pickup"` 은 의도된 것
```csharp
["person", "car", "motorcycle", "truck", "bus", "scooter", "bicycle", "pickup", "responder", "cone"]
```
COCO-80에 없는 클래스처럼 보여도 **사용자가 의도한 것**이다. 정리 대상이 아니다.
루트 모델의 클래스가 정확히 이 10개(`bicycle, bus, car, motorcycle, person, scooter, truck, pickup, responder, cone` — 라벨링 도구의 순서, 뒤의 셋은 뒤에 붙인 것)라서 그 모델로는 필터가 걸러내는 게 없다.
`pickup` 은 2026-11-08 8클래스 모델로 바꾸며 더했다(사용자: "8클래스에요"), `responder`(출동 차량 — 소방·구급·경찰·도로공사 순찰·견인)·`cone`(라바콘)은 2026-12-06 10클래스 모델로 바꾸며 더했다 — 빼면 그 검출이 통째로 사라진다.
차량 묶음(`DuplicateBoxes` — responder 는 차라 넣고 cone 은 뺀다)·범례 순서(`BoxLayer.LegendOrder` — pickup 은 truck 바로 아래, responder 는 그 아래, cone 은 맨 끝)·박스 색(`Box.pickup` · `Box.responder` 초록 · `Box.cone` 흰색)·
TrackerCheck 사본 둘에도 같이 더했다. 클래스를 또 더하면 이 다섯 곳과 UI 테스트의 차량 라벨 패턴(`Test-Incident`·`Test-VlmAnnotation` 의 `$veh`, `Test-Incident`·`Test-ZoneEvents` 의 CSV 패턴)을 함께 고친다.
responder 도 차량 묶음이라 차로에 5초 멈추면 유고 후보가 된다(사고 현장의 출동 차량도 '차로에 선 차'다 — 그 판정을 바꿀지는 정하지 않았다). cone 은 추적·구역 이벤트엔 들어가고 유고 판정엔 안 들어간다.
모델을 바꿔 쓸 때의 안전장치다 — 실제로 배포 폴더에 COCO 80클래스 YOLO26x 를 넣어 쓴 적이 있고, 그땐 이 필터가 6개 클래스만 남긴다(COCO 엔 scooter·pickup·responder·cone 없음).
보관한 7·8클래스 모델(`publish\best.yolo26m-1105.onnx` · `best.yolo26m-1108.onnx`)로 되돌려 쓰면 없는 클래스가 나오지 않을 뿐 아무것도 바뀌지 않는다.

### 3. 모델은 end-to-end NMS 내장
출력 `[1,300,6]`, 입력 고정(`dynamic:False`) — 지금 루트 모델은 `[1,3,736,1280]`(16:9 영상용 1280×736, 2026-12-06 — 그 전 640×384(11-06~) · YOLO26s 는 `[1,3,640,640]`). 추론 해상도는 **모델이 결정**하며 코드로 바꿀 수 없다 —
레터박스(`YoloLetterbox`)·SAHI 타일·NPU 짝 보정은 모델 입력 크기를 읽어 따른다. 16:9 가 아닌 소스(test5 1280×854 · 4:3 웹캠)는 640×640 판보다 작게 들어간다(소스 비율로 세션을 고르지 않는다 — "RF-DETR 검토").
따라서 단일 프레임 추론 후 **일반 NMS(교차 클래스 포함)는 다시 돌리지 않는다**(SAHI 타일 병합은 별개).
단, **같은 자리 중복 박스는 실제로 나와서 그것만 뺀다** (2026-10-24 실측: test4 916 프레임 중 466 프레임에 같은 묶음 IoU>0.7 쌍, 대부분 **같은 클래스 IoU≈1.0** —
`RunObjectDetection` 의 `iou` 인자가 이 end-to-end 모델엔 걸리지 않는 것으로 보인다. 범위만 다른 중복(짐칸·탑승자 포함/제외, IoU 0.5~0.7)과 같은 자리 car+truck 도 있다).
예전엔 겹쳐 그려져 티가 안 났지만 라벨이 겹치고 상태바·HUD·SAHI 검출 수가 부풀었다.
- 규칙은 `Detection.cs` 의 **`DuplicateBoxes` 하나** — 앱 표시와 추적기가 같이 쓴다. 같은 묶음(차량 8종은 한 묶음 — 11-08 pickup · 12-06 responder 더함)이고 작은 박스의 80% 이상이 큰 박스 안(IoS ≥ 0.8)
  **이고** 넓이비 ≥ 0.5 일 때만 중복, 신뢰도 높은 쪽을 라벨·좌표 그대로 남긴다. 일반 NMS 가 아니라서 나란히 일부만 겹친 두 차,
  버스 박스에 거의 다 들어가는 옆 차(넓이비 0.13~0.16)는 남는다. 이 방향(중복만 뺀다, 일반 NMS 아님)은 2026-10-25 사용자가 골랐다.
  판정은 신뢰도 순 대표와 **직접** 겹치는 박스만 흡수한다(흡수된 박스는 다른 박스를 흡수하지 않음 — 비이행). 그래서 사슬 중복 A⊃B⊃C 에서
  C 와 A 의 넓이비가 0.5 미만이면 박스 둘(추적기도 트랙 둘)이 남는다 (`Detection.cs` 주석, 2026-10-30 확인)
- 넣은 곳: `ProcessFrame`(그리기 전), HUD(`DetectBgra` 결과를 받자마자), SAHI(**타일 병합(`MergeCutPieces`) 뒤**). SAHI 를 타일마다 먼저 빼면
  병합 입력이 바뀌어 중복 아닌 박스가 빠지거나(test4 20.0초 원거리 car, test5 44.75초 타일 경계에 걸린 탱크로리 아랫부분) 병합이 지웠던 박스가
  되살아났다(test5 29.25초) → 병합 결과는 그대로 두고 그 위에서 뺀다. 이러면 다른 타일에서 나온 car/truck 중복(병합은 같은 라벨끼리만)도 빠진다
- 필터 전후 검출 수·SAHI 병합 결과 실측(`experiments/TrackerCheck` 의 `dedup`)은 docs/runtime.md '중복 박스 필터'
- 한계(확인 안 함): 크기가 비슷한 두 물체가 앞뒤로 거의 다 겹치면(작은 쪽 80% 이상이 큰 쪽 안) 하나로 친다 — 사람 둘이 앞뒤로 선 경우 등
- **NMS 를 넣어 내보낸 모델(Ultralytics `nms=True`)로 바꿔도 이 필터는 그대로 필요하다** — 클래스별 NMS 는 같은 자리 car+truck·범위만 다른 중복을 못 지운다(실측은 docs/runtime.md '중복 박스 필터')

### 4. DXGI GPU 선택 시 `PointerUSize`
어댑터 열거는 `GpuAdapters.Enumerate` 한 곳이다. `AdapterDescription1.DedicatedVideoMemory` 는 `SharpGen.Runtime.PointerUSize` 다.
`(long)` 캐스팅하면 **`OverflowException`** 이 나서 GPU 이름이 fallback("GPU")으로 표시된다. `(ulong)` 을 쓸 것.
`Microsoft Basic Render Driver`(1414:008C)는 Software 깃발 **없이도** 열거될 수 있어(2026-12-05 데스크탑 — 깃발 있는 WARP 와 둘) 깃발과 ID 둘 다로 뺀다(`IsSoftwareRenderer`) — 남으면 내장 여부를 못 읽어 판정이 VRAM 기준으로 내려간다(docs/screen-hud.md).

### 5. `old/` · `publish*/` 빌드 제외 글롭
SDK 기본 글롭이 `old/**` 의 소스와 생성 `.g.cs` 까지 끌어와 **724개 컴파일 에러**가 났던 적이 있다.
`.csproj` 의 `Compile/Page/ApplicationDefinition/Resource/None Remove` 항목을 지우지 말 것. (`old/` 에 소스 백업을 넣어도 안전한 이유 — `old/` 는 2026-11-06 지웠지만 다시 생기면 같은 일이 나서 그대로 둔다)

## 도메인 지식 — 파일 재생 · 시크

자세한 설명·실측은 [docs/playback.md](docs/playback.md) — 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 화면 녹화 webm/mp4 는 **VFR 이고 메타데이터가 거짓**이다(fps=1000·`FRAME_COUNT` 음수 쓰레기값 등). `metaReliable` → `ProbeSeekConsistent` → 백그라운드 `ScanFrames`(`_loadGeneration` 으로 무효화) 순으로 판정한다
- 메타데이터를 못 믿는 파일(`_seekByGrab`)엔 **`Set(PosFrames)` 를 절대 쓰지 않는다**(길이 없는 파일은 스트림이 망가져 곧바로 EOF 로 보인다) — grab 정밀화로만 앞으로 가고 뒤로는 파일을 다시 연다.
  CFR 만 `PosFrames` 로 시크한다(`PosMsec` 은 못 믿는다)
- **시크는 UI 스레드에서 하지 않는다** — UI 는 `_pendingSeekMs` 만 쓰고 재생 루프가 다음 `Read` 직전에 `ApplyPendingSeek`. 슬라이더 값을 코드로 바꿀 땐 `_isPlaybackUpdatingSlider` 로 감싼다
- 재생 속도는 **재생 시계**(`WaitUntilDueAsync` — 각 프레임을 그 영상 시각에 보인다)로 맞춘다. 프레임마다 '1/fps − 처리 시간'만큼 기다리기로 되돌리지 말 것(0.82·0.41배속이 났었다)
- **재생 루프는 EOF·카메라 유실에서 절대 `break` 하지 않는다**(`continue` 로 `_playSignal` 에 파킹). EOF 뒤 재생은 처음부터(`_atEof`)
- 멈춘 채 시크의 한 장 보기(`_stepRequest`·`_stepping`)·SAHI 의 시크 대기(`WaitForStepFrameAsync`·`SeekPending`)·슬라이더 드래그 깃발(썸의 `DragStarted`/`DragCompleted`)은 경쟁을 고친 자리다 — 순서·조건을 바꾸기 전에 문서를 본다
- 메타데이터를 믿는(CFR 판정) 파일도 **위치는 프레임의 PTS** 다(앞 프레임보다 늘었을 때만 — 아니면 번호로 센 시각). 고정 간격 파일은 둘이 같고(실측 0 ms),
  PTS 가 번호로 센 시각과 이어서 어긋나면(평균 fps 는 정상인 VFR) 그 자리에서 VFR 경로(`_vfr` · `_seekByGrab`)로 넘기고 길이를 다시 잰다(`OnVfrDetectedAsync`, 2026-11-28 — 번호 시각으로 되돌리지 말 것)
- 검출(`ProcessFrame`)이 **10번 이어서 실패하면** 재생을 멈추고 상태바에 위치·사유(`OnAnalysisStopped` — 파일은 실패가 시작된 곳으로 되돌린다). 한 번은 그 프레임만 건너뛴다.
  예외를 디버그 출력만 남기고 넘기던 옛 길로 되돌리지 말 것(계속 실패해도 '재생 완료'로 끝났다).
  단 **멈춘 채 옮긴 한 장**(한 장 보기)은 건너뛰지 않고 그 위치의 프레임을 박스 없이 보인다(`_lastFrame` 도 바꾼다 — 상태바에 위치·사유, 검출 수 칸 '검출 실패'. 2026-11-28 둘째 리뷰 2번 —
  건너뛰면 화면과 [정밀 분석]의 대상은 옛 프레임, 시각 표시만 새 위치였다). 그 한 장도 검출한 프레임과 **같은 길**(시크 뒤 정리·화면 식별·뷰/구역/유고 표시)로 내보내고
  추적기·감지기에만 넣지 않는다(`detectFailWhy` — 2026-12-01 리뷰 1번: 그림만 따로 보내면 'V1 · 1개'·구역·'⚠ 유고 후보'·구역 편집이 옮기기 전 화면 것으로 남아 다른 화면을 보며 그린 구역이 옛 뷰에 저장될 수 있었다)
- 디코딩 버퍼는 `_lastFrame` 과 맞바꿔 재사용한다(매 프레임 `Clone()` 금지), `BitmapSource.Create` 는 `IntPtr` 오버로드
- 파일은 **`OpenFileCapture` 로만** 연다(열기 · 시크 일관성 확인 · 길이 분석 · 뒤로 시크의 다시 열기 — 2026-12-06): AV1 이면 하드웨어 디코딩(D3D11), 다른 코덱은 소프트웨어 그대로다
  (1080p60 AV1 녹화가 소프트웨어 디코딩 25~30 ms/프레임이라 0.4~0.65배속으로 돌았다 — 재생 루프는 프레임을 건너뛰지 않아 처리가 늦으면 그만큼 느리게 돈다. docs/playback.md 'AV1').
  다른 코덱까지 하드웨어로 넓히지 말 것(작은 H.264 는 하드웨어가 오히려 느리고 — test4 1.4 → 2.2 ms — 화소가 평균 1단계쯤 달라져 검출을 지난 실측과 견줄 수 없게 된다). 어댑터를 고르는 `HwDevice` 는 `VideoAccelerationType.D3D11` 과만 쓴다(`Any` 와 주면 안 열린다 — 둘째 GPU 로 디코딩하면 더 느렸다)

## 도메인 지식 — 화면 HUD

자세한 설명·실측은 [docs/screen-hud.md](docs/screen-hud.md) — 오버레이 · 캡처(DXGI/GDI, 하이브리드 GPU 함정, 캡처 복구, 상태바 칸 폭) · '스스로 새 화면을 만드는' 고리 · 지연 처리 ·
성능 실측치(기각된 아이디어) · 입력 축소(`YoloLetterbox`). 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 오버레이는 `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` — **없으면 그린 박스가 다시 캡처돼 피드백 루프**. 클릭 통과(`WS_EX_TRANSPARENT`), 배치는 WPF `Left/Top` 이 아니라 `SetWindowPos` 물리 픽셀,
  박스는 요소를 만들지 않고 `BoxLayer.OnRender` 한 번에 그린다
- DXGI `DuplicateOutput` 은 **그 모니터가 붙은 어댑터의 장치로만** 된다. 하이브리드 GPU 에서 DXGI 가 안 되는 건 대개 프로세스 GPU 모드(Windows 그래픽 설정 — exe 경로별) 탓이지 코드 버그가 아니다.
  안내 문구는 `ScreenCapture.DescribeDxgiFailure` → `HybridGpuAdvice` 한 곳, 저전력/고성능 판정은 `GpuAdapters`
- 캡처 루프는 **전용 스레드에서 동기로**(GDI 의 `GetDC`/`ReleaseDC` 는 같은 스레드여야 한다). `TryCapture` 가 준 `Mat` 은 다음 호출 전까지만 유효하다. 실패는 `DxgiScreenCapture.OnFailure` 가
  '기다리면 된다(잠금 화면 등 — 던지지 말 것)'·'다시 만들어야 한다(장치 제거·회전)'로 가른다
- 정지 화면에서 GPU 가 쉬게 하는 장치: `BoxLayer.LooksSame`(보이는 결과가 같으면 다시 그리지 않음 — 결정적 추론에 기댄다), 상태바 영역을 캡처 무시 영역으로, 상태바 갱신은 초당 4회.
  **자주 바뀌는 표시는 `StatusBarPanel` 안에만** 둔다(그 밖에 두면 HUD 대상 모니터에서 추론을 깨운다)
- 루프 → UI 는 latest-wins(`_uiUpdatePending` — UI 콜백은 맨 앞에서 깃발을 내린다). HUD FPS 의 역수 ≈ 박스 지연
- **측정으로 기각된 아이디어 — 다시 제안하지 말 것**: GDI `CAPTUREBLT` 제거, 캡처 버퍼 알파 보정, (Nearest 때의) 긴 변 640 선축소. UI 테스트가 보고하는 HUD FPS 는 벤치마크로 쓰지 말 것
- YOLO 입력 레터박스는 `YoloLetterbox`(OpenCV 쌍선형, 박스 +0.5 — 빼면 AP 가 쌍선형 이득보다 크게 떨어진다). 남은 개선 후보: 모션 예측 외삽 (16:9 소스에 640×384 입력은 2026-11-06 루트 모델로 들어갔다 — YOLO26m. 12-06 부터 1280×736 — 레터박스·텐서 변환도 4배 화소라 HUD FPS 가 그만큼 준다, 실측은 docs/testing.md 12-06)

## 도메인 지식 — SAHI (on-demand)

재생을 멈춘 상태에서 현재 프레임 1장에만 실행한다 (실시간 경로에는 넣지 않음 — 타일 수만큼 추론이 늘어남).
- 타일 = **모델 입력 크기**(지금 1280×736 — 12-06. 1280×720 영상이면 타일 하나뿐이라 정밀 분석이 보통 검출과 같다: 큰 화면(1920×1080 이면 타일 4 + 전체 1)에서만 뜻이 있다), `overlap = 0.3`(가로·세로 각각). 2026-11-06 전엔 640 정사각형 고정이었다 — 640×384 모델에 640×640 타일을 넣으면 0.6배로 줄어 작은 물체를 원래 크기로 보려는 뜻이 사라진다
- 병합(2026-10-30 바꿈, 사용자 결정): **전체 프레임 검출 1회**(원본 SAHI 의 perform_standard_pred — 겹침(640 이면 192px · 384 면 116px)보다 큰 물체는 어느 타일에도 온전히 안 들어온다)와
  타일 검출을 `Sahi.MergeCutPieces(all, 0.45, 0.6)` 로 병합 → 그 결과에서 `DuplicateBoxes.Remove`(같은 자리 car/truck 등, 3번 항목. 타일마다 먼저 빼지 말 것).
  묶음은 예전 `MergeNms` 와 같다(같은 라벨, 신뢰도 순 대표와 IoU 0.45 또는 IoS 0.6 — 대표하고만 비교). 묶이는 두 박스 중 하나라도 **타일 안쪽 경계에 닿은 박스**
  (`TouchesInnerEdge`, 2px — 물체가 잘렸을 수 있음)면 대표를 합집합으로 넓히고, 둘 다 온전하면 예전처럼 대표만 남긴다. 전체 프레임 박스는 잘리지 않은 것으로 넣는다
- **IoS(Intersection over Smaller)가 핵심.** 타일 경계에서 잘린 작은 박스가 온전한 큰 박스 안에 들어앉는 경우 IoU만으로는 안 걸러진다.
  예전(지우기만 하는 `MergeNms`)엔 어느 쪽을 남길지를 신뢰도로만 정해, 잘린 박스의 신뢰도가 더 높으면 온전한 박스가 지워졌다 — test5 44.75초 탱크로리
  (잘린 truck 0.83 이 온전한 0.67 을 지움). 지금은 둘을 합쳐 온전한 박스(113×200)가 된다
- 기각: 원본 SAHI 처럼 **모든** 묶음을 합집합으로(`MergeNmm`, GREEDYNMM). 타일·전체 프레임 검출이 같은 물체에 몇 px 씩 다른 박스를 내서 test4 박스 2,028개 중
  817개가 1~4px 부풀었고(넓이 1.05~1.4배), 신뢰도 낮은 큰 박스가 옆 차 둘을 한 박스로 묶었다(62장 중 약 15곳). 경계 조각만 합치면 같은 비교에서 바뀐 박스가 205개로 줄고
  (대부분 전체 프레임 검출이 더 높은 신뢰도로 같은 차를 대신한 것 — 예: 타일 car 0.71 → 전체 truck 0.95) 옆 차 묶임은 없었다
  (2026-10-30, `experiments/TrackerCheck sahi [Variant=nmm]` — 15프레임에 1장, 루트 모델)

## 도메인 지식 — 추적기 (유고 감지 1단계, 2026-10-24 · 앱에 연결 2026-11-02)

자세한 설명·파라미터 근거·검증은 [docs/incident-detection.md](docs/incident-detection.md) '추적기'. 꼭 지킬 것:
- `Tracker.cs` 는 **시각 기준**(프레임 수 아님) 탐욕적 IoU 다. 차량 8종(pickup·responder 포함)은 한 묶음, 중복 박스는 한 물체로 묶고(`DuplicateBoxes`), 정지 판정은 마주 보는 두 변 중 덜 움직인 쪽으로 잰다.
  `Reset()` 은 트랙만 비우고 번호는 이어서 센다
- 앱은 `UpdateTagged`(번호·정지를 `Det.TrackId`·`Det.Stationary` init 속성으로)를 쓰고 **프레임 크기를 넘긴다**(`Update(dets, ms, 폭, 높이)` — 테두리에 걸친 박스의 멈춤 판정)
- 파일은 영상 시각(`posMs`)으로 돌리고 **시크한 프레임은 먼저 `Reset()`** 한다(뒤로 가는 시각만 저절로 비워진다). 카메라는 멈췄다 재개하면 비운다
- HUD 는 **가상 시계**(새 화면 사이를 `HudTrackStepCapMs` 250 ms 까지만 흐른 것으로) — 실제 시간을 넘기면 정지 화면에서 트랙이 만료돼 번호가 바뀐다. 캡처 교체·모니터 배치 변경·재개 때 비운다
- 락이 없으니 루프 스레드 하나에서만 부른다. 번호는 라벨 글자라 테스트는 검출 수 칸의 UIA `ItemType`(`#12 정지 · #15`)으로 읽는다

## 도메인 지식 — 관심 구역 (ROI, 유고 감지 2단계 — 2026-11-03)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '관심 구역'. 요점:
- 구역 = 번호 `Z1`…(지운 번호는 다시 쓰지 않는다) + 유형(차로 `lane` · 갓길 `shoulder` · 정지선·대기 `stopline` · 무시 `ignore`) + 프레임 0~1 좌표 점 3개 이상(`Roi.cs` — WPF 없음)
- 영상 옆 `<영상>.roi.json`(판 2 — 뷰 목록 포함)에 **바뀔 때마다 바로 저장**하고 구역이 없으면 파일을 지운다. 못 읽으면(뷰의 기준 화면이 그림으로 안 풀리는 것도 — 2026-11-25) 상태바에 사유, 옛 파일은 `.bad` 로 복사하고 빈 구역으로 시작한다
- 편집은 **파일 재생을 멈춘 채일 때만**(`UpdateRoiUi` 한 곳 — 뷰를 모르거나 화면이 움직이는 중에도 막힌다). 구역 그림은 편집이 바뀔 때만 다시 그린다(HUD 고리 없음). HUD·카메라엔 구역이 없다

## 도메인 지식 — 화면 전환 감지 (유고 감지 2단계의 하나, 2026-11-03)

자세한 설명·실측은 [docs/incident-detection.md](docs/incident-detection.md) '화면 전환 감지'. 요점:
- `SceneChangeDetector`: 64×36 흑백(`SceneThumbnail` — **앱과 실험 도구가 같은 코드**여야 도구가 잰 임계값이 맞는다)의 연속 프레임 평균 절대차로 움직임(≥ 12)·잠잠(< 6)을 보고,
  안정된 화면이 직전 안정 화면과 15 이상 다르면 전환이다. 검은(끊긴) 프레임은 빼고 본다. 5초 넘게 안정되지 않으면 전환으로 친다
- **파일만** 쓴다(카메라·HUD 는 안 씀). 움직이는 동안은 추적기에 넣지 않고(박스는 번호 없이 보임) 전환이면 `tracker.Reset()`. 시크·재개 때 감지기도 `Reset()`. 배지는 `Txt_SceneBadge`
- 천천히 하는 줌·팬은 d 가 작아 못 잡는다(test6 1416초 줌아웃 — d 최대 3.4) — 그건 '화면 식별' 절의 자세 지켜보기가 맡는다

## 도메인 지식 — 구역 진입·나감 이벤트 (유고 감지 3단계, 2026-11-03)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '구역 진입·나감 이벤트'. 요점:
- `ZoneEventDetector`: 추적된 박스의 **발 위치**(아래 가운데)로 진입 0.2초 · 나감 0.5초를 확정하고, 안에서 1.5초 넘게 끊기면 '나감 (추적 끝)' — **감지기가 불리지 않은 공백도 같다**(검은 끊김·카메라가 움직이는 동안 루프가 건너뛰어도, 다시 보였을 때 마지막으로 본 뒤 1.5초가 지났으면 그 관측을 반영하기 전에 '나감 (추적 끝)' 뒤 새로 센다 — 2026-11-28 둘째 리뷰 1번). Reset 직후(0.5초 안) **처음 볼 때 이미 안에 있던** 물체만 '이미 안에 있음'(밖에서 보였다 들어오면 '진입' — 2026-11-28). 무시 구역은 이벤트가 없다
- 루프는 구역의 **불변 스냅샷**(`_zoneShapes`)만 읽고, 구역을 바꾸면 `_zoneEventsReset` 깃발로 감지기를 비운다. 로그는 영상 아래 접이식 패널 — 목록은 최근 2000행이지만 헤더 개수와 [CSV 저장](→ `<영상>.events.csv`)은 영상을 연 뒤의 모든 이벤트(`_eventLog`. 2026-12-01 리뷰 2번 — 예전엔 CSV 도 목록만 써서 오래 분석하면 초반 기록이 빠졌다)

## 도메인 지식 — 유고 규칙 (유고 감지 4단계, 2026-11-03)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '유고 규칙'. 요점:
- `IncidentDetector`: 차량의 발이 **차로 구역** 안이고 `Stationary` 가 5초 이어지면 유고 후보다. 정지선·대기·무시 구역과 정체(같은 차로 구역에 자신 말고 정지 차량 3대 이상)는 빼고,
  **이미 선언한 것은 정체로 풀지 않는다**. 판정이 1초 안에 돌아오면 이어진 것으로 본다. 멈춘 시간은 '차로 구역 안 정지'가 이어진 동안이라
  나눠 그린 옆 차로 구역으로 발이 넘어가도 이어 센다(구역 번호는 멈추기 시작한 차로) — 차로마다 따로 세자는 제안(2026-11-28 리뷰 3번)은 경계에 멈춘 차를 놓쳐 받지 않았다(셀프 테스트 ⑪ 8·9)
- **못 본 시간은 정차로 세지 않는다**: 마지막으로 본 뒤 1.5초(`LostMs`) 넘게 지나 다시 보인 차는 — 그사이 감지기가 불렸든(그 차만 안 보임) 안 불렸든(검은 끊김·카메라가 움직이던 구간·멈춘 스트림의 VFR 공백) —
  다시 보인 때부터 센다(선언돼 있었으면 마지막으로 본 때로 '추적 끝' 해소). 추적기는 멈춘 트랙을 10초까지 같은 번호로 잇기 때문에 감지기 쪽에서 본다(2026-11-28 둘째 리뷰 1번 — 예전엔 화면이 3초 끊겼다 돌아오자마자 선언했다. 셀프 테스트 ⑩ 11 · ⑪ 10)
- 끝(움직임·차로 이탈 1초 · 추적 끝 · 화면 전환 · 시크 · 구역 변경)에는 꼭 끝 행을 남긴다 — 차가 움직였거나 차로를 벗어났으면 초록 `유고 해소 (다시 움직임)`, 그 밖은 결말을 모르는 채
  관찰이 끊긴 것이라 호박색 `관찰 끊김 (사유) — 확인 필요`(2026-12-01 사용자 선택 — 예전엔 모두 초록 '유고 해소'라 카메라가 돌았을 뿐인데 풀린 것처럼 읽혔다. CSV event 는 둘 다 `incident_end`, 사유는 note).
  선언된 박스는 `Det.Incident` 로 빨갛게(라벨 `TRUCK #6 유고 후보` — 검출 점수는 안 붙인다: '유고?' 뒤의 0.95 가 유고 확률로 읽혔다), 로그 헤더에 `⚠ 유고 후보 N`, 후보 행은 옅은 빨강 바탕.
  헤더 표시는 로그가 아니라 보이는 프레임의 판정 상태다 — 이벤트 [비우기]는 로그만 비우고 헤더는 두며(멈춘 채 비우면 빨간 박스와 어긋났다 — 둘째 리뷰 3번), 소스를 내릴 때만 0 으로
- **후보 장면 다시 보기**(2026-12-01, `MainWindow.Replay.cs` — 사용자가 시안 안 2 를 골랐다): 후보 행의 [다시 보기]·두 번 누르기·Enter → 멈추기 시작 2초 전부터 선언 2초 뒤까지 재생하고 멈춘다.
  **다시 보는 동안의 이벤트는 로그에 쌓지 않는다**(시크하면 추적기가 새 번호를 붙여 같은 후보가 또 선언된다) — 구간은 시크에 실어 루프로 넘기고(`_replayPending` → `replayArm`),
  루프는 다시 보는 동안 쌓인 감지 상태(`replayDirty`)를 비울 때 나오는 끝 행(시크·구역 변경)도 버린다. 끝난 뒤 이어 재생하면 그 상태를 조용히 비우고 새로 센다 — 그 자리에 계속 선 차는 한 번 더 기록된다
- 멈춘 채 구역을 고치면 재개를 기다리지 않고 그 자리에서 끝낸다(2026-11-25 — 루프의 일시정지 대기 두 곳이 `_zoneEventsReset` 을 꺼내 `EndIncidentsOffFrameAsync`. 감지기는 여전히 루프만 만진다).
  끝으로 시크해 프레임이 없을 때도 같은 길 — 대기 루프·EOF 가지를 고칠 땐 이 둘을 빠뜨리지 말 것

## 도메인 지식 — 화면 식별 (뷰 식별, 유고 감지 2b, 2026-11-03)

자세한 설명·실측은 [docs/incident-detection.md](docs/incident-detection.md) '화면 식별'. 요점:
- `ViewMatcher`: ORB 800 + RANSAC 호모그래피 — 같은 뷰 = 인라이어 ≥ 30 · 칸 ≥ 4 · 이동 ≤ 6% · 배율 0.9~1.12. 애매하면 알 수 없음(새 뷰로 쪼개지 않음), 처음 보는 안정 화면은 새 뷰 V1… 로 등록한다.
  구역은 어긋남을 보정하지 않는다(호모그래피로 옮기지 않음)
- 애매함(인라이어 15~29)은 **뷰마다** 본다(2026-11-25 — `RuledOutByOthers`): 다른 뷰가 넉넉히 맞았다고 지워지지 않고, 그 맞춤과 두 기준 화면 사이의 맞춤을 이어 붙인 자세가 이 뷰의 범위 밖일 때만 뺀다.
  '가장 많이 맞은 것 하나'로도(같은 자리를 새 뷰로 쪼갠다 — 셀프 테스트 29), '뷰마다 따로만'으로도(처음 보는 자세가 알 수 없음에 묶인다 — 셀프 테스트 8·30) 되돌리지 말 것
- 영상을 열 때·시크 뒤·전환이 안정된 뒤에만 식별한다. 첫 호출이 느려 **앱을 켤 때 `ViewMatcher.WarmUp`** 을 돌린다(빼면 세션 첫 재생이 0.8배속 안팎). 구역 파일은 구역을 편집할 때만 저장한다
- 뷰로 돌아올 때마다 번호·유고 5초를 새로 센다(방문 사이 이어 붙이기는 미구현)
- **자세 지켜보기**(2026-11-21, `CameraPoseWatch.cs` — docs/incident-detection.md '자세 지켜보기'): 뷰를 알아본 뒤 1초마다 ORB 로 자세를 보고, 천천히 하는 줌·팬이 허용 범위를 벗어나면
  화면 전환처럼 처리한다(멈춘 뒤 판정은 가로 960 SIFT — 지켜보기를 시작한 화면(닻) · 앞 움직임 전에 서 있던 화면(집) · 움직이기 전 화면과 견줘 **직접 잰 자세를 먼저** 쓴다 — 이어 붙이기만 하면 어긋남이 쌓였다).
  **움직이는 증거**(장면 — 또는 글자 짝을 뺀 나머지 — 가 화면에 퍼진 채 같이 옮겨짐)가 있는 동안만 추적기에 넣지 않는다 — 맞춤이 무너지기만 한 건(연기·큰 차) 증거가 아니다.
  글자 짝은 그 움직임이 제자리 짝의 절반 이상을 가르는 견줌에서 고르고(`PickOverlay` — 움직이기 전 화면 → 닻 → 집), 못 가르면 `Overlay = null`(모름 — 빈 목록 '글자 없음'과 다르다: 떠난 뷰에 묻지 않는다, 2026-11-25).
  차·사람의 움직임도 SIFT 로 '믿을 만한 움직임'이 재지므로 카메라 움직임은 **움직임이 8×6 칸에 퍼졌을 때만** 믿는다(앞뒤 화면 중 큰 쪽으로 잰다 — 줌인은 앞 화면 쪽으론 몰려 보인다. ORB 쪽 기준은 그 장면이 서 있을 때의 퍼짐에 맞춘다).
  평소 수준(무너짐을 재는 비율의 바탕)은 **뷰마다 확인된 것**을 기억한다(`ViewSession`). 잰 움직임 뒤엔 1초 기다렸다 식별한다(줌 직후 초점이 흐림). 2026-11-22 검토 뒤 — 실측은 그 문서 '퍼짐'
- **'장면만으로 이 뷰인가'를 기준 화면에 물을 땐 글자 마스크를 넓혀 뺀다**(`ViewRegistry.MatchReferenceStrict` — 2026-11-22): 글자 바로 옆 특징점은 기술자에 글자가 섞여 카메라가 움직여도 제자리로 맞아,
  흐린 장면에선 그것만으로 줌아웃한 화면을 줌 전 기준 화면이 받아들였다(인라이어 92). 식별 자체(`Identify`)는 넓히지 않는다 — 같은 자세의 장면 짝이 준다
- **언제 식별하고 무엇을 배우고 버리는지는 `ViewSession.cs` 한곳**(2026-11-22) — 재생 루프와 TrackerCheck 셀프 테스트 ⑬·`posewatch` 가 같은 것을 쓴다. 루프에 식별·지켜보기 순서를 다시 흩어 놓지 말 것(예전엔 실험 도구가 그 순서를 베껴 써서 앱과 달라질 수 있었다)
- **화면 고정 글자**(덧씌운 지사·방향·카메라 이름)는 카메라가 움직여도 제자리라 ORB 맞춤을 '같은 자리'로 끌어간다(test6 줌 전후가 같은 뷰로 나왔다). 식별은 배운 글자 자리(`OverlayMask`)를
  **특징점 뽑을 때부터** 빼고(맞출 때만 빼면 장면 짝이 모자랐다), 자세 지켜보기는 **빼지 않는다**(빼면 헛경보). 글자는 움직임을 잰 앞뒤 · 빠른 전환 앞뒤(글자로 보일 때 — `ViewRegistry.TextLike`)의 제자리 짝과 뷰 기준 화면끼리에서 배운다(배운 뒤 넓이 35% 한도) —
  겉모습 규칙(흰 글씨 + 검은 테두리)은 장면을 넓게 가리고 test4 글자를 놓쳐 쓰지 않았다. 내용이 바뀐 같은 자세는 보조 기준 화면(`AddRecent` — 세션에서만, 구역 파일 형식 그대로)으로 알아본다

## 도메인 지식 — VLM 설명 (유고 후보에 로컬 VLM 단서·설명 — 2026-11-07)

자세한 설명·실측은 [docs/vlm-annotation.md](docs/vlm-annotation.md) (실험은 `experiments/VlmCheck/README.md`). 꼭 지킬 것:
- **판정은 바꾸지 않는다** — 유고 후보 행 아래 둘째 줄에 단서 칩·한 줄 설명만 붙인다(실험 1~4차: 혼자 멈춘 차가 사고·고장인지 VLM 은 판단하지 못하고 근거를 지어낸다). 기본 꺼짐, 파일 재생만
- 질문·스키마·옵션(`VlmPrompt`)과 그림(`VlmCrop`)은 **실험 4차와 글자·화소까지 같게** 둔다 — 바꾸면 VlmCheck 로 다시 재고 `check_app_parity.py`(TrackerCheck `vlm`)로 둘이 같은지 본다
- 루프는 그림 영역만 복제하고 VLM 을 기다리지 않는다. 일은 행을 넣는 디스패치 **뒤에** 큐에 넣는다(결과가 와도 붙일 행이 없는 일이 없게). 끄기·비우기·소스 전환은 `_vlmEpoch` 를 올려 기다리던 일·진행 중 요청을 버린다(`ForgetVlmWork`)
- Ollama 는 사용자가 띄운다 — 앱은 HTTP 로만 부른다(새 NuGet 없음 — 위 1번과 무관). 끄거나 창을 닫으면 모델을 내린다(GPU 메모리 약 4 GB). CPU 로 돌려도 앱이 똑같이 느려져(실측) GPU 로 돈다
- UI 테스트는 가짜 VLM(`DETECTVIEW_TEST_FAULTS=vlm-fake` 등 — Debug 만)으로 돈다. 행의 UIA 이름(`DisplayName`)은 그대로 두고 VLM 은 ItemStatus·툴팁(HelpText)으로 낸다
- **질문에 추적기의 '멈춤' 사실을 넣지 말 것**(2026-11-26 재 봄 — VlmCheck 결과 14): 설명의 "주행 중"은 일부만 고쳐지고 test4 덤프트럭에 '앞에 선 차' 칩이 생긴다(3차와 같은 쏠림). '움직임을 쓰지 말라'는 지시도 모델이 따르지 않는다 — 질문 글로는 안 풀린다.
  같은 날 데스크탑 실측: 앱의 GPU 메모리는 재생 중 0.4~0.5 GiB · VLM(4B) 4.0 GiB — 함께 돌려도 앱 −4%. `num_ctx` 를 줄여도 0.2~0.3 GiB 만 줄고 답이 글자까지 같지 않다
- **모델을 바꾸거나 시간순 그림(앞뒤 화면)을 주자는 제안은 이미 재 봤다**(VlmCheck 결과 13·15 — 16 GB 에 들어가는 후보 여섯 · 3초 전부터의 세 칸): 규칙 숫자가 오른 모델도 앱이 보여 주는 칩은 4B 보다 못했고,
  시간순 그림은 4B 만 견줘 읽지만 대표 양성(test4 덤프트럭)에 틀린 답이 생긴다. 다시 꺼내기 전에 docs/vlm-annotation.md 의 11-22·11-26 기록을 본다.
  12-05 Qwen4-35B-A3B(결과 16)는 처음으로 앱 칩·설명이 4B 보다 나았다(차로 위 사람 5/5 · "주행 중" 다섯 중 하나) — 대신 GPU 두 장에 21 GiB · 한 번 3초.
  같은 날 새 장면 15개(결과 17)에선 이점이 반쯤만 남았다(사람 칩·움직임 말은 낫고 출동 차량 칩·차 이름은 4B 보다 못함) → 앱은 4B 그대로(바꿀지는 사용자).
  같은 날 앱과 함께(결과 16 ②): Ollama 는 4B 를 **앱과 같은 GPU 0** 에 올려 쉬지 않는 부하에서 앱 −30%(11-26 한 장일 땐 −4%), 요청에 `main_gpu 1` 이면 ±0, qwen4 를 두 장에 나누면 −4~7%.
- **VLM 을 올릴 GPU**(2026-12-05 — 사용자 결정, docs/vlm-annotation.md '올릴 GPU'): NVIDIA 어댑터가 둘 이상이면 앱과 다른 장의 순번을 요청 옵션 `main_gpu` 로 보낸다(`OllamaVlmClient.MainGpuFor` — DXGI 의 NVIDIA 순서 = Ollama 순서로 본다).
  **모든 요청에 같은 값**(순번이 바뀌면 Ollama 가 모델을 다시 올린다), Ollama 가 500 이면(그 순번을 못 씀) 순번을 버리고 다시 부른다. NVIDIA 가 하나면 보내지 않아 요청이 실험과 같다(`check_app_parity`)

## 도메인 지식 — RF-DETR 검토 (2026-11-04~06 — 3단계: 사용자가 YOLO26m 640×384 를 골라 루트 모델을 바꿨다)

수치·경과(단계별 AP · 16:9 비교 · 2026-11-08 8클래스 교체)는 [docs/rf-detr.md](docs/rf-detr.md)와 `experiments/RfDetrBench/README.md` — **모델을 바꾸거나 AP 를 견주기 전에 읽는다**(이 절에 있던 요약은 2026-11-21 그 문서 끝으로 글자 그대로 옮겼다). 꼭 알 것:
- 학습·평가 데이터는 WSL 백업 `/home/chisu/datasets_backup/visible_2026-11-04` 를 쓴다(원본은 라벨링 도구의 'WSL 학습' 버튼이 덮어쓴다) — **노트북의 WSL 에만 있다**(2026-12-08 확인: 데스크탑 WSL 엔 라벨링 도구의 데이터셋은 있어도 이 백업은 없다 — 데스크탑에서 평가하려면 먼저 옮긴다)

## 도메인 지식 — 추론 장치: NPU · TensorRT (왼쪽 패널 "추론 장치"에서 GPU / TensorRT / NPU 선택)

자세한 설명·실측은 [docs/npu.md](docs/npu.md) — 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 모델은 늘 GPU(DirectML)로 먼저 연다(제목 `(DirectML)`). 그 뒤 확인에서 **TensorRT 를 쓸 수 있으면 TensorRT 로 바꾼다**(2026-12-06 사용자 결정 — `InitInferenceDeviceAsync`):
  1280×736 10클래스 모델은 DirectML 로 한 장 약 20 ms 라 60fps 영상이 0.4~0.56배속, TensorRT(FP16 짝 약 6 ms)면 0.7~1.0배속이다(30fps 는 둘 다 1배속).
  명령줄 `--gpu` 면 DirectML 에 머물고 `--npu` 면 NPU 로. **UI 테스트는 `--gpu` 로 띄운다**(`Start-DetectView` 기본 — 지난 기록과 같은 장치로 견주려고. 기본 장치는 `Test-NpuSwitch` 5)·`Test-VfrPlayback` 이 `-Device Default` 로 본다).
  확인 중에 사용자가 이미 장치를 골랐으면 그 선택을 따른다. 가속 장치는 **짝 모델**이 있고 지금 `best.onnx` 의 짝일 때만 쓴다 — NPU 는 `<이름>.npu.onnx`(`tools\Make-NpuModel.ps1` — A16W8·가중치 채널별 QDQ, 메타데이터 `npu_quant`·`npu_source_md5`),
  TensorRT 는 `<이름>.fp16.onnx`(`tools\Make-Fp16Model.ps1` — FP16, 입출력 FP32, 메타데이터 `fp16_source_md5`). 짝은 publish 에 복사되지 않는다 — 배포 폴더 모델을 바꾸면 그 짝들도 도구로 다시 만든다.
  **FP32 를 NPU 에 넣지 말 것**(EP 의 BF16 변환이 실패하고 1.5시간 뒤 프로세스가 끝난다). **FP16 짝은 DirectML 로 못 연다**(그래프 융합 실패 — `best.onnx` 자리에 두면 앱이 안 뜬다)
- 장치 전환은 `MainWindow.Npu.cs` 의 상태 기계 하나(`_onDevice`·`_wantDevice`·`_prepDevice` — 2026-11-08 장치가 셋이 되며 `_onNpu`·`_wantNpu`·`_npuBusy` 를 일반화). 확인 · EP 준비 · 컴파일·엔진 만들기는
  모두 스레드 풀에서(UI 스레드에서 EP 카탈로그를 조회하면 창이 수 초 멈췄다), 진행은 상태바 `Txt_Device`. **준비는 한 번에 하나** — 진행 중 같은 장치를 다시 고르면 기다리고,
  다른 가속 장치를 고르면 '… 준비 대기'를 띄웠다가 앞 준비가 끝난 뒤 시작한다. 실패한 준비의 catch 는 고른 장치가 아직 그 장치일 때만 의향을 되돌린다
  (`_wantDevice == target` — 무조건 되돌리면 그사이 고른 장치가 덮인다, 2026-11-25). EP 는 장치마다 `EnsureReadyAsync`(카탈로그 전체 `EnsureAndRegisterCertifiedAsync` 는 8분 걸렸다)
- 캐시 키 = 짝 모델 MD5 `_` EP 패키지 버전 `_` ONNX Runtime 파일 버전 (`CacheKeyFor`) — VitisAI 기본 키는 다른 모델에도 옛 컴파일 결과를 재사용했다(틀린 결과·크래시 실측).
  NPU 는 `%LOCALAPPDATA%\DetectView\npu_cache`(VitisAI `cache_key`), TensorRT 는 `…\trt_cache\<키>`(`nv_runtime_cache_path` — JIT 커널, 엔진마다 파일 하나 6~7 MB). Claude 도구로 띄우면 패키지 폴더로 돌려질 수 있다
- TensorRT(NVIDIA TensorRT for RTX — Windows ML 카탈로그의 `NvTensorRTRTXExecutionProvider`, 새 NuGet 없음): FP16 짝으로 `session.Run` 약 2.8 ms(DirectML FP32 10.0 · 검출 99.6% / 99.9% 같음 · 같은 입력이면 비트까지 같다 — 노트북·640×384 때).
  데스크탑 · 1280×736 10클래스(12-06): DirectML 20.6 ms · TensorRT FP32 12.9 · **FP16 6.1 ms**, FP16 검출은 DirectML 대비 99.8% / 99.8%(NpuBench).
  대가는 추론 동안 그 스레드가 GPU 를 기다리며 돈다(1회당 CPU ≈ 추론 시간) · 첫 엔진 만들기 약 10초(캐시 뒤 수 초) · NVIDIA RTX(Ampere 이후)에서만 EP 가 나온다. CUDA 그래프 켬(EP 기본값)
- `_yolo` 교체는 `SwapYolo`(락 안에서 바꾸고 옛 것은 백그라운드 해제). NPU 는 GPU 보다 2.3~2.5배 느리다(YOLO26m 640×384 `session.Run` 8.8 vs 20.4 ms — 11-06). **10클래스 1280×736 짝은 노트북에서 GPU 29.5 vs NPU 76.5 ms**(2.6배 — 12-08):
  앱 재생 처리 약 12 FPS 라 30fps 영상도 약 0.4배속 — 이 모델은 NPU 로 원본 속도를 못 낸다(검출 일치 90.7% / 97.7%, docs/npu.md) — NPU 의 이점은 GPU 를 비워 두는 것과 전력

## 화면 디자인 (2026-11-01 개편 — 시안 B '관제 콘솔' · 색 조합 B2 '스틸 블루')

자세한 설명은 [docs/ui-design.md](docs/ui-design.md). 꼭 지킬 것:
- 모양은 **`App.xaml` 한 곳**(색·글꼴·스타일·박스 `Box.*`) — 코드는 색을 직접 쓰지 않고 키로 찾는다. **키 이름을 바꾸면 코드도 같이**
- 박스·라벨·클래스별 개수 범례는 모두 `BoxLayer`(앱 안 영상 `FrameBoxes`와 HUD 오버레이 공용). 범례 글자는 검출 수 칸의 UIA `ItemStatus`, 추적 번호는 `ItemType` 으로 나간다
- 테스트가 기대는 것(바꾸면 테스트도): x:Name 들, 버튼 `Content` 문자열(아이콘은 `Ui.Glyph`), 문자열 툴팁(UIA HelpText), 콤보 항목 `GPU`/`TensorRT`/`NPU`, 슬라이더 템플릿의 `PART_Track`, 오버레이 창 제목 `DetectView Overlay`
- 자주 바뀌는 표시는 `StatusBarPanel`(HUD 캡처 무시 영역) 안에만 두고, 그 밖엔 계속 도는 애니메이션을 두지 않는다
- `BoxLayer`·`RoiLayer` 는 크기가 바뀌면 WPF 가 `OnRender` 를 다시 불러 영상 자리에 다시 맞춘다 — `OnRenderSizeChanged` 에서 `InvalidateVisual` 을 더하지 말 것
  (2026-11-25 실측: .NET 10.0.15 — 창 크기·이벤트 목록 펼침마다 다시 그려진다. '안 그려진다'는 리뷰 지적은 틀렸다 — docs/testing.md)

## 동시성 규칙

- `_captureLock`(VideoCapture), `_yoloLock`(추론 직렬화 — 재생 루프 vs SAHI), `_lastFrameLock`
- `_yoloLock` 안에서만: 레터박스 버퍼(`_letterbox` — 다시 쓴다)와 YoloDotNet 의 결과 리스트(`RunObjectDetection` 이 돌려주는 리스트는 모듈 것이라 다음 호출이 비우고 다시 채운다).
  `YoloLetterbox.Detect` 가 락 안에서 결과를 옮긴다 (2026-11-05 — 예전 `ProcessFrame`·`DetectBgra` 는 그 리스트를 락 밖에서 읽었다. UI 가 동시 호출을 막아 드러나진 않았다)
- `_yolo` 해제(`OnClosed`)도 **`_yoloLock` 안에서** 한다. SAHI 는 `Task.Run` 에서 돌고 `StopPlaybackAsync` 가 기다려 주지 않아서,
  분석 중에 창을 닫으면 추론 도중 ONNX 세션이 해제될 수 있었다
- **`lock` 블록 안에서 `await` 금지.** 결과를 플래그(`ended`, `captureGone`)로 받아 락 밖에서 처리하는 패턴을 이미 쓰고 있다
- `System.Threading.Lock`(.NET 9+) 사용 — `object` 락 아님
- UI ↔ 루프 간 값 전달은 `Interlocked`/`volatile` + 불변 객체(`PixelRect` 등) 참조 교체로 한다
- 여러 값을 한 번에 넘길 땐 **`volatile` 필드를 마지막에** 쓴다(release). HUD 의 `_latestDets` 가 그 예 —
  먼저 쓰면 UI 가 새 박스를 옛 `_latestCapW/H` 로 스케일할 수 있다. 읽는 쪽은 `volatile` 필드를 먼저 읽는다(acquire)
- 버튼 상태 복원은 **`ApplyModeToUi()` 한 곳**으로 한다. 멱등이고 재생 버튼 글자는 `_isPlaying` 을 따른다.
  `IsEnabled` 를 직접 켜면 await 중 모드가 바뀐 경우(예: SAHI 중 HUD 시작) 어긋난다.
  오래 걸리는 작업 중 막을 컨트롤은 상태 깃발을 두고 `ApplyModeToUi` 가 보게 한다(SAHI 의 `_sahiBusy` — 직접 끄고 켜면 `AnalyzeAsync` 가 분석 중에 슬라이더를 다시 켰다).
  await 뒤 결과를 쓰기 전엔 `_loadGeneration` 이 그대로인지 확인한다 (모드 전환마다 증가)
- 소스 전환(파일 열기·카메라 시작·HUD 시작·정지)은 **`_switchingMode` 로 하나씩만** 한다. 정리(`StopPlaybackAsync`)를 await 하는 사이 다른 버튼을 누르면
  두 핸들러가 `_cts`·`_playbackTask` 를 서로 덮어써 재생 루프가 둘 도는 경쟁이 있었다 (2026-10-25)
- 이전 소스 정리는 **`TearDownSourceAsync()` 한 곳**(재생 정지 + 캡처 해제 + HUD 오버레이 닫기). 예전엔 HUD 에서 곧바로 파일·카메라로 가면 오버레이 창이 남았다.
  열기에 실패하면 `ResetToIdle(문구)` 로 `_mode = None` 까지 되돌린다 — 옛 모드가 남으면 버튼이 열리지 않은 소스 기준으로 켜졌다
  HUD 도 같다 (2026-10-31, 이슈 #2 — 예전엔 캡처 생성이 실패하면 MessageBox 만 뜨고 'HUD 실행 중'·빈 오버레이로 남았다): `StartHud` 가 모드·오버레이를 먼저 세우고
  캡처는 루프 스레드에서 만든다(GDI DC 규약). 루프가 첫 캡처 생성 결과를 `TaskCompletionSource` 로 알리고, `Btn_Screen_Click` 은 `_switchingMode` 를 쥔 채 루프 작업과 함께
  (`WhenAny`) 기다린다 — 루프가 알리지 않고 끝나거나 시작 전에 취소돼도 멈추지 않는다. 실패면 `TearDownSourceAsync` → `ResetToIdle("화면 캡처 시작 실패")` → 오류 창(메인 창이 주인).
  기다리는 사이 창이 닫혔으면(루프 토큰 취소) 아무것도 띄우지 않는다
  `OnClosed` 는 `TearDownSourceAsync` 를 부르지 않고 같은 세 단계를 직접 부른다 — 정리 단계를 더할 땐 둘 다 고칠 것.
  뷰 등록부(`ViewRegistry` — OpenCV 기술자·매처)는 소스를 내릴 때 `DisposeViewRegistry` 로 놓는다(`ClearRoi` · `OnClosed` — 루프가 끝난 뒤에만, 돌고 있으면 종료자에 맡긴다. 2026-11-28 둘째 리뷰 4번 — 예전엔 참조만 null)
- 길이 분석(`ScanFrames`)·SAHI 타일 루프는 `_loadGeneration` 이 바뀌면 중간에 멈춘다 (결과는 어차피 버려지는데 수 초~15초 CPU·GPU 를 계속 썼다)
- 버리는 추론 세션(NPU·GPU 전환 실패·취소 때 만든 것)도 `SwapYolo` 처럼 백그라운드에서 해제한다 (세션 해제 0.5초쯤 UI 가 멈칫)

## 컨벤션

- **주석 · UI 문자열 · 사용자 응답 모두 한국어.** 주석은 "무엇"이 아니라 "왜 이렇게 했는지"(특히 위 함정들)를 남긴다
- 카메라 인덱스는 DirectShow 열거 순서와 일치시킨다 (`DsDevice.GetDevicesOfCat` + `VideoCaptureAPIs.DSHOW`). OpenCV 인덱스만 믿으면 항상 0번 카메라만 열린다
- OpenCvSharp: `new Mat(rows, cols, type, IntPtr, step)` 은 폐기됨 → `Mat.FromPixelData(...)`
- 열거형 이름은 `VideoCaptureAPIs` (`VideoCaptureApis` 아님)
- WPF 프로젝트의 암시적 using 에는 `System.IO` 가 없다 → `System.IO.Path` 처럼 전체 이름으로
- `Vortice.DXGI` 와 `Vortice.Direct3D11` 을 함께 쓰면 `MapFlags` 등이 모호하다 → 전체 이름으로
- WPF 의 `Track`(`System.Windows.Controls.Primitives`)은 추적기의 `Track`(`Tracker.cs`, 같은 네임스페이스 `DetectView`)과 이름이 겹쳐 using 보다 추적기 쪽이 먼저 잡힌다 → 전체 이름으로
- C# 14(.NET 10)에선 배열의 `.Reverse()` 가 LINQ 가 아니라 제자리 `MemoryExtensions.Reverse(Span)` 로 잡힌다(반환값 없음 — 문장으로 쓰면 원본을 뒤집는다) → 새 순서가 필요하면 `Enumerable.Reverse(arr)`

## 테스트

`tests/ui/` — 실제 앱을 띄워 UI Automation 으로 조작하는 회귀 테스트. 단위 테스트는 아직 없다.
테스트 파일마다 무엇을 보는지 · 지난 전체 통과 기록 · 테스트가 확인하지 않는 것은 [docs/testing.md](docs/testing.md) — 테스트를 고치거나 결과를 견줄 땐 거기를 본다.

```bash
pwsh tests/ui/Run-All.ps1
```

- 기본 대상은 `bin\Debug` 아래 **가장 최근에 빌드된** `DetectView.exe`(먼저 `dotnet build`). `-ExeDir publish` 로 배포본도 본다(상대 경로는 저장소 루트 기준).
  필요: GPU(DirectML), `publish\test1·4·5.mp4`(gitignore — worktree 에선 `publish` 연결을 둔다, '빌드 · 배포'), 있으면 `test6.mp4`(`Test-CameraPose`). 실행 중 창이 떴다 닫히고 바탕화면을 캡처한다.
  **기본 영상이 없으면 그 테스트(또는 그 단계)는 실패가 아니라 [INFO] 로 건너뛰고 `Run-All` 이 끝에 '테스트 영상이 없어 건너뛴 곳' 으로 모은다**(2026-12-08 — 영상은 공개 저장소에 없어 GitHub 에서 받은 사람은 11개 파일이 실패했다. 영상별 목록은 README '테스트').
  이 PC 에선 영상이 다 있으니 **그 목록이 나오면 영상이 빠진 것** — 통과 수를 지난 기록과 견주기 전에 본다. `-Video` 로 직접 준 영상이 없으면 예전처럼 실패다(`Common.ps1` `Confirm-TestVideos` · `Add-VideoSkip`)
- **테스트 영상이 없다고 사용자의 녹화·영상 등 개인 파일을 찾아 대신 쓰지 않는다**(UI 테스트 · NpuBench 등 실험도) — 건너뛰거나, 어떤 파일을 왜 쓸지 **먼저 묻는다**.
  2026-12-08 새로 clone 한 노트북의 세션이 영상이 없자 PC 의 화면 녹화를 묻지 않고 `publish\test1~3.mp4` 로 하드 링크해 NPU 테스트에 썼다(사용자 지적 — 그 변경은 올리지 않았다).
  사용자가 경로를 직접 준 파일은 그 일에만 쓰고, 개인 영상의 내용은 저장소·공개 문서에 넣지 않는다
  NPU 전환 검사는 AMD NPU 와 exe 옆 짝 모델이 있을 때만 돈다(데스크탑에선 [INFO] 로 건너뛴다). **1280×736 모델에선 NPU PC 에서 NPU 배속 검사 셋이 실패한다**(NPU 가 원본 속도를 못 내서 — 앱 잘못이 아니다, docs/testing.md 'Test-NpuSwitch')
- **영상은 `New-TestVideo` 로 연다**(`Common.ps1` — 임시 폴더에 하드 링크, finally 에서 `Remove-TestVideos`). 앱이 영상 옆에 구역 파일·CSV 를 쓰고 테스트도 그 자리에 쓰고 지우므로
  원본 영상을 곧바로 열면 사용자의 구역 파일·복구본을 지울 수 있었다(2026-11-28 — `Test-Roi` 가 그랬다). 새 테스트도 원본 경로를 앱에 넘기지 말 것
- 요소는 **`x:Name`(UIA AutomationId)** 으로 찾고 [파일 열기]만 버튼 글자로 찾는다. 버튼 아이콘은 `Ui.Glyph` 로 그린다 — `Content` 를 문자열이 아닌 것으로 바꾸면 UIA 이름이 비어 버튼을 못 찾는다.
  툴팁도 문자열로(UIA HelpText). 상태 문구·버튼 글자·툴팁 문구·창 제목 형식도 검사 대상이다 — **이름·문구를 바꾸면 테스트도 같이 고칠 것**
- 파일: `Test-FilePlayback`(재생·시크·SAHI·EOF·범례·번호) · `Test-Tracking`(test4 덤프트럭의 번호·정지, 시크 뒤 새 번호) · `Test-Roi`(실제 마우스로 구역 편집·파일) ·
  `Test-SceneChange`(전환 배지·검은 끊김) · `Test-ZoneEvents`(이벤트 로그·CSV · 목록이 넘쳐도 CSV 는 처음부터 — Debug 만) · `Test-Incident`(유고 후보·끝 행 · 다시 보기) · `Test-VlmAnnotation`(가짜 VLM 으로 VLM 줄·CSV·끄기·실패) · `Test-ViewIdentity`(합성 재방문 영상의 뷰 식별) · `Test-CameraPose`(test6 의 천천히 한 줌아웃 → 새 뷰) ·
  `Test-VfrPlayback`(VFR webm 두 개 + 평균 fps 는 정상인 VFR mp4 — 화면의 시각 막대 부호로 보인 프레임 확인) · `Test-FileDetectFault`(검출 연속 실패 → 멈춤·알림·재개 · 멈춘 채 옮긴 한 장의 검출 실패 → 박스 없이 보이고 SAHI 도 그 프레임 · 다른 화면으로 옮긴 한 장이면 그 화면의 뷰·유고 '시크' 해소, Debug 만) · `Test-ScreenHud`(HUD·캡처 방식·결함 주입) · `Test-NpuSwitch`(NPU·TensorRT 전환·창 응답·TensorRT 와 GPU 검출 비교·실패 경로)
- `Measure-Fps.ps1 -ExeDir <폴더>` 는 테스트가 아니라 A/B 계측이다 — 실행 묶음끼리 수 FPS 흔들리니 기준선을 앞뒤로 두 번 잰다
- 종료 코드 = 실패 건수(`Run-All` 은 0/1). 스크립트는 UTF-8 **BOM** 으로 저장한다(Windows PowerShell 5.1 이 한국어를 깨뜨리지 않게 — `Run-All` 이 첫머리에서 검사하고
  `.editorconfig` 가 편집기에 알린다). 파일 열기 대화상자 자동화 요령은 `Common.ps1` 머리말
- UIA 루트는 **`Start-DetectView` 가 돌려준 프로세스의 `.Root`** 를 쓴다 — WPF 트리가 붙을 때까지 기다려 확인한 바로 그 루트다(`Wait-AppRoot`). `$AE::FromHandle` 로 다시 잡지 말 것:
  창이 뜬 직후에 잡은 루트는 WPF 요소가 안 보이는 Win32 프록시일 수 있고 그 루트로는 끝까지 못 찾는다(2026-11-17 데스크탑 — docs/testing.md).
  꼭 있어야 하는 요소는 `Need`(없으면 이름을 담아 그 자리에서 던진다 — `ById` 는 조용히 `$null`), 예외 줄은 `Format-Error`(난 곳을 붙인다)
- 마지막 전체 통과: 2026-12-06 늦은 밤, 데스크탑 — 10클래스 1280×736 모델 + TensorRT 기본 판 Debug `Run-All` 356 통과 · `Test-ViewIdentity` 표본 수 1건(값은 맞음 — `--gpu` DirectML 이 무거워져
  UIA 표본이 줄었다: 구간 문턱을 내리고 그 파일 27 모두 통과), `TrackerCheck selftest` 모두 통과(docs/testing.md 12-06). 배포본 `publish` 도 이 판·모델로 바꿨다(`faf0df0` — `Run-All -ExeDir publish` 292 모두 통과, docs/build-deploy.md).
  그 전: 같은 날 밤 OpenCvSharp5 5.1 로 올리고 AV1 을 하드웨어 디코딩으로 여는 판 Debug `Run-All` 353 항목 모두 통과. `TrackerCheck selftest` 도 모두 통과
  (4.13 으로 빌드한 같은 소스의 출력과 ⑬ 25 한 줄의 수치만 다르다), RuntimeParity 검출 CSV 는 4.13 과 바이트까지 같다. 그 판의 배포(`819b247`)는 `Run-All -ExeDir publish` 287 통과 · `Test-Roi` 의 포커스 검사 1건은 다시 돌려 통과.
  `Test-Roi`·`Test-ViewIdentity` 는 실제 마우스를 써서 실행 중 포인터·포커스가 바뀌면 한 단계가 안 먹을 수 있다(12-01·12-06 한 번씩 — 다시 돌리면 통과). 자세한 기록과 그 전 기록(노트북 포함)은 docs/testing.md
- 표본 수 검사(`표본을 충분히 모음`·구간별 `표본 N개` 문턱 — `Test-Incident`·`Test-ViewIdentity`·`Test-SceneChange`)는 그날 PC 의 UIA 응답 속도에 따라 모자랄 수 있다
  (2026-11-29 새벽 — 둘째 리뷰 반영판의 `Run-All` 에서 10건, 고치기 전 커밋을 따로 빌드해 돌려도 같게 모자랐다. 같은 날 오전 같은 판의 배포본 `Run-All -ExeDir publish` 에선 모두 통과). 표본의 값은 맞고 표본만 모자라면 고치기 전 커밋을 임시 worktree 에서 빌드해 같은 테스트로 대조한다

- 테스트 영상 내용(유고 감지 기준 사례)은 docs/testing.md 끝 '테스트 영상 내용' — `test4.mp4` 는 방향이 바뀌는 CCTV(0~10.5초 차로에 정차한 덤프트럭 = 양성, 21.2초~ 신호대기 행렬 = 음성),
  `test5.mp4` 는 터널 출구 갓길에 정차한 화물차(양성, 1280×854 60fps — 29.63~29.98초에 스트림이 검게 끊긴다),
  `test6.mp4` 는 26분짜리 터널 입구 차량 화재 처리 현장(2026-11-21 — 한 방향이 막히고 뒤로 정체, 소방차·경찰차·사람. 1620×1080 60fps · 2.2 GB, 녹화 65 구간을 이어 붙여
  약 24.6초마다 이음매 — 원본 녹화의 6.6~16.8초가 빠져 차가 한 프레임에 자리를 옮긴다. 1416초쯤 천천히 줌아웃 — 화면 전환 감지엔 안 잡히고 자세 지켜보기가 잡는다).
  `Test-CameraPose` 가 그 줌 구간을 쓴다(없으면 건너뜀). 테스트 영상이라 검출기 학습에 쓰지 않는다

## 코드 인덱스 (graft)

`graft/` 에 파일별 카드 + 호출 그래프가 들어 있다 (2026-09-21 도입. 인덱싱 대상은 git 이 추적하는 소스 — 루트, `tests/`, `tools/`, `experiments/`).
소스를 통째로 읽는 대신 여기서 `file:line` 을 받아 그 지점만 열면 된다.

쿼리마다 그래프를 자동 갱신하므로 **코드를 고친 뒤 `graft build` 를 다시 돌릴 필요는 없다.**
`graft/` 안의 `.md` 카드만 턴 끝에 갱신되므로, 방금 고친 파일은 카드보다 위 도구를 믿을 것(턴 끝 갱신은 전역 훅이 한다 — 데스크탑은 아직 꺼져 있어 카드가 멈춰 있다, '개발 PC').
또 git 이 추적하는 `.ignore` 의 `!graft/` 때문에 Grep(ripgrep) 결과에 `graft/*.md` 카드(줄 범위 포함)가 섞여 나온다 — 소스 줄로 착각하지 말 것.

### 함정 1 — `old/` 를 커밋하면 인덱스가 망가진다
graft 는 무시 규칙을 **`git ls-files --exclude-standard` 로만** 적용한다. 그래서:
- git 저장소가 아니었을 때는 `.gitignore` 가 통째로 무시돼 `obj/` 생성 코드와 `old/` 백업까지 잡혔다 (15개 → **234개**).
  검색하면 `old/backup_.../MainWindow.xaml.cs` 의 옛 `InitializeYoloModel` 이 상위에 뜬다 — 실수로 백업본을 고칠 위험.
- git 은 **추적(tracked) 중인 파일은 `.gitignore` 와 무관하게 포함**시키고 graft 도 그 규칙을 따른다.
  → `old/` 를 한 번이라도 `git add` 하면 무시 규칙이 무력해진다. 절대 커밋하지 말 것(2026-11-06 지웠지만 다시 만들어도 같다).

### 함정 2 — C# 간선은 `?.` 호출과 메서드 그룹을 놓친다
`graft callers` 는 호출자를 **빠뜨릴 수 있다**. 실제로 확인된 두 형태:
```csharp
_overlay?.ClearBoxes();                 // null 조건부 호출 → 간선 없음
await Dispatcher.InvokeAsync(OnVideoEnded);   // 메서드 그룹 전달 → 간선 없음
```
둘 다 `callers` 결과가 0 이라 죽은 코드처럼 보이지만 멀쩡히 쓰인다.
이 코드베이스는 Dispatcher 람다와 `?.` 가 많아 특히 자주 걸린다.
**이름을 바꾸거나 지우기 전에는 `callers` 가 아니라 `graft grep "<이름>"` 으로 확인할 것.**

### 현재 모드
LLM 개념 맵(`graft build --deep`)은 API 키가 필요해서 돌리지 않았다. 지금은 렉시컬 검색 모드이고,
구조 파악·호출 추적에는 충분하다.

## 도구 사용 주의

- 이 환경의 **Bash 도구에 PowerShell cmdlet을 넣으면 "command not found"** 가 난다. PowerShell 도구를 따로 쓸 것
- **`python` 은 PATH 에 없다** (WindowsApps 스텁만 있음). `uv` 로 격리 실행한다: `uv run --no-project --python 3.12 --with <패키지> <스크립트>.py`
  (한 줄 명령은 `uv run --no-project --python 3.12 python -c "..."`). 다른 프로젝트의 가상 환경(같은 PC 의 다른 저장소 `.venv` 등)은 건드리지 않는다
- **Windows 경로의 백슬래시가 이스케이프로 풀려 제어 문자가 들어간 적이 있다** — 2026-11-05~06 `publish` 뒤 백슬래시 + `best…` 가 백스페이스(0x08) 한 글자로 바뀌어
  문서 셋·메모 하나에 들어갔다(화면엔 `publishest.onnx` 로 보인다 — 11-06 고침). Bash 도구는 명령을 큰따옴표로 한 번 더 감싸 heredoc 안에서도 백슬래시 둘을 하나로 줄인다.
  경로가 든 글을 도구로 쓴 뒤엔 제어 문자가 없는지 본다: `git grep -lP "\x08"`
  2026-11-25 에도 heredoc 으로 넘긴 `'\\n'` 이 `'\n'` 으로 줄어 파이썬이 줄바꿈으로 풀었다 — 백슬래시가 든 글(정규식·경로)은 자리표시 글자로 쓰고 스크립트 안에서 `chr(92)` 로 바꾼다.
  같은 날: **Bash 도구의 명령이 약 8천 자를 넘으면 뒤가 잘린 채 실행된다**(heredoc 이 중간에 끊겨 `unexpected EOF while looking for matching` 으로 통째로 실패) — 긴 편집은 여러 명령으로 나눈다.
  MSYS `grep` 에 CR 한 글자 패턴을 주면 빈 패턴이 돼 모든 줄이 맞는다(작업 트리가 CRLF 로 보였다 — 실제론 LF) — 줄 끝은 바이트로 센다
- **git 저장소다** (2026-09-21 `git init`, 브랜치 `main`). 되돌리기 안전망이 생겼으니 백업 폴더를 따로 쌓지 않는다. git 이전 기록이 든 옛 `old/`(공개 전 기록 bundle 포함 — 아래 원격 항목)는
  2026-11-06 사용자가 클라우드에 백업하고 이 PC 에서 지웠다
- **원격은 `origin` 하나 = 공개 저장소 GitHub `Ch2Su/DetectView`** (2026-11-02 공개 — 사용자 결정: 옛 기록은 공개하지 않는다).
  올리는 건 `main` 하나다. 경과(첫 커밋·GitHub 사용자 이름 변경·옛 비공개 저장소)는 docs/repo-history.md
  - **옛 개발 기록(2026-09-21~11-02, 커밋 75개)은 공개하지 않았다** — 이 PC 의 로컬 태그 `old-history`(`f8d66f4`)와 사용자가 클라우드에 백업한 bundle 에만 있다.
    **이 문서·메모의 커밋 해시(`6d1f61a` 등)와 이슈 번호 #1~#11 은 모두 그 옛 기록의 것**이다 — 해시는 `git show <해시>`·`git log old-history` 로 이 PC 에서 본다.
    태그를 지우면 이 PC 에선 옛 기록이 사라진다(클라우드의 bundle 로 되살린다)
  - **옛 기록을 `origin` 에 올리지 말 것** — `old-history` 태그·`claude/*`·`spike/*` 브랜치·옛 worktree 가 다 그렇다. 올리면 옛 커밋 75개(실제 이메일이 작성자인 72개와 뺀 CCTV 스크린샷 포함)가 공개된다.
    로컬 `.git/hooks/pre-push`(git 이 추적하지 않음 — 지우면 보호가 사라진다)가 옛 기록의 뿌리 커밋 둘을 조상으로 가진 커밋·태그를 공개 저장소로 올리면 push 전체를 거부한다(그래서 `git push --tags` 도 막힌다).
    공개 저장소는 **주소로** 알아본다 — 새·옛 주인 이름(`ch2su`·`chisu0208`) 둘 다, 대소문자 무시(11-06). 주인 이름이 또 바뀌면 훅의 목록에도 더할 것 — 안 그러면 origin 을 새 주소로 바꾸는 순간 보호가 소리 없이 꺼진다.
    옛 기록의 커밋을 `main` 에 merge·cherry-pick 하지도 말 것 — merge 는 옛 기록 전체를, cherry-pick 은 옛 작성자(실제 이메일)를 끌고 온다. 필요한 건 파일 내용만 옮긴다.
  - **rebase·amend·force push 로 올린 기록을 고쳐 쓰지 말 것** (옛 기록 때도 웹에서 생긴 첫 커밋을 force push 로 지우지 않고 합쳤다 — `f7646a6`).
  - 커밋 작성자 이메일은 이 저장소 설정·전역 `~/.gitconfig` 모두 GitHub noreply 다 — 실제 주소가 작성자인 커밋을 push 하면 GitHub 가 막는다(GH007). 공개 정리의 나머지 경과는 docs/repo-history.md
- GitHub CLI `gh` 는 winget 으로 설치한 `C:\Program Files\GitHub CLI\gh.exe` 다. 설치 전에 뜬 앱·셸에선 PATH 에 없으니 전체 경로로 부른다
- **남은 버그·개선 거리는 GitHub 이슈로 관리한다** — 2026-10-30 분석에서 남은 낮은 버그 11건을 #1~#11 로 등록했고, 2026-10-31~11-01 모두 고쳤다
  (이 문서의 해당 서술 옆에 그 번호가 남아 있다 — **그 이슈들은 옛 비공개 저장소와 함께 지워졌다**. 공개 저장소의 이슈는 #1 부터 다시 매겨지니
  옛 번호는 '옛 이슈 #7' 처럼 구분해 가리킨다). 고칠 땐 커밋 메시지에 `Fixes #N` 을 넣는다(`main` 에 push 되면 공개 저장소의 그 이슈가 닫힌다). 이 문서의 서술도 같이 고친다.
  여러 이슈를 한꺼번에 고칠 땐 이슈 묶음마다 worktree 를 따로 두고 고친 뒤 검토를 거쳐 `main` 에 cherry-pick 했다 — UI 테스트는 합친 뒤 한 번에 돌린다

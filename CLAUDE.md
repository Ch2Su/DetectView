# CLAUDE.md — DetectView

WPF(.NET 10) 실시간 객체 검출 애플리케이션. YOLO ONNX 모델을 GPU(**DirectML** · TensorRT)로 추론해
① 동영상 파일 ② 웹캠 ③ 바탕화면 실시간 캡처(투명 HUD 오버레이) 세 가지 소스를 처리한다.
학교 과제로 시작해(제출 완료) 지금은 개인 취미 프로젝트다.

## 이름 · 모델

- 폴더·프로젝트·솔루션·네임스페이스·`AssemblyName`·제품명·창 제목 모두 **`DetectView`**(`DetectView.csproj` · `DetectView.slnx`), 배포 폴더는 `publish`.
  2026-11-03 전엔 `YOLO11_Test` · `publish_gpu_ver` 였다 — 문서의 옛 서술도 새 이름으로 바꿔 놓았다
- 모델 `best.onnx`: YOLO**26m** 파인튜닝, 입력 **1280×736**(16:9 영상용), **10클래스**(78 MB, 2026-12-06~). YOLO11 아님.
  앞선 모델(YOLO26s 640×640 → YOLO26m 640×384 7·8클래스)과 바꾼 경과는 docs/build-deploy.md · docs/rf-detr.md. 학습은 따로 있는 라벨링 도구가 한다(위치는 `CLAUDE.local.md`)

## 개발 PC

이 PC 의 하드웨어·폴더 경로·보안 설정·로컬 도구 상태와 이 PC 에만 있는 git 상태(옛 기록 태그·push 보호 훅)는 **`CLAUDE.local.md`** 에 둔다 —
git 에 올리지 않는 파일이라 PC 마다 따로다(공개 저장소에 개인 환경 정보를 올리지 않는다 — 2026-12-08 사용자 결정).
새로 clone 한 PC 엔 이 파일이 없다 — 그땐 하드웨어·도구를 직접 확인하고, 그 PC 의 `CLAUDE.local.md` 를 만들지 사용자에게 묻는다.
개발은 **데스크탑**(RTX 5060 Ti 두 장 · NPU 없음 · 하이브리드 GPU 아님)에서 하고, 노트북(Ryzen AI 5 340 · RTX 5060 Laptop · AMD NPU · 하이브리드 GPU)은 NPU 를 볼 때만 쓴다.
**문서의 실측엔 어느 PC 에서 쟀는지 적는다**(표시 없이 2026-11-17 전 날짜가 붙은 값은 노트북 것). 다른 PC 에서 잰 값과 섞어 견주지 말 것.
데스크탑에서 확인할 수 없는 영역(NPU · 하이브리드 GPU 의 DXGI 함정)을 고치면 검증이 비는 걸 알린다

## 빌드 · 배포

```bash
dotnet publish DetectView.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

- 프로젝트 파일을 꼭 지정한다(생략하면 `.slnx` 가 잡혀 `NETSDK1194`). 결과는 `DetectView.exe` 한 파일(약 141 MB) + exe 옆의 `best.onnx` — `.csproj` 의 `ExcludeSymbolsFromPublish` 타깃이 pdb·`.lib` 를 뺀다.
  `best.onnx` 는 exe 에 들어가지 않고 **exe 폴더**(`AppContext.BaseDirectory`)에서 찾는다 — 작업 디렉터리 기준으로 되돌리지 말 것(바로가기로 띄우면 모델을 못 찾았다)
- publish 뒤에는 배포본으로 UI 테스트를 돌린다: `pwsh tests\ui\Run-All.ps1 -ExeDir publish`
- **`publish\best.onnx` 는 루트의 것과 다를 수 있고, 사용자가 수시로 바꾼다. 건드리지 말 것**(지금은 루트와 같은 10클래스 — 옆에 보관한 옛 모델 이름은 docs/build-deploy.md).
  **성능을 재거나 비교하기 전엔 그 순간 어떤 모델인지 확인한다** — 앱이 떠 있으면 창 제목, 아니면 파일 끝의 Ultralytics 메타데이터(한 줄 명령은 docs/build-deploy.md)
- publish 는 `best.onnx` 를 `PreserveNewest` 로 복사한다 → **루트 것이 배포 폴더 것보다 새로우면 덮어쓴다**. worktree 에서 배포하면 거의 늘 그렇다(파일 시각이 체크아웃한 때다) —
  그땐 임시 폴더로 `-o` 를 주고 `DetectView.exe` 만 배포 폴더로 옮긴다. worktree 에서 UI 테스트를 돌릴 땐 worktree 에 `publish` → 본 checkout 의 `publish` 연결(junction)을 두고, 끝나면 링크만 지운다
- 배포 폴더 모델을 바꾸면 짝 둘도 다시 만든다(짝은 publish 에 복사되지 않는다): NPU `pwsh tools\Make-NpuModel.ps1 -Model publish\best.onnx`(→ 그 옆 `best.npu.onnx`) ·
  TensorRT `pwsh tools\Make-Fp16Model.ps1 -Model publish\best.onnx`(→ 그 옆 `best.fp16.onnx`)
- **앱용 ONNX 를 새로 내보낼 땐 end-to-end(`[1,300,6]`)인지 본다** — Ultralytics `export(format="onnx")` 기본값은 NMS 전 원출력이다. `nms=False`(또는 `end2end=True`)와 **`max_det=300`** 을 준다
  (라벨링 도구의 가중치엔 `max_det` 1000 이 박혀 있다). val 도 `nms=False` 로 재야 앱과 같다(안 주면 mAP 가 0.007~0.010 높게 나온다).
  **입력 크기는 학습 크기를 따른다**(1280 으로 학습한 10클래스를 640×384 로 내보내면 mAP50-95 0.508 → 0.366). 명령·실측은 docs/build-deploy.md
- 스모크 테스트: 창 제목이 `DetectView — <모델> <입력 가로×세로> (<학습일> 학습) — <GPU 이름> (DirectML)` 로 바뀌면 GPU 초기화 성공이고,
  TensorRT 를 쓸 수 있으면 수 초 뒤 `… (TensorRT · FP16)` 로 다시 바뀐다(`--gpu` 로 띄우면 DirectML 그대로 — "추론 장치"). 제목 만드는 법(`DescribeModel`)은 docs/build-deploy.md

## 파일 구조

파일별 역할 표는 [docs/files.md](docs/files.md)(실험 프로젝트는 `experiments/CLAUDE.md` — 그 폴더의 파일을 다룰 때 읽힌다).
`MainWindow` 는 partial class 로 기능별 분할돼 있다(`MainWindow.<기능>.cs`).
- 남의 코드·파일을 가져오면 `THIRD-PARTY-NOTICES.md` 에 더한다(저장소 라이선스는 GNU AGPL-3.0 — `LICENSE`)
- `README.md`(GitHub 첫 화면)는 화면이 크게 바뀌면 같이 고친다. 스크린샷은 영상 사용 권리를 확인하지 못해 뺐다 — 다시 넣으려면 권리가 분명한 영상으로
- GitHub 커뮤니티 파일(`CONTRIBUTING.md` · `CODE_OF_CONDUCT.md` · `SECURITY.md` · `.github/` 의 이슈 · PR 양식 — 2026-12-18): 기여 안내와 PR 양식엔 빌드 · 테스트 명령이 적혀 있어 그 명령이 바뀌면 같이 고치고,
  앱이 읽고 쓰는 파일 · 네트워크 요청이 바뀌면 `SECURITY.md` 의 '이 앱이 다루는 것'도 고친다. 보안 신고는 GitHub 비공개 취약점 신고로 받는다(저장소 설정에서 켜 둠 — 끄면 신고 링크가 틀린다. 공개 파일에 개인 메일을 쓰지 않는다)
- 코드 인덱스 도구의 훅·상태줄·스킬은 저장소에 넣지 않는다(전역 설정이나 git 이 안 보는 로컬 파일에만 — 프로젝트에도 있으면 훅이 두 번 돈다).
  도구를 다시 설치해 추적되는 `.claude/settings.json` 에 훅·`statusLine` 이 들어오면 뺀다

## 자세한 문서 (`docs/` — 세션마다 자동으로 읽히지 않는다)

아래 절 가운데 링크가 있는 것은 요약과 꼭 지킬 규칙만이다 — **그 영역을 고치기 전엔 해당 문서를 읽는다**.

| 문서 | 내용 |
|---|---|
| `docs/playback.md` | 파일 재생 · 시크 — VFR 판정 · 시크 전략 · 재생 시계 · 멈춘 채 시크·한 장 보기 · EOF · AV1 |
| `docs/screen-hud.md` | 화면 HUD — 오버레이 · DXGI/GDI 캡처 · 하이브리드 GPU 함정 · 캡처 복구 · 상태바 칸 · 새 화면 고리 · 지연 처리 · 성능 실측치 · 입력 축소 |
| `docs/incident-detection.md` | 유고 감지 — 추적기 · 관심 구역 · 화면 전환 감지 · 구역 진입·나감 이벤트 · 유고 규칙 · 화면 식별 · 자세 지켜보기 |
| `docs/npu.md` | 추론 장치 — NPU · TensorRT: 장치 전환 · 짝 모델 · 캐시 키 · 실측 |
| `docs/ui-design.md` | 화면 디자인 — 배치 · `App.xaml` · 박스 그리기 · 클래스별 개수 범례 |
| `docs/rf-detr.md` | 검출 모델을 고른 경과 — RF-DETR 검토의 결론 · AP 를 견줄 때 지킬 것(실험 자체는 `experiments/RfDetrBench/README.md`) |
| `docs/vlm-annotation.md` | VLM 설명 — 유고 후보에 로컬 VLM 단서·설명을 붙인다: 흐름 · 크롭 · 단서 표시 · 실패 · 올릴 GPU · 실측 · 재 본 제안 · 확인 방법 |
| `docs/testing.md` | UI 테스트 — 파일별 설명 · 최근 통과 기록 · 함정 · 테스트가 확인하지 않는 것 · 테스트 영상 내용 |
| `docs/files.md` | 파일 구조 — 파일별 역할 표 |
| `docs/build-deploy.md` | 빌드 · 배포 — 배포 절차 · 최근 배포 이력 · 배포 폴더의 지금 모델과 보관 모델 · ONNX 내보내기 실측 · 창 제목 만드는 법 |
| `docs/runtime.md` | 런타임 · 패키지 — 런타임 교체 비교 · OpenCvSharp 판 · 중복 박스 필터 · SAHI 병합 방식 비교 실측 |
| `docs/repo-history.md` | 공개 저장소 경과 — 첫 커밋 · 옛 기록 보관 · 공개 정리 |

새로 알게 된 실측·경과는 해당 `docs/` 문서에 쓰고, CLAUDE.md 에는 모든 세션이 알아야 할 규칙·함정만 더한다.
**문서엔 지금 맞는 사실과 규칙·그 까닭을 쓴다** — 고친 버그의 경과·지난 통과 기록·은퇴한 모델의 세부 수치는 쌓아 두지 않는다(git 기록에 남는다 — 2026-12-08 경량화, 그 전 글은 커밋 `75780b9`)

## 절대 건드리면 안 되는 것들 (실제로 한 번씩 터졌던 부분)

### 1. ONNX Runtime 은 Windows ML 것 하나만
```xml
<PackageReference Include="Microsoft.Windows.AI.MachineLearning" Version="2.6.93" />
```
- Windows ML 이 `Microsoft.ML.OnnxRuntime.dll`(관리 어셈블리, **버전 0.0.0.0**)과 `onnxruntime.dll`(1.30)·`DirectML.dll` 을 가져온다.
  `Microsoft.ML.OnnxRuntime.*`(`.Gpu` 포함)나 `YoloDotNet.ExecutionProvider.*` 패키지를 넣으면 **이름이 겹친다**(그 공급자들은 ORT 1.23 에 묶여 0.0.0.0 으로는 로드조차 안 된다).
  **ONNX 관련 패키지를 추가할 때 이 충돌을 먼저 의심할 것** — 코드에서 쓰지도 않던 `YoloSharp` 가 ORT 를 끌어와 CPU 판으로 되돌려 놓은 적이 있다
- 실행 공급자는 직접 둔다: `WindowsMlExecutionProvider.cs`(YoloDotNet `IExecutionProvider` 구현 — YoloDotNet 의 DirectML 공급자 MIT 소스 바탕). YoloDotNet 본체는 ORT 를 참조하지 않고 세션을 리플렉션으로 읽는다.
  원본과 다른 점 둘: FP16 출력 버퍼를 **모든 차원의 곱**으로 잡는다, 생성자에서 세션을 만든 뒤 실패하면 세션을 해제하고 넘긴다
- **TensorRT 도 이 런타임으로 쓴다** — Windows ML EP 카탈로그의 NVIDIA TensorRT for RTX EP(`NvTensorRTRTXExecutionProvider`). 새 NuGet 을 넣지 말 것(위 이름 겹침). 실측·대가는 "추론 장치"
- 추론 장치(DirectML · TensorRT)는 고른 DXGI 어댑터(`SelectBestGpu` — `GpuAdapters.Best`)와 **같은 장을 LUID 로** 맞춘다(`WindowsMlExecutionProvider.PickFor` ← `FindDmlDevice` · `FindGpuDevice`).
  같은 GPU 가 두 장이면 앱은 GPU 0(바탕화면이 있는 장)에서 돈다. **EP 장치 목록의 '첫 장치'나 PCI ID 만으로 고르던 길로 되돌리지 말 것** — 목록은 DXGI 순서가 아니고(부팅마다 다를 수 있다) 같은 GPU 두 장은 PCI ID 도 같아,
  추론이 GPU 1 에서 돌아 '앱과 다른 장'으로 보낸 VLM 과 한 장에 올랐다(2026-12-18 — docs/npu.md '어느 GPU 에서 도는가' · `Test-NpuSwitch` 5 · `TrackerCheck gpu`).
  못 찾으면 첫 DirectML 장치로 돌고 제목에 `<벤더> GPU` 로 드러난다
- 검증법: 출력의 `runtimes\win-x64\native\onnxruntime.dll` 이 **23.1 MB · 파일 버전 1.30.1**, `DirectML.dll` 17.8 MB(1.15.4). 실행 중 프로세스 모듈에 이 둘이 올라와 있어야 한다
- TFM 은 `net10.0-windows10.0.19041.0`(Windows ML 의 WinRT API 때문). **22621 이상으로 올리지 말 것** — `Vortice.DXGI` 가 그 TFM 전용 빌드로 바뀐다
- 런타임·SkiaSharp·YoloDotNet 을 바꿀 땐 `experiments/RuntimeParity/`(같은 소스를 `Old/`·`WinML/` 로 두 번 빌드)로 **검출 결과가 비트까지 같은지** 먼저 본다.
  지금 `SkiaSharp` 는 4.159.0 인데 YoloDotNet 4.2.0 은 3.119.1 을 참조해 컴파일됐다(빌드로는 이진 호환을 모른다 — 검출 CSV 가 바이트까지 같은 것으로 확인, docs/runtime.md)
- `Vortice.Direct3D11` 은 `Vortice.DXGI` 와 같은 판(3.8.3)으로 맞춘다
- OpenCvSharp 두 패키지(관리 `OpenCvSharp5` · 네이티브 `OpenCvSharp5.runtime.win`)는 **같은 날짜 판**이어야 한다(어긋나면 빌드는 되고 부르는 순간 터진다).
  판은 저장소 루트 **`Directory.Build.props` 의 `OpenCvSharpVersion` 한 곳**(지금 **5.1.0.20261125**)이고 본 앱과 실험 프로젝트 다섯(NpuBench·TrackerCheck·RfDetrBench·RuntimeParity/Old·WinML)이 그 값을 쓴다.
  **판은 거기서만 바꾼다** — `dotnet add package` 로 한쪽만 올리면 그 줄의 `$(OpenCvSharpVersion)` 이 숫자로 덮여 다시 어긋난다(속성이 비면 복원이 NU1015 로 멈춘다). 4.x 의 `OpenCvSharp4` 패키지를 다시 섞지 말 것.
  바꿀 땐 ① NuGet 에 그 날짜의 runtime.win 이 있는지 먼저 보고 ② 네이티브가 바뀌면 "파일 재생 · 시크"의 OpenCV 동작·검출 결과(RuntimeParity)·UI 테스트를 다시 본다(5.1 로 올린 경과·바뀐 API 는 docs/runtime.md 'OpenCvSharp 판')
- **OpenCV 5 에서 결과가 달라진 함수**: `PutText`(글자 모양) · `WarpAffine`(정수 이동이 아닌 변환) · `FindHomography`(행렬이 소수 6~8째 자리에서 다르다 — 인라이어 수는 같다) · `AddWeighted` 일부.
  앱은 `FindHomography` 만 쓴다(문턱 바로 옆 판정이 갈릴 수 있다). 셀프 테스트의 합성 글자는 4.13 이 그린 대로 구운 도장을 찍는다(`experiments/TrackerCheck/TextStamps.cs`) — 장면에 글자를 새로 그릴 땐 `PutText` 대신 도장을 굽는다
- `Directory.Build.props` 는 MSBuild 가 위로 올라가며 처음 찾은 하나만 읽어서 `.claude\worktrees\` 의 빌드도 가져간다 — 지금은 속성 하나라 무해하지만 타깃을 넣으면 그 빌드들에도 걸린다

### 2. `TargetClasses` 의 `"scooter"`·`"pickup"` 은 의도된 것
```csharp
["person", "car", "motorcycle", "truck", "bus", "scooter", "bicycle", "pickup", "responder", "cone"]
```
COCO-80에 없는 클래스처럼 보여도 **사용자가 의도한 것**이다. 정리 대상이 아니다.
- 루트 모델의 클래스가 정확히 이 10개(라벨링 도구의 순서 `bicycle, bus, car, motorcycle, person, scooter, truck, pickup, responder, cone`)라서 그 모델로는 필터가 걸러내는 게 없다.
  모델을 바꿔 쓸 때의 안전장치다(COCO 80클래스 모델을 넣으면 6개 클래스만 남긴다). **빼면 그 검출이 통째로 사라진다**
- `responder` = 출동 차량(소방·구급·경찰·도로공사 순찰·견인), `cone` = 라바콘
- 클래스를 또 더하면 다섯 곳을 같이 고친다: 차량 묶음(`DuplicateBoxes` — responder 는 차라 넣고 cone 은 뺀다) · 범례 순서(`BoxLayer.LegendOrder`) · 박스 색(`Box.*`) · TrackerCheck 사본 둘.
  UI 테스트의 차량 라벨 패턴(`Test-Incident`·`Test-ShoulderStop`·`Test-VlmAnnotation` 의 `$veh`, `Test-Incident`·`Test-ShoulderStop`·`Test-ZoneEvents` 의 CSV 패턴)도 함께
- responder 도 차량 묶음이라 차로에 5초 멈추면 유고 후보가 된다(사고 현장의 출동 차량도 '차로에 선 차'다 — 그 판정을 바꿀지는 정하지 않았다). cone 은 추적·구역 이벤트엔 들어가고 유고 판정엔 안 들어간다

### 3. 모델은 end-to-end NMS 내장
출력 `[1,300,6]`, 입력 고정 `[1,3,736,1280]`(`dynamic:False`). 추론 해상도는 **모델이 결정**하며 코드로 바꿀 수 없다 —
레터박스(`YoloLetterbox`)·SAHI 타일·NPU 짝 보정은 모델 입력 크기를 읽어 따른다. 16:9 가 아닌 소스는 세로가 꽉 차고 양옆이 빈다(test5 1280×854 → 0.86배 — 소스 비율로 세션을 고르지 않는다, docs/rf-detr.md).
단일 프레임 추론 후 **일반 NMS(교차 클래스 포함)는 다시 돌리지 않는다**(SAHI 타일 병합은 별개).
단, **같은 자리 중복 박스는 실제로 나와서 그것만 뺀다**(`RunObjectDetection` 의 `iou` 인자가 이 모델엔 걸리지 않는 것으로 보인다 — 같은 클래스 IoU≈1.0 쌍, 같은 자리 car+truck, 범위만 다른 중복):
- 규칙은 `Detection.cs` 의 **`DuplicateBoxes` 하나** — 앱 표시와 추적기가 같이 쓴다. 같은 묶음(차량 8종은 한 묶음)이고 작은 박스의 80% 이상이 큰 박스 안(IoS ≥ 0.8)
  **이고** 넓이비 ≥ 0.5 일 때만 중복, 신뢰도 높은 쪽을 라벨·좌표 그대로 남긴다. 일반 NMS 가 아니라서 나란히 일부만 겹친 두 차,
  버스 박스에 거의 다 들어가는 옆 차(넓이비 0.13~0.16)는 남는다(이 방향은 사용자가 골랐다).
  판정은 신뢰도 순 대표와 **직접** 겹치는 박스만 흡수한다(비이행 — 사슬 중복 A⊃B⊃C 에서 C 와 A 의 넓이비가 0.5 미만이면 박스 둘이 남는다)
- 넣은 곳: `ProcessFrame`(그리기 전), HUD(`DetectBgra` 결과를 받자마자), SAHI(**타일 병합(`MergeCutPieces`) 뒤** — 타일마다 먼저 빼면 병합 입력이 바뀌어
  중복 아닌 박스가 빠지거나 병합이 지웠던 박스가 되살아났다)
- 한계(확인 안 함): 크기가 비슷한 두 물체가 앞뒤로 거의 다 겹치면(작은 쪽 80% 이상이 큰 쪽 안) 하나로 친다 — 사람 둘이 앞뒤로 선 경우 등
- **NMS 를 넣어 내보낸 모델(Ultralytics `nms=True`)로 바꿔도 이 필터는 그대로 필요하다** — 클래스별 NMS 는 같은 자리 car+truck·범위만 다른 중복을 못 지운다(실측은 docs/runtime.md '중복 박스 필터')

### 4. DXGI GPU 선택 시 `PointerUSize`
어댑터 열거는 `GpuAdapters.Enumerate` 한 곳이다. `AdapterDescription1.DedicatedVideoMemory` 는 `SharpGen.Runtime.PointerUSize` 다.
`(long)` 캐스팅하면 **`OverflowException`** 이 나서 GPU 이름이 fallback("GPU")으로 표시된다. `(ulong)` 을 쓸 것.
`Microsoft Basic Render Driver`(1414:008C)는 Software 깃발 **없이도** 열거될 수 있어 깃발과 ID 둘 다로 뺀다(`IsSoftwareRenderer`) — 남으면 내장 여부를 못 읽어 판정이 VRAM 기준으로 내려간다(docs/screen-hud.md).

### 5. `old/` · `publish*/` 빌드 제외 글롭
SDK 기본 글롭이 `old/**` 의 소스와 생성 `.g.cs` 까지 끌어와 **724개 컴파일 에러**가 났던 적이 있다.
`.csproj` 의 `Compile/Page/ApplicationDefinition/Resource/None Remove` 항목을 지우지 말 것(`old/` 는 지금 없지만 다시 생기면 같은 일이 난다).

## 도메인 지식 — 파일 재생 · 시크

자세한 설명·실측은 [docs/playback.md](docs/playback.md) — 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 화면 녹화 webm/mp4 는 **VFR 이고 메타데이터가 거짓**이다(fps=1000·`FRAME_COUNT` 음수 쓰레기값 등). `MetaReliable` → `ProbeSeekConsistent` → 백그라운드 `ScanFrames`(`_loadGeneration` 으로 무효화) 순으로 판정한다
- **파일 읽기(열기 · 메타데이터 판정 · 시크가 가는 법 · 프레임 시각 · 재생 중 VFR 알아보기)는 `VideoFileReader.cs` 한곳**(2026-12-13 재생 루프·파일 열기에서 꺼냄 — WPF 없음).
  TrackerCheck 의 `tracks` 와 셀프 테스트 ⑮ 가 같은 클래스를 쓴다 — 고치면 ⑮ 를 돌린다. 시크 **요청을 꺼내는 순서**(`_pendingSeek` · `_stepping`)와 길이·슬라이더(`_durationMs`)는 루프·UI 에 남아 있다
- 메타데이터를 못 믿는 파일(`_seekByGrab`)엔 **`Set(PosFrames)` 를 절대 쓰지 않는다**(길이 없는 파일은 스트림이 망가져 곧바로 EOF 로 보인다) — grab 정밀화로만 앞으로 가고 뒤로는 파일을 다시 연다.
  CFR 만 `PosFrames` 로 시크한다(`PosMsec` 은 못 믿는다). **지금 선 프레임의 시각으로 가는 것도 되감기다**(`_passedFrame` — '목표 < 지금 위치'로 되돌리면 보이는 프레임으로 다시 시크할 때
  다음 프레임이 나오고 마지막 프레임에선 EOF 가 된다 — 셀프 테스트 ⑮ 16)
- **시크는 UI 스레드에서 하지 않는다** — UI 는 시크 요청 `_pendingSeek` 만 쓰고 재생 루프가 다음 `Read` 직전에 `ApplyPendingSeek`(→ `VideoFileReader.Seek`).
  요청은 **위치와 [다시 보기] 구간을 한 묶음**(`SeekRequest` — 불변 기록 참조 교체)으로 넘긴다 — 둘을 따로 넘기던 길로 되돌리지 말 것(루프가 시크를 건 뒤 구간을 꺼내는 틈에 누른 새 다시 보기를 그만둔 것으로 쳤다 — 일곱째 리뷰 51번, `Test-FileDetectFault` 9h).
  슬라이더 값을 코드로 바꿀 땐 `_isPlaybackUpdatingSlider` 로 감싼다
  (최댓값도 — `SetSliderMaximum`: 줄면 WPF 가 넘친 값을 따라 줄이며 `ValueChanged` 를 낸다. 길이 분석이 그것을 시크로 받아 '재생 완료'가 풀렸었다).
  길이를 모르는 동안 슬라이더는 0~1 이라 멈춘 화면의 시각은 `PausedTimeMs`(보이는 프레임 `_shownFrameMs`)로 쓰고, 길이가 들어오면 멈춘 프레임 자리로 슬라이더를 옮긴다(넷째 리뷰 33번)
- 재생 속도는 **재생 시계**(`WaitUntilDueAsync` — 각 프레임을 그 영상 시각에 보인다)로 맞춘다. 프레임마다 '1/fps − 처리 시간'만큼 기다리기로 되돌리지 말 것(0.82·0.41배속이 났었다).
  루프는 프레임을 건너뛰지 않는다 — 처리가 늦으면 그만큼 느리게 돈다
- **재생 루프는 EOF·카메라 유실에서 절대 `break` 하지 않는다**(`continue` 로 `_playSignal` 에 파킹). EOF 뒤 재생은 처음부터(`_atEof`).
  끝을 읽은 뒤 알리기 전에 사용자가 옮겼으면 끝 알림(`OnVideoEnded`)이 거짓을 돌려주고 루프가 그 시크로 이어 간다(넷째 리뷰 31번 — 끝 알림 · 다시 보기 끝 알림을 고칠 땐 `SeekPending` 을 먼저 본다).
  루프가 받아 두지 않은 예외(파일 읽기 · 분석 단계 · UI 로 보낸 표시 코드)도 루프를 끝내지 않는다 — 프레임 루프(`RunFramesAsync`)를 감싼 바깥 고리가 받아 멈춘 것으로 되돌리고 알린 뒤(`OnPlaybackFault`) 대기로 돌아간다.
  그 고리를 걷어 내지 말 것(예전엔 버튼이 '일시정지'인 채 화면이 멈추고 재생을 눌러도 돌지 않았다 — `Test-FileDetectFault` 10)
- 멈춘 채 시크의 한 장 보기(`_stepRequest`·`_stepping`)·SAHI 의 기다림(`WaitForStepFrameAsync` — 시크 대기 `SeekPending` · 재생 중 들고 있기 문을 지난 프레임의 `_stepping`)·슬라이더 드래그 깃발(썸의 `DragStarted`/`DragCompleted`)은 경쟁을 고친 자리다 — 순서·조건을 바꾸기 전에 문서를 본다
- 메타데이터를 믿는(CFR 판정) 파일도 **위치는 프레임의 PTS** 다(앞 프레임보다 늘었을 때만 — 아니면 번호로 센 시각).
  PTS 가 번호로 센 시각과 이어서 어긋나면(평균 fps 는 정상인 VFR) 그 자리에서 VFR 경로(`_vfr` · `_seekByGrab`)로 넘기고 길이를 다시 잰다(`OnVfrDetectedAsync` — 번호 시각으로 되돌리지 말 것).
  그게 시크 직후라 grab 으로 다시 시크할 때 **멈춰 있으면 한 장 보기도 다시 건다**(재생 신호로 본다 — 멈춘 채 옮긴 시크만 보면 읽는 사이 누른 일시정지 · [정밀 분석]이 옛 화면에 묶였다, 다섯째 리뷰 MH3).
  실려 있던 다시 보기 구간은 **비어 있을 때만** 다시 놓는다(`CompareExchange` — 덮으면 그새 누른 새 [다시 보기]가 지워졌다, 여섯째 리뷰 41번)
- 검출(`ProcessFrame`)이 **10번 이어서 실패하면** 재생을 멈추고 상태바에 위치·사유(`OnAnalysisStopped` — 파일은 실패가 시작된 곳으로 되돌린다). 한 번은 그 프레임만 건너뛴다.
  알리기 전에 사용자가 옮겼으면(`SeekPending`) 멈추지 않고 옮긴 자리에서 이어 분석하며 실패만 알린다(일곱째 리뷰 53번 — 끝 알림과 같은 꼴, `Test-FileDetectFault` 6 마).
  '이어서'는 이어 재생한 프레임끼리다 — 시크한 자리 · 파일 끝에서 새로 센다(`inferFails` — 안 그러면 끝에서 실패한 수가 옮긴 자리로 이어져 몇 번 만에 멈추고 끝으로 되돌아갔다).
  건너뛴 프레임은 따로 세어 **파일 끝에서 알린다** — `재생 완료 — 검출 실패로 3장 건너뜀 (처음 00:09.7)`(사유는 툴팁 · `skippedFrames` — 시크로는 비우지 않고 파일을 열 때 · 끝을 알린 뒤 새로,
  분석 중단의 열 장은 그 자리부터 다시 분석하니 뺀다. 2026-12-18 사용자 선택 '건너뛴 장 수 모두' — 예전엔 열 번 안쪽의 실패는 중간이든 끝이든 알림 없이 '재생 완료'였다).
  예외를 디버그 출력만 남기고 넘기던 옛 길로 되돌리지 말 것(계속 실패해도 '재생 완료'로 끝났다).
  단 **멈춘 채 옮긴 한 장**(한 장 보기)은 건너뛰지 않고 그 위치의 프레임을 박스 없이 보인다(`_lastFrame` 도 바꾼다 — 상태바에 위치·사유, 검출 수 칸 '검출 실패').
  재생 중 옮긴 프레임(`seeked`)도 같다(그 검출 중에 일시정지하면 다음 프레임이 안 와, 건너뛰면 화면 · [정밀 분석]이 옮기기 전 프레임에 남았다 — 여섯째 리뷰 40번).
  그 한 장도 검출한 프레임과 **같은 길**(시크 뒤 정리·화면 식별·뷰/구역/유고 표시)로 내보내고 추적기·감지기에만 넣지 않는다(`detectFailWhy` — 그림만 따로 보내면 뷰·구역·유고 표시와 구역 편집이 옮기기 전 화면 것으로 남는다)
- **상태바의 알림**(docs/playback.md '상태바의 실패 알림'): 실패를 알리고 재생이 이어지는 자리는 `ShowFailNote` 로 띄운다 — 글자만 쓰면 걷을 곳이 없어 파일 끝까지 남는다(다음에 검출한 프레임이 걷는다).
  툴팁(사유 전문)은 글자를 쓴 **뒤에** 정한다(글자가 바뀌면 `MainWindow` 생성자의 한곳이 비운다). 오래 걸리는 일의 진행 문구('분석 중(재생 가능)' · '모델을 내리는 중…')는 `FinishStatus` 로 끝낸다
  (다시 보기 · 실패 알림이 받아 둔 앞 문구도 바꾼다 — 안 그러면 그 알림이 걷히며 끝난 일의 문구가 되살아난다. 2026-12-24 코드 리뷰 1 · 4 · 7 · 8번)
- 디코딩 버퍼는 `_lastFrame` 과 맞바꿔 재사용한다(매 프레임 `Clone()` 금지), `BitmapSource.Create` 는 `IntPtr` 오버로드.
  **맞바꾸는 자리는 화면에 내보내는 디스패치**(`MainImage.Source` 바로 뒤)다 — 분석 단계 · VLM 그림은 루프의 `shown` 을 읽는다. 분석 단계 앞으로 되돌리지 말 것
  (그 사이에서 예외가 나면 [정밀 분석]이 화면에 나온 적 없는 프레임을 분석했다 — `Test-FileDetectFault` 10b)
- 파일은 **`VideoFileReader.OpenCapture` 로만** 연다(열기 `VideoFileReader.Open` · 시크 일관성 확인 · 길이 분석 · 뒤로 시크의 다시 열기): AV1 이면 하드웨어 디코딩(D3D11), 다른 코덱은 소프트웨어 그대로다.
  다른 코덱까지 하드웨어로 넓히지 말 것(작은 H.264 는 하드웨어가 오히려 느리고 화소가 평균 1단계쯤 달라져 검출을 지난 실측과 견줄 수 없게 된다).
  어댑터를 고르는 `HwDevice` 는 `VideoAccelerationType.D3D11` 과만 쓴다(`Any` 와 주면 안 열린다 — docs/playback.md 'AV1')

## 도메인 지식 — 화면 HUD

자세한 설명·실측은 [docs/screen-hud.md](docs/screen-hud.md) — 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 오버레이는 `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` — **없으면 그린 박스가 다시 캡처돼 피드백 루프**. 클릭 통과(`WS_EX_TRANSPARENT`), 배치는 WPF `Left/Top` 이 아니라 `SetWindowPos` 물리 픽셀
  (앱은 System DPI aware 라 그 모니터 배율이 시스템 배율과 같을 때만 물리 픽셀이다 — docs/screen-hud.md '오버레이'), 박스는 요소를 만들지 않고 `BoxLayer.OnRender` 한 번에 그린다
- **하이브리드 GPU 함정**: DXGI `DuplicateOutput` 은 **그 모니터가 붙은 어댑터의 장치로만** 된다. 하이브리드 GPU 에서 DXGI 가 안 되는 건 대개 프로세스 GPU 모드(Windows 그래픽 설정 — exe 경로별) 탓이지 코드 버그가 아니다.
  안내 문구는 `ScreenCapture.DescribeDxgiFailure` → `HybridGpuAdvice` 한 곳, 저전력/고성능 판정은 `GpuAdapters`
- 캡처 루프는 **전용 스레드에서 동기로**(GDI 의 `GetDC`/`ReleaseDC` 는 같은 스레드여야 한다). `TryCapture` 가 준 `Mat` 은 다음 호출 전까지만 유효하다. 실패는 `DxgiScreenCapture.OnFailure` 가
  '기다리면 된다(잠금 화면 등 — 던지지 말 것)'·'다시 만들어야 한다(장치 제거·회전)'로 가른다. 새 화면의 매핑(`Map`) 실패는 따로 세어(`OnMapFailure` — 매핑이 될 때만 지운다) 3초 넘으면 다시 만들고
  (복제의 유예 시계는 새 화면마다 지워져 매핑만 실패하면 영영 닿지 않았다), **다시 만든 DXGI 캡처도 화면을 주기 전에 매핑만 실패해 잃으면 사유가 붙은 GDI 로 간다**
  (`MapFailureCode` · 루프의 `dxgiMapLosses` — DXGI 생성자는 매핑하지 않아 다시 만들기만 하면 GDI 로 끝내 안 넘어갔다). 매핑 실패가 이어지는 동안 시간 초과로 돌아온 캡처는
  캡처 오류 시각을 지우지 않는다(`MapFailing` — 지우면 화면이 드물게 바뀔 때 '캡처 오류'가 안 떴다. 2026-12-19).
  매핑이 실패한 채 새 화면 없이 돌아갈 땐 복사해 둔 화면을 다시 매핑해 보고(`RetryMapAfterFailure` — 안 하면 멈춘 화면에서 '캡처 오류'에 머물렀다), GDI 뒤의 DXGI 재시도는 바꾸기 전에 매핑이 되는지 본다
  (안 보면 3초마다 GDI ↔ DXGI 를 되풀이했다 — 2026-12-20, docs/screen-hud.md '캡처 복구') — 그 확인 중에 일시정지 · 종료면 바꾸지 않는다(2026-12-21).
  다시 복제가 복사해 둔 화면(스테이징)을 새로 만들면 매핑 실패 시각도 지운다(남으면 해상도 변경 뒤 멈춘 화면에서 '캡처 오류'에 머물렀다 — 2026-12-21)
- 정지 화면에서 GPU 가 쉬게 하는 장치: `BoxLayer.LooksSame`(보이는 결과가 같으면 다시 그리지 않음 — 결정적 추론에 기댄다), 상태바 영역을 캡처 무시 영역으로, 상태바 갱신은 초당 4회.
  **자주 바뀌는 표시는 `StatusBarPanel` 안에만** 둔다(그 밖에 두면 HUD 대상 모니터에서 추론을 깨운다)
- 루프 → UI 는 latest-wins(`_uiUpdatePending` — UI 콜백은 맨 앞에서 깃발을 내린다). HUD FPS 의 역수 ≈ 박스 지연
- **측정으로 기각된 아이디어 — 다시 제안하지 말 것**: GDI `CAPTUREBLT` 제거, 캡처 버퍼 알파 보정, (Nearest 때의) 긴 변 640 선축소. UI 테스트가 보고하는 HUD FPS 는 벤치마크로 쓰지 말 것
- YOLO 입력 레터박스는 `YoloLetterbox`(OpenCV 쌍선형, 박스 +0.5 — 빼면 AP 가 쌍선형 이득보다 크게 떨어진다). 1280×736 입력은 레터박스·텐서 변환도 화소 수만큼 든다 —
  데스크탑 1920×1080 HUD 는 DirectML 39.5 · TensorRT 104 FPS(docs/screen-hud.md '성능 실측치'). 남은 개선 후보: 모션 예측 외삽

## 도메인 지식 — SAHI (on-demand)

재생을 멈춘 상태에서 현재 프레임 1장에만 실행한다(실시간 경로에는 넣지 않음 — 타일 수만큼 추론이 늘어난다).
- 타일 = **모델 입력 크기**(지금 1280×736), `overlap = 0.3`(가로·세로 각각). 1280×720 영상이면 타일 하나뿐이라 정밀 분석이 보통 검출과 같다 — 큰 화면(1920×1080 이면 타일 4 + 전체 1)에서만 뜻이 있다.
  타일을 모델 입력과 다른 크기로 두지 말 것(줄어서 들어가 작은 물체를 원래 크기로 보려는 뜻이 사라진다)
- 병합: **전체 프레임 검출 1회**(겹침 — 가로 384px · 세로 221px — 보다 큰 물체는 어느 타일에도 온전히 안 들어온다)와 타일 검출을 `Sahi.MergeCutPieces(all, 0.45, 0.6)` 로 병합 →
  그 결과에서 `DuplicateBoxes.Remove`(같은 자리 car/truck 등 — 3번. 타일마다 먼저 빼지 말 것).
  분석하는 사이 추론 장치가 바뀌면(`SwapYolo` 가 세는 `_yoloSwaps`) 처음부터 다시 하고 완료 문구에 알린다 — 타일마다 그때의 `_yolo` 로 검출하니 그대로면 두 장치의 검출이 섞인다(`Test-NpuSwitch` 4b).
  묶음은 같은 라벨, 신뢰도 순 대표와 IoU 0.45 또는 **IoS 0.6**(대표하고만 비교 — 타일 경계에서 잘린 작은 박스가 온전한 큰 박스 안에 들어앉으면 IoU 만으로는 안 걸러진다).
  묶이는 두 박스 중 하나라도 **타일 안쪽 경계에 닿은 박스**(`TouchesInnerEdge`, 2px — 물체가 잘렸을 수 있음)면 대표를 합집합으로 넓히고, 둘 다 온전하면 대표만 남긴다. 전체 프레임 박스는 잘리지 않은 것으로 넣는다
  (지우기만 하면 잘린 박스의 신뢰도가 더 높을 때 온전한 박스가 지워졌다 — test5 44.75초 탱크로리)
- **기각 — 다시 제안하지 말 것**: 원본 SAHI 처럼 **모든** 묶음을 합집합으로(`MergeNmm`, GREEDYNMM). test4 박스 2,028개 중 817개가 1~4px 부풀고(넓이 1.05~1.4배)
  신뢰도 낮은 큰 박스가 옆 차 둘을 한 박스로 묶었다(62장 중 약 15곳). 경계 조각만 합치면 옆 차 묶임이 없었다(`experiments/TrackerCheck sahi [Variant=nmm]`)

## 도메인 지식 — 추적기 (유고 감지 1단계)

자세한 설명·파라미터 근거·검증은 [docs/incident-detection.md](docs/incident-detection.md) '추적기'. 꼭 지킬 것:
- `Tracker.cs` 는 **시각 기준**(프레임 수 아님) 탐욕적 IoU 다. 차량 8종(pickup·responder 포함)은 한 묶음, 중복 박스는 한 물체로 묶고(`DuplicateBoxes`), 정지 판정은 마주 보는 두 변 중 덜 움직인 쪽으로 잰다.
  오래 안 보인 정지 트랙을 다시 이을 땐 마지막 박스와 **자리 잡은 박스**(멈춘 동안 5초 박스의 네 변 중앙값) 중 큰 IoU 를 쓰되 **가려져 좁아진 흔적(넓이 ≤ 0.8배) · √(W·H) ≥ 32px 일 때만**
  (test5 화물차가 가려 좁아진 박스로 끊겨 두 번 선언됐다. 조건 없이 쓰면 먼 작은 차를 사슬로 이어 오경보가 늘었다 — 정답 붙은 영상 45개, `experiments/PixelRule/README.md` '끊긴 트랙 다시 잇기')
  `Reset()` 은 트랙만 비우고 번호는 이어서 센다
- 앱은 `UpdateTagged`(번호·정지를 `Det.TrackId`·`Det.Stationary` init 속성으로)를 쓰고 **프레임 크기를 넘긴다**(`Update(dets, ms, 폭, 높이)` — 테두리에 걸친 박스의 멈춤 판정)
- 파일은 영상 시각(`posMs`)으로 돌리고 **시크한 프레임은 먼저 `Reset()`** 한다(뒤로 가는 시각만 저절로 비워진다). 카메라는 멈췄다 재개하면 비운다
- HUD 는 **가상 시계**(새 화면 사이를 `HudTrackStepCapMs` 250 ms 까지만 흐른 것으로) — 실제 시간을 넘기면 정지 화면에서 트랙이 만료돼 번호가 바뀐다. 캡처 교체·모니터 배치 변경·재개 때 비운다
  (재개는 요청을 꺼내자마자 — 검출이 된 뒤로 미루지 말 것: 첫 화면의 검출이 실패하면 영영 안 비워졌다, 2026-12-24)
- 락이 없으니 루프 스레드 하나에서만 부른다. 번호는 라벨 글자라 테스트는 검출 수 칸의 UIA `ItemType`(`#12 정지 · #15`)으로 읽는다

## 도메인 지식 — 관심 구역 (ROI, 유고 감지 2단계)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '관심 구역'. 요점:
- 구역 = 번호 `Z1`…(지운 번호는 다시 쓰지 않는다) + 유형(차로 `lane` · 갓길 `shoulder` · 정지선·대기 `stopline` · 무시 `ignore`) + 프레임 0~1 좌표 점 3개 이상(`Roi.cs` — WPF 없음)
- 영상 옆 `<영상>.roi.json`(판 2 — 뷰 목록 포함)에 **바뀔 때마다 바로 저장**하고 구역이 없으면 파일을 지운다. 못 읽으면(뷰의 기준 화면이 그림으로 안 풀리는 것도) 상태바에 사유, 옛 파일은 `.bad` 로 복사하고 빈 구역으로 시작한다.
  **읽지 못한 원본은 `.bad` 로 남긴 것이 확인된 뒤에만 덮어쓰거나 지운다**(`Roi.cs` `RecordFile` — 구역 · 검수 파일이 같이 쓴다. 못 남기면 저장이 '저장 안 됨' 길로 간다 — 예전엔 다른 프로그램이 쥔 파일을 못 읽고 빈 기록으로 덮었다).
  읽을 땐 공유 읽기다(`RecordFile.Read` — 쓰기용으로 열려 있는 파일도 읽는다. `File.ReadAllText` 로 되돌리지 말 것)
  저장이 실패하면 고친 구역은 화면에만 남는다 — 개수 칸 `⚠ 저장 안 됨` 으로 구별하고 다시 고칠 때 · 영상을 내리기 전 · 창을 닫기 전에 다시 쓴다(`_roiSaveError` — 검수 저장 실패와 같은 길).
  내리기 · 닫기 전에 다시 써도 실패하면 묻는다(`ConfirmLeaveUnsaved` → `UnsavedDialog` — '유고 규칙'의 검수 줄)
- 편집은 **파일 재생을 멈춘 채일 때만**(`UpdateRoiUi` 한 곳 — 뷰를 모르거나 화면이 움직이는 중에도 막힌다). 구역 그림은 편집이 바뀔 때만 다시 그린다(HUD 고리 없음). HUD·카메라엔 구역이 없다
- 넓이가 없어지는(점이 한 줄로 놓이는) 편집은 새 구역을 닫을 때와 같은 문턱으로 **알림 없이 거절한다**(`RoiLayer` — 점 지우기는 안 지우고, 끌기는 놓을 때 누르기 전 모양으로 되돌린다. 2026-12-19 사용자 결정).
  **파일 읽기(`Roi.cs`)는 막지 않는다**(막으면 파일 전체가 `.bad` 로 간다)

## 도메인 지식 — 화면 전환 감지 (유고 감지 2단계의 하나)

자세한 설명·실측은 [docs/incident-detection.md](docs/incident-detection.md) '화면 전환 감지'. 요점:
- `SceneChangeDetector`: 64×36 흑백(`SceneThumbnail` — **앱과 실험 도구가 같은 코드**여야 도구가 잰 임계값이 맞는다)의 연속 프레임 평균 절대차로 움직임(≥ 12)·잠잠(< 6)을 보고,
  안정된 화면이 직전 안정 화면과 15 이상 다르면 전환이다. 검은(끊긴) 프레임은 빼고 본다. 5초 넘게 안정되지 않으면 전환으로 친다
- **파일만** 쓴다(카메라·HUD 는 안 씀). 움직이는 동안은 추적기에 넣지 않고(박스는 번호 없이 보임) 전환이면 `tracker.Reset()`. 시크·재개 때 감지기도 `Reset()`. 배지는 `Txt_SceneBadge`.
  검은 화면을 포기한 전환의 그 프레임(`SceneStep.BlankFrame` — 검은 그림)은 전환 처리와 로그의 '화면 전환' 행은 그 프레임에 두되 **추적기 · 화면 식별에 넣지 않는다** — 식별은 자리 잡은 첫 검지 않은 화면에서
  (검은 그림을 식별하면 '알 수 없음'이 다음 식별을 1초 미뤘다 — 2026-12-19, 셀프 테스트 ⑭ 10)
- 천천히 하는 줌·팬은 d 가 작아 못 잡는다(test6 1416초 줌아웃 — d 최대 3.4) — 그건 '화면 식별' 절의 자세 지켜보기가 맡는다

## 도메인 지식 — 구역 진입·나감 이벤트 (유고 감지 3단계)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '구역 진입·나감 이벤트'. 요점:
- 발 위치는 **`RoiGeometry.Foot`**(박스 아래 가운데를 프레임 가장자리 화소 가운데까지만 내보낸다) — 구역 이벤트 · 유고 규칙 · 사용자 표시 행이 같이 쓴다. 0~1 로만 자르면 프레임 밖으로 넘친 박스의 발이 1.0 이 되고
  다각형 판정에선 아래 · 오른쪽 끝 위의 점이 어떤 구역에도 안 들어, 화면 끝까지 그린 차로에서도 화면 아래에 걸쳐 멈춘 차를 놓쳤다. 발을 계산하는 곳을 더할 땐 이 함수를 쓴다
- `ZoneEventDetector`: 추적된 박스의 **발 위치**(아래 가운데)로 진입 0.2초 · 나감 0.5초를 확정하고, 안에서 1.5초 넘게 끊기면 '나감 (추적 끝)' — **감지기가 불리지 않은 공백도 같다**
  (검은 끊김·카메라가 움직이는 동안 루프가 건너뛰어도, 다시 보였을 때 마지막으로 본 뒤 1.5초가 지났으면 그 관측을 반영하기 전에 '나감 (추적 끝)' 뒤 새로 센다).
  Reset 직후(0.5초 안) **처음 볼 때 이미 안에 있던** 물체만 '이미 안에 있음'(밖에서 보였다 들어오면 '진입'). 무시 구역은 이벤트가 없다
- 루프는 구역의 **불변 스냅샷**(`_zoneShapes`)만 읽고, 구역을 바꾸면 `_zoneEventsReset` 깃발로 감지기를 비운다. 로그는 영상 아래 접이식 패널 — 목록은 최근 2000행이지만
  헤더 개수와 [CSV 저장](→ `<영상>.events.csv`)은 영상을 연 뒤의 모든 이벤트다(`_eventLog` — CSV 를 목록에서 쓰면 오래 분석했을 때 초반 기록이 빠진다)

## 도메인 지식 — 유고 규칙 (유고 감지 4단계)

자세한 설명은 [docs/incident-detection.md](docs/incident-detection.md) '유고 규칙'. 요점:
- `IncidentDetector`: 차량의 발이 **차로·갓길 구역** 안이고 `Stationary` 가 5초 이어지면 유고 후보다 — 차로면 `차로 정차 (높음)`, 갓길이면 `갓길 정차 (낮음)`(이벤트의 `ZoneKind`.
  2026-12-12 사용자 선택 — 예전엔 규칙이 갓길 구역을 안 봐서 갓길을 제대로 '갓길'로 그리면 갓길에 선 차를 놓쳤다). 발을 품은 차로·갓길 구역 가운데 **넓이가 가장 작은 것**이 이긴다
  (차로 안에 따로 그린 갓길 = 갓길, 갓길까지 덮게 그린 차로 = 차로). 정지선·대기·무시 구역과 정체(같은 차로·갓길 구역에 자신 말고 정지 차량 3대 이상 — 구역마다 따로)는 빼고,
  **이미 선언한 것은 정체로 풀지 않는다**. 정체 제외를 바꾸는 안(끄기 · 세기 시작할 때만 · 가까운 차만 · 출동 차량 단서)은 정답 붙은 실제 영상으로 재 봤다 —
  `experiments/PixelRule/README.md` '정체 제외 규칙'(앱은 그대로 — 바꿀지는 사용자, 다시 꺼내기 전에 그 표를 본다). 판정이 끊긴 것을 본 뒤 1초 안에 돌아오면 이어진 것으로 본다(유예는 끊긴 것을 **처음 본** 때부터 — 못 본 시간으로 유예를 써 버리지 않는다, 셀프 테스트 ⑪ 11). 멈춘 시간은 '차로·갓길 구역 안 정지'가 이어진 동안이라
  나눠 그린 옆 차로(갓길) 구역으로 발이 넘어가도 이어 센다(구역 번호·등급은 멈추기 시작한 구역) — 차로마다 따로 세자는 제안은 경계에 멈춘 차를 놓쳐 받지 않았다(셀프 테스트 ⑪ 8·9)
- **못 본 시간은 정차로 세지 않는다**: 마지막으로 본 뒤 1.5초(`LostMs`) 넘게 지나 다시 보인 차는 — 그사이 감지기가 불렸든(그 차만 안 보임) 안 불렸든(검은 끊김·카메라가 움직이던 구간·VFR 공백) —
  다시 보인 때부터 센다. 추적기는 멈춘 트랙을 10초까지 같은 번호로 잇기 때문에 감지기 쪽에서 본다(셀프 테스트 ⑩ 11 · ⑪ 10).
  **이미 선언한 후보만 5초까지 기다린다**(`DeclaredLostMs` — 2026-12-13 사용자 선택): 그 안에 같은 번호로 돌아오면 끝 행·다시 선언 없이 잇고(깜빡이는 사고 차량), 안 돌아오면 5초 뒤 마지막으로 본 때로 '추적 끝'
  (그동안 헤더 후보 수에 남는다). 10초는 정답 붙은 영상에서 이어 주는 것 없이 끝 행만 늦췄다(`experiments/PixelRule/README.md` '선언된 후보의 긴 끊김' · 셀프 테스트 ⑪ 13)
- 끝(움직임·차로 이탈 1초 · 추적 끝 · 화면 전환 · 시크 · 구역 변경)에는 꼭 끝 행을 남긴다 — **끝내는 프레임에 차가 움직이고 있을 때만** 초록 `유고 해소 (다시 움직임)`, 그 밖은 결말을 모르는 채
  관찰이 끊긴 것이라 호박색 `관찰 끊김 (사유) — 확인 필요`(사용자 선택. CSV event 는 둘 다 `incident_end`, 사유는 note).
  멈춘 채 발만 구역을 벗어난 차(경계에 선 차의 박스 떨림 · 조금 옮겨 구역 밖에 다시 선 차)도 호박색 `관찰 끊김 (구역 벗어남)` 이다 — 서 있는 차를 '해소'로 되돌리지 말 것(2026-12-13 사용자 선택 · 셀프 테스트 ⑪ 14).
  선언된 박스는 `Det.Incident` 로 빨갛게(라벨 `TRUCK #6 유고 후보` — 검출 점수는 안 붙인다: 유고 확률로 읽혔다), 로그 헤더에 `⚠ 유고 후보 N`, 후보 행은 옅은 빨강 바탕.
  갓길 정차는 같은 길에 **호박색으로 한 단계 낮게**(시안 '갓길 정차 알림' 안 2 — `Det.ShoulderStop` · `Box.ShoulderStop` · 라벨 `TRUCK #12 갓길 정차` · 헤더에 따로 `갓길 정차 N`(`Txt_EventShoulder`) · 행 `ShoulderRowBrush`).
  헤더 표시는 로그가 아니라 보이는 프레임의 판정 상태다 — 이벤트 [비우기]는 로그만 비우고 헤더는 두며, 소스를 내릴 때만 0 으로
- **선언된 후보의 박스는 검출이 0.3초까지 빠져도 그려 둔다**(`AnalysisPipeline.AddHeldBoxes` → `Det.Held` — 2026-12-18 사용자 선택: 선언된 후보만 · 0.3초 · 모양은 같게.
  멈춘 차의 신뢰도가 한두 프레임 문턱 아래로 떨어져 후보 박스가 깜빡였다). **화면 표시만이다** — 감지기·VLM 그림(`Tracked`)엔 넣지 않는다. 다른 박스로 넓히거나 시간을 늘리는 건 사용자 결정.
  '같게 보인다'(`Det.LooksSameAs`)는 모양이 같아도 `Held` 를 견준다 — 레이어가 든 목록을 `ClearIncidents` 가 뒤에서 읽는다
- **후보 장면 다시 보기**(`MainWindow.Replay.cs`): 후보 행의 [다시 보기]·두 번 누르기·Enter → 멈추기 시작 2초 전부터 선언 2초 뒤까지 재생하고 멈춘다.
  구간 끝이 파일 끝과 겹치면(끝 프레임은 영상 길이보다 앞이라 구간 끝에 못 닿는다) 재생해 닿은 파일 끝을 다시 보기 끝으로 친다 — 판정 줄 · `다시 보기 끝 — 영상 끝 00:30.5 에서 멈춤 (재생하면 처음부터)`
  (2026-12-18 사용자 선택. 끝으로 옮겨 닿은 것은 그만둔 것 — 루프 EOF 가지의 `replayAtEnd`).
  **다시 보는 동안의 이벤트는 로그에 쌓지 않는다**(시크하면 추적기가 새 번호를 붙여 같은 후보가 또 선언된다) — 구간은 시크 요청에 실어 루프로 넘기고(`SeekRequest.Replay` → `replayArm`),
  루프는 그 프레임들을 분석 단계에 '조용한 프레임'으로 넘기고(`AnalysisInput.Quiet`), 분석 단계는 그동안 쌓인 감지 상태를 비울 때 나오는 끝 행도 버린다. 끝난 뒤 이어 재생하면 그 상태를 조용히 비우고 새로 센다 — 그 자리에 계속 선 차는 한 번 더 기록된다.
  [다시 보기]의 것이 아닌 시크는 루프가 아직 안 꺼낸 구간을 걷는다(`SeekToMs` 의 `replay` — 구간을 주는 건 `StartReplay` 뿐. 안 걷으면 구간이 새 시크에 실려 가 옮긴 자리에서 '다시 보기 끝'으로 멈춘다).
  루프가 이미 꺼낸 구간을 보이지 못하고 버리면(grab 시크를 따라가는 사이 옮김 · 옮긴 곳에 프레임이 없음) 루프가 알린다(`DropReplayArmAsync` → `OnReplayCancelled` — 구간을 버리는 자리를 더할 땐 여기로).
  루프가 보내는 그만둔 알림은 모두 새 [다시 보기]가 구간을 실었으면(`ReplayQueued`) 두고 그것을 시작한다(다섯째 리뷰 MH2 — 안 보면 그 틈에 누른 새 다시 보기의 알림 · 판정 줄 대상을 지운다, `Test-FileDetectFault` 9d · 9e).
  구간 끝에서 멈추는 순간 온 새 시크(다른 후보의 [다시 보기] · 슬라이더)는 끝 알림이 이기지 않는다 — 루프는 시크가 기다리면 구간 끝으로 치지 않고, 그 사이에 온 것은 `OnReplayEnded` 가 보고 루프를 잇는다(넷째 리뷰 30번 · `Test-FileDetectFault` 9c)
- **검수**(`MainWindow.Review.cs` · `ReviewLabels.cs`): 후보마다 정상 · 돌발(문제 차량 · 출동 차량) · 판단 보류를 고르고 멈춘 화면에서 놓친 사고 차를 찍는다 — **판정은 바꾸지 않고 기록만 한다**(`IncidentDetector` 는 검수를 모른다).
  영상 옆 `<영상>.label.json`(`PixelRule/track_tokens.py --label` 이 읽는 꼴 — 정상은 role `normal`, 기본 `"unmarked": "unknown"` 을 [검수 끝]이 뺀다 — 키가 없어도 표시 없이 `incident: true` 만 든 파일은 검수 끝으로 열지 않는다: `track_tokens` 도 나머지를 모름으로 읽는다)에 고를 때마다 저장하고 손으로 쓴 표시·모르는 키는 그대로 둔다. 꼴을 바꾸면 `track_tokens.py` 도 같이.
  손으로 쓴 `incident: true`(영상 단위 정답)는 `incident_by_hand` 키로 따로 남긴다(`incident` 값만으론 다시 열었을 때 손으로 쓴 것인지 표시에서 계산한 것인지 알 수 없다 — 짐작으로 되돌리지 말 것).
  **어느 후보가 어느 검수를 받는지는 `ReviewLinks`(`ReviewLabels.cs`) 한곳이 정하고 기억한다** — 화면의 행과 따로라 [비우기]로 행이 사라져도 남는다(행만 보고 고르던 길로 되돌리지 말 것 — [비우기] · 시크 뒤 옆 차가 그 검수를 가져갔다. 2026-12-24 코드 리뷰 3번).
  차례: ① 번호로 아는 그 차(이미 받았거나 멈춘 구간에 그 자리에 서 있었고 그 뒤 떠나지 않은 번호 — 다시 보고 고른 뒤 이어 재생하면 5초를 새로 세어 멈춘 구간이 안 겹친다, 코드 리뷰 2번)
  ② 자리 · 멈춘 구간이 2초 여유로 겹치는 것(`ReviewStore.PickFor` · `SameCandidate` — **그 2초를 늘려 ①을 대신하지 말 것**, 옆 차까지 든다) ③ 새 검수.
  나란히 선 두 차(박스 IoU 0.5 를 넘는다)가 나눠 쓰지 않게 ②에선 **같은 추적 구간**(추적기를 비운 뒤 — `Tracker.SessionFirstId` 이상)의 다른 번호가 받은 검수(`HeldByOtherTracks` — 일곱째 리뷰 47번) ·
  그 자리에 더 오래 서 있던 다른 번호의 검수 · 그 프레임의 다른 차에 더 겹치는 검수를 뺀다.
  뷰 번호(후보 이벤트의 `View` · 파일의 `view`)를 둘 다 알고 다르면 같은 후보가 아니다. 읽지 못했던 파일을 다시 읽어 이을 때도 같은 규칙이다(`ReviewLinks.Reread` — [비우기]로 행이 사라진 후보도 함께 보고, 같은 새 검수를 나눠 쓰던 후보도 다른 차면 저마다 받는다).
  숫자 키는 키 반복(`IsRepeat`)을 받지 않는다(누른 채 둔 0 이 방금 이은 검수를 지웠다 — 48번).
  [검수 끝]은 누른 뜻을 다시 읽기 전에 정한다(다시 읽은 값을 뒤집으면 검수 끝 파일이 지워졌다 — 넷째 리뷰 27 · 28 · 29번).
  지우기(0)도 누를 때 보이던 검수로 정한다 — '검수 전'으로 보이던 행이 다시 읽어 지난 검수를 이었으면 지우지 않고 알린다(여섯째 리뷰 37번). 앱이 모르는 역할을 단 표시는 손으로 쓴 표시처럼 글자 그대로 둔다(`ReviewStore.AppRole` — 46번).
  저장된 사용자 표시는 이어 재생이 지나간 프레임과 옮겨 온 그 프레임의 것만 행으로 되살린다(`ManualMarksDue` — 옮겨 왔는지는 루프의 실제 시크로 안다, 프레임 간격으로 짐작하지 말 것).
  열지 못한 검수 파일(잠김)은 그대로 두고 고르기 직전에 다시 읽는다(`RetryUnreadReview` — 위 '관심 구역'의 `RecordFile`)
  저장이 실패하면 고른 것은 화면에만 남는다 — 칩 `⚠` · [검수] `저장 실패` 로 저장된 것과 구별하고 다음에 고를 때 · [다시 저장] · 영상을 내리기 전 · 창을 닫기 전에 다시 쓴다(`_reviewSaveError` — 상태바 한 줄만으로 되돌리지 말 것).
  내리기 · 닫기 전에 다시 써도 실패하면(구역도) **묻는 창**을 띄운다 — [다시 저장] · [저장하지 않고 …] · [취소](`ConfirmLeaveUnsaved` → `UnsavedDialog`, 2026-12-13 시안 안 1 사용자 선택).
  소스를 내리는 길(파일 열기 · 카메라 · 화면 HUD · 정지 · 창 닫기 `OnClosing`)은 모두 내리기 전에 `ConfirmLeaveUnsaved` 를 부른다 — **길을 더할 땐 여기도**.
  묻고 난 뒤 내리는 동안(`_leavingSource` — `TearDownSourceAsync` · `OnClosed`)엔 검수 · 구역 · 놓친 사고 표시를 고치지 못하게 막는다(그때 고친 것의 저장 실패는 물을 곳이 없다 — 여섯째 리뷰 39번. 고치는 입력을 더할 땐 이 깃발도 본다)
- 멈춘 채 구역을 고치면 재개를 기다리지 않고 그 자리에서 끝낸다(루프의 일시정지 대기 두 곳이 `_zoneEventsReset` 을 꺼내 `EndIncidentsOffFrameAsync` — 감지기는 여전히 루프만 만진다).
  끝으로 시크해 프레임이 없을 때도 같은 길 — 대기 루프·EOF 가지를 고칠 땐 이 둘을 빠뜨리지 말 것

## 도메인 지식 — 화면 식별 (뷰 식별, 유고 감지 2b)

자세한 설명·실측은 [docs/incident-detection.md](docs/incident-detection.md) '화면 식별' · '자세 지켜보기' — 이 영역(`ViewIdentity.cs` · `ViewSession.cs` · `CameraPoseWatch.cs`)을 고치기 전에 읽는다. 요점:
- `ViewMatcher`: ORB 800 + RANSAC 호모그래피 — 같은 뷰 = 인라이어 ≥ 30 · 칸 ≥ 4 · 이동 ≤ 6% · 배율 0.9~1.12. 애매하면 알 수 없음(새 뷰로 쪼개지 않음), 처음 보는 안정 화면은 새 뷰 V1… 로 등록한다.
  구역은 어긋남을 보정하지 않는다(호모그래피로 옮기지 않음)
- 애매함(인라이어 15~29)은 **뷰마다** 본다(`RuledOutByOthers`) — '가장 많이 맞은 것 하나'로도(같은 자리를 새 뷰로 쪼갠다 — 셀프 테스트 29), '뷰마다 따로만'으로도(처음 보는 자세가 알 수 없음에 묶인다 — 셀프 테스트 8·30) 되돌리지 말 것
- 영상을 열 때·시크 뒤·전환이 안정된 뒤에만 식별한다. 첫 호출이 느려 **앱을 켤 때 `ViewMatcher.WarmUp`** 을 돌린다(빼면 세션 첫 재생이 0.8배속 안팎). 구역 파일은 구역을 편집할 때만 저장한다.
  뷰로 돌아올 때마다 번호·유고 5초를 새로 센다(방문 사이 이어 붙이기는 미구현)
- **자세 지켜보기**(`CameraPoseWatch.cs`): 뷰를 알아본 뒤 1초마다 자세를 보고, 천천히 하는 줌·팬이 허용 범위를 벗어나면 화면 전환처럼 처리한다.
  **움직이는 증거**(장면이 화면에 퍼진 채 같이 옮겨짐 — 8×6 칸에 퍼졌을 때만 믿는다: 차·사람의 움직임도 '믿을 만한 움직임'으로 재진다)가 있는 동안만 추적기에 넣지 않는다 —
  맞춤이 무너지기만 한 건(연기·큰 차) 증거가 아니다. 멈춘 뒤 판정은 **직접 잰 자세를 먼저** 쓴다(이어 붙이기만 하면 어긋남이 쌓인다)
- **화면 고정 글자**(덧씌운 지사·방향·카메라 이름)는 카메라가 움직여도 제자리라 맞춤을 '같은 자리'로 끌어간다. 식별은 배운 글자 자리(`OverlayMask`)를 **특징점 뽑을 때부터** 빼고(맞출 때만 빼면 장면 짝이 모자랐다),
  자세 지켜보기는 **빼지 않는다**(빼면 헛경보). '장면만으로 이 뷰인가'를 기준 화면에 물을 땐 마스크를 넓혀 뺀다(`ViewRegistry.MatchReferenceStrict` — 식별 `Identify` 는 넓히지 않는다).
  글자 짝을 못 가르면 `Overlay = null`(모름 — 빈 목록 '글자 없음'과 다르다: 떠난 뷰에 묻지 않는다). 겉모습 규칙(흰 글씨 + 검은 테두리)으로 글자를 찾는 방법은 쓰지 않았다
- **검출 뒤의 순서(화면 전환 감지 → 화면 식별 → 추적기 → 구역 이벤트 → 유고 규칙 — 언제 비우고 · 언제 추적기에 안 넣고 · 어느 구역으로 판정하는지)는 `AnalysisPipeline.cs` 한곳**(2026-12-13 재생 루프에서 꺼냄 — WPF 없음).
  재생 루프는 프레임과 깃발(시크 · 구역 변경 · 다시 보기 · 검출 실패)을 넘기고 결과를 화면에 보내기만 한다. TrackerCheck `tracks` 와 셀프 테스트 ⑭ 가 같은 클래스를 쓴다 — 루프나 도구에 이 순서를 다시 적지 말 것
- **언제 식별하고 무엇을 배우고 버리는지는 `ViewSession.cs` 한곳** — 재생 루프와 TrackerCheck 셀프 테스트 ⑬·`posewatch` 가 같은 것을 쓴다. 루프에 식별·지켜보기 순서를 다시 흩어 놓지 말 것

## 도메인 지식 — VLM 설명 (유고 후보에 로컬 VLM 단서·설명)

자세한 설명·실측은 [docs/vlm-annotation.md](docs/vlm-annotation.md)(실험은 `experiments/VlmCheck/README.md`). 꼭 지킬 것:
- **판정은 바꾸지 않는다** — 유고 후보 행 아래 둘째 줄에 단서 칩·한 줄 설명만 붙인다(혼자 멈춘 차가 사고·고장인지 VLM 은 판단하지 못하고 근거를 지어낸다). 기본 꺼짐, 파일 재생만
- 질문·스키마·옵션(`VlmPrompt`)과 그림(`VlmCrop`)은 **실험 4차와 글자·화소까지 같게** 둔다 — 바꾸면 VlmCheck 로 다시 재고 `check_app_parity.py`(TrackerCheck `vlm`)로 둘이 같은지 본다
- 루프는 그림 영역만 복제하고 VLM 을 기다리지 않는다. 일은 행을 넣는 디스패치 **뒤에** 큐에 넣는다(결과가 와도 붙일 행이 없는 일이 없게). 끄기·비우기·소스 전환은 `_vlmEpoch` 를 올려 기다리던 일·진행 중 요청을 버린다(`ForgetVlmWork`) — 루프는 세대를 **켜짐을 보기 전에** 읽어 일에 싣는다(뒤에 읽으면 켜짐을 본 직후 끈 VLM 이 행에 붙었다 — 일곱째 리뷰 52번)
- Ollama 는 사용자가 띄운다 — 앱은 HTTP 로만 부른다(새 NuGet 없음). 끄거나 창을 닫으면 모델을 내린다(GPU 메모리 약 4 GB). CPU 로 돌려도 앱이 GPU 때만큼 또는 더 느려져 GPU 로 돈다
- UI 테스트는 가짜 VLM(`DETECTVIEW_TEST_FAULTS=vlm-fake` 등 — Debug 만)으로 돈다. 행의 UIA 이름(`DisplayName`)은 그대로 두고 VLM 은 ItemStatus·툴팁(HelpText)으로 낸다
- **VLM 을 올릴 GPU**(사용자 결정 — docs/vlm-annotation.md '올릴 GPU'): NVIDIA 어댑터가 둘 이상이면 앱과 다른 장의 순번을 요청 옵션 `main_gpu` 로 보낸다(`OllamaVlmClient.MainGpuFor` — DXGI 의 NVIDIA 순서 = Ollama 순서로 본다.
  앱과 같은 GPU 0 에 올리면 앱이 −30%, 다른 장이면 ±0). 앱이 그 어댑터(`GpuAdapters.Best`)에서 돈다는 데 기댄다 — 추론 장치를 LUID 로 맞추는 까닭(1번). **모든 요청에 같은 값**(순번이 바뀌면 Ollama 가 모델을 다시 올린다), Ollama 가 500 이면 순번을 버리고 다시 부른다. NVIDIA 가 하나면 보내지 않아 요청이 실험과 같다
- **이미 재 보고 접은 제안 — 다시 꺼내기 전에 그 문서를 본다**: 질문에 추적기의 '멈춤' 사실 넣기(쏠림만 생긴다) · '움직임을 쓰지 말라'는 지시(모델이 따르지 않는다) · `num_ctx` 줄이기 ·
  모델 바꾸기(16 GB 에 들어가는 후보 여섯) · 시간순 그림(앞뒤 세 칸). Qwen4-35B-A3B 는 처음으로 4B 보다 나았지만 새 장면에선 이점이 반쯤만 남았고 GPU 두 장에 21 GiB 다 → **앱은 4B 그대로**(바꿀지는 사용자)

## 도메인 지식 — 검출 모델을 고른 경과 (RF-DETR 검토)

RF-DETR 는 넣지 않았고 YOLO26m 을 골랐다(사용자 결정). 수치·경과는 [docs/rf-detr.md](docs/rf-detr.md)와 `experiments/RfDetrBench/README.md` — **모델을 바꾸거나 AP 를 견주기 전에 읽는다**.
- 학습·평가 데이터는 WSL 의 백업본을 쓴다(원본은 라벨링 도구의 'WSL 학습' 버튼이 덮어쓴다) — 경로와 어느 PC 에 있는지는 `CLAUDE.local.md`

## 도메인 지식 — 추론 장치: NPU · TensorRT (왼쪽 패널 "추론 장치"에서 GPU / TensorRT / NPU 선택)

자세한 설명·실측은 [docs/npu.md](docs/npu.md) — 이 영역을 고치기 전에 읽는다. 꼭 지킬 것:
- 모델은 늘 GPU(DirectML)로 먼저 연다(제목 `(DirectML)`). 그 뒤 확인에서 **TensorRT 를 쓸 수 있으면 TensorRT 로 바꾼다**(사용자 결정 — `InitInferenceDeviceAsync`):
  1280×736 모델은 DirectML 로 한 장 약 20 ms 라 60fps 영상이 0.4~0.56배속, TensorRT(FP16 짝 약 6 ms)면 0.7~1.0배속이다(30fps 는 둘 다 1배속).
  명령줄 `--gpu` 면 DirectML 에 머물고 `--npu` 면 NPU 로. **UI 테스트는 `--gpu` 로 띄운다**(`Start-DetectView` 기본 — 지난 기록과 같은 장치로 견주려고. 기본 장치는 `Test-NpuSwitch`·`Test-VfrPlayback` 이 `-Device Default` 로 본다).
  확인하는 동안 TensorRT·NPU 항목은 막혀 있다(고를 수 있는 건 지금 장치인 GPU 뿐). `--npu` 인데 확인에서 못 쓴다고 나오면 준비하지 않고 GPU 에 머물며 실패로 알린다
- 가속 장치는 **짝 모델**이 있고 지금 `best.onnx` 의 짝일 때만 쓴다 — NPU 는 `<이름>.npu.onnx`(`tools\Make-NpuModel.ps1` — A16W8·가중치 채널별 QDQ, 메타데이터 `npu_quant`·`npu_source_md5`),
  TensorRT 는 `<이름>.fp16.onnx`(`tools\Make-Fp16Model.ps1` — FP16, 입출력 FP32, 메타데이터 `fp16_source_md5`). 두 도구는 결과가 원본과 같은 파일이면 멈추고 임시 파일에 다 쓴 뒤 옮긴다.
  짝 확인은 켤 때 한 번 하고 고를 땐 그 결과를 쓴다 — **두 파일의 크기·수정 시각(`PairStamp`)이 바뀌었으면 다시 확인한다**(옛 확인으로 바뀐 짝을 쓰면 캐시 키가 어긋난다 — `Test-NpuSwitch` 3b).
  **FP32 를 NPU 에 넣지 말 것**(EP 의 BF16 변환이 실패하고 1.5시간 뒤 프로세스가 끝난다). **FP16 짝은 DirectML 로 못 연다**(그래프 융합 실패 — `best.onnx` 자리에 두면 앱이 안 뜬다)
- 장치 전환은 `MainWindow.Npu.cs` 의 상태 기계 하나(`_onDevice`·`_wantDevice`·`_prepDevice`). 확인 · EP 준비 · 컴파일·엔진 만들기는 모두 스레드 풀에서(UI 스레드에서 EP 카탈로그를 조회하면 창이 수 초 멈춘다),
  진행은 상태바 `Txt_Device`. **준비는 한 번에 하나** — 진행 중 같은 장치를 다시 고르면 기다리고, 다른 가속 장치를 고르면 '… 준비 대기'를 띄웠다가 앞 준비가 끝난 뒤 시작한다.
  실패한 준비의 catch 는 고른 장치가 아직 그 장치일 때만 의향을 되돌린다(`_wantDevice == target` — 무조건 되돌리면 그사이 고른 장치가 덮인다).
  EP 는 장치마다 `EnsureReadyAsync`(카탈로그 전체 `EnsureAndRegisterCertifiedAsync` 는 8분 걸렸다)
- 캐시 키 = 짝 모델 MD5 `_` EP 패키지 버전 `_` ONNX Runtime 파일 버전(`CacheKeyFor`) — VitisAI 기본 키는 다른 모델에도 옛 컴파일 결과를 재사용했다(틀린 결과·크래시).
  NPU 는 `%LOCALAPPDATA%\DetectView\npu_cache`(VitisAI `cache_key`), TensorRT 는 `…\trt_cache\<키>`(`nv_runtime_cache_path` — 엔진마다 파일 하나 약 7 MB). Claude 도구로 띄우면 패키지 폴더로 돌려질 수 있다
- TensorRT(데스크탑 · 1280×736): FP16 짝 `session.Run` **6.1 ms**(DirectML 20.6 · TensorRT FP32 12.9), 검출은 DirectML 대비 99.8% / 99.8% 같다.
  대가는 추론 동안 그 스레드가 GPU 를 기다리며 돈다(CPU 코어 하나) · 첫 엔진 만들기(켜서 TensorRT 로 바뀌기까지 9.1초, 캐시 뒤 5.3~5.4초) · NVIDIA RTX(Ampere 이후)에서만 EP 가 나온다
- `_yolo` 교체는 `SwapYolo`(락 안에서 바꾸고 옛 것은 백그라운드 해제 — 그 해제도 `_yoloLock` 안에서: 해제와 겹친 TensorRT 추론이 실패했다, 아래 동시성 규칙). **이 모델은 NPU 로 원본 속도를 못 낸다** — 노트북에서 GPU 29.5 vs NPU 76.5 ms(앱 재생 처리 약 12 FPS — 30fps 영상도 약 0.4배속,
  검출 일치 90.7% / 97.7%). NPU 의 이점은 GPU 를 비워 두는 것과 전력

## 화면 디자인 (시안 B '관제 콘솔' · 색 조합 B2 '스틸 블루')

자세한 설명은 [docs/ui-design.md](docs/ui-design.md). 꼭 지킬 것:
- 모양은 **`App.xaml` 한 곳**(색·글꼴·스타일·박스 `Box.*`) — 코드는 색을 직접 쓰지 않고 키로 찾는다. **키 이름을 바꾸면 코드도 같이**
- 박스·라벨·클래스별 개수 범례는 모두 `BoxLayer`(앱 안 영상 `FrameBoxes`와 HUD 오버레이 공용). 범례 글자는 검출 수 칸의 UIA `ItemStatus`, 추적 번호는 `ItemType` 으로 나간다
- 테스트가 기대는 것(바꾸면 테스트도): x:Name 들, 버튼 `Content` 문자열(아이콘은 `Ui.Glyph`), 문자열 툴팁(UIA HelpText), 콤보 항목 `GPU`/`TensorRT`/`NPU`, 슬라이더 템플릿의 `PART_Track`, 오버레이 창 제목 `DetectView Overlay`
- 자주 바뀌는 표시는 `StatusBarPanel`(HUD 캡처 무시 영역) 안에만 두고, 그 밖엔 계속 도는 애니메이션을 두지 않는다
- `BoxLayer`·`RoiLayer` 는 크기가 바뀌면 WPF 가 `OnRender` 를 다시 불러 영상 자리에 다시 맞춘다 — `OnRenderSizeChanged` 에서 `InvalidateVisual` 을 더하지 말 것(실측으로 확인 — '안 그려진다'는 리뷰 지적은 틀렸다)

## 동시성 규칙

- `_captureLock`(VideoCapture), `_yoloLock`(추론 직렬화 — 재생 루프 vs SAHI), `_lastFrameLock`. `System.Threading.Lock`(.NET 9+) 사용 — `object` 락 아님
- `_yoloLock` 안에서만: 레터박스 버퍼(`_letterbox` — 다시 쓴다)와 YoloDotNet 의 결과 리스트(`RunObjectDetection` 이 돌려주는 리스트는 모듈 것이라 다음 호출이 비우고 다시 채운다).
  `YoloLetterbox.Detect` 가 락 안에서 결과를 옮긴다
- `_yolo` 해제(`OnClosed`)도 **`_yoloLock` 안에서** 한다(SAHI 는 `Task.Run` 에서 돌고 `StopPlaybackAsync` 가 기다려 주지 않는다 — 분석 중에 창을 닫으면 추론 도중 세션이 해제될 수 있다)
- **`lock` 블록 안에서 `await` 금지.** 결과를 플래그(`ended`, `captureGone`)로 받아 락 밖에서 처리한다
- UI ↔ 루프 간 값 전달은 `Interlocked`/`volatile` + 불변 객체(`PixelRect` 등) 참조 교체로 한다.
  여러 값을 한 번에 넘길 땐 **불변 기록 하나로 묶어 `volatile` 참조 한 번으로** 넘긴다 — HUD 의 `_hudLatest`(`HudResult` — 박스 · 캡처 크기 · FPS)가 그 예
  (예전엔 크기를 따로 쓰고 박스를 마지막에 쓰는 순서에 기댔다 — 어긋나면 UI 가 새 박스를 옛 캡처 크기로 스케일한다)
- 버튼 상태 복원은 **`ApplyModeToUi()` 한 곳**으로 한다(멱등 — 재생 버튼 글자는 `_isPlaying` 을 따른다). `IsEnabled` 를 직접 켜면 await 중 모드가 바뀐 경우(예: SAHI 중 HUD 시작) 어긋난다.
  오래 걸리는 작업 중 막을 컨트롤은 상태 깃발을 두고 `ApplyModeToUi` 가 보게 한다(SAHI 의 `_sahiBusy`). await 뒤 결과를 쓰기 전엔 `_loadGeneration` 이 그대로인지 확인한다(모드 전환마다 증가)
- 소스 전환(파일 열기·카메라 시작·HUD 시작·정지)은 **`_switchingMode` 로 하나씩만** 한다(정리를 await 하는 사이 다른 버튼을 누르면 두 핸들러가 `_cts`·`_playbackTask` 를 서로 덮어써 재생 루프가 둘 돈다).
  창 닫기(`OnClosed`)는 `_switchingMode` 를 거치지 않으니 버튼은 `await TearDownSourceAsync()` 뒤 **`_closing` 을 보고 그만둔다**(창 정리와 같이 깨어나 닫히는 창에 새 소스를 세우지 않게 — 버튼을 더할 땐 여기도).
  await 뒤에 새 일을 시작하는 곳도 같다 — 장치 전환(`SwitchToAsync` 첫머리) · VLM 켜기(확인 뒤) · HUD 시작 실패의 오류 창(다섯째 리뷰 M4 — `OnClosed` 가 재생 루프를 기다리는 동안엔 `_inferenceClosed` · VLM 취소가 아직 서지 않는다)
- 이전 소스 정리는 **`TearDownSourceAsync()` 한 곳**(재생 정지 + 캡처 해제 + HUD 오버레이 닫기). 열기에 실패하면 `ResetToIdle(문구)` 로 `_mode = None` 까지 되돌린다(옛 모드가 남으면 버튼이 열리지 않은 소스 기준으로 켜진다).
  HUD 도 같다: `StartHud` 가 모드·오버레이를 먼저 세우고 캡처는 루프 스레드에서 만든다(GDI DC 규약). 루프가 첫 캡처 생성 결과를 `TaskCompletionSource` 로 알리고, `Btn_Screen_Click` 은 `_switchingMode` 를 쥔 채
  루프 작업과 함께(`WhenAny`) 기다린다 — 루프가 알리지 않고 끝나거나 시작 전에 취소돼도 멈추지 않는다. 실패면 `TearDownSourceAsync` → `ResetToIdle("화면 캡처 시작 실패")` → 오류 창(메인 창이 주인).
  기다리는 사이 창이 닫혔으면(루프 토큰 취소) 아무것도 띄우지 않는다
- `OnClosed` 는 `TearDownSourceAsync` 를 부르지 않고 같은 세 단계를 직접 부른다 — **정리 단계를 더할 땐 둘 다 고칠 것**.
  앱 종료는 **`OnClosed` 의 finally 가 건다**(`OnClosing` 이 `ShutdownMode` 를 `OnExplicitShutdown` 으로) — 기본값으로 되돌리면 WPF 가 종료를 먼저 걸어 재생 중에 닫을 때
  `await StopPlaybackAsync()` 뒤 정리(VLM 모델 내리기 · 세션 해제)가 하나도 돌지 않는다(`Test-FileDetectFault` 7 — 결함 `close-log` 의 종료 코드 77)
  뷰 등록부(`ViewRegistry` — OpenCV 기술자·매처)는 소스를 내릴 때 `DisposeViewRegistry` 로 놓는다(`ClearRoi` · `OnClosed` — 루프가 끝난 뒤에만, 돌고 있으면 종료자에 맡긴다)
- 길이 분석(`ScanFrames`)·SAHI 타일 루프는 `_loadGeneration` 이 바뀌면 중간에 멈춘다
- 버리는 추론 세션(전환 실패·취소 때 만든 것)도 `SwapYolo` 처럼 백그라운드에서 해제한다(세션 해제 0.5초쯤 UI 가 멈칫한다).
  새 세션은 `_yolo` · `SwapYolo` 로 넘기기 전까지 만든 쪽 책임이다 — 세션은 `NewYolo` 로 만들고 넘기기 전 단계(제목 만들기 등)는 `DisposeIfThrows` 로 감싼다(던지면 놓는다).
  세션 해제는 모두 **`DisposeYoloAside` — 백그라운드에서 `_yoloLock` 을 쥐고** 한다. 락 없이 해제하면 그동안 새 세션의 TensorRT 추론이
  'execution context enqueue failed' 로 실패했다(정밀 분석 중 장치를 바꾸면 '정밀 분석 실패' — `Test-NpuSwitch` 4b). 그 대신 UI 스레드에선 `_yoloLock` 을 잡지 않는다(해제 0.5초 동안 멈춘다 — `SwapYolo` 한 번은 예외)

## 컨벤션

- **주석 · UI 문자열 · 사용자 응답 모두 한국어.** 주석은 "무엇"이 아니라 "왜 이렇게 했는지"(특히 위 함정들)를 남긴다
- 카메라 인덱스는 DirectShow 열거 순서와 일치시킨다(`DsDevice.GetDevicesOfCat` + `VideoCaptureAPIs.DSHOW`). OpenCV 인덱스만 믿으면 항상 0번 카메라만 열린다
- OpenCvSharp: `new Mat(rows, cols, type, IntPtr, step)` 은 폐기됨 → `Mat.FromPixelData(...)`. 열거형 이름은 `VideoCaptureAPIs`(`VideoCaptureApis` 아님)
- WPF 프로젝트의 암시적 using 에는 `System.IO` 가 없다 → `System.IO.Path` 처럼 전체 이름으로
- `Vortice.DXGI` 와 `Vortice.Direct3D11` 을 함께 쓰면 `MapFlags` 등이 모호하다 → 전체 이름으로
- WPF 의 `Track`(`System.Windows.Controls.Primitives`)은 추적기의 `Track`(`Tracker.cs`, 같은 네임스페이스 `DetectView`)과 이름이 겹쳐 추적기 쪽이 먼저 잡힌다 → 전체 이름으로
- C# 14(.NET 10)에선 배열의 `.Reverse()` 가 LINQ 가 아니라 제자리 `MemoryExtensions.Reverse(Span)` 로 잡힌다(반환값 없음 — 문장으로 쓰면 원본을 뒤집는다) → 새 순서가 필요하면 `Enumerable.Reverse(arr)`

## 테스트

`tests/ui/` — 실제 앱을 띄워 UI Automation 으로 조작하는 회귀 테스트. 단위 테스트는 없다(추적기·구역·유고·뷰 식별 로직, 그것들을 잇는 분석 단계, 파일 읽기·시크, 검수 기록 · 기록 파일 지키기는 `experiments/TrackerCheck selftest`).
테스트 파일마다 무엇을 보는지 · 최근 통과 기록 · 함정 · 테스트가 확인하지 않는 것은 [docs/testing.md](docs/testing.md) — 테스트를 고치거나 결과를 견줄 땐 거기를 본다.

```bash
pwsh tests/ui/Run-All.ps1
```

- 기본 대상은 `bin\Debug` 아래 **가장 최근에 빌드된** `DetectView.exe`(먼저 `dotnet build`). `-ExeDir publish` 로 배포본도 본다(상대 경로는 저장소 루트 기준).
  필요: GPU(DirectML), `publish\test1·4·5.mp4`(gitignore — worktree 에선 `publish` 연결을 둔다, '빌드 · 배포'), 있으면 `test6.mp4`(`Test-CameraPose`). 실행 중 창이 떴다 닫히고 바탕화면을 캡처한다
- **기본 영상이 없으면 그 테스트(또는 그 단계)는 실패가 아니라 [INFO] 로 건너뛰고 `Run-All` 이 끝에 '테스트 영상이 없어 건너뛴 곳' 으로 모은다**(영상은 공개 저장소에 없다 — 영상별 목록은 README '테스트').
  데스크탑(개발 PC)엔 영상이 다 있으니 **그 목록이 나오면 영상이 빠진 것** — 통과 수를 지난 기록과 견주기 전에 본다. `-Video` 로 직접 준 영상이 없으면 실패다(`Common.ps1` `Confirm-TestVideos` · `Add-VideoSkip`)
- **테스트 영상이 없다고 사용자의 녹화·영상 등 개인 파일을 찾아 대신 쓰지 않는다**(UI 테스트 · NpuBench 등 실험도) — 건너뛰거나, 어떤 파일을 왜 쓸지 **먼저 묻는다**.
  사용자가 경로를 직접 준 파일은 그 일에만 쓰고, 개인 영상의 내용은 저장소·공개 문서에 넣지 않는다
- NPU 전환 검사는 AMD NPU 와 exe 옆 짝 모델이 있을 때만 돈다(데스크탑에선 [INFO] 로 건너뛴다). **1280×736 모델에선 NPU PC 에서 NPU 배속 검사 셋이 실패한다**(NPU 가 원본 속도를 못 내서 — 앱 잘못이 아니다, docs/testing.md 'Test-NpuSwitch')
- **영상은 `New-TestVideo` 로 연다**(`Common.ps1` — 임시 폴더에 하드 링크, finally 에서 `Remove-TestVideos`). 앱이 영상 옆에 구역 파일·CSV 를 쓰고 테스트도 그 자리에 쓰고 지우므로
  원본 영상을 곧바로 열면 사용자의 구역 파일·복구본을 지울 수 있다. 새 테스트도 원본 경로를 앱에 넘기지 말 것
- 요소는 **`x:Name`(UIA AutomationId)** 으로 찾고 [파일 열기]만 버튼 글자로 찾는다. 버튼 아이콘은 `Ui.Glyph` 로 그린다 — `Content` 를 문자열이 아닌 것으로 바꾸면 UIA 이름이 비어 버튼을 못 찾는다.
  툴팁도 문자열로(UIA HelpText). 상태 문구·버튼 글자·툴팁 문구·창 제목 형식도 검사 대상이다 — **이름·문구를 바꾸면 테스트도 같이 고칠 것**
- 파일: `Test-FilePlayback`(재생·시크·SAHI·EOF·범례·번호) · `Test-Tracking` · `Test-Roi`(실제 마우스로 구역 편집) · `Test-SceneChange` · `Test-ZoneEvents` · `Test-Incident`(유고 후보·끝 행·다시 보기) · `Test-ShoulderStop`(갓길 정차) ·
  `Test-VlmAnnotation`(가짜 VLM) · `Test-ViewIdentity` · `Test-CameraPose`(test6 줌아웃) · `Test-VfrPlayback` · `Test-FileDetectFault`(Debug 만) · `Test-ScreenHud` · `Test-NpuSwitch`
- `Measure-Fps.ps1 -ExeDir <폴더> [-Device Default]` 는 테스트가 아니라 A/B 계측이다 — 실행 묶음끼리 수 FPS 흔들리니 기준선을 앞뒤로 두 번 잰다
- 종료 코드 = 실패 건수(`Run-All` 은 0/1). 스크립트는 UTF-8 **BOM** 으로 저장한다(Windows PowerShell 5.1 이 한국어를 깨뜨리지 않게 — `Run-All` 이 첫머리에서 검사하고 `.editorconfig` 가 편집기에 알린다).
  파일 열기 대화상자 자동화 요령은 `Common.ps1` 머리말
- UIA 루트는 **`Start-DetectView` 가 돌려준 프로세스의 `.Root`** 를 쓴다(`Wait-AppRoot` 가 WPF 트리가 붙을 때까지 기다려 확인한 루트). `$AE::FromHandle` 로 다시 잡지 말 것 —
  창이 뜬 직후에 잡은 루트는 WPF 요소가 안 보이는 Win32 프록시일 수 있고 그 루트로는 끝까지 못 찾는다.
  꼭 있어야 하는 요소는 `Need`(없으면 이름을 담아 그 자리에서 던진다 — `ById` 는 조용히 `$null`), 예외 줄은 `Format-Error`
- UI 테스트 전에 `nvidia-smi` 로 GPU 0 의 **사용률과 메모리**를 본다 — 다른 프로그램이 메모리만 쥐고 있어도 '재생 속도' · 표본 수 검사가 떨어진다(docs/testing.md '함정' 5)
- 흔들리는 검사 둘: 표본 수 검사(`표본을 충분히 모음`·구간별 `표본 N개` 문턱 — `Test-Incident`·`Test-ViewIdentity`·`Test-SceneChange`·`Test-ShoulderStop`·`Test-CameraPose`)는 그날 PC 의 UIA 응답 속도에 따라 모자랄 수 있다 —
  표본의 값은 맞고 표본만 모자라면 고치기 전 커밋을 임시 worktree 에서 빌드해 같은 테스트로 대조한다. `Test-Roi`·`Test-ViewIdentity` 는 실제 마우스를 써서 실행 중 포인터·포커스가 바뀌면 한 단계가 안 먹을 수 있다(다시 돌리면 통과)
- 마지막 전체 통과: 2026-12-25 데스크탑, 10클래스 1280×736 · 2026-12-24 코드 리뷰의 확인된 12건을 고친 판(`722d630`) — Debug 634 모두 통과(다른 프로그램이 GPU 를 쓰는 사이라 `Run-All` 한 번이 아니라 파일별로 나눠 돌렸다 — docs/testing.md '최근 통과 기록') ·
  `TrackerCheck selftest` 모두 통과(228 — 12-24) · `gpu` 모두 통과(12-19). 배포본 `a1943b8`(12-21 밤) — `Run-All -ExeDir publish` 385 모두 통과(12-22). 그 12건은 아직 배포하지 않았다
- 테스트 영상 내용(유고 감지 기준 사례)은 docs/testing.md 끝 '테스트 영상 내용' — `test4.mp4` 는 방향이 바뀌는 CCTV(0~10.5초 차로에 정차한 덤프트럭 = 양성, 21.2초~ 신호대기 행렬 = 음성),
  `test5.mp4` 는 터널 출구 갓길에 정차한 화물차(양성, 1280×854 60fps — 29.63~29.98초에 스트림이 검게 끊긴다),
  `test6.mp4` 는 26분짜리 터널 입구 차량 화재 처리 현장(1620×1080 60fps — 약 24.6초마다 이음매, 1416초쯤 천천히 줌아웃). 테스트 영상이라 검출기 학습에 쓰지 않는다

## 코드 인덱스 (trail — 예전 이름 graft)

개인 도구다 — 저장소엔 아무것도 들어 있지 않고(색인·기록은 git 이 보지 않는 로컬 폴더), 설치된 PC 에서만 쓴다(있는지는 `CLAUDE.local.md` — 없으면 Grep 으로 찾는다).
파일별 카드 + 호출 그래프에서 `file:line` 을 받아 그 지점만 열면 된다. 쿼리마다 그래프를 새로 읽으므로 코드를 고친 뒤 다시 빌드할 필요는 없다(렉시컬 검색 모드 — LLM 개념 맵은 돌리지 않았다).

- **함정 1 — `old/` 같은 백업 소스를 커밋하면 인덱스가 망가진다.** 무시 규칙을 `git ls-files --exclude-standard` 로만 적용해서, 추적(tracked)되는 파일은 `.gitignore` 와 무관하게 잡힌다
  (백업본의 옛 `InitializeYoloModel` 이 검색 상위에 떠 백업본을 고칠 위험). 백업 폴더를 `git add` 하지 말 것
- **함정 2 — C# 간선은 `?.` 호출과 메서드 그룹을 놓친다.** `_overlay?.ClearBoxes();` · `Dispatcher.InvokeAsync(OnVideoEnded)` 는 `callers` 결과가 0 이라 죽은 코드처럼 보이지만 멀쩡히 쓰인다
  (이 코드베이스는 Dispatcher 람다와 `?.` 가 많다). **이름을 바꾸거나 지우기 전에는 `callers` 가 아니라 `grep "<이름>"` 으로 확인할 것**

## 도구 사용 주의

- 이 환경의 **Bash 도구에 PowerShell cmdlet을 넣으면 "command not found"** 가 난다. PowerShell 도구를 따로 쓸 것
- **`python` 은 PATH 에 없다**(WindowsApps 스텁만 있음). `uv` 로 격리 실행한다: `uv run --no-project --python 3.12 --with <패키지> <스크립트>.py`
  (한 줄 명령은 `uv run --no-project --python 3.12 python -c "..."`). 다른 프로젝트의 가상 환경은 건드리지 않는다
- **Bash 도구는 백슬래시를 줄인다** — 명령을 큰따옴표로 한 번 더 감싸 heredoc 안에서도 백슬래시 둘이 하나가 된다. `publish` 뒤 백슬래시 + `b…` 가 백스페이스(0x08)로 바뀌어 문서에 들어간 적이 있고
  (화면엔 `publishest.onnx` 로 보인다), `'\\n'` 이 줄바꿈으로 풀린 적도 있다. 경로·정규식이 든 글은 Edit/Write 도구나 스크립트 파일로 쓰고(스크립트 안에선 `chr(92)`), 쓴 뒤 `git grep -lP "\x08"` 로 본다
- **Bash 도구의 명령이 약 8천 자를 넘으면 뒤가 잘린 채 실행된다**(heredoc 이 중간에 끊겨 통째로 실패) — 긴 편집은 여러 명령으로 나눈다.
  MSYS `grep` 에 CR 한 글자 패턴을 주면 빈 패턴이 돼 모든 줄이 맞는다 — 줄 끝은 바이트로 센다
- `pwsh -File <스크립트> -<배열 인자> 35,70,120` 은 한 문자열로 넘어가 정수 3570120 으로 읽힐 수 있다 — 목록은 문자열 인자로 받아 스크립트 안에서 나눈다
- **git 저장소다**(브랜치 `main`). 되돌리기 안전망이 있으니 백업 폴더를 따로 쌓지 않는다
- **원격은 `origin` 하나 = 공개 저장소 GitHub `Ch2Su/DetectView`**. 올리는 건 `main` 하나다(경과는 docs/repo-history.md)
  - **옛 개발 기록(2026-09-21~11-02)은 공개하지 않았다**(사용자 결정). 옛 기록의 커밋·태그·브랜치(`claude/*`·`spike/*`)를 `origin` 에 올리거나 `main` 에 merge·cherry-pick 하지 말 것 —
    옛 기록이 있는 PC 의 태그·push 보호 훅은 `CLAUDE.local.md`. 문서·주석에 남은 그 무렵 커밋 해시와 이슈 번호 #1~#11 은 옛 기록의 것이라 공개 저장소에선 찾을 수 없다(가리킬 땐 '옛 이슈 #7' 처럼 구분한다)
  - **rebase·amend·force push 로 올린 기록을 고쳐 쓰지 말 것**
  - 커밋 작성자 이메일은 GitHub noreply 다 — 실제 주소가 작성자인 커밋을 push 하면 GitHub 가 막는다(GH007)
- **남은 버그·개선 거리는 GitHub 이슈로 관리한다**. 고칠 땐 커밋 메시지에 `Fixes #N` 을 넣고(`main` 에 push 되면 그 이슈가 닫힌다) 문서의 해당 서술도 같이 고친다.
  여러 이슈를 한꺼번에 고칠 땐 이슈 묶음마다 worktree 를 따로 두고 고친 뒤 검토를 거쳐 `main` 에 cherry-pick 한다 — UI 테스트는 합친 뒤 한 번에 돌린다

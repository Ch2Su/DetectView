# 파일 구조

파일마다 지금 무엇을 하는지 적는다. 자세한 동작·실측은 묶음 제목이 가리키는 `docs/` 문서에, 경과는 git 기록에 있다. 코드 위치는 코드 인덱스 도구(trail)로 찾는다.

규칙 셋 (CLAUDE.md 에도 있다):
- 남의 코드·파일을 가져오면 `THIRD-PARTY-NOTICES.md` 에 더한다
- `README.md` 는 화면이 크게 바뀌면 같이 고친다
- 코드 인덱스 도구의 훅·상태줄·스킬은 저장소에 넣지 않는다

## 파일별 역할

`MainWindow` 는 partial class 로 기능별로 나뉘어 있다(`MainWindow.<기능>.cs` — 솔루션 탐색기에서는 `MainWindow.xaml` 아래에 묶여 보인다).
**†** 는 실험 프로젝트(`experiments/TrackerCheck`·`RuntimeParity`)가 소스로 링크해 같이 빌드하는 파일이다 — WPF·`MainWindow` 에 기대는 코드를 넣지 않는다.

### 창 · 재생 (docs/playback.md)

| 파일 | 역할 |
|---|---|
| `MainWindow.xaml` | 메인 창 배치 — 왼쪽 패널·영상 칸·재생 줄·이벤트 로그·상태바. `x:Name`·버튼 글자·툴팁은 UI 테스트가 찾는 것 (docs/ui-design.md) |
| `MainWindow.xaml.cs` | 공용 상태(`_mode`, 재생 루프 제어)와 모드 공통 UI — 정지·재생/일시정지·슬라이더·`ApplyModeToUi`(버튼 상태·지금 소스 버튼·상태 점)·소스 정리(`TearDownSourceAsync`·`ResetToIdle`)·제목 표시줄 색·종료 |
| `MainWindow.File.cs` | 파일 열기(`OpenVideoFile` — 읽기는 `VideoFileReader`), 길이 분석 결과를 슬라이더에(`AnalyzeAsync` · `OnVfrDetectedAsync`) |
| `MainWindow.Camera.cs` | 카메라 열거(DirectShow)·시작 |
| `MainWindow.Playback.cs` | 파일/카메라 공용 재생 루프(`PlaybackLoop`), 재생 시계(원본 속도), 시크 요청(`SeekToMs`→`ApplyPendingSeek`→`VideoFileReader.Seek`), EOF·카메라 유실, 검출 연속 실패 시 멈춤. 보이는 프레임마다 분석 단계(`AnalysisPipeline.Step`)를 부르고 그 결과(박스·이벤트·배지·후보 수)를 화면에 보낸다 |
| `MainWindow.Sahi.cs` | SAHI 버튼·실행·결과 그리기 |
| `Sahi.cs` † | SAHI 순수 알고리즘 (`TileOrigins`, 앱이 쓰는 `TouchesInnerEdge`·`MergeCutPieces`, 비교용 `MergeNms`·`MergeNmm`, IoU/IoS) |

### 검출 · 추론 장치 (docs/npu.md · docs/runtime.md)

| 파일 | 역할 |
|---|---|
| `MainWindow.Inference.cs` | 모델 로드·창 제목(`DescribeModel`), GPU 선택(`SelectBestGpu`·`CreateGpuYolo` — 판정은 `GpuAdapters`), 검출 진입점 `ProcessFrame`·`DetectTile`·`DetectBgra`(모두 `YoloLetterbox` 를 거쳐 `_yoloLock` 안에서). `InputSampling`(쌍선형)은 레터박스를 거치지 않는 길이 생길 때의 대비 |
| `YoloLetterbox.cs` † | YOLO 입력 레터박스를 OpenCV 쌍선형으로 직접 만들어 YoloDotNet 에 넘기고 박스를 +0.5 해 되돌린다 (docs/screen-hud.md '입력 축소'). 모델 입력 크기 `InputSize`(정사각형이 아닐 수 있다)는 SAHI 타일·창 제목도 읽는다 |
| `Detection.cs` † | 검출 결과 `Det`(추적 번호 `TrackId`·`Stationary`·유고 후보 `Incident` 는 init 속성)와 같은 자리 중복 박스 판정 `DuplicateBoxes`(앱 표시·추적기 공용 — CLAUDE.md '절대 건드리면 안 되는 것들' 3번) |
| `WindowsMlExecutionProvider.cs` † | YoloDotNet 실행 공급자 — Windows ML 의 ONNX Runtime 으로 DirectML·NPU·TensorRT 세션을 돌린다. 고른 어댑터와 같은 장의 EP 장치를 LUID 로 고른다(`PickFor` ← `FindDmlDevice` · `FindGpuDevice` — 같은 곳 1번) |
| `GpuAdapters.cs` † | GPU 어댑터 목록(DXGI 하드웨어)과 고성능/저전력 판정 — 내장 여부(DXCore `IsIntegrated`)로 가르고 못 읽으면 전용 VRAM. 추론 GPU 선택과 HUD 안내(`DisplayTopology.FindMonitorGpu`)가 같은 함수(`IsHighPerformance`·`Best`)를 쓴다 |
| `MainWindow.Npu.cs` | 추론 장치 GPU·TensorRT·NPU 전환의 상태 기계(`_onDevice`·`_wantDevice`·`_prepDevice`)와 왼쪽 패널 '추론 장치', NPU 준비(짝 모델 확인 → VitisAI EP 준비 → 백그라운드 컴파일 → `_yolo` 교체) |
| `MainWindow.Trt.cs` | TensorRT 준비 — FP16 짝 확인(`CheckTrtModel`) → TensorRT for RTX EP 준비 → 백그라운드 엔진 만들기. 전환은 `MainWindow.Npu.cs` 의 상태 기계 |

### 화면 HUD (docs/screen-hud.md)

| 파일 | 역할 |
|---|---|
| `MainWindow.Screen.cs` | 모니터 선택, 캡처 루프(`ScreenLoop` — 첫 캡처 결과 보고·캡처 복구·모니터 배치 감시·추적기), 오버레이 갱신, 상태바 무시 영역, FPS 칸 문제 표시, UIA 진단 값 |
| `ScreenCapture.cs` | `MonitorInfo`, `PixelRect`, `IScreenCapture`, `ScreenCaptureLostException`, `ScreenCapture.Create()`(DXGI 우선·GDI 대체)·`Fallback()`(사유 붙은 GDI)·`GetMonitors()`, DXGI 실패 안내 |
| `DxgiScreenCapture.cs` · `GdiScreenCapture.cs` | DXGI Desktop Duplication 캡처(기본 경로) · GDI BitBlt 캡처(DXGI 가 안 될 때) |
| `DisplayTopology.cs` | 모니터가 실제로 붙은 GPU(`QueryDisplayConfig`)와 이 exe 의 Windows 그래픽 설정(레지스트리 읽기) — GDI 대체 안내용 |
| `OverlayWindow.xaml(.cs)` | 바탕화면 위 투명 HUD 창 (박스와 범례는 `BoxLayer` 가 그린다) |
| `UnsavedDialog.xaml(.cs)` | 구역 · 검수 저장이 실패한 채 소스를 내리거나 창을 닫으려 할 때 묻는 창([다시 저장] · [저장하지 않고 …] · [취소]) — 띄우는 판단은 `MainWindow.xaml.cs` 의 `ConfirmLeaveUnsaved` |

### 유고 감지 (docs/incident-detection.md · VLM 은 docs/vlm-annotation.md)

| 파일 | 역할 |
|---|---|
| `Tracker.cs` † | 객체 추적기(시각 기반 탐욕적 IoU). 프레임 크기를 받으면(`Update(dets, ms, 폭, 높이)`) 테두리에 걸친 박스의 멈춤 판정을 바로잡고, `UpdateTagged` 는 번호·정지 여부를 `Det` 에 붙여 돌려준다. 파일·카메라·HUD 가 쓴다 |
| `Roi.cs` † | 관심 구역 모델·기하·파일 — `RoiZone`(프레임 0~1 좌표 점들 + 유형 `RoiKind` + 그린 뷰 `ViewId`)·`RoiSet`(번호·`<영상>.roi.json` 판 2 읽기/쓰기 — 뷰 목록 포함)·`RoiGeometry`(다각형 판정 · 발 위치 `Foot`)·`RecordFile`(영상 옆 기록 파일의 공유 읽기 · 읽지 못한 원본을 `.bad` 로 지키기 — 검수 파일도 쓴다)·`FileSaveRetry` |
| `RoiLayer.cs` | 영상 위 구역 그리기·편집 요소(`RoiLayer`)와 유형별 색(`RoiTheme` — `App.xaml` 의 `Roi.*`). 파일 영상에서만, 편집 중에만 마우스를 받는다 |
| `MainWindow.Roi.cs` | 왼쪽 패널 '구역'(목록·추가/지우기·유형)과 `RoiLayer` 를 잇고 구역 파일에 바로 저장. 편집 가능 여부는 `UpdateRoiUi` 한 곳 |
| `SceneChange.cs` † | 화면 전환 감지(`SceneChangeDetector`) — 카메라가 돌거나 화면이 바뀌었는지 64×36 흑백 그림 열로 본다 |
| `SceneThumbnail.cs` † | 프레임 → 64×36 흑백 그림. 앱과 실험 도구가 **같은 코드**로 만들어야 도구가 잰 임계값이 앱에서도 맞는다 |
| `MainWindow.Scene.cs` | 영상 위 화면 전환 배지(`SceneBadge` — `ShowSceneBadge`). 감지·추적기 연결과 배지 종류(`SceneBadgeKind`)는 `AnalysisPipeline.cs` |
| `ViewIdentity.cs` † | 화면 식별 — `ViewMatcher`(ORB + RANSAC 호모그래피로 두 화면이 같은 카메라 자세인지)·`ViewRegistry`(아는 뷰를 알아보고 처음 보는 안정 화면은 새 뷰로 기억, 보조 기준 화면 `AddRecent`)·`ViewInfo`(번호 + 기준 화면 JPEG — 구역 파일에 들어감)·`OverlayMask`(화면 고정 글자 자리) |
| `CameraPoseWatch.cs` † | 자세 지켜보기 — 뷰를 알아본 뒤 1초마다 ORB 로 카메라 자세를 보고, 천천히 하는 줌·팬이 뷰의 허용 범위를 벗어나면 Moved(멈춘 뒤 가로 960 SIFT 로 잰다) |
| `ViewSession.cs` † | 파일 재생의 화면 식별 + 자세 지켜보기를 한곳에 — 언제 식별하고, 카메라가 움직였을 때 무엇을 배우고 버리는지. 재생 루프와 `TrackerCheck` 의 셀프 테스트 ⑬·`posewatch` 가 같은 것을 쓴다 |
| `VideoFileReader.cs` † | 영상 파일 하나를 읽는다(2026-12-13 재생 루프·파일 열기에서 꺼냄) — 열기(`Open` · `OpenCapture` — AV1 만 하드웨어 디코딩) · 메타데이터를 믿을지(`MetaReliable`) · 시크(`Seek` — CFR 은 프레임 시크, 못 믿는 파일은 grab 따라가기 · 뒤로는 다시 열기) · 프레임과 그 영상 시각(`Read` → `FrameRead` — PTS, 재생 중 VFR 알아보기) · 길이 분석(`ProbeSeekConsistent` · `ScanFrames`). 락 없음(앱은 `_captureLock` 안에서 부른다). 재생 루프와 `TrackerCheck` 의 `tracks` · `frame` · 셀프 테스트 ⑮ 가 같은 것을 쓴다 |
| `AnalysisPipeline.cs` † | 검출 뒤의 분석 단계를 한곳에(2026-12-13 재생 루프에서 꺼냄) — 화면 전환 감지 → 화면 식별·자세 지켜보기(`ViewSession`) → 추적기 → 구역 이벤트 → 유고 규칙. 언제 비우고(시크 · 구역 변경 · 화면 전환), 언제 추적기에 안 넣고(움직이는 중 · 검은 끊김 · 검출 실패한 한 장), 어느 구역으로 판정하는지(지금 뷰의 것), 다시 보는 동안 무엇을 로그에서 빼는지(`AnalysisInput.Quiet`), 선언된 후보의 박스를 검출 없이 잠깐 그려 두는 것(`AddHeldBoxes` — 화면 표시만). 프레임 하나에 `Step` 한 번 → `AnalysisStep`(박스 · 이벤트 · 배지 · 후보 수). 재생 루프와 `TrackerCheck` 의 `tracks` · 셀프 테스트 ⑭ 가 같은 것을 쓴다. 배지 종류 `SceneBadgeKind` 도 여기 |
| `ZoneEvents.cs` † | 구역 진입·나감 이벤트(`ZoneEventDetector`) — 추적기를 거친 박스의 발 위치가 구역 안인지로 본다. 이벤트 `ZoneEvent`(유고 후보의 상자 `Box` — 프레임 0~1 `NormBox`, 사용자 표시 `UserMark` 도 같은 꼴) |
| `IncidentRules.cs` † | 유고 규칙(`IncidentDetector`) — 차로에 멈춘 차량이 정지로 5초 이어지면 유고 후보. 이벤트는 `ZoneEvent`(Incident·IncidentEnd) |
| `MainWindow.Events.cs` | 영상 아래 접이식 이벤트 로그(`EventLogPanel` — 목록·CSV 저장·비우기·`⚠ 유고 후보 N`)와 구역 스냅샷을 루프에 넘기는 `PublishZoneShapes`. 유고 후보 행의 VLM 둘째 줄(`EventListItem`) |
| `MainWindow.Replay.cs` | 후보 장면 다시 보기 — 유고 후보 행에서 멈추기 시작 2초 전 ~ 선언 2초 뒤를 재생하고 멈춘다. 구간(`ReplayRange`)을 시크에 실어 루프에 넘기고, 그동안의 이벤트를 로그에 넣지 않는 쪽은 루프(`replay`)와 분석 단계(`AnalysisInput.Quiet`) |
| `MainWindow.Review.cs` | 검수 — 후보 행의 칩 · 다시 보기 뒤 판정 줄(`ReviewStrip`) · 숫자 키 · 머리줄 [검수] 메뉴 · 놓친 사고 표시(`MarkLayer` — 멈춘 화면에서 누른 차의 박스를 찾는다). 고를 때마다 `ReviewStore` 로 저장 (docs/incident-detection.md '유고 규칙'의 검수) |
| `ReviewLabels.cs` † | 검수 기록 `<영상>.label.json` 읽기·쓰기(`ReviewStore` · `ReviewMark`) — `experiments/PixelRule/track_tokens.py --label` 이 읽는 꼴. 손으로 쓴 표시·모르는 키는 그대로 두고, 손으로 쓴 영상 단위 정답은 `incident_by_hand` 로, 되살릴 사용자 표시는 `ManualMarksDue`, [다음 후보 ›]의 순서는 `NextAfter`. 어느 후보가 어느 검수를 받는지는 `ReviewLinks` — 시크로 번호가 바뀐 같은 차에 잇고(`SameCandidate`) 나란히 선 차와 가린다(`PickFor`). 화면의 행과 따로 기억해 [비우기] · 시크 뒤에도 남는다 |
| `MainWindow.Vlm.cs` | [VLM 설명] 토글·Ollama 확인·모델 올리고 내리기. 루프가 떼어 준 그림 영역을 큐에 넣고 작업 하나가 VLM 을 불러 그 행에 붙인다 |
| `VlmAnnotator.cs` † | VLM 질문·스키마·요청 JSON·답 읽기(`VlmPrompt` — 실험 4차와 글자까지 같게)와 Ollama HTTP 호출(`OllamaVlmClient` — NVIDIA 가 둘 이상이면 앱과 다른 장에 올린다 `MainGpuFor`) |
| `VlmCrop.cs` † | VLM 에 보낼 그림 — 실험(`make_cases.crop_around`)과 같은 3배 정사각 크롭·빨간 박스·긴 변 512·JPEG 90 |

### 화면 모양 (docs/ui-design.md)

| 파일 | 역할 |
|---|---|
| `App.xaml` | 화면 모양 전체를 한 곳에 — 색·글꼴·버튼/콤보/슬라이더/툴팁/스크롤바 스타일·박스 색(`Box.*`)·구역 색(`Roi.*`) |
| `Ui.cs` | 스타일이 읽는 첨부 속성 — 버튼 아이콘(`Glyph`·`GlyphBrush`)·`HoverBackground`·`IconOnly`·지금 소스 버튼(`IsActive`) |
| `BoxLayer.cs` | 검출 박스 렌더러(단일 비주얼) — HUD 오버레이와 앱 안 영상(`FrameBoxes`)이 같이 쓴다. 클래스별 개수 범례도 그리고, 범례 글자(`LegendText`)는 검출 수 칸의 UIA `ItemStatus`, 추적 번호(`TrackText`)는 `ItemType` 으로 나간다 |
| `App.xaml.cs` · `AssemblyInfo.cs` | 템플릿 그대로(빈 코드 비하인드 · WPF `ThemeInfo`) |

### 프로젝트 · 설정 · 폴더

| 파일 | 역할 |
|---|---|
| `DetectView.csproj` · `.slnx` | TFM·패키지, `old/`·`publish*/`·`experiments/` 를 빌드에서 빼는 글롭(지우지 말 것 — `old/` 는 지금 없지만 다시 생겨도 안전하게: CLAUDE.md '절대 건드리면 안 되는 것들' 5번), 모델·짝 모델의 출력 복사(짝은 publish 에 복사하지 않는다), publish 에서 pdb·`.lib` 를 빼는 `ExcludeSymbolsFromPublish` |
| `Directory.Build.props` | OpenCvSharp 판(`OpenCvSharpVersion`)을 두는 한 곳 — 본 앱·실험 프로젝트 다섯이 같이 읽는다 (같은 곳 1번) |
| `TestFaults.cs` | Debug 빌드 전용 결함 주입 — 환경 변수 `DETECTVIEW_TEST_FAULTS`(쉼표 구분: `hud-*`·`file-detect-*`·`file-show-late`·`file-seek-late`·`file-loop-throw`·`sahi-wait-swap`·`monitors-gone`·`replay-to-end`·`close-log`·`trt-prep-fail`·`event-rows-2`·`vlm-*` — 이름마다의 뜻은 파일 머리 주석). 훅은 `[Conditional("DEBUG")]`(값을 돌려주는 것은 `#if DEBUG`)라 Release 엔 호출 자체가 없다 |
| `best.onnx` | 루트 모델 — 빌드·publish 가 exe 옆으로 복사한다 (docs/build-deploy.md) |
| `best.npu.onnx` · `best.fp16.onnx` | 루트 `best.onnx` 의 짝 — NPU 용(A16W8·가중치 채널별 QDQ, 20.7 MB) · TensorRT 용(FP16 — 입출력은 FP32, 39.2 MB, DirectML 로는 못 연다). 원본을 바꾸면 다시 만든다 |
| `tools/` | `Make-NpuModel.ps1`(+ `npu_quantize.py`)·`Make-Fp16Model.ps1`(+ `fp16_convert.py`): 위 짝 `<이름>.npu.onnx`·`<이름>.fp16.onnx` 만들기. 결과가 원본과 같은 파일(같은 경로·하드 링크)이면 멈추고, 임시 파일에 다 쓴 뒤 옮긴다 |
| `tests/ui/` | UI 자동화 회귀 테스트(PowerShell + UI Automation) — `Run-All.ps1`·`Common.ps1`·`Test-*.ps1` 14개·계측 `Measure-Fps.ps1` (docs/testing.md). `media/` 에 합성 VFR 표본 셋 · 프레임 없는 AVI 하나와 그 넷 중 셋을 만든 스크립트(`make_*.py`, 판 고정) |
| `experiments/` | 따로 빌드하는 실험 프로젝트(`NpuBench`·`RfDetrBench`·`RuntimeParity`·`TrackerCheck`·파이썬 `VlmCheck`·`PixelRule`) — 설명은 `experiments/CLAUDE.md` |
| `docs/` · `CLAUDE.md` | 영역별 자세한 문서(세션마다 자동으로 읽히지 않는다 — 목록은 CLAUDE.md '자세한 문서')와 세션마다 읽히는 규칙·함정 |
| `README.md` | GitHub 첫 화면. 스크린샷은 영상 사용 권리를 확인하지 못해 뺐다 — 다시 넣으려면 권리가 분명한 영상으로 |
| `CONTRIBUTING.md` · `CODE_OF_CONDUCT.md` · `SECURITY.md` · `.github/` | GitHub 커뮤니티 파일 — 기여 안내(빌드 · 테스트 명령 · 커밋 규칙) · 행동 강령(Contributor Covenant 를 참고해 새로 씀) · 보안 정책(GitHub 비공개 취약점 신고로 받는다 — 연락처로 개인 메일을 쓰지 않는다) · `.github/ISSUE_TEMPLATE/`(버그 신고 · 기능 제안 양식 — 버그엔 창 제목 · Windows 판 칸) · `.github/pull_request_template.md`. 빌드 · 테스트 명령이나 규칙이 바뀌면 기여 안내와 PR 양식도 같이 고친다 |
| `LICENSE` · `THIRD-PARTY-NOTICES.md` | 저장소 라이선스 GNU AGPL-3.0(들어 있는 `best.onnx` 가 Ultralytics YOLO26 파인튜닝이라 프로젝트 전체에 AGPL-3.0 이 요구된다)과 남의 저작물 고지(모델 AGPL-3.0·`WindowsMlExecutionProvider.cs` 의 바탕 YoloDotNet MIT) |
| `.gitattributes` · `.editorconfig` · `.gitignore` · `.claude/settings.json` | 줄 끝 LF 고정 · PowerShell 스크립트 UTF-8 BOM · git 에 올리지 않는 것 · 이 저장소의 Claude Code 설정(허용 명령) |
| `publish/` | git 에 없는 배포 폴더 — `DetectView.exe` + 모델(docs/build-deploy.md)과 테스트 영상 `test*.mp4`(docs/testing.md '테스트 영상 내용') |

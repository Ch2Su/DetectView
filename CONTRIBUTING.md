# DetectView 에 기여하기

DetectView 는 학교 과제로 시작해 지금은 한 사람이 취미로 만드는 프로젝트입니다.
이슈와 풀 리퀘스트는 반갑게 읽지만 혼자 시간 날 때 보는 터라 **답이 늦거나 받아들이지 못할 수 있습니다**. 정해 둔 일정이나 로드맵도 없습니다.

## 이슈

- 버그와 개선 거리는 [GitHub 이슈](https://github.com/Ch2Su/DetectView/issues)로 관리합니다. 새 이슈를 열면 '버그 신고' · '기능 제안' 양식이 나옵니다.
- 버그 신고엔 **창 제목**을 꼭 붙여 주세요. 모델 · 입력 크기 · GPU · 추론 장치가 들어 있어 같은 조건을 다시 만들 수 있습니다.
  예: `DetectView — YOLO26m 1280×736 (2026-12-06 학습) — NVIDIA GeForce RTX 5060 Ti (TensorRT · FP16)`
- 보안 취약점은 공개 이슈에 적지 말고 [보안 정책](SECURITY.md)대로 비공개로 알려 주세요.
- 영상 · 스크린샷을 올릴 땐 공개해도 되는 것인지 먼저 봐 주세요. 도로 CCTV 영상엔 사람 얼굴이나 차량 번호가 담길 수 있습니다.
- 제안하기 전에 [`CLAUDE.md`](CLAUDE.md) 와 [`docs/`](docs) 를 한 번 찾아봐 주세요. 이미 재 보고 접은 안(예: 화면 HUD 입력의 긴 변 640 선축소, SAHI 에서 모든 묶음을 합집합으로 합치기)이 그 까닭과 함께 적혀 있습니다.

## 개발 환경

- Windows 11 x64, [.NET 10 SDK](https://dotnet.microsoft.com/download), DirectX 12 를 지원하는 GPU
- 테스트 · 도구 스크립트는 PowerShell 7(`pwsh`)로 돌립니다. 짝 모델을 다시 만들 땐 [uv](https://docs.astral.sh/uv/) 도 필요합니다
- 빌드:

  ```bash
  dotnet build
  ```

  배포용 단일 실행 파일 명령은 [README 의 '빌드와 실행'](README.md#빌드와-실행)에 있습니다(프로젝트 파일 `DetectView.csproj` 를 꼭 지정합니다).

## 고치기 전에 읽을 것

- [`CLAUDE.md`](CLAUDE.md) — 설계 결정과 '절대 건드리면 안 되는 것들'(실제로 한 번씩 터졌던 곳). 예를 들어
  - ONNX Runtime 은 Windows ML(`Microsoft.Windows.AI.MachineLearning`) 것 하나만 씁니다. `Microsoft.ML.OnnxRuntime.*` 같은 패키지를 더하면 이름이 겹쳐 로드되지 않습니다
  - OpenCvSharp 의 판은 `Directory.Build.props` 한 곳에서만 바꿉니다
  - 모델은 NMS 가 모델 안에 든 end-to-end(`[1, 300, 6]`) 출력을 전제로 합니다
- [`docs/`](docs) — 영역별 자세한 설명과 실측(파일 재생 · 화면 HUD · 유고 감지 · 추론 장치 …). 파일마다의 역할은 [`docs/files.md`](docs/files.md) 에 있습니다

## 테스트

단위 테스트는 없고 아래 둘로 확인합니다.

1. **셀프 테스트** — 추적기 · 관심 구역 · 유고 규칙 · 화면 식별 · 분석 단계 · 파일 읽기 · 검수 기록을 합성 장면으로 봅니다.
   GPU 없이 돌고, 테스트 영상이 없으면 그 영상을 쓰는 단계만 `[INFO]` 로 건너뜁니다.

   ```bash
   dotnet run --project experiments/TrackerCheck/TrackerCheck.csproj -c Release -- selftest
   ```

2. **UI 테스트** — 실제 앱을 띄워 UI Automation 으로 조작합니다. GPU(DirectML)가 필요하고,
   몇 분 동안 창이 여러 번 떴다 닫히고 마우스가 움직이고 바탕화면을 캡처하니 그동안은 PC 를 쓰지 마세요.

   ```bash
   dotnet build
   pwsh tests/ui/Run-All.ps1
   ```

   - 종료 코드 0 이면 통과입니다. `bin\Debug` 아래 가장 최근에 빌드된 `DetectView.exe` 를 띄웁니다
   - 테스트 영상(`publish\test1.mp4` 등)은 사용 권리를 확인하지 못해 저장소에 없습니다. 영상이 없으면 그 테스트는 `[INFO]` 로 건너뛰고 끝에 건너뛴 곳을 모아 보여 줍니다 —
     그만큼은 확인되지 않은 것이니 풀 리퀘스트에 적어 주세요. 기대값이 그 영상의 내용에 맞춰져 있어 다른 영상을 넣으면 앱이 멀쩡해도 실패합니다
   - 테스트는 `x:Name` · 버튼 글자 · 툴팁 · 상태 문구 · 창 제목 형식으로 요소를 찾고 확인합니다. 이것들을 바꾸면 테스트도 같이 고쳐 주세요
   - 파일마다 무엇을 보는지는 [`docs/testing.md`](docs/testing.md) 에 있습니다

NPU(AMD Ryzen AI)와 내장 + 외장 GPU 노트북의 화면 캡처는 그 하드웨어가 있어야 확인됩니다. 그쪽을 건드렸는데 확인하지 못했다면 그렇다고 적어 주세요.

## 코드 · 커밋

- 주석 · UI 문자열은 한국어로 씁니다. 주석엔 '무엇'보다 '왜 이렇게 했는지'를 남깁니다
- 줄 끝은 LF 입니다(`.gitattributes`). PowerShell 스크립트(`.ps1`)만 UTF-8 **BOM** 으로 저장합니다 — Windows PowerShell 5.1 이 BOM 없는 한국어를 깨뜨려서이고, `Run-All.ps1` 이 첫머리에서 검사합니다
- 동작 · 규칙이 바뀌면 그 영역의 `docs/` 문서와 `CLAUDE.md` 를, 화면이 크게 바뀌면 `README.md` 를 같이 고칩니다
- 다른 사람의 코드 · 파일을 가져오면 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md) 에 출처와 라이선스를 더합니다
- `best.onnx` 를 바꾸면 짝 모델(`best.fp16.onnx` · `best.npu.onnx`)도 `tools/` 의 스크립트로 다시 만듭니다
- 커밋 메시지는 한국어 한 줄로 씁니다(문서 · 테스트만 바꾼 커밋은 `문서:` · `테스트:` 로 시작합니다). 이슈를 고치는 커밋엔 `Fixes #번호` 를 넣어 주세요 — `main` 에 들어가면 그 이슈가 닫힙니다

## 풀 리퀘스트

- 작은 고침은 바로 보내셔도 됩니다. 크게 바꾸거나 화면 배치를 바꾸는 일은 먼저 이슈로 이야기해 주시면 헛수고를 줄일 수 있습니다
- 풀 리퀘스트 양식의 '확인한 것'을 채워 주세요 — 돌린 테스트와 결과, 돌린 PC 의 창 제목, 확인하지 못한 것

## 라이선스

이 저장소는 [GNU AGPL-3.0](LICENSE) 입니다. 풀 리퀘스트를 보내시면 그 변경을 같은 AGPL-3.0 으로 배포하는 데 동의하신 것으로 봅니다.

## 행동 강령

이 프로젝트에 참여할 땐 [행동 강령](CODE_OF_CONDUCT.md)을 지켜 주세요.

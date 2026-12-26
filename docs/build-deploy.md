# 빌드 · 배포

> 배포하거나 모델을 바꾸기 전에 읽는다. 꼭 지킬 규칙은 CLAUDE.md '빌드 · 배포'에 있고, 여기는 절차·지금 상태·근거 숫자다. 실측은 따로 적지 않으면 데스크탑(RTX 5060 Ti) 것이다.
> 2026-12-08 최근 판 기준으로 줄였다 — 그 전 배포 이력(2026-10-24~11-29)과 모델을 바꾼 경과는 git 기록(`75780b9` 의 이 파일).

## 배포 절차

```bash
dotnet publish DetectView.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o <출력 폴더>
```

1. **임시 폴더로 만들어 `DetectView.exe` 만 `publish` 로 옮긴다**(11-21 부터의 배포는 모두 이렇게 했다) — publish 가 `best.onnx` 를 `PreserveNewest` 로 복사해, 루트 것이 더 새로우면(내용이 같아도 · worktree 면 거의 늘) 배포 폴더 모델을 덮어쓴다
2. 배포 폴더 모델은 사용자가 승인했을 때만 바꾸고, 바꿨으면 짝 둘도 그 폴더에 만든다(짝은 publish 에 복사되지 않는다 — docs/npu.md '짝 모델 만들기')
3. 띄워서 창 제목(모델·장치)을 본다 — `(DirectML)` 로 떴다가 TensorRT 를 쓸 수 있으면 수 초 뒤 `(TensorRT · FP16)`. 프로세스 모듈은 `onnxruntime.dll` 1.30.1 · `DirectML.dll` 1.15.4
4. `pwsh tests\ui\Run-All.ps1 -ExeDir publish`. 통과 수는 Debug `Run-All` 보다 적다(결함 주입 검사는 Debug 전용이라 [INFO]). `Test-ScreenHud` 는 화면에 검출할 물체가 없으면 8항목쯤 건너뛰고,
   `Test-Roi` 는 실제 마우스를 써서 한 단계가 실패할 수 있다(그 파일만 다시 돌린다)

## 배포 이력 (최근 판만)

- **2026-12-26 — 지금 배포본 `722d630`** (`a1943b8` 에 코드 리뷰(2026-12-24)에서 확인된 12건의 수정을 더한 판 — 상태바에 남던 옛 알림 · 다시 보기 문구 · 같은 자리의 다른 차가 가져가던 검수 ·
  함께 선언된 후보를 건너뛰던 [다음 후보 ›] · 재생 오류 순간의 옮긴 화면 · HUD 를 재개할 때의 추적 번호. docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,258,593 바이트**(141.4 MB).
  **들어 있는 .NET 런타임이 10.0.15 → 10.0.16 으로 올랐다** — 런타임은 exe 안에 들어가고 그 판은 빌드한 SDK 가 정한다(그날 SDK 가 11.0.100 → 11.0.101 로 올랐다).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 2.0초에 `(DirectML)`, 5.7초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 3.6 · 9.7초) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  Release DLL 에 새 결함 이름(`file-loop-seek`)은 없다(결함 이름 46개를 모두 찾아보면 `dxgi-redup-fail` 하나만 예외 글 안에 남아 있다 — Release 에선 늘 거짓인 조건 뒤라 실행되지 않는다).
  `Run-All -ExeDir publish` **385 항목 모두 통과**(12-26 — 다시 돌린 파일 없음 · 건너뛴 영상 없음. 수는 앞 판과 같다: 그 12건의 새 단계는 모두 결함 주입이라 Release 에선 [INFO].
  같은 코드의 Debug 는 634 모두 통과).
  앱의 전용 GPU 메모리는 한 장에만(TensorRT 319 MiB, 다른 장 0). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-21 밤 — `a1943b8` (`65ce1f5` 에 박스 모양 바꿈 — 32 DIP 아래 박스의 라벨 숨김 · 형광색 · 꺾쇠 8 · 또렷한 테두리 — 을 더한 판. 앱 코드는 `App.xaml` · `BoxLayer.cs` 만 다르다.
  docs/ui-design.md '박스 그리기'): `DetectView.exe` **148,253,419 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 2.9초에 `(DirectML)`, 6.4초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 3.5 · 8.3초 — 다른 작업이 GPU 를 쓰기 시작한 때라 앞 판과 견줄 값은 아니다) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  `Run-All -ExeDir publish` 385 항목 모두 통과(12-22 0시 — GPU 를 쓰던 다른 작업이 끝난 뒤. 같은 코드의 Debug `Run-All` 은 612 모두 통과). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-21 — `65ce1f5` (`b7a4595` 에 여섯째 리뷰(`7e15753` — 권장 4건과 방어 묶음) · 일곱째 리뷰(`63eb1fe` — 권장 5건과 방어 묶음) ·
  Gemini 12-20 밤 교차 검증의 남은 둘(`65ce1f5`)을 더한 판 — 다시 읽어 이은 검수 지키기 · 시크와 다시 보기 구간 한 묶음 · 옮긴 뒤의 분석 중단 · DXGI 재시도 확인 중 일시정지 ·
  다시 보기 뒤 옛 실패 알림 등. docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,253,360 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 2.0초에 `(DirectML)`, 5.2초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 3.1 · 6.6초) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  Release DLL 에 새 결함 이름(`stop-late` · `dxgi-map-once-static` · `replay-seek-late` · `analysis-stop-late` · `vlm-off-late` · `dxgi-map-once-resize` · `dxgi-map-fail-window` · `dxgi-probe-pause` · `dxgi-map-retry-late`)은 없다.
  `Run-All -ExeDir publish` **385 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 앞 판보다 6 는 것은 새 단계 가운데 결함 주입 없이 도는 `Test-Incident` 10 마 · 10 바다:
  잠근 검수 파일을 여는 단계라 파일 대화상자 항목도 함께 는다. 나머지 새 단계는 결함 주입이라 Release 에선 [INFO]).
  앱의 전용 GPU 메모리는 한 장에만(TensorRT 319 MiB · DirectML 316 MiB, 다른 장 0). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-19 저녁 — `b7a4595` (`ca8f08b` 에 다섯째 리뷰(`b7a4595` — 권장 4건과 방어 묶음)를 더한 판 — DXGI 매핑만 실패할 때 GDI 로 · 드문 새 화면의 캡처 오류 ·
  다시 보기 그만둔 알림 경합 · VFR 다시 시크 중 일시정지 + 닫는 창 확인 셋 등. docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,250,702 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 2.0초에 `(DirectML)`, 5.3초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 3.2 · 8.0초) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  Release DLL 에 새 결함 이름(`replay-cancel-late` · `vfr-reseek-late` · `step-read-late` · `dxgi-map-fail-all` · `dxgi-map-sparse`)은 없다.
  `Run-All -ExeDir publish` **379 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 수는 앞 판과 같다: 새 단계는 모두 결함 주입이라 Release 에선 [INFO]).
  앱의 전용 GPU 메모리는 한 장에만(TensorRT 319 MiB · DirectML 316 MiB, 다른 장 0). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-19 — `ca8f08b` (`d913f21` 에 셋째 리뷰(`fca8dbd` — 권장 5건과 방어 묶음) · 넷째 리뷰(`45859a9` — 권장 6건과 방어 묶음 셋) · Release 빌드 고침(`ca8f08b`)을 더한 판.
  docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,250,084 바이트**(141.4 MB). 임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다
  (MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음). 띄우면 1.8초에 `(DirectML)`, 5.1초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 2.9 · 8.0초) ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). Release DLL 에 새 결함 이름(`replay-end-late` · `file-end-late` · `scan-late` · `dxgi-map-fail`)은 없다.
  `45859a9` 는 Release 로 빌드되지 않았다(결함 훅 둘을 `#if DEBUG` 구역 안에 둠 — 배포하며 알고 `ca8f08b` 로 고침, docs/testing.md '결함 주입').
  `Run-All -ExeDir publish` **379 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 앞 판 373 에서 는 6 은 결함 주입 없이 도는 새 단계: `Test-Roi` 47 → 50(3b · 3c) · `Test-Incident` 67 → 70(10 라)).
  앱의 전용 GPU 메모리는 한 장에만(TensorRT 319 MiB · DirectML 316 MiB, 다른 장 0). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-18 밤 — `d913f21` (`3e814c3` 에 둘째 리뷰 18 · 20번을 더한 판 — 파일 끝에서 검출 실패로 건너뛴 프레임 알림 · 파일 끝에 닿아 끝난 다시 보기, 문구는 사용자 선택.
  docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,246,237 바이트**(141.4 MB). 임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다
  (MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음). 띄우면 1.7초에 `(DirectML)`, 4.9초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 2.8 · 7.4초) ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). Release DLL 에 새 결함 이름(`replay-to-end`)은 없다.
  `Run-All -ExeDir publish` **373 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 수는 앞 판과 같다: 새 단계(`Test-FileDetectFault` 3b · 6 라 · `Test-Incident` 12)는 모두 결함 주입이라 Release 에선 [INFO]).
  스마트 앱 컨트롤에 막히지 않았다
- 2026-12-18 저녁 — `3e814c3` (`bfcd342` 에 둘째 리뷰(15~26번)의 앱 버그 6건과 덤 2건 수정을 더한 판 — 화면에 나온 프레임만 정밀 분석 · 검수 끝 판정 · 옮겨 간 화면의 구역 ·
  HUD 시작 중 모니터 목록 · 정밀 분석 중 장치 전환 · CSV 라벨 · 연속 검출 실패 수 · 세션 해제를 추론 락 안에서. docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,245,670 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 1.8초에 `(DirectML)`, 5.1초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 2.9 · 10.9초) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  Release DLL 에 새 결함 이름(`sahi-wait-swap` · `monitors-gone`)은 없다. 앱의 전용 GPU 메모리는 한 장에만(TensorRT 319 MiB · DirectML 316 MiB, 다른 장 0).
  `Run-All -ExeDir publish` 373 항목 중 **372 통과 · 1 실패**(건너뛴 영상 없음 — 앞 판 369 에서 는 4 는 `Test-Incident` 63 → 67: 9a-2 의 구역 검사 · 11).
  실패는 `Test-Incident` 9a-2 의 구역 검사가 막 다시 연 첫 화면을 식별이 표시에 닿기 전에 읽은 것('뷰 확인 중' — 행의 구역 `Z1 차로` · 옮겨 간 화면 `V1 · 1개` 는 맞았다)이라
  테스트가 `V1 · 1개` 를 5초까지 기다려 읽게 고치고 이 exe 로 `Test-Incident` 만 다시 돌려 **67 모두 통과**(Debug 빌드도 67 모두 통과). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-18 아침 — `7b4475d` (`4b68f31` 에 추론 장치를 고른 어댑터와 같은 장(LUID)으로 고르기를 더한 판 — docs/npu.md '어느 GPU 에서 도는가'): `DetectView.exe` **148,245,259 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 2.0초에 `(DirectML)`, 5.4초에 `(TensorRT · FP16)`(새 exe 의 첫 실행은 3.9 · 12.3초) · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  기본 장치로 띄운 앱의 전용 GPU 메모리는 GPU 0 에 316 MiB · GPU 1 에 0(앞 판은 130 + 184 MiB 로 두 장에 나뉘었다).
  `Run-All -ExeDir publish` **369 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 앞 판 367 에서 는 2 는 `Test-NpuSwitch` 5 의 새 검사 둘: TensorRT 314 MiB · DirectML 311 MiB 가 한 장에만). 스마트 앱 컨트롤에 막히지 않았다.
  옮길 때 앞 판 exe 로 뜬 창이 있어 덮어쓸 수 없었다 — 떠 있는 exe 는 같은 폴더 안에서 이름을 바꿀 수 있어(창은 그대로 돈다) `DetectView.exe.old-4b68f31` 로 비켜 두고 새 exe 를 넣었다(그 파일은 창을 닫은 뒤 지운다)
- 2026-12-18 새벽 — `4b68f31` (`a50720b` 에 전체 코드 리뷰의 버그 10건 수정을 더한 판 — 읽지 못한 기록 파일 지키기 · 검수의 돌발 여부와 이을 검수 고르기 · 화면 끝에 걸친 발 · VFR 의 지금 프레임 시크 ·
  그려 둔 박스 · 사용자 표시 되살리기 · 다시 보기 직후 시크 · 재생 루프 예외 · VLM 리디렉션. docs/testing.md '최근 통과 기록'): `DetectView.exe` **148,244,023 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 3.0초에 `(DirectML)`, 6.6초에 `(TensorRT · FP16)` · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). Release DLL 에 새 결함 이름(`file-seek-late` · `file-loop-throw`)은 없다.
  `Run-All -ExeDir publish` **367 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 앞 판 357 에서 는 10 은 `Test-Incident` 53 → 63: 새 9a-2 · 10 과 그 단계가 띄운 앱의 검사). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-18 — `a50720b` (`26a427e` 에 선언된 유고 후보·갓길 정차의 박스를 검출 없이 0.3초까지 그려 두기를 더한 판 — docs/incident-detection.md '유고 규칙'의 앱 연결. 사이의 커밋은 테스트·문서뿐이다):
  `DetectView.exe` **148,240,402 바이트**(141.4 MB). 임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 옮기기 앞뒤로 같음).
  띄우면 3.3초에 `(DirectML)`, 9.8초에 `(TensorRT · FP16)` · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  `Run-All -ExeDir publish` **357 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음 — 선언 뒤 표본 모두에 후보 박스: 38/38 · 21/21). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-16 — `26a427e` (`5a6deca` 에 소스를 내릴 때 시크 요청 비우기(`5615bf7`) · 짝 확인을 켤 때 한 번(`8aa7bd1`)을 더한 판 — 그 뒤 README 커밋 여섯은 더한 것을 다시 빼서 파일이 `8aa7bd1` 과 같다):
  `DetectView.exe` **148,240,064 바이트**(141.4 MB). 임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…`).
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). 새 exe 의 첫 실행은 3.6초에 `(DirectML)` · 8.7초에 `(TensorRT · FP16)`.
  앞 판과 번갈아 다섯 번씩 띄우면 DirectML 제목 뒤 TensorRT 로 바뀌기까지 평균 **3.96 → 3.36초**(켜서부터 6.0 → 5.4초 — 다섯 번 모두 빨랐다).
  `Run-All -ExeDir publish` 357 항목 중 **352 통과 · 5 실패**(건너뛴 영상 없음) — 다섯 다 표본 수만 모자랐고(`Test-ShoulderStop` 2 · `Test-ViewIdentity` 3) 같은 exe 로 다시 돌려 통과했다.
  앞 배포본과 번갈아 돌린 표본 수도 같아 이 판 탓이 아니다(docs/testing.md '최근 통과 기록'). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-13 밤 — `5a6deca` (`5f62e20` 에 구역 끝 행 '관찰 끊김 (구역 벗어남)' · 검수 · 구역 저장 실패 표시 · 저장하지 못한 채 닫기 · 영상 바꾸기 전에 묻는 창을 더한 판):
  `DetectView.exe` **148,238,609 바이트**(141.4 MB). 임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…`).
  띄우면 2.7초에 `(DirectML)`, 6.6초에 `(TensorRT · FP16)` · 모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB).
  `Run-All -ExeDir publish` **355 항목 모두 통과**(건너뛴 영상 없음 — `Test-ShoulderStop` 의 표본 수 검사가 58개로 한 번 모자라 그 파일만 다시 돌려 62개로 통과). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-13 — `5f62e20` (`a716498` 에서 파일 읽기·시크를 재생 루프·파일 열기에서 `VideoFileReader` 로 꺼낸 판 — 동작은 같다): `DetectView.exe` **148,233,523 바이트**(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…`). 띄우면 3.0초에 `(DirectML)`, 6.9초에 `(TensorRT · FP16)` ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). `Run-All -ExeDir publish` **331 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-13 — `a716498` (`426f05d` 에서 검출 뒤의 분석 단계를 재생 루프에서 `AnalysisPipeline` 으로 꺼낸 판 — 동작은 같다): `DetectView.exe` 148,232,313 바이트(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…`). 띄우면 2.5초에 `(DirectML)`, 6.1초에 `(TensorRT · FP16)` ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). `Run-All -ExeDir publish` **331 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-13 — `426f05d` (`3149cfa` 에 선언된 유고 후보를 추적이 끊겨도 5초까지 기다리기를 더한 판): `DetectView.exe` 148,229,761 바이트(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…`). 띄우면 3.1초에 `(DirectML)`, 7.0초에 `(TensorRT · FP16)` ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). `Run-All -ExeDir publish` **331 항목 모두 통과**(다시 돌린 파일 없음 · 건너뛴 영상 없음). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-13 — `3149cfa` (12-12 의 유고 리뷰 수정 · 검수 · 갓길 정차 · 추적기의 '자리 잡은 박스' 다시 잇기까지): `DetectView.exe` 148,229,623 바이트(141.4 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(MD5 `A828ADCA…` · `70E5D956…` · `CFEDE35C…` — 루트 `best.onnx` 와 같음). 띄우면 2.8초에 `(DirectML)`, 6.6초에 `(TensorRT · FP16)` ·
  모듈 `onnxruntime.dll` 1.30.1(23.1 MB) · `DirectML.dll` 1.15.4(17.8 MB). `Run-All -ExeDir publish` **331 항목 모두 통과**(파일별 수는 docs/testing.md '최근 통과 기록'). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-09 — `03e4a37` (화면 문구만 바뀐 판 — NPU '첫 실행 약 1분 반' · VLM '2~4초'. 동작은 `faf0df0` 과 같다): `DetectView.exe` 148,211,472 바이트(141.3 MB).
  임시 폴더로 만들어 exe 만 옮겼고 배포 폴더의 모델·짝은 그대로다(루트와 바이트까지 같음). 띄우면 3.5초에 `(DirectML)`, 7.5초에 `(TensorRT · FP16)`.
  `Run-All -ExeDir publish` **292 항목 모두 통과**. 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-06 늦은 밤 — `faf0df0` (10클래스 1280×736 · TensorRT 기본 장치 · Windows ML 2.6.93 · SkiaSharp 4.159.0): `DetectView.exe` 148,211,469 바이트(141.3 MB).
  사용자 승인("배포하기")으로 배포 폴더 모델도 바꿨다(아래). `Run-All -ExeDir publish` **292 항목 모두 통과**(+5 — `Test-NpuSwitch` 5) 기본 장치 등). 스마트 앱 컨트롤에 막히지 않았다
- 2026-12-06 밤 — `819b247` (OpenCvSharp5 5.1 · AV1 하드웨어 디코딩): 147,026,775 바이트(140.2 MB) — 앞 판 132,731,402 에서 는 것은 OpenCV 5 네이티브(`OpenCvSharpExtern.dll` 87.7 MB · `opencv_videoio_ffmpeg510_64.dll` 41.2 MB)가 커져서다.
  287 통과 · 1 실패(`Test-Roi` 의 '앱 창이 맨 앞' — 다시 돌려 통과). 배포본으로 AV1 1080p60 mkv 둘: 0.92~0.97 · 0.75~0.79배속 — OpenCV 4.13 이던 앞 판은 0.50~0.65 · 0.40~0.45(8클래스 640×384 모델 때 — docs/playback.md 'AV1')

## 배포 폴더의 모델

- **`publish\best.onnx` 는 루트의 것과 다를 수 있고 사용자가 수시로 바꾼다 — 건드리지 말 것**(YOLO26s ↔ COCO 80클래스 YOLO26x 등, 한 세션 안에서도 바뀐 적이 있다).
  사용자 승인을 받아 바꾼 것은 세 번(11-06 · 11-08 · 12-06)이고, 그때마다 앞 모델과 짝을 이름을 바꿔 옆에 보관했다
- **지금(2026-12-06~ · 12-16 배포 때 확인)**: 루트와 같은 10클래스 YOLO26m 1280×736 — `best.onnx` MD5 `A828ADCA…` · `best.npu.onnx` `70E5D956…` · `best.fp16.onnx` `CFEDE35C…`(셋 다 루트 것과 바이트까지 같다)
- 옆에 보관한 옛 모델(앱은 `best.onnx` · `best.npu.onnx` · `best.fp16.onnx` 만 읽는다):

  | 파일 | 모델 | MD5 (원본 · NPU 짝 · FP16 짝) |
  |---|---|---|
  | `best.yolo26m-1108.onnx` · `.npu.onnx` · `.fp16.onnx` | 8클래스 YOLO26m 640×384 (11-08 ~ 12-06 배포) | `AB56CED7…` · `546567CB…` · `D7D760DC…` |
  | `best.yolo26m-1105.onnx` · `.npu.onnx` | 7클래스 YOLO26m 640×384 (11-06 ~ 11-08) | `94A26C12…` · `BD18D32C…` |
  | `best.yolo26s-0917.onnx` · `.npu.onnx` | YOLO26s 640×640 (09-17 학습 — 11-06 까지) | `87D0E1CB…` · `D889EA23…` |

  `Test-NpuSwitch` 의 '다른 모델의 짝' 검사가 이 가운데 짝이 아닌 `*.onnx` 를 '다른 모델'로 쓴다 — 루트와 배포 폴더가 같은 모델이라 이것들밖에 없다(지우면 그 검사는 건너뛴다)
- **성능을 재거나 비교하기 전엔 그 순간 어떤 모델인지 확인한다** — 앱이 떠 있으면 창 제목, 아니면 파일 끝의 Ultralytics 메타데이터:
  `uv run --no-project --python 3.12 python -c "import re,sys;f=open(sys.argv[1],'rb');f.seek(-65536,2);t=f.read().decode('utf-8','ignore');[print(k,'=',v.strip()[:80]) for k,v in re.findall(r'(description|names|date|imgsz)\x12.?([^\x00-\x08\x0e-\x1f]+)',t)]" publish/best.onnx`
  지금 모델은 `imgsz = [736, 1280]` · `date = 2026-12-06T22:15…`. 같은 가중치를 다른 입력 크기로 내보낸 판은 이름·날짜가 같을 수 있으니 `imgsz` 로 가린다

## 앱용 ONNX 내보내기

앱은 end-to-end 출력 `[1,300,6]` 을 전제로 한다(CLAUDE.md '절대 건드리면 안 되는 것들' 3번). 지금 모델을 내보낸 명령(Ultralytics **8.4.228**):

`YOLO(pt).export(format="onnx", imgsz=[736, 1280], nms=False, max_det=300)`
— `uv run --no-project --python 3.12 --with "ultralytics==8.4.228" --with onnx --with onnxslim --with onnxruntime` 안에서. 가중치는 스크래치로 복사해 쓰고 라벨링 도구의 `.venv` 는 건드리지 않는다

- **`nms=False`**(또는 `end2end=True`) — Ultralytics 8.4.142(11-08 모델을 내보낸 판)의 `export(format="onnx")` 기본값은 NMS 전 원출력 `[1,84,8400]`(메타데이터 `end2end False`)이다(8.4.31 때는 기본값이 end-to-end 였다).
  원출력 꼴을 앱이 어떻게 처리하는지는 확인하지 않았다
- **val 도 `nms=False`** — 안 주면 one-to-many 출력 + NMS 로 재서(학습 중 검증·`best.pt` 고르기도) mAP 가 앱이 쓰는 end-to-end 출력보다 0.007~0.010 높게 나온다(2026-11-05 실측).
  val 의 NMS 가 multi-label(한 박스가 여러 클래스로 남음)이라서다 — `nms=True` 로 내보낸 ONNX(박스마다 최고 클래스 하나)는 앱 경로에서 end-to-end 보다 AP 가 0.003~0.005 **낮다**(같은 날 — docs/rf-detr.md)
- **`max_det=300`** — 라벨링 도구의 12-06 가중치엔 그 도구의 `predict.max_det` 1000 이 인자로 남아 있어 그냥 내보내면 출력이 `[1,1000,6]` 이다.
  11-08 모델을 내보낸 `experiments/RfDetrBench/step2/export_trained.py` 는 `max_det` 을 주지 않으니 이런 가중치엔 그대로 쓰지 말 것
- **입력 크기는 학습 크기를 따른다**(아래 표). 메타데이터 `date` 는 **내보낸 때**라 창 제목의 '학습일'이 그 날짜가 된다. 루트 모델을 바꿨으면 짝 둘을 다시 만든다(docs/npu.md '짝 모델 만들기')

### 10클래스 YOLO26m 1280×736 (2026-12-06 — 지금 모델)

사용자 요청("새로 학습한 클래스 10개의 모델을 적용")으로 바꿨고, 입력 크기와 기본 장치도 사용자가 골랐다.

- **가중치**: 라벨링 도구(위치는 `CLAUDE.local.md`)의 운영 가중치 `models/best_y26m_10cls_split1.pt`(sha256 `678edce4…`) — 12-06 실제 DB 첫 분할(train 334 · val 72 · test 72)로 COCO 출발 · **imgsz 1280** · batch 5 · 100 epoch
  (그 저장소 docs/experiments.md '새 데이터 첫 분할·첫 학습'). 클래스 = 8클래스 + `responder`(8, 출동 차량) · `cone`(9, 라바콘)
- **내보낸 결과**: 78.2 MB(81,964,953 바이트 — 문서의 파일 크기는 탐색기처럼 1 MB = 1,048,576 바이트로 적는다) · MD5 `A828ADCA…` · 입력 `[1,3,736,1280]` · 출력 `[1,300,6]` · opset 18 · 노드 418개 · `end2end True` · `date` 12-06 22:15
- **입력 크기를 고른 근거** (test 72장, 앱처럼 end-to-end — `val(split="test", rect=True, nms=False, batch=1)`, CPU. mAP50-95, '공통 8클래스'는 두 모델이 다 가진 8클래스의 평균):

  | 모델 @ 입력 | 공통 8클래스 | responder | cone |
  |---|---|---|---|
  | 8클래스(그때까지 앱) @ 640 | 0.454 | – | – |
  | 10클래스 @ 640 | 0.366 | 0.176 | 0.039 |
  | **10클래스 @ 1280** | **0.508** | 0.231 | 0.207 |
  | (참고) 8클래스 @ 1280 | 0.557 | – | – |

  1280 으로 학습한 모델이라 640 에서 크게 떨어진다. 그 도구의 `test_baseline`(가릴 영역 빼고 채점, 1280)으로는 공통 8클래스 0.621 대 8클래스 모델 0.663 — 채점 방식이 달라 위 표와 견주지 않는다.
  라벨이 옛 8클래스 모델의 자동 라벨을 고친 것이라 그 모델에 유리하게 잰다(그 문서의 '치우침'). test 72장 · responder 7 · cone 13 박스라 흔들림이 크다
- **속도** (`session.Run` — NpuBench `--gpu-only --trt`, README 결과 6b): **DirectML 20.4~20.6 ms · TensorRT FP32 12.9~13.2 · FP16 6.1 ms**(FP16 검출은 DirectML 대비 재현율 99.8% · 정밀도 99.8%). 같은 날 앞 모델(640×384)은 DirectML 6.6 · TensorRT FP32 3.9 ms
- **앱 재생 (Debug)**: DirectML 로는 처리 약 36 FPS 라 30fps test4 는 1.00배속이지만 60fps 는 test5 0.56 · test6 0.51 · AV1 녹화 0.48 · 0.41배속. TensorRT 로는 test5 1.00 · test6 0.96 · AV1 0.89 · 0.70
  → **사용자 결정으로 켤 때 TensorRT 를 쓸 수 있으면 TensorRT 로 바꾼다**(docs/npu.md '기본 장치')
- **짝**: `tools\Make-NpuModel.ps1`(90초, 20.7 MB — 보정 입력도 1280×736) · `tools\Make-Fp16Model.ps1`(39.2 MB). NPU 짝은 2026-12-08 노트북에서 확인했다 — NPU 76.5 ms · GPU 대비 90.7% / 97.7%, 원본 속도는 못 낸다(docs/npu.md).
  두 도구 스크립트에 Zone.Identifier(내려받은 파일 표시)가 붙어 있으면 `pwsh -File` 이 RemoteSigned 에 막힌다 — 표시는 사용자 몫이라 그대로 두고 PowerShell 도구 안에서 돌렸다

## 창 제목 만드는 법 (`DescribeModel` — `MainWindow.Inference.cs`)

`DetectView — <모델> <입력 가로×세로> (<학습일> 학습) — <장치>`. 예: `DetectView — YOLO26m 1280×736 (2026-12-06 학습) — NVIDIA GeForce RTX 5060 Ti (DirectML)`

- **모델 이름**: ONNX 메타데이터 `description`("Ultralytics YOLO26m model …")에서 뽑는다. YoloDotNet 의 `ModelInfo` 에는 s/x 같은 크기가 없어 쓰지 않고, 메타데이터가 없는 모델일 때만 `ModelInfo` 로 대신한다
- **입력 크기**: ONNX 입력 꼴에서 읽는다 — 같은 가중치를 다른 입력 크기로 내보낸 판은 이름·학습일이 같은데 속도가 다르다(640×640 판과 640×384 판이 31% — 2026-11-06)
- **학습일**: 메타데이터 `date` — Ultralytics 가 **내보낸 때**다(지금 모델은 12-06 학습 · 같은 날 22:15 내보냄)
- **장치**: GPU `<GPU 이름> (DirectML)` · TensorRT `<GPU 이름> (TensorRT · FP16)` · NPU `AMD NPU (VitisAI · a16w8-pc)`(docs/npu.md). UI 테스트가 제목 형식에 기댄다 — 바꾸면 테스트도
- **설명을 못 만들면**(메타데이터 · 입력 꼴 읽기가 던짐): GPU 는 세션을 그대로 쓰고 제목만 `DetectView — <GPU 이름> (DirectML)` 로(`GpuTitle` — 켤 때 '모델 로드 실패'로 가지 않게).
  TensorRT · NPU 는 그 전환이 실패하고 만든 세션을 놓는다(지금 장치에 머문다 — 2026-12-19)

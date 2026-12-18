# 화면 HUD

> 화면 HUD 를 고치기 전에 읽는 참고서다 — 지금 코드 · 지금 모델(10클래스 YOLO26m 1280×736) 기준. 꼭 지킬 규칙의 요약은 CLAUDE.md '도메인 지식 — 화면 HUD'.
> 2026-12-08 줄였다 — 고친 버그의 경과와 은퇴한 모델의 세부 실측은 뺐다(그 전 글은 git 기록 `75780b9`).
> 날짜가 붙은 실측은 그때 PC 것이다: 2026-11-17 전은 노트북(하이브리드 GPU — AMD 내장 + NVIDIA), 그 뒤는 데스크탑(NVIDIA 두 장 — 하이브리드 아님). 새로 알게 된 실측·경과는 여기에 더한다.

## 오버레이
- 오버레이 창: `WS_EX_TRANSPARENT`(클릭 통과) + `WS_EX_LAYERED` + `WS_EX_TOOLWINDOW`(Alt+Tab 숨김)
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` — **없으면 그린 박스가 다시 캡처돼 피드백 루프**가 생긴다. DXGI·GDI 캡처 모두에서 제외되는 걸 실측으로 확인했다
- 창 배치는 WPF `Left/Top`(DIP)이 아니라 **`SetWindowPos` 물리 픽셀**로 한다(혼합 DPI 다중 모니터에서 어긋난다). HWND 가 생기기 전의 호출은 `_pendingBounds` 에 두었다가 적용한다
- `AllowsTransparency=True` 창은 비싸다 — 박스마다 요소를 만들지 않고 `BoxLayer.OnRender` **한 번에 전부** 그린다(모니터 왼쪽 위 클래스별 개수 범례 포함 — docs/ui-design.md).
  Pen/Brush 는 `App.xaml` 의 `Box.*` 로 처음 그릴 때 한 번 만들어 얼려 둔다(`BoxLayer.Theme` — 화면 배율이 바뀌면 다시)

## 캡처 (DXGI Desktop Duplication — 안 되면 GDI)
- `DuplicateOutput` 은 **그 모니터가 연결된 어댑터**의 D3D11 장치로만 된다. 모니터 장치 이름(`\\.\DISPLAYn`)으로 출력을 찾아 그 어댑터에 장치를 만든다 — 추론 GPU 와 캡처 GPU 가 다를 수 있다(아래 '하이브리드 GPU 함정')
- DXGI 는 **화면이 바뀔 때만** 프레임을 준다 → `TryCapture` 가 `null` 이면 추론을 건너뛰고 이전 박스를 둔다. `LastPresentTime == 0` 은 마우스만 움직인 것
- 돌려준 `Mat` 은 매핑된 스테이징 텍스처를 감싼 것이라 **다음 `TryCapture` 호출 전까지만 유효**하다. `ReleaseFrame` 은 복사 직후 바로 한다
- 일시정지 → 재개 때는 `_hudForceRefresh` 로 마지막 화면을 다시 검출한다(정지 화면이면 새 프레임이 오지 않아 지운 박스가 안 돌아온다).
  `TryCapture(forceLatest)` 는 새 화면을 **기다리지 않고** 매핑해 둔 마지막 화면을 곧바로 다시 준다(`Redelivered` = true) — 먼저 기다리면 그사이 바뀐 화면(재개 버튼 글자 등)이 와서
  강제 경로가 깨져도 드러나지 않는다. 마지막 화면이 아직 없으면(갓 만든 복제) 보통처럼 기다리고, GDI 는 매번 새로 캡처한다
- 회전 디스플레이·원격 데스크톱 등 DXGI 가 안 되는 환경은 `ScreenCapture.Create` 가 GDI 로 대체한다. 상태바에 `· 캡처 DXGI/GDI` 로 보인다.
  두 캡처는 같은 영역에서 화소가 완전히 같고 검출도 같았다(아래 '성능 실측치')
- HUD 를 시작할 땐 **누른 때의 모니터**(`MonitorInfo`)를 들고 간다(`Btn_Screen_Click`) — 앞 소스를 내리는(await) 사이 [새로고침]이 목록을 다시 채울 수 있다.
  예전엔 순번만 들고 있다가 내린 뒤 목록에서 꺼내, 목록이 줄었으면 범위 밖 예외로 앱이 꺼졌다(2026-12-18 리뷰 24번 — `Test-ScreenHud` 결함 (4), Debug 결함 주입 `monitors-gone`).
  루프는 시작할 때 그 모니터를 장치 이름으로 다시 읽고(`FindMonitor`), 정말 빠졌으면 캡처 생성이 실패해 시작 실패 길(오류 창 · 소스 없음)로 간다
- 캡처 루프는 **전용 스레드(LongRunning)에서 동기로** 돈다. `await` 로 스레드가 바뀌면 GDI 경로의 DC(`GetDC`/`ReleaseDC` 는 같은 스레드여야 한다)가 깨진다
- GDI 경로: `BitBlt` 가 실패하면(잠금 화면·UAC 보안 데스크톱) **`timeoutMs` 만큼 쉬고** `null`(새 화면 없음)을 돌려준다 — 옛 버퍼를 새 화면처럼 넘기지 않고,
  쉬지 않으면 HUD 루프가 대기 없이 다시 불러 잠금 화면 내내 코어 하나를 헛돈다(잠금 화면에서 `BitBlt` 가 실제로 실패하는지는 미측정).
  GDI 는 변경 영역을 모르므로 아래 '고리' 장치 가운데 무시 영역과 `대기` 표시가 듣지 않는다 — **정지 화면에서도 매 반복 캡처·추론한다**(GPU 가 쉬지 않는다. `LooksSame` 은 오버레이 재그리기만 막는다).
  해제는 DC 에 원래 비트맵을 되돌린 뒤 지운다(문서 규약 — 선택된 채 지워도 노트북 Windows 11 에선 누수가 없었지만(50회 실측) 규약대로 둔다)

## 하이브리드 GPU 함정 (노트북 — 데스크탑에선 확인할 수 없다)
노트북(2026-11-17 전 개발 PC)은 노트북 화면이 **AMD 내장 GPU**, 외부 모니터가 **NVIDIA** 에 붙어 있었다(둘 다 실측). 지금 데스크탑은 하이브리드가 아니라 이 절의 동작을 재현할 수 없다 —
이 영역(`DisplayTopology` · `GpuAdapters` · `ScreenCapture` 의 안내)을 고치면 검증이 비는 것을 알린다.

- 출력이 어느 어댑터 아래로 열거되는지는 물리 연결이 아니라 **프로세스의 GPU 모드**가 정한다. 프로세스가 고성능(외장) 모드로 뜨면 노트북 화면(`DISPLAY1`)도 NVIDIA 아래로 보이고
  `DuplicateOutput` 이 `DXGI_ERROR_UNSUPPORTED`(0x887A0004)로 실패해 GDI 로 떨어진다. **코드 버그가 아니다**
- GPU 모드는 Windows 설정 → 디스플레이 → 그래픽의 앱별 지정이고 **실행 파일 경로별**이다(`HKCU\Software\Microsoft\DirectX\UserGpuPreferences` — `GpuPreference=1` 절전 · `2` 고성능 · `0` Windows에서 결정).
  exe 를 다른 폴더·PC 로 옮기면 다시 지정해야 한다. 앱은 이 레지스트리를 **읽기만** 한다
- 어느 지정이 맞는지는 HUD 대상 모니터가 붙은 GPU 에 달렸다(노트북 실측 2026-09-23 · 10-24):
  - 노트북 화면(AMD)을 HUD 하면 '절전'이 해결책이다 — 캡처는 AMD 에서 DXGI 로 되고 추론은 `SelectBestGpu` 가 고른 NVIDIA 에서 그대로 돈다(성능 카운터로 확인.
    DirectML 장치는 그 어댑터와 같은 장을 LUID 로 맞춘다 — CLAUDE.md '절대 건드리면 안 되는 것들' 1번. 성능 카운터 확인은 PCI ID 로 맞추던 때의 것이다). '고성능'은 노트북 화면을 깨뜨린다
  - NVIDIA 쪽 외부 모니터(주 모니터 2560×1440)를 HUD 하면 반대로 **'절전'이 DXGI 를 깨뜨린다**(GDI · HUD 33 FPS). 옛·새 ONNX Runtime 둘 다 같아 런타임과 무관했다
  - 지정이 없으면(Windows에서 결정) 10-24 엔 모니터마다 자기 GPU 아래로 열거돼 두 모니터 모두 DXGI 였다. 다만 9-23 엔 지정 없는 exe 가 외장 GPU 모드로 떴다 — 까닭은 미확인
    (외부 모니터가 어느 GPU 에 붙는지는 꽂은 단자 USB-C/HDMI 에 따라 달라질 수 있다 — 추정)
- DXGI 가 안 되면 상태바에 **할 일**을 짧게 띄우고, 자세한 단계와 **지금 실행 중인 exe 경로**(지정이 경로별이라)는 상태바 툴팁(`FallbackHelp`)에 둔다.
  문구는 `ScreenCapture.DescribeDxgiFailure` → `HybridGpuAdvice` **한 곳**에서 만든다. 권하는 지정은 모니터가 실제로 붙은 GPU 와 지금 지정에 따라 고른다:

  | 모니터가 붙은 GPU | 이 exe 의 지금 설정 | 상태바 |
  |---|---|---|
  | 저전력(노트북 화면) | '고성능' | `느림 — 그래픽 설정의 '고성능' 지정을 풀고 재시작` |
  | 저전력 | 없음 / Windows에서 결정 | `느림 — 그래픽 설정에서 이 앱을 '절전'으로 지정 후 재시작` |
  | 고성능(외부 모니터) | '절전' | `느림 — 그래픽 설정의 '절전' 지정을 풀고 재시작` |
  | 고성능 | 없음 / Windows에서 결정 | `느림 — 그래픽 설정에서 이 앱을 '고성능'으로 지정 후 재시작` |
  | 이미 그 GPU 로 지정됨 · GPU 하나 · 판별 실패 | — | `DXGI 불가: 0x887A0004 (원인 미상)` (툴팁에 모니터·GPU·판별·설정) |
- 판별(`DisplayTopology.cs` · `GpuAdapters`):
  - 모니터가 붙은 어댑터는 **`QueryDisplayConfig` 의 대상 어댑터 LUID** 로 안다 — 시스템 구성이라 프로세스 GPU 모드와 무관하다('절전' 프로세스에서도 NVIDIA 로 맞게 나온다).
    **`IDXGIFactory6.EnumAdapterByGpuPreference` 로 가르면 안 된다** — 지정 없는 프로세스에선 맞았지만 '절전' 프로세스에선 판별이 틀려 원인 미상으로 빠졌다(실측)
  - 저전력/고성능은 **내장 GPU 인지**로 가른다(`GpuAdapters.IsHighPerformance` — 추론 GPU 를 고르는 `SelectBestGpu` → `GpuAdapters.Best` 와 같은 함수).
    모든 어댑터의 내장 여부(DXCore `IsIntegrated`, LUID 로 맞춤)를 읽었고 내장·외장이 섞여 있으면 내장 = 저전력 · 외장 = 고성능(메모리 크기는 안 본다).
    그 밖(모두 같은 종류 · 하나라도 못 읽음 — dxcore.dll 은 Windows 10 2004+)엔 전용 VRAM 최대 = 고성능(같으면 모두). 추론 GPU 는 고성능 쪽 가운데 VRAM 최대, 같으면 먼저 열거된 것
  - 전용 VRAM 크기로만 가르지 않는 까닭: VGM·BIOS UMA 로 내장 GPU 의 `DedicatedVideoMemory` 를 외장 이상으로 잡으면 안내가 거꾸로 나오고 추론이 내장 GPU 로 옮겨 간다
  - DXCore 를 고른 까닭(노트북 실측): 판정 전체가 첫 호출 약 8 ms · 이후 약 2 ms 더 들 뿐이고 GPU 드라이버 DLL 을 올리지 않는다. D3D11 `UnifiedMemoryArchitecture` 는 어댑터마다
    장치를 만들어야 해 NVIDIA 280~480 ms, D3DKMT 의 HybridIntegrated/HybridDiscrete 는 하이브리드 짝 표시라 데스크톱 내장+외장에선 꺼질 수 있다(추정)
  - `GpuAdapters.Enumerate` 는 `Microsoft Basic Render Driver`(1414:008C)를 Software 깃발뿐 아니라 **이름·ID 로도** 뺀다(`IsSoftwareRenderer`) — 2026-12-05 데스크탑에서 평소의 WARP(깃발 있음) 말고
    깃발이 빈 것이 하나 더 열거됐고, 목록에 남으면 DXCore 로 내장 여부를 못 읽어 판정 전체가 VRAM 기준으로 내려간다(왜 생겼는지는 가르지 않았다).
    다른 Microsoft 어댑터는 가상 머신의 유일한 어댑터일 수 있어 건드리지 않는다
  - 점검은 `experiments/TrackerCheck gpu` — 돌리는 PC 의 실제 어댑터에서 내장 여부를 못 읽으면 실패하고(vtable 순번·IID 를 잘못 고쳐도 노트북에선 VRAM 기준이 같은 답을 내
    결과로는 안 드러난다), VGM·동률·외장 둘·못 읽음 등 합성 사례를 열거 순서 양쪽으로 본다. 확인 안 함: VGM 을 실제로 키운 PC
- `Test-ScreenHud.ps1` 은 GDI 를 [INFO] 로 보고하고, 안내가 있으면 툴팁(exe 경로·연결 GPU)과 **권하는 지정이 레지스트리의 지금 지정과 앞뒤가 맞는지**(같은 지정을 다시 권하거나 없는 지정을 풀라고 하지 않는지) 본다

## 캡처 복구
실행 중 복제를 잃으면 `DxgiScreenCapture.OnFailure` 가 실패를 가른다(실패를 삼키고 같은 장치로 다시 복제만 하면 화면 회전·장치 제거 뒤 `대기 (화면 변화 없음)` 에 머문다):
- **같은 장치로는 못 살린다** → 곧바로 `ScreenCaptureLostException`: 장치 제거(장치의 `DeviceRemovedReason` 이 실패, DEVICE_REMOVED/HUNG/RESET·DRIVER_INTERNAL_ERROR·D3DDDIERR_DEVICEREMOVED), 회전(`DisplayRotatedException`)
- **기다리면 된다** → 던지지 않고 같은 장치로 0.25초마다 다시 복제: ACCESS_LOST·E_ACCESSDENIED(잠금 화면·UAC 보안 데스크톱)·NOT_CURRENTLY_AVAILABLE·MODE_CHANGE_IN_PROGRESS·SESSION_DISCONNECTED.
  **던지지 말 것** — 잠긴 동안 장치째 새로 만들어도 DXGI 를 못 열어 장치 생성(0.2초)만 버리고, 같은 장치로 다시 복제하면 풀리자마자 이어진다
- **UNSUPPORTED·모르는 실패** → 화면 모드·데스크톱 전환 중에도 잠깐 나서(DuplicateOutput 문서가 '예상되는 오류'로 다룬다) 프레임 없이 3초(`FailureGraceMs`) 넘게 이어질 때만 던진다

던진 뒤와 그 둘레:
- `ScreenLoop` 이 같은 루프 스레드에서 해제하고 모니터를 장치 이름으로 다시 읽어 새로 만든다. **DXGI 를 쓴 적 있는 HUD 는 `DxgiScreenCapture` 를 바로 연다**
  (`ScreenCapture.Create` 는 DXGI 가 안 되면 곧바로 GDI 라, 잠긴 동안 다시 만들면 GDI 로 떨어진다). 생성 실패는 `ClassifyCreateFailure` 로 가른다 —
  기다리면 될 것(Wait)은 캡처 없이 0.5·1·2초 뒤 2초마다 다시 열고(그때마다 장치를 새로 만든다 — 0.2초씩), 잠깐일 수도 있는 것(Grace: UNSUPPORTED·장치 생성 실패·출력 못 찾음)은 3초까지 그렇게 기다리며,
  회전(Fallback)이나 Grace 초과면 사유가 붙은 GDI(`ScreenCapture.Fallback`). 처음부터 GDI 였던 HUD 는 `ScreenCapture.Create` 로 만든다(GDI 까지 실패하면 0.5·1·2·4초 뒤 5초마다)
- GDI 로 떨어져도 DXGI 를 쓴 적 있으면 3초마다 DXGI 를 다시 열어 본다(TDR 끝, 0°↔180° 회전 되돌림). `D3D11CreateDevice` 가 한 번에 0.18~0.24초라 그동안 루프가 멈춰서
  장치까지 만든 시도마다 간격을 두 배로(30초까지). 처음부터 GDI 면(환경 탓) 다시 시도하지 않는다
- 루프는 1초마다 `GetMonitors`(약 10 µs)로 대상 모니터를 장치 이름으로 확인한다. 영역(X·Y·W·H)이 바뀌면 오버레이·무시 영역·상태바를 새 좌표로 맞추고, 캡처는 GDI 만 새로 만든다 —
  DXGI 는 모드가 바뀌면 다시 복제하며 해상도를 따라가고 회전은 상실로 온다. 모니터가 없어지면 `모니터 연결 끊김` 을 띄우고 돌아오면 다시 만든다
- **갓 만든 DXGI 복제의 첫 프레임은 검은 화면이다**(`LastPresentTime` 0·`AccumulatedFrames` 0·모든 화소 0 — 2026-10-31 8회 실측) → 건너뛴다. 그래서 새 DXGI 캡처는 화면이 바뀌어야
  첫 화면을 준다. 기다리면 될 끊김 동안엔 오버레이 박스를 지우지 않는다(지우면 풀린 뒤 화면이 그대로일 때 안 돌아온다)
- **FPS 칸 문제 표시**: 캡처가 끊긴 채(`IScreenCapture.Interruption`)·캡처 예외·검출 예외가 1초 넘게 이어지면 `캡처 끊김 (재연결 중)`·`캡처 오류 (재시도 중)`·`검출 오류 (재시도 중)`,
  캡처 자체가 없으면 곧바로 `모니터 연결 끊김`·`캡처 끊김 (재연결 중)`. 자세한 사유는 툴팁. 끊김·모니터 없음은 경고 색, 캡처·검출 오류는 위험 색으로 띄운다(`PostHudProblem` — 걷으면 원래 색).
  오류·모니터 없음은 옛 박스를 지우고, 떠 있는 동안 `RenderHudLatest` 는 밀려 온 옛 결과를 그리지 않는다
- 검출이 실패한 화면은 물러났다가(0.5·1·2초, 그 뒤 5초마다) 마지막 화면으로 다시 검출한다(정지 화면이면 새 화면이 안 와서). 재개·재검출의 강제 캡처는 캡처가 끊긴 동안 미룬다
- 남은 것: 추론 GPU 의 장치가 제거되면(TDR) `검출 오류` 로 드러나지만 추론 세션(`_yolo`)은 다시 만들지 않는다 — 앱을 다시 시작해야 한다

## 상태바 칸
- 상태 문구는 최소 창 폭(900)에서도 다 보이는 길이로 둔다(넘치면 "…"). 최소 폭에서 HUD 의 상태 문구 칸은 575px 이고 가장 긴 HUD 문구
  `… · 캡처 GDI (느림 — 그래픽 설정에서 이 앱을 '고성능'으로 지정 후 재시작)` 가 568px 다(UIA 실측 — 2026-11-02 노트북)
- **FPS·검출 칸은 폭을 고정한다**(`MinWidth` — `App.xaml` 의 `Status…Width`, 숫자는 Tabular): 오른쪽 끝에 붙은 StackPanel 이라 한 칸이 넓어지면 그 왼쪽 칸(해상도 · 장치 진행 `Txt_Device`)이 모두 밀린다.
  FPS 칸은 모드에 따라 폭이 다르다(`ApplyModeToUi` — HUD 에선 숫자와 번갈아 뜨는 '대기 (화면 변화 없음)' 113px 에 맞춘다). 폭을 잰 근거는 `MainWindow.xaml` 의 상태바 주석
- 숫자 칸을 고정폭 글꼴로 바꾸지 말 것(상태 문구 칸이 16px 좁아져 가장 긴 문구가 다시 잘린다). FPS 칸에 띄우는 문제 문구(위 '캡처 복구')는 113px 이하로 둔다(넘으면 최소 창 폭에서 HUD 상태 문구를 가린다)

## "스스로 새 화면을 만드는" 고리 — 정지 화면에서 GPU 가 쉬게 하는 장치들
DXGI 는 캡처에서 제외된 오버레이나 앱 자신의 UI 가 바뀌어도 "새 화면"을 준다. 방치하면 추론 → 다시 그리기 → 새 화면 → 추론이 초당 100회 이상 무한 반복한다(실측). 그래서:
1. `BoxLayer.Update` 는 **보이는 결과가 같으면 다시 그리지 않는다**(`LooksSame`: 0.5px(오버레이 DIP)·신뢰도 소수 둘째 자리 기준. 클래스별 개수 범례도 박스에서만 나와서 같이 걸러진다).
   개수·배율이 같으면 **i번째끼리** 비교하므로 같은 박스라도 순서가 바뀌면 다시 그린다. 고리가 멈추는 건 같은 입력에 같은 순서를 내는 결정적 추론 덕분이라,
   결과 순서를 흔드는 처리(병렬 병합·정렬)나 비결정적 EP 를 넣으면 다시 돈다(NPU 가 결정적인지는 확인 안 함)
2. 상태바(`StatusBarPanel`) 영역을 `_hudIgnoreRegion` 으로 캡처에 넘겨, **변경 사각형(dirty/move rects)이 모두 그 안이면 새 화면으로 치지 않는다** — 메인 창이 HUD 대상 모니터에 있을 때(단일 모니터면 항상) 필요하다.
   그래서 자주 바뀌는 표시는 `StatusBarPanel` 안에만 둔다
3. HUD 상태바 텍스트는 **초당 4회**로 제한하고, 1초 넘게 새 화면이 없으면 `대기 (화면 변화 없음)` 을 띄운다

## 지연 처리
캡처 루프는 UI 를 **기다리지 않는다**. `_latestDets` 등에 최신 결과만 덮어쓰고 `Interlocked.Exchange(ref _uiUpdatePending, 1)` 로 중복 디스패치를 막는 latest-wins 방식이다.
UI 콜백은 **맨 앞에서** 깃발을 0 으로 내린 뒤 `_latestDets` 를 읽는다 — 다 그린 뒤에 내리면 읽은 뒤~내리기 전에 온 결과가 다음 새 화면까지 묻힌다
(화면이 그대로 멈추면 낡은 박스가 계속 남는다). 같은 결과를 두 번 그려도 `LooksSame` 이 거른다.
HUD FPS = 1 / (화면 획득 → 검출 완료) — 새 화면을 기다린 시간은 빼고 잰다. 즉 **FPS 의 역수 ≈ 박스 지연**.

## 성능 실측치

**데스크탑 · 지금 모델(10클래스 YOLO26m 1280×736)** (2026-12-08, 배포본 `faf0df0`, RTX 5060 Ti · 주 모니터 1920×1080 · DXGI):
화면 구석에 색이 쉬지 않고 바뀌는 작은 창(맨 위)을 띄워 새 화면이 끊이지 않게 하고, HUD 를 켠 뒤 3초를 버리고 15초 동안 `Txt_InferenceFps` 를 0.25초마다 읽은 중앙값 — 앱을 새로 띄워 3회씩
(임시 스크립트. 표본이 실행마다 58개씩 고르게 모였다):

| 추론 장치 | HUD FPS (실행별 중앙값) | 박스 지연 ≈ 역수 |
|---|---|---|
| GPU (DirectML — `--gpu`) | **39.5** (39.6 · 39.5 · 39.5, 최소 36.5 · 최대 41.1) | 약 25 ms |
| TensorRT FP16 (기본 장치) | **104.0** (104.0 · 103.9 · 104.9, 최소 97.3 · 최대 108.1) | 약 10 ms |

같은 날 파일 재생 처리 FPS(720p `test1.mp4`, 같은 배포본 — `Measure-Fps.ps1`)는 DirectML 37.8 · 33.3(앞뒤 두 묶음) · TensorRT 81.6 이었다 — HUD 쪽이 조금 빠른 까닭은 가르지 않았다.

**UI 테스트가 보고하는 HUD FPS 는 벤치마크로 쓰지 말 것**: 정지에 가까운 화면에선 새 프레임이 몇 장 안 와서 워밍업이 섞인 평균이 수렴하지 않는다(같은 실행에서 14.8 → 31.5 처럼 들쭉날쭉).
재려면 위처럼 새 화면이 끊이지 않게 한다.

소스가 모델 입력(1280×736)에 들어가는 배율: HUD 2560×1440 은 0.5배, 1920×1080 은 0.667배(1280×720 — 위아래 8px 여백), 720p 는 1.0배(줄이지 않는다), test5(1280×854)는 0.862배(1103×736),
4:3 1280×960 은 0.767배. 소스 비율에 따라 세션을 나눠 두지 않는다 — 모델 하나로 두고 SAHI 타일을 모델 입력 크기에 맞춘다.

**그때 노트북 · YOLO26s 640×640** (2026-09-11, RTX 5060 Laptop — 지금 구조(DXGI 캡처 · 정지 화면 대기)를 고른 근거로만 남긴다. 지금 모델의 속도가 아니다):

| 항목 | 최적화 전 | 최적화 후 |
|---|---|---|
| HUD (앱 실측, 2560×1440) | 29 FPS | ~104 FPS (DXGI) |
| 화면 캡처 1회 (2560×1440 / 1920×1080) | GDI 21.3 / 14.7 ms | DXGI 복사+매핑 2.15 / 0.75 ms |
| 정지 화면에서 추론 | 계속 (~30회/s) | 0회/s (대기) |
| 추론 (DirectML, 1회 — YoloDotNet 경로 전체라 `session.Run` 만 잰 값과 견줄 수 없다) | ~11 ms | (동일) |

DXGI 와 GDI 캡처는 같은 영역에서 **화소가 완전히 같았고** 검출 결과도 11/11 일치(IoU 1.000)였다 — GDI 로 떨어져도 느릴 뿐 결과는 같다.

**측정으로 기각된 아이디어 — 다시 제안하지 말 것** (2026-09-11 노트북 · YOLO26s):
- 추론 전 긴 변 640 으로 선축소: 추론 10.82 → 10.51 ms(효과 없음)이고 검출 결과가 달라졌다(10개 중 9개만 일치, IoU 0.899). YoloDotNet 기본 리사이즈(`Proportional` + `Nearest`)가 이미 싸던 때의 판단이다.
  지금 앱이 레터박스를 직접 만드는 것(아래 '입력 축소')은 조건이 다르다 — 속도가 아니라 정확도 때문이고, 학습과 같은 쌍선형에 박스를 그린 자리 그대로 되돌린다
- GDI `CAPTUREBLT` 플래그 제거: 효과 없음
- 캡처 버퍼 알파 채널 보정: 불필요. 알파=0 버퍼를 넣어도 검출 결과가 같다(`SKAlphaType.Opaque` 로 넘긴다)

남은 개선 후보(미구현): 모션 예측 외삽(비용 거의 0, 방향 전환 시 오버슈트).

## 입력 축소 — OpenCV 쌍선형 레터박스 (`YoloLetterbox.cs` — 속도가 아니라 정확도)
- **까닭**: Ultralytics 는 학습·검증 모두 쌍선형(`cv2.INTER_LINEAR`)으로 줄이는데, YoloDotNet 4.2.0 에 맡기면 기본값이 Nearest 다(`ImageConfig.DefaultSamplingOptions` —
  `YoloOptions.SamplingOptions` 의 XML 문서 주석은 Linear 라고 잘못 적혀 있다)
- **지금**: 레터박스를 OpenCV `INTER_LINEAR` 로 직접 만들어 넘긴다. 검출이 모두 지나는 `DetectBgra` 한 곳이라 파일·카메라·HUD·SAHI 가 같이 쓴다. 모델 입력 크기 그대로라 YoloDotNet 은 배율 1 로 그린다 —
  그래서 `YoloOptionsFor` 가 넘기는 `InputSampling`(YoloDotNet 쪽 쌍선형)은 듣지 않는다(대비로 남겼다). 크기 규칙은 YoloDotNet 과 같다: 모델보다 작은 이미지는 키우지 않고 가운데 · 아니면 비율 유지 `(int)(w·s + 0.5)` · 검은 여백
- **박스 +0.5 를 빼지 말 것**: YoloDotNet 은 좌표를 정수로 내린다(`ObjectDetectionModuleV26` 의 `(int)((x − xPad) × gain)` — 평균 −0.5 px). 박스가 레터박스 좌표의 정수로 오니 +0.5 하고
  그린 자리 그대로의 여백·배율로 되돌린다. 대가는 정수 칸이 원래 크기에서 배율의 역수만큼 커지는 것이다(640 입력 때 720p 2 px · 1440p 4 px — 실수 좌표였다면 AP 0.6725, 아래 0.6658 과의 차 0.007 이 그 몫)
- **정확도**(2026-11-05 노트북 · 그때 배포 모델 YOLO26s 640×640 — 데이터셋 시험 분할 973장을 앱 코드 그대로: `TrackerCheck testsplit` 이 같은 `YoloLetterbox.cs` 를 링크해 검출하고 `eval_test.py --app-json` 이 채점):
  AP **0.6555(Nearest) → 0.6602(YoloDotNet 쌍선형) → 0.6658(지금 방식)**, 작은 물체 AP 0.364 → 0.373 → 0.388(그때 루트 모델도 0.8080 → 0.8134 → 0.8250). 앞 걸음의 몫은 입력 보간, 뒤 걸음의 몫은 박스 좌표다.
  **+0.5 를 빼면 0.6535 로 YoloDotNet 쌍선형보다도 나빠진다**(흉내로 잼). 자세한 건 `experiments/RfDetrBench/README.md` '앱의 쌍선형 축소'
- **비용**(같은 날 · 같은 조건): YoloDotNet(Skia) 쌍선형은 한 번에 1.5~2.2 ms 라 파일 재생 처리 FPS 가 8% 떨어졌고(Nearest 93.1 · 92.1 → 85.2 · 85.2), OpenCV 레터박스는 Nearest 와 같다(93.4 · 92.6 —
  `Measure-Fps`, test1.mp4, Debug). OpenCV 축소·복사는 0.08~0.17 ms 이고, 모델 입력과 같은 크기(SAHI 타일)는 원본 그대로 복사된다. 검출 한 번의 시간은 `TrackerCheck inputbench` 로 잰다
- **도구와 같은 입력**: NPU 짝의 보정(`tools/npu_quantize.py` — 메타데이터 `npu_resize = linear`)·NpuBench·`eval_test.py --yolo-resize linear --yolo-no-upscale` 의 입력이 앱과 같은 규칙·같은 보간이다
- **결정성 그대로** — 같은 입력은 비트 단위로 같은 검출이다(같은 프레임 50번 × 두 크기, 시험 분할 25장 × 두 모델). 위 '고리' 1번(`LooksSame`)이 기대는 성질.
  레터박스 버퍼는 다시 쓰므로 `_yoloLock` 안에서만 쓴다(CLAUDE.md '동시성 규칙')

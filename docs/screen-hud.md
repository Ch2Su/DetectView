# 화면 HUD

> CLAUDE.md 에서 옮긴 절이다(2026-11-05 — CLAUDE.md 가 매 세션 컨텍스트를 너무 많이 차지해서 내용은 글자 그대로 옮기고, CLAUDE.md 에는 같은 제목으로 요약·꼭 지킬 규칙만 남겼다).
> 본문의 '위'·'아래'·'○○ 절'이 가리키는 곳은 이 문서나 CLAUDE.md, 또는 다른 `docs/` 문서다 — CLAUDE.md 의 '자세한 문서' 표에서 찾는다. 새로 알게 된 실측·경과는 여기에 더한다.

## 도메인 지식 — 화면 HUD

### 오버레이
- 오버레이 창: `WS_EX_TRANSPARENT`(클릭 통과) + `WS_EX_LAYERED` + `WS_EX_TOOLWINDOW`(Alt+Tab 숨김)
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` — **이게 없으면 그린 박스가 다시 캡처되어 피드백 루프**가 생긴다. DXGI·GDI 캡처 모두에서 제외됨을 실측 확인
- 창 배치는 WPF `Left/Top`(DIP)이 아니라 **`SetWindowPos` 물리 픽셀**로 한다. 혼합 DPI 다중 모니터에서 어긋나기 때문. HWND 생성 전 호출에 대비해 `_pendingBounds` 로 지연 적용
- `AllowsTransparency=True` 창은 비싸다. 박스마다 요소를 만들지 않고 `BoxLayer.OnRender` **한 번에 전부** 그린다(모니터 왼쪽 위 클래스별 개수 범례 포함 — 아래 "화면 디자인"). Pen/Brush 는 `App.xaml` 의 `Box.*` 로 처음 그릴 때 한 번 만들어 얼려 둔다(`BoxLayer.Theme`, 화면 배율이 바뀌면 다시)

### 캡처 (DXGI Desktop Duplication, 대체 경로 GDI)
- `DuplicateOutput` 은 **그 모니터가 연결된 어댑터**의 D3D11 장치로만 호출 가능하다. 모니터 장치 이름(`\\.\DISPLAYn`)으로 출력을 찾아 그 어댑터에 장치를 만든다. 이 PC는 하이브리드라 노트북 화면은 **AMD 내장 GPU**, 외부 모니터는 **NVIDIA** 에 붙어 있다 — 추론 GPU(NVIDIA)와 캡처 GPU가 다를 수 있다 (두 경우 모두 실측 확인)
- **하이브리드 GPU 함정**: 출력이 어느 어댑터 아래로 열거되는지는 물리 연결이 아니라 **프로세스의 GPU 모드**가 정한다.
  프로세스가 고성능(외장) GPU 모드로 뜨면 노트북 화면(`DISPLAY1`)도 NVIDIA 아래로 보이고, `DuplicateOutput` 이
  `DXGI_ERROR_UNSUPPORTED`(0x887A0004)로 실패해 GDI 로 떨어진다. **코드 버그가 아니다.**
  - **해결: Windows 설정 → 디스플레이 → 그래픽에서 `DetectView.exe` 를 "절전"으로** (검증됨, 2026-09-23).
    캡처는 AMD 에서 DXGI 로 되고, 추론은 `SelectBestGpu` 가 고른 NVIDIA 에서 그대로 돈다
    (9/23 엔 어댑터 번호로 골랐고, 10/24 Windows ML 교체 뒤엔 PCI 벤더·장치 ID 로 DirectML 장치를 맞춘다 — 1번 항목)
    (성능 카운터: NVIDIA 11% · AMD 1.7% 는 UI 렌더링뿐, YOLO26s 파일 재생 ~98 FPS)
  - 이 설정은 **실행 파일 경로별**이다(`HKCU\Software\Microsoft\DirectX\UserGpuPreferences`, `GpuPreference=1` 절전 · `2` 고성능 · `0` Windows에서 결정).
    `publish\DetectView.exe` 는 9/23 부터 '절전'이었다가 **2026-10-24 저녁 사용자가 'Windows에서 결정'(`0`)으로 바꿨다**
    (외부 모니터 HUD 가 '절전'에서 GDI 로 떨어져서). exe 를 다른 폴더·PC 로 옮기면 다시 설정해야 한다
  - 설정이 없는 실행 파일이 9/11 엔 내장 GPU 모드(DXGI 정상), 9/23 엔 외장 GPU 모드로 떴다 — 기본 동작이 바뀐 이유는 미확인
  - **반대 사례 (2026-10-24 실측): HUD 대상이 NVIDIA 쪽 외부 모니터면 '절전'이 오히려 DXGI 를 깨뜨린다.**
    모니터 0 = 주 모니터 `DISPLAY6`(2560×1440, 외부)일 때 `publish`('절전')에서는 옛 런타임 exe·새 런타임 exe **둘 다** GDI(HUD 33 FPS).
    설정이 없는 exe(`bin\Debug`·scratchpad 배포본, 두 런타임 모두)는 같은 모니터에서 DXGI 였다 → 런타임과 무관하고 GPU 모드 탓이다.
    즉 '절전'은 노트북 화면(AMD)을 HUD 할 때의 해결책이고, '고성능'은 반대로 노트북 화면을 깨뜨린다(9/23).
    **설정이 없으면(Windows에서 결정) 10/24 엔 모니터마다 자기 GPU 아래로 열거돼 두 모니터 모두 DXGI 였다.**
    외부 모니터가 어느 GPU 에 붙는지는 꽂은 단자(USB-C/HDMI)에 따라 달라질 수 있다 — 9/11 과 9/23 의 차이도 이것일 수 있다 (추정, 미확인)
  - DXGI 가 안 되면 상태바에 **할 일**을 짧게 표시하고, 자세한 단계와 **지금 실행 중인 exe 경로**(설정이 경로별이라)는 상태바 툴팁(`FallbackHelp`)에 둔다.
    문구는 `ScreenCapture.DescribeDxgiFailure` → `HybridGpuAdvice` 한 곳에서 만든다. **권하는 설정은 모니터가 실제로 붙은 GPU 와 지금 설정에 따라 고른다** (2026-10-24):
    | 모니터가 붙은 GPU | 이 exe 의 지금 설정 | 상태바 |
    |---|---|---|
    | 저전력(노트북 화면) | '고성능' | `느림 — 그래픽 설정의 '고성능' 지정을 풀고 재시작` |
    | 저전력 | 없음 / Windows에서 결정 | `느림 — 그래픽 설정에서 이 앱을 '절전'으로 지정 후 재시작` |
    | 고성능(외부 모니터) | '절전' | `느림 — 그래픽 설정의 '절전' 지정을 풀고 재시작` (10/24 실제로 나온 안내) |
    | 고성능 | 없음 / Windows에서 결정 | `느림 — 그래픽 설정에서 이 앱을 '고성능'으로 지정 후 재시작` |
    | 이미 그 GPU 로 지정됨 · GPU 하나 · 판별 실패 | — | `DXGI 불가: 0x887A0004 (원인 미상)` (툴팁에 모니터·GPU·판별·설정) |
  - 판별은 `DisplayTopology.cs`: 모니터가 붙은 어댑터는 **`QueryDisplayConfig` 의 대상 어댑터 LUID**(시스템 구성이라 프로세스 GPU 모드와 무관 — '절전' 프로세스에서도 NVIDIA 로 맞게 나옴),
    저전력/고성능은 **내장 GPU 인지**로 가른다(`GpuAdapters.IsHighPerformance` — 추론 GPU 선택 `SelectBestGpu` → `GpuAdapters.Best` 와 같은 함수). 지금 설정은 레지스트리를 **읽기만** 한다.
    모든 어댑터의 내장 여부(DXCore `IsIntegrated`, LUID 로 맞춤)를 읽었고 내장·외장이 섞여 있으면 내장 = 저전력·외장 = 고성능(메모리 크기는 안 봄).
    그 밖(모두 같은 종류·하나라도 못 읽음 — dxcore.dll 은 Windows 10 2004+)엔 예전처럼 전용 VRAM 최대 = 고성능(같으면 모두). 추론 GPU 는 고성능 쪽 중 VRAM 최대, 같으면 먼저 열거된 것.
    예전엔 전용 VRAM 크기로만 갈라서, VGM·BIOS UMA 로 내장 GPU 의 `DedicatedVideoMemory` 를 외장 이상으로 잡으면 안내가 거꾸로 나오고 추론이 내장 GPU 로 옮겨 갔다
    (이슈 #3, 2026-10-31 수정). 점검은 `experiments/TrackerCheck gpu` — 이 PC 의 실제 어댑터에서 내장 여부를 못 읽으면 실패하고(vtable 순번·IID 를 잘못 고쳐도 이 PC 에선
    VRAM 기준이 같은 답을 내 결과로는 안 드러난다), VGM·동률·외장 둘·못 읽음 등 합성 사례를 열거 순서 양쪽으로 본다.
    2026-12-05 데스크탑(RTX 5060 Ti 두 장)에서 이 실제 어댑터 점검이 실패했다 — DXGI 가 `Microsoft Basic Render Driver`(1414:008C)를 둘 열거했는데 평소의 WARP(Software 깃발) 말고
    LUID 가 다른 하나는 깃발이 비어 있어 목록에 들어갔고, DXCore 로 내장 여부를 못 읽자 판정 전체가 VRAM 기준으로 내려갔다(이 PC 에선 답이 같아 드러나지 않음 — 왜 생겼는지는 가르지 않음).
    `Enumerate` 가 그 이름·ID 를 깃발 없이도 뺀다(`IsSoftwareRenderer` — 다른 Microsoft 어댑터는 가상 머신의 유일한 어댑터일 수 있어 건드리지 않음). 고친 뒤 점검 통과 · `Test-ScreenHud`·`Test-NpuSwitch` 통과.
    DXCore 를 고른 이유(이 PC 콘솔 실측, 후보 셋 다 AMD 내장 · NVIDIA 외장): 판정 전체가 옛 코드보다 첫 호출 약 8 ms·이후 약 2 ms 더 들고 GPU 드라이버 DLL 을 안 올린다.
    D3D11 `UnifiedMemoryArchitecture` 는 어댑터마다 장치를 만들어야 해 NVIDIA 280~480 ms, D3DKMT 의 HybridIntegrated/HybridDiscrete 는 하이브리드 짝 표시라
    데스크톱 내장+외장에선 꺼질 수 있다(추정). 확인 안 함: VGM 을 실제로 키운 PC.
    `IDXGIFactory6.EnumAdapterByGpuPreference` 로 가르면 안 된다 — 설정 없는 프로세스에선 맞았지만 '절전' 프로세스에선 판별이 틀려 원인 미상으로 빠졌다(실측)
  - 상태바는 최소 창 폭(900)에서도 다 보이는 길이로 유지할 것 (넘치면 `TextTrimming` 으로 "…" 처리).
    **FPS·검출 칸은 폭을 고정한다**(2026-11-02 사용자 요청 — 'FPS 나 검출 숫자가 변할 때마다 다른 글자들도 이동'): 오른쪽 칸들은 오른쪽 끝에 붙은 StackPanel 이라 한 칸이 넓어지면
    그 왼쪽 칸(해상도·NPU 진행)이 모두 밀렸다. 이제 두 칸에 `MinWidth`(App.xaml `Status…Width`)를 주고, 숫자는 `Typography.NumeralAlignment="Tabular"`
    (이 글꼴은 12px Display 에서 '1' 이 '8' 보다 1px 좁아 자릿수가 같아도 FPS 글자 폭이 흔들렸다 — '검출 N' 처럼 한글 뒤 숫자는 맑은 고딕이라 안 듣지만 칸이 고정이라 상관없다).
    FPS 칸(오른쪽 맞춤)은 **모드에 따라 폭이 다르다**(`ApplyModeToUi`): 파일·카메라 50(숫자 '999.9 FPS' 49px), HUD 114(그 자리에 숫자와 번갈아 뜨는 '대기 (화면 변화 없음)'·'캡처 끊김 (재연결 중)' 등 113px).
    처음엔 113 하나로 고정했는데 파일 재생 중 해상도와 FPS 사이가 비어 사용자가 줄여 달라고 했다 — 숫자 폭 하나로만 두면 HUD 에서 대기 문구가 뜰 때마다 밀린다.
    검출 칸은 46('검출 999' 45px). 폭은 잰 값 + 화면 배율 반올림 여유 1px. 그보다 넓은 글자('검출 N (SAHI)' 76px)가 올 때만 칸이 넓어진다.
    UIA 로 4초 동안 0.2초마다 잰 칸 왼쪽 끝: 고치기 전 FPS 3~4가지·해상도 3~5가지·검출 3가지 → 고친 뒤 모두 1가지 (파일 재생·HUD 둘 다).
    최소 폭에서 상태 문구 칸은 HUD **575px**·파일 재생 645px(UIA 실측, HUD 는 1920×1080 — FPS 칸이 HUD 에선 늘 가장 넓을 때와 같다) — 가장 긴 HUD 문구
    `… · 캡처 GDI (느림 — 그래픽 설정에서 이 앱을 '고성능'으로 지정 후 재시작)`(568px)까지 들어간다. 11-01 개편 뒤엔 585px(FPS 칸이 가장 넓고 검출 두 자리일 때 — 검출 칸 고정으로 7px,
    해상도 숫자 Tabular·FPS 여유로 3px 줄었다), 개편 전엔 칸이 568px 라 이 문구만 598px 로 말줄임됐다.
    상태바 숫자 칸을 고정폭 글꼴로 바꾸면 16px 좁아져(552px) 다시 잘린다 — 그래서 숫자도 UI 글꼴이고 같은 폭은 Tabular 로 맞춘다
    테스트(`Test-ScreenHud.ps1`)는 GDI 를 [INFO] 로 보고하고, 안내가 있으면 툴팁(exe 경로·연결 GPU)과 **권한 설정이 레지스트리의 지금 설정과 앞뒤가 맞는지**(같은 설정을 다시 권하거나 없는 지정을 풀라고 하지 않는지) 확인한다
- DXGI 는 **화면이 바뀔 때만** 프레임을 준다 → `TryCapture` 가 `null` 이면 추론을 건너뛰고 이전 박스를 유지. `LastPresentTime == 0` 은 마우스만 움직인 것
- 반환 `Mat` 은 매핑된 스테이징 텍스처를 감싼 것이라 **다음 `TryCapture` 호출 전까지만 유효**. `ReleaseFrame` 은 복사 직후 바로 한다
- 일시정지 → 재개 시 `_hudForceRefresh` 로 마지막 화면을 다시 검출한다 (정지 화면이면 새 프레임이 오지 않아 지운 박스가 안 돌아옴).
  `TryCapture(forceLatest)` 는 새 화면을 기다리지 않고 매핑해 둔 마지막 화면을 곧바로 다시 준다(`Redelivered` = true). 예전엔 먼저 100 ms 동안 새 화면을 기다려
  그사이 바뀐 화면(재개 버튼 글자 등)을 돌려줘서 강제 경로가 깨져도 드러나지 않았다(이슈 #11). 마지막 화면이 아직 없으면(갓 만든 복제) 보통처럼 기다리고, GDI 는 매번 새로 캡처한다
- 회전 디스플레이·원격 데스크톱 등 DXGI 불가 환경은 `ScreenCapture.Create` 가 GDI 로 대체. 상태바에 `· 캡처 DXGI/GDI` 표시
- **캡처 복구 (2026-10-31, 이슈 #1)** — 예전엔 실행 중 복제를 잃으면 처음 만든 장치로 250 ms 마다 다시 복제만 하고 실패를 삼켜서, 화면 회전·장치 제거(TDR·드라이버 업데이트) 뒤
  `대기 (화면 변화 없음)` 에 머물렀고 추론 예외도 화면에 드러나지 않았다. 지금은 `DxgiScreenCapture.OnFailure` 가 실패를 가른다:
  - 같은 장치로는 못 살린다 → 곧바로 `ScreenCaptureLostException`: 장치 제거(`GetDeviceRemovedReason` 실패, DEVICE_REMOVED/HUNG/RESET·DRIVER_INTERNAL_ERROR·D3DDDIERR_DEVICEREMOVED), 회전(`DisplayRotatedException`)
  - 기다리면 된다 → 던지지 않고 같은 장치로 0.25초마다 다시 복제: ACCESS_LOST·E_ACCESSDENIED(잠금 화면·UAC 보안 데스크톱)·NOT_CURRENTLY_AVAILABLE·MODE_CHANGE_IN_PROGRESS·SESSION_DISCONNECTED.
    **던지지 말 것** — 잠긴 동안 장치째 새로 만들어도 DXGI 를 못 열어 장치 생성(0.2초)만 버리고, 같은 장치로 다시 복제하면 풀리자마자 이어진다
  - UNSUPPORTED·모르는 실패: 화면 모드·데스크톱 전환 중에도 잠깐 나서(DuplicateOutput 문서가 '예상되는 오류'로 다룬다) 프레임 없이 3초(`FailureGraceMs`) 넘게 이어질 때만 던진다
  - 던지면 `ScreenLoop` 이 같은 루프 스레드에서 해제하고 모니터를 장치 이름으로 다시 읽어 새로 만든다. **DXGI 를 쓴 적 있는 HUD 는 `DxgiScreenCapture` 를 바로 연다**
    (`ScreenCapture.Create` 는 DXGI 가 안 되면 곧바로 GDI 라, 잠긴 동안 다시 만들면 GDI 로 떨어졌다). 생성 실패는 `ClassifyCreateFailure` 로 가른다 —
    기다리면 될 것(Wait)은 캡처 없이 0.5·1·2초 뒤 2초마다 다시 열고, 잠깐일 수도 있는 것(Grace: UNSUPPORTED·장치 생성 실패·출력 못 찾음)은 3초까지 그렇게 기다리며,
    회전(Fallback)이나 Grace 초과면 사유가 붙은 GDI(`ScreenCapture.Fallback`). 처음부터 GDI 였던 HUD 는 `ScreenCapture.Create` 로 만든다(GDI 까지 실패하면 0.5·1·2·4초 뒤 5초마다)
  - GDI 로 떨어져도 DXGI 를 쓴 적 있으면 3초마다 DXGI 를 다시 열어 본다(TDR 끝, 0°↔180° 회전 되돌림). `D3D11CreateDevice` 가 한 번에 0.18~0.24초라 그동안 루프가 멈춰서
    장치까지 만든 시도마다 간격을 두 배로(30초까지). 처음부터 GDI 면(환경 탓) 다시 시도하지 않는다
  - 루프는 1초마다 `GetMonitors`(약 10 µs)로 대상 모니터를 장치 이름으로 확인한다. 영역(X·Y·W·H)이 바뀌면 오버레이·무시 영역·상태바를 새 좌표로 맞추고(예전엔 해상도를 바꾸면
    오버레이가 옛 크기로 남았다), 캡처는 GDI 만 새로 만든다 — DXGI 는 모드가 바뀌면 다시 복제하며 해상도를 따라가고 회전은 상실로 온다. 모니터가 없어지면 `모니터 연결 끊김` 을 띄우고 돌아오면 다시 만든다
  - **갓 만든 DXGI 복제의 첫 프레임은 검은 화면이다** (`LastPresentTime` 0·`AccumulatedFrames` 0·모든 픽셀 0 — 10-31 8회 실측) → 건너뛴다. 그래서 새 DXGI 캡처는 화면이 바뀌어야
    첫 화면을 준다. 기다리면 될 끊김 동안엔 오버레이 박스를 지우지 않는다(지우면 풀린 뒤 화면이 그대로일 때 안 돌아온다)
  - **FPS 칸 문제 표시**: 캡처가 끊긴 채(`IScreenCapture.Interruption`)·캡처 예외·검출 예외가 1초 넘게 이어지면 `캡처 끊김 (재연결 중)`·`캡처 오류 (재시도 중)`·`검출 오류 (재시도 중)`,
    캡처 자체가 없으면 곧바로 `모니터 연결 끊김`·`캡처 끊김 (재연결 중)`. 자세한 사유는 툴팁. 문구 폭은 최소 창 폭에서 HUD 상태를 가리지 않게 '대기 (화면 변화 없음)'(113px — 11-01 개편 뒤 상태바 글꼴, 옛 맑은 고딕은 116px) 이하.
    끊김·모니터 없음은 경고 색, 캡처·검출 오류는 위험 색으로 띄운다(`PostHudProblem` — 걷으면 원래 색).
    오류·모니터 없음은 옛 박스를 지우고, 떠 있는 동안 `RenderHudLatest` 는 밀려 온 옛 결과를 그리지 않는다
  - 검출이 실패한 화면은 물러났다가(0.5·1·2초, 그 뒤 5초마다) 마지막 화면으로 다시 검출한다(정지 화면이면 새 화면이 안 와서). 재개·재검출의 강제 캡처는 캡처가 끊긴 동안 미룬다
  - 남은 것: 추론 GPU 의 장치가 제거되면(TDR) `검출 오류` 로 드러나지만 추론 세션(`_yolo`)은 다시 만들지 않는다 — 앱을 다시 시작해야 한다.
    DXGI 다시 열기를 기다리는 동안(드문 경우 — 장치 제거와 잠금 화면이 겹침 등)엔 2초마다 장치를 새로 만든다(0.2초씩)
- GDI 경로는 `BitBlt` 가 실패하면(잠금 화면·UAC 보안 데스크톱) **`timeoutMs` 만큼 쉬고** `null`(새 화면 없음)을 돌려준다 — 옛 버퍼를 새 화면처럼 넘기지 않게.
  쉬지 않고 곧바로 돌려주면 HUD 루프가 대기 없이 다시 불러 잠금 화면 내내 코어 하나를 헛돌았다(2026-10-30 코드 검토로 발견. 잠금 화면에서 `BitBlt` 가 실제로 실패하는지는 미측정).
  GDI 는 변경 영역을 모르므로 아래 '고리' 장치 중 무시 영역과 `대기` 표시가 듣지 않는다 — **정지 화면에서도 매 반복 캡처·추론한다**(GPU 가 쉬지 않음. `LooksSame` 은 오버레이 재그리기만 막는다).
  해제는 DC 에 원래 비트맵을 되돌린 뒤 지운다(문서 규약). 선택된 채 지워도 이 PC Windows 11 에선 누수가 없었다(50회 실측) — 규약 때문에 맞춘 것
- 캡처 루프는 **전용 스레드(LongRunning)에서 동기로** 돈다. `await` 로 스레드가 바뀌면 GDI 대체 경로의 DC(`GetDC`/`ReleaseDC` 는 같은 스레드여야 함)가 깨진다

### "스스로 새 화면을 만드는" 고리 — 정지 화면에서 GPU 가 쉬게 하는 장치들
DXGI 는 캡처에서 제외된 오버레이나 앱 자신의 UI 가 바뀌어도 "새 화면"을 준다. 방치하면 추론 → 다시 그리기 → 새 화면 → 추론이 초당 100회 이상 무한 반복한다(실측). 그래서:
1. `BoxLayer.Update` 는 **보이는 결과가 같으면 다시 그리지 않는다** (`LooksSame`: 0.5px·신뢰도 소수 둘째 자리 기준. 클래스별 개수 범례도 박스에서만 나와서 같이 걸러진다)
   — 개수·배율이 같으면 **i번째끼리** 비교하므로 같은 박스라도 순서가 바뀌면 다시 그린다(0.5 는 오버레이 DIP 단위). 고리가 멈추는 건 같은 입력에
   같은 순서를 내는 결정적 추론(DirectML) 덕분이라, 결과 순서를 흔드는 처리(병렬 병합·정렬)나 비결정적 EP 를 넣으면 다시 돈다(NPU 가 결정적인지는 확인 안 함)
2. 상태바(`StatusBarPanel`) 영역을 `_hudIgnoreRegion` 으로 캡처에 넘겨, **변경 사각형(dirty/move rects)이 모두 그 안이면 새 화면으로 치지 않는다** — 메인 창이 HUD 대상 모니터에 있을 때(단일 모니터면 항상) 필요
3. HUD 상태바 텍스트는 **초당 4회**로 제한, 1초 넘게 새 화면이 없으면 `대기 (화면 변화 없음)` 표시

### 지연 처리
캡처 루프는 UI를 **기다리지 않는다**. `_latestDets` 등에 최신 결과만 덮어쓰고
`Interlocked.Exchange(ref _uiUpdatePending, 1)` 로 중복 디스패치를 막는 latest-wins 방식이다.
UI 콜백은 **맨 앞에서** 깃발을 0 으로 내린 뒤 `_latestDets` 를 읽는다 — 예전엔 다 그린 뒤 `finally` 에서 내려서, 읽은 뒤~내리기 전에 온 결과가
다음 새 화면까지 묻혔다(화면이 그대로 멈추면 낡은 박스가 계속 남음, 2026-10-30). 같은 결과를 두 번 그려도 `LooksSame` 이 거른다.
HUD FPS = 1 / (화면 획득 → 검출 완료) — 새 화면을 기다린 시간은 빼고 잰다. 즉 **FPS 의 역수 ≈ 박스 지연**.

### 성능 실측치 (2026-09-11, RTX 5060 Laptop, YOLO26s)
| 항목 | 최적화 전 | 최적화 후 |
|---|---|---|
| HUD (앱 실측, 2560×1440) | 29 FPS | **~104 FPS** (DXGI) |
| HUD 1회: 캡처+검출 (벤치, 2560×1440 / 1920×1080) | 29.6 / 24.1 ms | **10.6 / 8.4 ms** |
| 화면 캡처 1회 (2560×1440 / 1920×1080) | GDI 21.3 / 14.7 ms | DXGI 복사+매핑 **2.15 / 0.75 ms** |
| 정지 화면에서 추론 | 계속 (~30회/s) | **0회/s** (대기) |
| 슬라이더 값 변경 1회당 UI 멈춤 (720p mp4) | 117 ms (최대 210) | **2~3 ms** |
| 추론 (DirectML, 1회) | ~11 ms | (동일) |

위 수치는 YOLO26s 기준이다. 파일 재생 처리 속도는 YOLO26s(`visible` 데이터셋 모델)로 ~98 FPS (720p, 2026-09-23).
YOLO26x 는 제대로 잰 적이 없다 (사용자 체감: s 로 바꾸니 빨라짐).
**UI 테스트가 보고하는 HUD FPS 는 벤치마크로 쓰지 말 것**: 정지에 가까운 화면에선 새 프레임이 몇 장 안 와서
워밍업이 섞인 평균이 수렴하지 않는다 (같은 실행에서 14.8 → 31.5 처럼 들쭉날쭉).

DXGI 와 GDI 캡처는 같은 영역에서 **픽셀이 완전히 동일**했고 검출 결과도 11/11 일치(IoU 1.000).

**측정으로 기각된 아이디어 — 다시 제안하지 말 것:**
- 추론 전 긴 변 640으로 선축소: 추론 10.82 → 10.51 ms(효과 없음). YoloDotNet 기본 리사이즈가 `Proportional` + `Nearest` 라 이미 싸다. 오히려 검출 결과가 달라진다(10개 중 9개만 일치, IoU 0.899)
  (2026-09-11, Nearest 때의 판단. 2026-11-05 부터 앱은 레터박스를 OpenCV 쌍선형으로 직접 만들어 넘긴다 — 아래 '입력 축소' ②. 그쪽은 학습과 같은 쌍선형이고
  박스를 그린 자리 그대로 되돌려(+0.5) 결과가 오히려 나아졌다)
- GDI `CAPTUREBLT` 플래그 제거: 효과 없음
- 캡처 버퍼 알파 채널 보정: 불필요. 알파=0 버퍼를 넣어도 검출 결과 동일 (`SKAlphaType.Opaque` 로 넘김)

남은 개선 후보(미구현): 모션 예측 외삽(비용 거의 0, 방향 전환 시 오버슈트).
16:9 소스에 640×384 입력 모델(같은 가중치를 `--imgsz 384 640` 로 내보냄 — 16:9 이미지에서 AP 가 같고 `session.Run` −31%: YOLO26s 6.34 → 4.39 ms · YOLO26m 13.16 → 9.14 ms,
2026-11-05 `experiments/RfDetrBench` README 'YOLO 남은 여지')은 **2026-11-06 루트 모델로 들어갔다**(YOLO26m 640×384 — CLAUDE.md "RF-DETR 검토" 3단계). 그때 적은 '소스 비율로 세션 둘'은 하지 않았다 —
모델 하나(640×384)로 두고 SAHI 타일을 모델 입력 크기로 바꿨다. HUD(2560×1440)·720p 영상은 640×640 과 같은 배율로 들어가고, 16:9 가 아닌 소스(test5 1280×854 · 4:3 웹캠)는 더 작게 들어간다

**입력 축소 — OpenCV 쌍선형 레터박스 (`YoloLetterbox.cs`, 2026-11-05, 속도가 아니라 정확도)**: Ultralytics 는 학습·검증 모두 쌍선형(`cv2.INTER_LINEAR`)으로 줄이는데,
YoloDotNet 4.2.0 에 맡기면 기본값이 Nearest 다(`ImageConfig.DefaultSamplingOptions` — `YoloOptions.SamplingOptions` 의 XML 문서 주석은 Linear 라고 잘못 적혀 있다). 같은 날 두 단계로 바꿨다:
① YoloDotNet 의 축소를 쌍선형으로(`SamplingOptions = SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None)` — `InputSampling`·`YoloOptionsFor`, 커밋 `a15dcd2`) — 정확도는 올랐지만
Skia 쌍선형이 한 번에 1.5~2.2 ms 라 재생 FPS 가 8% 떨어졌다. ② (포크 세션이 낸 길, 사용자 결정) **레터박스를 OpenCV 로 직접 만들어 넘긴다** — `YoloLetterbox`, 검출이 모두 지나는
`DetectBgra` 한 곳이라 파일·카메라·HUD·SAHI 가 함께 바뀐다. 모델 입력 크기 그대로라 YoloDotNet 은 배율 1 로 그리고(그래서 ① 의 `InputSampling` 은 이제 듣지 않는다 — 대비로 남김),
박스는 레터박스 좌표의 정수로 오니 +0.5 하고 그린 자리 그대로의 여백·배율로 되돌린다. 크기 규칙은 YoloDotNet 과 같다(모델보다 작은 이미지는 키우지 않고 가운데 · `(int)(w·s + 0.5)` · 검은 여백).
위 '기각' 항목의 선축소와는 조건이 다르다 — 그건 Nearest 기준이었고 박스를 되돌리는 법을 따로 다루지 않았다.
- **정확도** (데이터셋 시험 분할 973장, 앱 코드 그대로 — `TrackerCheck testsplit` 이 같은 `YoloLetterbox.cs` 를 링크해 검출하고 `eval_test.py --app-json` 이 채점):
  배포 YOLO26s AP **0.6555(Nearest) → 0.6602(①) → 0.6658(②)**, 작은 물체 AP 0.364 → 0.373 → 0.388. 루트 모델 0.8080 → 0.8134 → 0.8250(작은 물체 0.570 → 0.578 → 0.618).
  ① 의 몫은 입력, ② 의 몫은 박스 좌표다 — YoloDotNet 은 좌표를 정수로 내리고(`ObjectDetectionModuleV26` 의 `(int)((x − xPad) × gain)` — 평균 −0.5 px) 레터박스를 정수 위치에 그리고 실수 여백으로 되돌린다
  (1280×854 인 test5 는 세로 1 px). ② 는 둘 다 없앤 대신 정수 칸이 원래 크기에서 배율만큼 커진다(720p 2 px · 1440p 4 px — 실수 좌표면 0.6725, 그 차 0.007 이 그 몫).
  **+0.5 를 빼면 0.6535 로 ① 보다 나빠진다**(흉내로 잼 — RfDetrBench README).
  RF-DETR 2단계에서 적은 +0.02~0.03(0.653 → 0.672)은 그 평가기가 640 보다 작은 111장을 **키울 때** 생긴 몫이 섞인 값이었다 — YoloDotNet(과 `YoloLetterbox`)은 작은 이미지를 키우지 않는다
  (그 111장은 ①·Nearest 가 비트 단위로 같다. 앱의 실제 입력 — 720p 이상 영상·화면 — 엔 해당 없음). 자세한 건 `experiments/RfDetrBench/README.md` '앱의 쌍선형 축소'
- **입력은 학습과 같은 쌍선형**: OpenCV `INTER_LINEAR` 이라 NPU 짝의 보정(`npu_quantize.py`)·NpuBench·`eval_test.py --yolo-resize linear --yolo-no-upscale` 의 입력과 같은 규칙·같은 보간이다.
  ① 의 Skia 쌍선형과도 720p·1440p 프레임에서 화소까지 같다(시험 분할의 섞인 배율에선 ±1, 화소 12.5%). 예전의 Nearest 흉내(`INTER_NEAREST_EXACT`)는 앱과 달랐다 —
  973장 중 540장, 정확히 2배 축소(1280×720)면 Skia 는 2×2 묶음의 왼쪽 위·`NEAREST_EXACT` 는 오른쪽 아래 화소를 고른다
- **비용**: 파일 재생 처리 FPS **Nearest 93.1 · 92.1 → ① 85.2 · 85.2 → ② 93.4 · 92.6**(`Measure-Fps`, test1.mp4, Debug, 셋을 번갈아 두 번) — ② 는 Nearest 와 같다.
  검출 한 번(`TrackerCheck inputbench`, 720p): Nearest 7.2 · ① 8.3 · ② 7.4 ms(실행마다 흔들림). OpenCV 축소·복사는 0.08~0.17 ms 이고 남는 0.6 ms 는 YoloDotNet 이 640×640(여백 포함)을 RGBX 로 옮겨 그리는 몫.
  SAHI 타일(640×640)은 배율 1 이라 원본 그대로 복사된다(다른 화소 0). HUD 의 박스 지연도 같은 만큼일 것이다(따로 재지 않음)
- **결정성 그대로** — 같은 입력은 비트 단위로 같은 검출(같은 프레임 50번 × 두 크기, 시험 분할 25장 × 두 모델 — 세 방식 모두). 위 "'스스로 새 화면을 만드는' 고리" 1번(`LooksSame`)이 기대는 성질.
  레터박스 버퍼는 다시 쓰므로 `_yoloLock` 안에서만 쓴다(아래 '동시성 규칙')
- 추적 기준(`TrackerCheck track`, 루트 모델): test4 덤프트럭·test5 화물차 모두 트랙 1개 그대로, test4 끊김 후보 9 → 2. 덤프트럭 번호가 14 → 9 로 바뀐다(UI 테스트는 번호를 박지 않는다)
- NPU 짝도 쌍선형으로 다시 보정했다(아래 "NPU" — 루트 `best.npu.onnx` `0B58A84E…`, 메타데이터 `npu_resize = linear`, GPU 대비 97.5% / 98.5%)
- 배포 폴더(`publish`)는 이 절을 쓴 때(2026-11-05 낮)엔 Nearest 판이었고 **같은 날 쌍선형 판(`f863585`)으로 다시 배포했다** — 그 뒤 배포본은 모두 쌍선형이다(이력은 docs/build-deploy.md.
  2026-11-25 고침 — '지금 배포본은 Nearest 판'이라는 옛 문구가 남아 있었다). 배포 폴더 모델을 바꾸면 짝도 `-Model publish\best.onnx` 로 다시 만든다(Nearest 로 보정한 옛 짝도 쓰긴 된다 — NpuBench README 결과 3)

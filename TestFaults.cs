using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OpenCvSharp;

namespace DetectView
{
    /// <summary>
    /// 시험용 결함 주입 (Debug 빌드 전용). UI 테스트(tests/ui/Test-ScreenHud.ps1 · Test-VlmAnnotation.ps1)가 실제로 일으키기 어려운 실패 —
    /// 캡처 생성 실패·복구 불가 복제 상실·검출 예외 — 를 일으켜 복구·표시 경로를 끝까지 돌려 보게 하고, 진짜 Ollama 없이 VLM 설명을 돌려 본다.
    /// 환경 변수 DETECTVIEW_TEST_FAULTS 에 이름을 쉼표로 나열한다 (앱을 띄울 때만 읽는다):
    ///   hud-create-fail   [화면 HUD] 의 첫 캡처 생성이 실패한다 (이슈 #2 — 소스 없음으로 되돌리고 오류 창)
    ///   hud-capture-lost  HUD 의 첫 DXGI 캡처가 첫 화면 1.5초 뒤(화면이 그대로면 3초 뒤) 한 번 <see cref="ScreenCaptureLostException"/> 을
    ///                     던진다 (이슈 #1 — 새로 만들어 이어 감)
    ///   hud-detect-fail   HUD 검출이 첫 화면부터 3초 동안 예외를 낸다 (이슈 #1 — FPS 칸에 사유, 풀리면 되돌아옴)
    ///   vlm-fake          VLM 설명이 진짜 Ollama 대신 0.6초 뒤 정해진 답을 낸다 — 단서 출동 차량·차로 위 사람·앞에 선 차, 설명에 받은 그림 크기
    ///   vlm-down          VLM 설명이 켜지기는 하지만 부를 때마다 0.1초 뒤 '연결 안 됨'으로 실패한다 (모델 미리 올리기·내리기도 곧바로 실패)
    ///   vlm-absent        VLM 설명을 켤 때의 확인이 'Ollama 가 꺼져 있음'으로 실패한다
    ///   vlm-off-late      재생 루프가 VLM 이 켜진 것을 보고 유고 후보 그림을 떼기 직전에 [VLM 설명]을 끈다(프로세스당 한 번) — 끈 VLM 이 그 후보 행에 붙지 않는지
    ///                     (Test-VlmAnnotation 7 — 2026-12-21 일곱째 리뷰 52번. 평소엔 켜짐을 본 순간과 그림을 떼는 사이의 틈)
    ///   vlm-main-gpu-9    진짜 Ollama 에 main_gpu 9(범위 밖)를 보낸다 — Ollama 가 500 을 내면 순번 없이 다시 불러 모델을 올리고 상태바를 바로잡는지.
    ///                     진짜 Ollama·모델이 있어야 해서 UI 테스트엔 없다(손으로 — docs/vlm-annotation.md '올릴 GPU')
    ///   trt-prep-fail     TensorRT 준비가 짝 모델 확인 2.5초 뒤 실패한다 — 그사이 다른 장치를 고른 뒤 앞 준비가 실패하는 길(Test-NpuSwitch)
    ///   file-detect-once  파일 재생의 검출이 영상 3.0초 이상인 첫 프레임에서 한 번 예외 — 한 프레임만 건너뛰고 이어 간다(Test-FileDetectFault)
    ///   file-detect-fail  파일 재생의 검출이 영상 5.0초 이상인 첫 프레임부터 12번 이어서 예외, 그 뒤 풀린다 — 10번째에 멈추고 상태바에 위치·사유,
    ///                     다시 재생하면 5.0초부터(Test-FileDetectFault)
    ///   file-detect-step  멈춘 채 옮긴 한 장(한 장 보기)의 검출이 한 번 예외 — 그 위치의 프레임을 박스 없이 보이고 [정밀 분석]도 그 프레임을 쓰는지(Test-FileDetectFault)
    ///   file-detect-stuck 파일의 검출이 영상 5.0초 이상이면 늘 예외(한 장 보기도 — 장치를 잃은 것처럼). 멈춘 채 실패한 한 장을 이어서 옮겨도 '분석 중단'으로 바뀌지 않는지,
    ///                     분석이 멈춘 뒤 다른 소스(HUD)로 바꾸면 그 알림이 남지 않는지(Test-FileDetectFault)
    ///   file-detect-seek  재생 중 옮긴 프레임(영상 5.0초 이상 — 한 장 보기 아님)의 검출을 재생이 멈출 때까지 3초까지 붙든 뒤 한 번 예외 — 옮기는 사이 누른 일시정지에서
    ///                     그 위치의 프레임을 박스 없이 보이고 [정밀 분석]도 그 프레임을 쓰는지(Test-FileDetectFault 4b — 2026-12-20 여섯째 리뷰 40번. 평소엔 그 한 프레임을 검출하는 사이)
    ///   file-show-late    파일 재생에서 영상 2.0초 이상인 프레임은 '들고 있기' 문(멈췄으면 보이지 않고 든다)을 지난 뒤 0.6초 늦게 화면에 나간다 —
    ///                     그사이 누른 [정밀 분석]의 결과를 그 프레임이 덮지 않는지(Test-FileDetectFault 8 — 평소엔 수 ms 틈이라 가끔만 걸렸다)
    ///   file-seek-late    파일 재생 루프가 기다리는 시크를 꺼내기 직전에 1초 쉰다 — [다시 보기]가 실어 둔 구간을 루프가 꺼내기 전에 다른 곳으로 옮기면
    ///                     그 구간이 새 시크에 실려 가지 않는지(Test-FileDetectFault 9 — 평소엔 한 프레임 남짓한 틈)
    ///   replay-seek-late  다시 보기가 실린 시크를 파일에 건 직후(그 구간을 꺼내 보이기 전) 새 시크(같은 후보의 [다시 보기])를 3초까지 기다린다(프로세스당 한 번) —
    ///                     새 다시 보기가 이어지는지(Test-FileDetectFault 9h — 2026-12-21 일곱째 리뷰 51번. 평소엔 한 프레임 남짓한 틈 — grab 으로 시크하는 VFR 파일은 수 초)
    ///   analysis-stop-late 검출이 열 번 이어서 실패해 '분석 중단'을 UI 로 보내기 직전에 새 시크를 5초까지 기다린다(프로세스당 한 번) — 알림 전에 옮긴 자리에서
    ///                     이어 분석하는지(Test-FileDetectFault 6 마 — 2026-12-21 일곱째 리뷰 53번. 평소엔 알림을 보내는 수 ms 틈)
    ///   file-loop-throw   파일 재생 루프가 영상 3.0초 이상인 첫 프레임에서 분석 단계 직전에 한 번 예외(검출 실패와 달리 루프가 받아 두지 않던 자리) —
    ///                     재생을 멈춘 것으로 되돌리고 사유를 알린 뒤, 다시 재생하면 이어 가는지(Test-FileDetectFault 10). 멈춘 채 옮긴 한 장에서 터지면
    ///                     [정밀 분석]이 화면에 나온 적 없는 그 한 장이 아니라 보이던 프레임을 분석하는지(Test-FileDetectFault 10b)
    ///   file-loop-seek    (file-loop-throw 와 함께) 그 예외를 던지기 직전에 새 시크를 5초까지 기다린다 — 오류로 멈추는 순간 옮겨 둔 자리의 한 장이 화면에 나오는지
    ///                     (Test-FileDetectFault 10c — 2026-12-24 코드 리뷰 5번. 평소엔 그 한 프레임을 처리하는 수십 ms)
    ///   sahi-wait-swap    [정밀 분석]이 검출 한 번(전체 프레임 또는 첫 타일)을 마친 뒤 추론 장치가 바뀔 때까지 20초까지 기다린다(프로세스당 한 번) —
    ///                     분석하는 사이 장치가 바뀌면 처음부터 다시 분석하는지(Test-NpuSwitch 4b — 평소엔 켠 뒤 TensorRT 로 바뀌는 수 초 안에 누를 때 등)
    ///   monitors-gone     모니터 목록 새로고침(RefreshMonitors)이 처음 한 번 뒤로는 빈 목록을 낸다(모니터를 뺀 것처럼 — HUD 루프의 모니터 확인은 그대로) —
    ///                     [화면 HUD] 를 시작하는 사이 [새로고침]으로 목록이 줄어도 누른 때의 모니터로 시작하는지(Test-ScreenHud — 예전엔 범위 밖 예외로 앱이 꺼졌다)
    ///   replay-to-end     후보 장면 다시 보기의 구간 끝을 선언 2초 뒤가 아니라 영상 길이로 둔다 — 끝 프레임은 영상 길이보다 앞이라 구간 끝에 못 닿고 파일 끝에 닿는다:
    ///                     영상 끝 2초 안에 선언된 후보를 다시 볼 때와 같은 길(Test-Incident 12 — 예전엔 판정 줄 없이 '재생 완료'로 끝났다)
    ///   replay-seek-slow  후보 장면 다시 보기가 실린 시크를 루프가 꺼낸 뒤 그 첫 읽기를 1.5초까지 붙든다 — grab 으로 시크하는 파일(VFR)이 목표를 따라가는 동안처럼:
    ///                     그사이 다른 곳으로 옮기면 그 읽기는 '멈춤'(superseded)이 된다. 다시 보기 알림이 걷히는지(Test-FileDetectFault 9b — 예전엔 알림이 남은 채 평소대로 기록됐다)
    ///   replay-cancel-late 다시 보던 중에 다른 곳으로 옮겨 루프가 다시 보기를 그만둘 때, 그 알림을 UI 로 보내기 전에 새 [다시 보기]를 1.5초까지 기다린다 —
    ///                     그 틈에 누른 새 다시 보기가 옛 알림에 지워지지 않는지(Test-FileDetectFault 9d · 9e — 2026-12-19 다섯째 리뷰. 평소엔 옮긴 프레임을 처리하는 수십 ms)
    ///   vfr-reseek-late   파일의 첫 프레임을 읽기 전에 시크가 올 때까지 3초까지 붙들고(열자마자 재생 중에 옮긴 것처럼 — VFR 을 알아보기 전의 프레임 시크가 되게),
    ///                     그 시크에서 VFR 로 드러나 grab 으로 다시 시크를 걸기 직전에 재생이 멈출 때까지 1.5초까지 기다린다 — 그 틈에 누른 일시정지 · [정밀 분석]이
    ///                     목표 자리의 프레임을 보이는지(Test-VfrPlayback — 2026-12-19 다섯째 리뷰. 평소엔 그 한 프레임을 읽는 사이)
    ///   replay-vfr-reseek 다시 보기가 실린 시크의 첫 읽기를 'VFR 로 드러나 다시 시크'로 바꾸고(메타데이터를 믿고 연 파일이 거기서 VFR 로 드러난 것처럼 — 프로세스당 한 번),
    ///                     다시 시크를 걸기 직전에 새 [다시 보기](구간 · 시크가 다 놓임)를 3초까지 기다린다 — 그 틈에 누른 새 다시 보기가 남는지
    ///                     (Test-FileDetectFault 9f — 2026-12-20 여섯째 리뷰 41번. 평소엔 VFR 로 드러나는 그 한 프레임을 읽는 사이)
    ///   stop-late         재생 정지(소스를 내릴 때 — 정지 · 파일 열기 · HUD · 카메라)가 1.5초 늦게 시작한다 — 내리는 사이 고른 검수가 저장되지 못한 채 사라지지 않는지
    ///                     (Test-Incident 13 — 2026-12-20 여섯째 리뷰 39번. 평소엔 재생 루프가 내려가는 수십 ms)
    ///   step-read-late    멈춘 채 옮긴 한 장(한 장 보기)마다 시크를 꺼낸 뒤 그 읽기를 2.5초 늦추고(VFR 을 멀리 grab 으로 따라가는 동안처럼), VFR 로 드러난 파일의
    ///                     길이 다시 재기를 그 읽기가 붙들린 동안으로 미룬다 — 그사이 길이가 바뀌어도 슬라이더가 옛 프레임 자리로 돌아가지 않는지(Test-VfrPlayback — 다섯째 리뷰 '봐 줄 것' ②)
    ///   box-tiny-hidpi    박스를 그릴 때 배율이 450% 인 것처럼(픽셀/DIP 4.5) 하고 모든 상자를 가장 작게(4 장치 픽셀) — 테두리가 상자보다 두꺼워도 그리기가 터지지 않는지
    ///                     (Test-FileDetectFault 11 — 예전엔 음수 폭의 사각형으로 예외가 나 앱이 꺼졌다. 이 PC 는 배율 100%)
    ///   sahi-analysis-stop [정밀 분석]이 검출 한 번을 마친 뒤 재생 루프가 '분석 중단'을 알린 것처럼 1초 자리로 되돌린다(프로세스당 한 번) — 그 뒤 나온 옛 프레임의 결과가
    ///                     되돌린 화면·상태바를 덮지 않는지(Test-FileDetectFault 12 — 평소엔 누른 순간 루프가 열 번째 실패를 처리 중일 때만)
    ///   vfr-scan-late     메타데이터를 믿고 연 파일이 VFR 로 드러난 뒤 길이 다시 재기를 파일 끝에 닿을 때까지 미룬다 — 끝에서 슬라이더 최댓값이 줄어도 '재생 완료'가
    ///                     풀리지 않는지(Test-VfrPlayback — 평소엔 긴 파일에서 재는 동안 끝에 닿을 때)
    ///   replay-end-late   다시 보기가 구간 끝에 닿아 루프가 멈춘 뒤 그 끝 알림을 UI 로 보내기 전에 새 시크를 1.5초까지 기다린다 — 끝나는 순간 다른 후보의 [다시 보기]를
    ///                     누르면 새 다시 보기가 시작되는지(Test-FileDetectFault 9c — 예전엔 옛 끝 알림이 새 다시 보기를 멈추고 새 후보의 판정 줄을 띄웠다. 평소엔 한 프레임 남짓한 틈)
    ///   file-end-late     파일 끝을 읽은 뒤 '재생 완료' 알림을 UI 로 보내기 전에 새 시크를 1.5초까지 기다린다 — 그 틈에 옮긴 자리부터 이어 재생하는지
    ///                     (Test-FileDetectFault 14 — 예전엔 끝 알림이 그 시크를 보지 않고 끝으로 멈춰, 재생하면 처음부터였다. 평소엔 수 ms 틈)
    ///   scan-late         길이 분석(메타데이터를 못 믿는 파일)의 끝을 재생을 멈출 때까지 미룬다 — 길이를 모르는 동안 멈춘 화면의 시각과, 분석이 끝난 뒤의 시각 · 슬라이더가
    ///                     보이는 프레임 자리인지(Test-VfrPlayback — 예전엔 둘 다 00:00.0 이었다. 평소엔 길이 분석이 수 초 걸리는 긴 녹화에서)
    ///   dxgi-redup-fail   HUD 의 첫 DXGI 캡처가 2초 뒤 한 번 복제를 버리고(접근 상실처럼), 이어지는 다시 복제는 크기가 바뀐 것처럼 스테이징 텍스처를 새로 만들다 한 번 실패한다 —
    ///                     그 뒤 다시 복제해 이어 가는지(Test-ScreenHud — 예전엔 만든 복제가 새고 해제된 스테이징을 다시 썼다)
    ///   dxgi-map-fail     HUD 의 첫 DXGI 캡처가 처음 새 화면을 매핑한 지 2초 뒤부터 매핑(Map)이 늘 E_OUTOFMEMORY 로 실패한다(새 화면은 그대로 받는다 —
    ///                     AcquireNextFrame 은 성공) — 3초 넘게 이어지면 캡처를 새로 만들어 이어 가는지(Test-ScreenHud 2c — 2026-12-19 넷째 리뷰 36번).
    ///                     새 화면이 드물어도(시간 초과가 사이사이 끼어도) 다시 만들기 전에 FPS 칸에 '캡처 오류'가 뜨는지(Test-ScreenHud 2e — 다섯째 리뷰 H1)
    ///   dxgi-map-fail-all 프로세스의 첫 매핑 2초 뒤부터 모든 DXGI 캡처의 매핑이 늘 E_OUTOFMEMORY 로 실패한다(다시 만든 캡처 · GDI 뒤 다시 연 캡처도) —
    ///                     DXGI 를 다시 만들어도 매핑만 실패하면 사유가 붙은 GDI 로 넘어가는지(Test-ScreenHud 2d — 2026-12-19 다섯째 리뷰 H1)
    ///   dxgi-map-sparse   (dxgi-map-fail 과 함께) DXGI 캡처의 매핑 실패가 이어지는 동안 캡처를 한 번 걸러 새 화면 없이 시간 초과로 돌려보낸다 — 새 화면이 드물어도
    ///                     다시 만들기 전에 FPS 칸에 '캡처 오류'가 뜨는지(Test-ScreenHud 2e — 화면에 다른 움직임이 있으면 결함 없이는 시간 초과가 끼지 않는다)
    ///   dxgi-map-once-static HUD 의 첫 매핑 2초 뒤 매핑이 한 번만 실패하고, 그 뒤로는 받은 화면을 새 화면으로 치지 않는다(화면이 멈춘 것처럼) — 새 화면이 없어도
    ///                     복사해 둔 화면을 다시 매핑해 '캡처 오류'에 머물지 않는지(Test-ScreenHud 2f — 2026-12-20 여섯째 리뷰 43번)
    ///   dxgi-map-once-resize dxgi-map-once-static 과 같이 매핑이 한 번 실패하고 화면이 멈춘 것처럼 되며, 실패 뒤 첫 캡처에서 복제를 버려 다시 복제가 해상도가 바뀐 것처럼
    ///                     복사해 둔 화면(스테이징)을 새로 만든다 — 매핑 실패가 남지 않아 '캡처 오류'에 머물지 않는지(Test-ScreenHud 2g — 2026-12-21 일곱째 리뷰 55번)
    ///   dxgi-map-retry-late 프로세스의 첫 매핑 2초 뒤부터 4.2초까지 매핑이 실패하고(다시 만드는 유예 3초 안), 실패가 시작된 뒤로는 화면이 멈춘 것처럼 된다 —
    ///                     복사해 둔 화면을 2초 남짓 뒤에 다시 매핑해 되살렸을 때 박스 지연을 다시 매핑한 때부터 재는지(Test-ScreenHud 2i — 2026-12-21 Gemini 12-20 밤 7번)
    ///   dxgi-map-fail-window 프로세스의 첫 매핑 2초 뒤부터 14초까지 모든 DXGI 캡처의 매핑이 실패한다(GDI 로 넘어간 뒤 DXGI 로 돌아갈 수 있게) — dxgi-probe-pause 와 함께
    ///   dxgi-probe-pause  GDI 에서 DXGI 로 돌아가기 전 확인이 화면을 받은 순간 일시정지한다(프로세스당 한 번) — 멈춘 동안 DXGI 로 바꾸지 않고 재개하면 바꾸는지
    ///                     (Test-ScreenHud 2h — 2026-12-21 일곱째 리뷰 54번. 평소엔 확인하는 0.5초 안의 틈)
    ///   event-rows-2      이벤트 목록을 2행까지만 둔다(평소 2000) — 목록이 넘쳐 오래된 행이 빠져도 [CSV 저장]이 처음부터 쓰는지 짧은 영상으로(Test-ZoneEvents)
    ///   close-log         창을 닫을 때 정리(OnClosed)가 끝까지 돌았으면 종료 코드 77 — 재생 중에 닫아도 루프를 기다린 뒤의 정리가 도는지(Test-FileDetectFault)
    /// HUD·파일·SAHI 훅은 모두 [Conditional("DEBUG")] 라 Release 에선 부르는 코드째 컴파일되지 않는다 (환경 변수도 읽지 않음). HUD 훅은 HUD 캡처 루프 스레드에서만,
    /// 파일 훅은 재생 루프 스레드에서만, SAHI 훅은 정밀 분석 작업에서만 부른다 — 어느 쪽도 한 번에 하나라 락을 두지 않는다. 가짜 VLM(<see cref="VlmClient"/>)·TensorRT 준비 실패(<see cref="TrtPrepAsync"/>)·
    /// 이벤트 목록 행 수(<see cref="EventListRows"/>)·VLM 순번(<see cref="VlmMainGpu"/>)·닫을 때의 종료 코드(<see cref="ClosedExitCode"/>)·모니터 목록(<see cref="Monitors"/>)·
    /// 다시 보기 구간 끝(<see cref="ReplayToEnd"/>)은 값을 돌려줘야 해서 #if DEBUG 로 감쌌다
    /// (부르는 쪽도 — MainWindow.Vlm.cs · MainWindow.Trt.cs · MainWindow.Events.cs · MainWindow.xaml.cs · MainWindow.Screen.cs · MainWindow.Replay.cs)
    /// </summary>
    internal static class TestFaults
    {
        public const string EnvVar = "DETECTVIEW_TEST_FAULTS";

        /// <summary>[루프] 첫 캡처를 만들기 직전 (MainWindow.ScreenLoop). 복구 중 다시 만들 때는 부르지 않는다</summary>
        [Conditional("DEBUG")]
        public static void HudCreate()
        {
#if DEBUG
            if (Has("hud-create-fail"))
                throw new InvalidOperationException($"시험용 결함: 캡처 생성 실패 ({EnvVar}=hud-create-fail)");
#endif
        }

        /// <summary>[루프] DXGI TryCapture 맨 앞 — 처음 불린 DXGI 캡처(HUD 의 첫 캡처)가 첫 화면 1.5초 뒤 한 번 상실을 던진다.
        /// 화면이 그대로면 첫 화면이 안 온다(갓 만든 복제는 화면이 바뀌어야 준다) → 그땐 처음 불린 지 3초 뒤에 던진다.
        /// TryCapture 는 새 화면이 없어도 0.1초마다 불리므로 시각으로 건다</summary>
        [Conditional("DEBUG")]
        public static void DxgiTryCapture(object capture)
        {
#if DEBUG
            if (s_lostDone || !Has("hud-capture-lost")) return;
            if (s_lostTarget == null) { s_lostTarget = capture; s_lostFirstCall = Stopwatch.GetTimestamp(); }
            if (!ReferenceEquals(capture, s_lostTarget)) return;   // 복구로 새로 만든 캡처는 대상이 아니다
            bool due = s_lostFirstFrame != 0
                ? Stopwatch.GetElapsedTime(s_lostFirstFrame).TotalMilliseconds >= 1500
                : Stopwatch.GetElapsedTime(s_lostFirstCall).TotalMilliseconds >= 3000;
            if (!due) return;
            s_lostDone = true;
            throw new ScreenCaptureLostException($"시험용 결함: 복구 불가 복제 상실 ({EnvVar}=hud-capture-lost)");
#endif
        }

        /// <summary>[루프] DXGI 캡처가 새 화면을 매핑했다 — 상실 대상의 첫 화면 시각을 남긴다</summary>
        [Conditional("DEBUG")]
        public static void DxgiFrame(object capture)
        {
#if DEBUG
            if (s_lostFirstFrame == 0 && ReferenceEquals(capture, s_lostTarget)) s_lostFirstFrame = Stopwatch.GetTimestamp();
#endif
        }

        /// <summary>[루프] HUD 검출 직전 — 처음 부른 때부터 3초 동안 예외</summary>
        [Conditional("DEBUG")]
        public static void HudDetect()
        {
#if DEBUG
            if (!Has("hud-detect-fail")) return;
            if (s_detectFirst == 0) s_detectFirst = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(s_detectFirst).TotalMilliseconds < 3000)
                throw new InvalidOperationException($"시험용 결함: 검출 예외 ({EnvVar}=hud-detect-fail)");
#endif
        }

        /// <summary>[재생 루프] 파일 프레임 검출(ProcessFrame) 직전 — file-detect-once · file-detect-fail · file-detect-step · file-detect-stuck (위 머리말).
        /// posMs = 그 프레임의 영상 시각, step = 멈춘 채 옮긴 한 장(한 장 보기)인가</summary>
        [Conditional("DEBUG")]
        public static void FileDetect(double posMs, bool step)
        {
#if DEBUG
            if (step && Has("file-detect-step") && !s_fileStepDone)
            {
                s_fileStepDone = true;
                throw new InvalidOperationException($"시험용 결함: 한 장 보기 검출 예외 ({EnvVar}=file-detect-step)");
            }
            if (Has("file-detect-once") && !s_fileOnceDone && posMs >= 3000)
            {
                s_fileOnceDone = true;
                throw new InvalidOperationException($"시험용 결함: 검출 예외 한 번 ({EnvVar}=file-detect-once)");
            }
            if (Has("file-detect-fail") && posMs >= 5000 && s_fileFails < 12)
            {
                s_fileFails++;
                throw new InvalidOperationException($"시험용 결함: 검출 예외 ({EnvVar}=file-detect-fail)");
            }
            if (Has("file-detect-stuck") && posMs >= 5000)
                throw new InvalidOperationException($"시험용 결함: 검출이 계속 실패 ({EnvVar}=file-detect-stuck)");
#endif
        }

        /// <summary>[재생 루프] 파일 프레임 검출 직전 — file-detect-seek: 재생 중 옮긴 프레임(seeked · 한 장 보기 아님 · 영상 5.0초 이상)의 검출을
        /// 재생이 멈출 때(paused)까지 3초까지 붙든 뒤 한 번 예외 (프로세스당 한 번)</summary>
        [Conditional("DEBUG")]
        public static void FileDetectSeek(double posMs, bool seeked, bool step, Func<bool> paused)
        {
#if DEBUG
            if (!seeked || step || posMs < 5000 || s_fileSeekDone || !Has("file-detect-seek")) return;
            s_fileSeekDone = true;
            WaitUntil(paused, 3000);
            throw new InvalidOperationException($"시험용 결함: 옮긴 프레임 검출 예외 ({EnvVar}=file-detect-seek)");
#endif
        }

        /// <summary>[재생 루프] 시크 직후 VFR 로 드러나 다시 시크를 걸기 직전 — replay-vfr-reseek 면 새 [다시 보기](newReplay — 구간과 시크가 다 놓임)를 3초까지 기다린다 (MainWindow.Playback.cs)</summary>
        [Conditional("DEBUG")]
        public static void ReplayVfrReseekLate(Func<bool> newReplay)
        {
#if DEBUG
            if (Has("replay-vfr-reseek")) WaitUntil(newReplay, 3000);
#endif
        }

        /// <summary>[재생 루프, _captureLock 안] 다시 보기가 실린 시크를 파일에 건 직후(그 구간을 꺼내 보이기 전) — replay-seek-late 면 새 시크(newSeek — 다른 [다시 보기])를
        /// 3초까지 기다린다(프로세스당 한 번). grab 으로 시크하는 VFR 파일이 목표를 따라가는(수 초) 동안처럼 (MainWindow.Playback.cs ApplyPendingSeek)</summary>
        [Conditional("DEBUG")]
        public static void ReplaySeekLate(bool replaySeek, Func<bool> newSeek)
        {
#if DEBUG
            if (!replaySeek || s_replaySeekLateDone || !Has("replay-seek-late")) return;
            s_replaySeekLateDone = true;
            WaitUntil(newSeek, 3000);
#endif
        }

        /// <summary>[재생 루프] 검출이 이어서 실패해 '분석 중단'을 UI 로 보내기 직전 — analysis-stop-late 면 새 시크(newSeek)를 5초까지 기다린다(프로세스당 한 번)</summary>
        [Conditional("DEBUG")]
        public static void AnalysisStopLate(Func<bool> newSeek)
        {
#if DEBUG
            if (s_analysisStopLateDone || !Has("analysis-stop-late")) return;
            s_analysisStopLateDone = true;
            WaitUntil(newSeek, 5000);
#endif
        }

        /// <summary>[재생 루프] VLM 이 켜진 것을 보고 유고 후보 그림을 떼기 직전 — vlm-off-late 면 그 순간 사용자가 [VLM 설명]을 끈 것처럼 turnOff 를 부른다(프로세스당 한 번)</summary>
        [Conditional("DEBUG")]
        public static void VlmOffLate(Action turnOff)
        {
#if DEBUG
            if (s_vlmOffDone || !Has("vlm-off-late")) return;
            s_vlmOffDone = true;
            turnOff();
#endif
        }

        /// <summary>[HUD 루프] GDI 에서 DXGI 로 돌아가기 전 확인이 화면을 받았다 — dxgi-probe-pause 면 그 순간 사용자가 일시정지한 것처럼 pause 를 부른다(프로세스당 한 번)</summary>
        [Conditional("DEBUG")]
        public static void DxgiProbeGot(Action pause)
        {
#if DEBUG
            if (s_probePauseDone || !Has("dxgi-probe-pause")) return;
            s_probePauseDone = true;
            pause();
#endif
        }

        /// <summary>[재생 루프] 재생 중인 파일 프레임이 '들고 있기' 문을 지나 화면에 나가기로 정해진 직후(한 장 보기 · 카메라는 부르지 않는다) — file-show-late.
        /// 루프 스레드를 재우므로 그동안 화면 · 추적기 · _lastFrame 은 이 프레임 앞에 머문다</summary>
        [Conditional("DEBUG")]
        public static void FileShow(double posMs)
        {
#if DEBUG
            if (Has("file-show-late") && posMs >= 2000) Thread.Sleep(600);
#endif
        }

        /// <summary>[재생 루프] 기다리는 시크를 꺼내기 직전 (pending = 꺼낼 시크가 있다) — file-seek-late</summary>
        [Conditional("DEBUG")]
        public static void FileSeek(bool pending)
        {
#if DEBUG
            if (pending && Has("file-seek-late")) Thread.Sleep(1000);
#endif
        }

        /// <summary>[재생 루프] 다시 보기를 그만둔 알림을 UI 로 보내기 전 — replay-cancel-late 면 새 [다시 보기](pending)를 1.5초까지 기다린다 (MainWindow.Playback.cs)</summary>
        [Conditional("DEBUG")]
        public static void ReplayCancelLate(Func<bool> pending)
        {
#if DEBUG
            if (Has("replay-cancel-late")) WaitUntil(pending, 1500);
#endif
        }

        /// <summary>[재생 루프] 시크 직후 VFR 로 드러나 다시 시크를 걸기 직전 — vfr-reseek-late 면 재생이 멈출 때(paused)까지 1.5초까지 기다린다 (MainWindow.Playback.cs)</summary>
        [Conditional("DEBUG")]
        public static void VfrReseekLate(Func<bool> paused)
        {
#if DEBUG
            if (Has("vfr-reseek-late")) WaitUntil(paused, 1500);
#endif
        }

        /// <summary>[재생 루프, _captureLock 안] 파일 프레임을 읽기 직전 — step-read-late 면 한 장 보기(step)의 읽기를 2.5초 늦춘다 (시크는 이미 꺼냈다).
        /// 붙들린 동안은 <see cref="StepReadScanAsync"/> 가 기다리던 길이 다시 재기를 놓아준다</summary>
        [Conditional("DEBUG")]
        public static void StepRead(bool step)
        {
#if DEBUG
            if (!step || !Has("step-read-late")) return;
            s_stepReading = true;
            Thread.Sleep(2500);
            s_stepReading = false;
#endif
        }

        /// <summary>[재생 루프, _captureLock 안] 기다리는 시크를 꺼내기 직전 — vfr-reseek-late 면 이 파일의 첫 프레임을 읽기 전(anyFrame 거짓)에 시크가 올 때까지(pending) 3초까지 붙든다.
        /// 이 시험의 표본(vfr_cfrmeta.mp4)은 30fps 구간을 FPS 23 으로 읽어 재생 0.4초쯤이면 VFR 로 알아본다 — 그 전에 재생 중의 시크가 오게</summary>
        [Conditional("DEBUG")]
        public static void HoldFirstRead(bool anyFrame, Func<bool> pending)
        {
#if DEBUG
            if (!anyFrame && Has("vfr-reseek-late")) WaitUntil(pending, 3000);
#endif
        }

        /// <summary>[재생 루프] 화면에 내보낼 파일 프레임의 분석 단계(AnalysisPipeline.Step) 직전 — file-loop-throw (프로세스당 한 번).
        /// file-loop-seek 도 있으면 던지기 직전에 새 시크(newSeek)를 5초까지 기다린다</summary>
        [Conditional("DEBUG")]
        public static void FileLoop(double posMs, Func<bool> newSeek)
        {
#if DEBUG
            if (!Has("file-loop-throw") || s_fileLoopDone || posMs < 3000) return;
            s_fileLoopDone = true;
            if (Has("file-loop-seek")) WaitUntil(newSeek, 5000);
            throw new InvalidOperationException($"시험용 결함: 재생 루프 예외 ({EnvVar}=file-loop-throw)");
#endif
        }

        /// <summary>[정밀 분석 작업] 검출 한 번(전체 프레임 또는 첫 타일)을 마친 뒤 — sahi-wait-swap 이면 추론 장치가 바뀔 때까지(swapped) 20초까지 기다린다(프로세스당 한 번)</summary>
        [Conditional("DEBUG")]
        public static void SahiDetected(Func<bool> swapped)
        {
#if DEBUG
            if (!Has("sahi-wait-swap") || s_sahiWaitDone) return;
            s_sahiWaitDone = true;
            var sw = Stopwatch.StartNew();
            while (!swapped() && sw.ElapsedMilliseconds < 20_000) Thread.Sleep(50);
#endif
        }

        /// <summary>[재생 루프] 다시 보기 구간 끝에서 멈춘 뒤 끝 알림을 보내기 전 — replay-end-late 면 새 시크(pending)를 1.5초까지 기다린다 (MainWindow.Playback.cs)</summary>
        [Conditional("DEBUG")]
        public static void ReplayEndLate(Func<bool> pending)
        {
#if DEBUG
            if (Has("replay-end-late")) WaitUntil(pending, 1500);
#endif
        }

        /// <summary>[재생 루프] 파일 끝을 읽은 뒤 '재생 완료' 알림을 보내기 전 — file-end-late 면 새 시크(pending)를 1.5초까지 기다린다 (MainWindow.Playback.cs)</summary>
        [Conditional("DEBUG")]
        public static void FileEndLate(Func<bool> pending)
        {
#if DEBUG
            if (Has("file-end-late")) WaitUntil(pending, 1500);
#endif
        }

#if DEBUG
        /// <summary>[UI] 가짜 VLM — vlm-fake · vlm-down · vlm-absent 중 하나가 있으면 그것, 없으면 null(진짜 Ollama)</summary>
        public static IVlmClient? VlmClient() =>
            Has("vlm-fake") ? new FakeVlm(FakeVlmMode.Answer)
            : Has("vlm-down") ? new FakeVlm(FakeVlmMode.Down)
            : Has("vlm-absent") ? new FakeVlm(FakeVlmMode.Absent)
            : null;

        /// <summary>[UI] TensorRT 준비의 짝 모델 확인 뒤 — trt-prep-fail 이면 2.5초 뒤 실패한다. 준비하는 사이 다른 장치를 고른 뒤 앞 준비가 실패하는 길을 돌려 본다
        /// (MainWindow.Npu.cs SwitchToAsync 의 catch — 그 실패가 새로 고른 장치를 덮어쓰지 않는지)</summary>
        public static async Task TrtPrepAsync()
        {
            if (!Has("trt-prep-fail")) return;
            await Task.Delay(2500);
            throw new InvalidOperationException($"시험용 결함: TensorRT 준비 실패 ({EnvVar}=trt-prep-fail)");
        }

        /// <summary>[UI] 진짜 Ollama 에 보낼 main_gpu — vlm-main-gpu-9 면 9(이 PC 엔 없는 순번), 없으면 null(앱이 고른다 — OllamaVlmClient.PickMainGpu)</summary>
        public static int? VlmMainGpu() => Has("vlm-main-gpu-9") ? 9 : null;

        /// <summary>[UI] 창 정리(OnClosed)가 끝까지 돌았을 때의 종료 코드 — close-log 면 77, 없으면 0. 정리가 돌지 않고 끝나면 WPF 가 0 으로 끝낸다 (MainWindow.xaml.cs)</summary>
        public static int ClosedExitCode() => Has("close-log") ? 77 : 0;

        /// <summary>[UI] 이벤트 목록에 둘 행 수 — event-rows-2 면 2, 없으면 null(평소 값). 목록이 넘쳐 오래된 행이 빠지는 길을 2000건 넘게 쌓지 않고 돌려 본다 (MainWindow.Events.cs)</summary>
        public static int? EventListRows() => Has("event-rows-2") ? 2 : null;

        /// <summary>[UI] 모니터 목록 새로고침이 찾은 목록 — monitors-gone 이면 처음 한 번 뒤로는 빈 목록 (MainWindow.Screen.cs RefreshMonitors — HUD 루프의 모니터 확인엔 걸지 않는다)</summary>
        public static List<MonitorInfo> Monitors(List<MonitorInfo> found) => !Has("monitors-gone") || s_monitorLists++ == 0 ? found : [];

        /// <summary>[UI] 다시 보기 구간 끝을 영상 길이로 둘지 — replay-to-end (MainWindow.Replay.cs StartReplay)</summary>
        public static bool ReplayToEnd() => Has("replay-to-end");

        /// <summary>[재생 루프] 다시 보기가 실린 시크를 꺼낸 뒤 첫 읽기 — replay-seek-slow 면 1.5초까지 새 시크·정지(interrupted)를 기다리고, 오면 참(그 읽기를 '멈춤'으로).
        /// CFR 파일은 시크가 한 번에 끝나 이 틈이 없다 — grab 으로 시크하는 파일처럼 만든다 (MainWindow.Playback.cs)</summary>
        public static bool ReplaySeekInterrupted(Func<bool> interrupted)
        {
            if (!Has("replay-seek-slow")) return false;
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 1500)
            {
                if (interrupted()) return true;
                Thread.Sleep(20);
            }
            return false;
        }

        /// <summary>[재생 루프] 다시 보기가 실린 시크의 첫 읽기 — replay-vfr-reseek 면 참(프로세스당 한 번): 부르는 쪽이 그 읽기를 'VFR 로 드러나 다시 시크'로 바꾼다 (MainWindow.Playback.cs)</summary>
        public static bool ReplayFakeVfr()
        {
            if (!Has("replay-vfr-reseek") || s_replayVfrDone) return false;
            s_replayVfrDone = true;
            return true;
        }

        /// <summary>[UI] 재생 정지 맨 앞 — stop-late 면 1.5초 기다린다 (MainWindow.Playback.cs StopPlaybackAsync)</summary>
        public static async Task StopLateAsync()
        {
            if (Has("stop-late")) await Task.Delay(1500);
        }

        /// <summary>[UI] 박스를 그릴 때 배율 450%·가장 작은 상자로 — box-tiny-hidpi (BoxLayer.cs)</summary>
        public static bool BoxTinyHiDpi() => Has("box-tiny-hidpi");

        /// <summary>[정밀 분석 작업] 검출 한 번 뒤 — sahi-analysis-stop 이면 참(프로세스당 한 번): 부르는 쪽이 UI 로 '분석 중단'을 보낸다 (MainWindow.Sahi.cs)</summary>
        public static bool SahiAnalysisStop()
        {
            if (!Has("sahi-analysis-stop") || s_sahiStopDone) return false;
            s_sahiStopDone = true;
            return true;
        }

        /// <summary>[UI] VFR 로 드러난 파일의 길이 다시 재기 직전 — vfr-scan-late 면 파일 끝에 닿을 때(atEof)까지(60초까지) 기다린 뒤 0.3초 더 (MainWindow.File.cs)</summary>
        public static async Task VfrScanLateAsync(Func<bool> atEof)
        {
            if (!Has("vfr-scan-late")) return;
            var sw = Stopwatch.StartNew();
            while (!atEof() && sw.ElapsedMilliseconds < 60_000) await Task.Delay(50);
            await Task.Delay(300);
        }

        /// <summary>[UI] VFR 로 드러난 파일의 길이 다시 재기 직전 — step-read-late 면 한 장 보기의 읽기가 붙들린 동안(<see cref="StepRead"/>)이 될 때까지 20초까지 기다린다 (MainWindow.File.cs)</summary>
        public static async Task StepReadScanAsync()
        {
            if (!Has("step-read-late")) return;
            var sw = Stopwatch.StartNew();
            while (!s_stepReading && sw.ElapsedMilliseconds < 20_000) await Task.Delay(20);
        }

        private static void WaitUntil(Func<bool> done, int maxMs)
        {
            var sw = Stopwatch.StartNew();
            while (!done() && sw.ElapsedMilliseconds < maxMs) Thread.Sleep(20);
        }

        /// <summary>[UI] 길이 분석이 잰 길이를 쓰기 직전 — scan-late 면 재생이 시작된 뒤(10초까지) 멈출 때까지(60초까지) 기다린 뒤 1초 더 (MainWindow.File.cs AnalyzeAsync)</summary>
        public static async Task ScanLateAsync(Func<bool> playing)
        {
            if (!Has("scan-late")) return;
            var sw = Stopwatch.StartNew();
            while (!playing() && sw.ElapsedMilliseconds < 10_000) await Task.Delay(50);
            sw.Restart();
            while (playing() && sw.ElapsedMilliseconds < 60_000) await Task.Delay(50);
            await Task.Delay(1000);
        }

        /// <summary>[HUD 루프] DXGI TryCapture 맨 앞 — dxgi-redup-fail 이면 처음 불린 캡처가 2초 뒤 한 번 참(복제를 버린다). 그 뒤 <see cref="DxgiStagingFail"/> 가 한 번 참</summary>
        public static bool DxgiDropDuplication(object capture)
        {
            if (!Has("dxgi-redup-fail") || s_redupDropped) return false;
            if (s_redupTarget == null) { s_redupTarget = capture; s_redupFirstCall = Stopwatch.GetTimestamp(); }
            if (!ReferenceEquals(capture, s_redupTarget) || Stopwatch.GetElapsedTime(s_redupFirstCall).TotalMilliseconds < 2000) return false;
            s_redupDropped = true;
            return true;
        }

        /// <summary>[HUD 루프] 다시 복제의 스테이징 텍스처 만들기 — 복제를 버린 뒤 처음 한 번 참(크기가 바뀐 것처럼 새로 만들다 실패)</summary>
        public static bool DxgiStagingFail(object capture)
        {
            if (!s_redupDropped || s_redupFailDone || !ReferenceEquals(capture, s_redupTarget)) return false;
            s_redupFailDone = true;
            return true;
        }

        /// <summary>[HUD 루프] dxgi-map-sparse: DXGI 캡처의 매핑 실패가 이어지는 동안 부를 때마다 참 · 거짓을 번갈아 — 참이면 부르는 쪽이 새 화면 없이 시간 초과로 돌아간다
        /// (화면이 초당 10번보다 드물게 바뀌어 매핑 실패 사이사이 시간 초과가 끼는 것처럼 — 화면에 다른 움직임이 있으면 결함 없이는 안 생긴다)</summary>
        public static bool DxgiSparseFrames() => Has("dxgi-map-sparse") && (s_sparseFlip = !s_sparseFlip);

        /// <summary>[HUD 루프] DXGI 캡처가 새 화면을 매핑한 직후(매핑이 성공했을 때) — 참이면 부르는 쪽이 매핑을 풀고 결과를 E_OUTOFMEMORY 로 바꾼다.
        /// dxgi-map-fail: 처음 매핑한 캡처만 그 첫 매핑 2초 뒤부터 늘 참 — 캡처를 새로 만들면 대상이 아니다(새 객체).
        /// dxgi-map-fail-all: 프로세스의 첫 매핑 2초 뒤부터 모든 캡처에서 늘 참 — 다시 만든 캡처도 매핑만 실패한다(생성은 되고 새 화면도 받는다)</summary>
        public static bool DxgiMapFail(object capture)
        {
            if (Has("dxgi-map-retry-late"))
            {
                if (s_mapFailFirst == 0) s_mapFailFirst = Stopwatch.GetTimestamp();
                if (Stopwatch.GetElapsedTime(s_mapFailFirst).TotalMilliseconds is not (>= 2000 and < 4200)) return false;
                s_mapOnceDone = true;   // 실패가 시작됐다 — 그 뒤로는 멈춘 화면처럼 (DxgiStaticScreen)
                return true;
            }
            if (Has("dxgi-map-fail-window"))
            {
                if (s_mapFailFirst == 0) s_mapFailFirst = Stopwatch.GetTimestamp();
                double ms = Stopwatch.GetElapsedTime(s_mapFailFirst).TotalMilliseconds;
                return ms is >= 2000 and < 14000;
            }
            if (Has("dxgi-map-once-static") || Has("dxgi-map-once-resize"))
            {
                if (s_mapFailFirst == 0) s_mapFailFirst = Stopwatch.GetTimestamp();
                if (s_mapOnceDone || Stopwatch.GetElapsedTime(s_mapFailFirst).TotalMilliseconds < 2000) return false;
                s_mapOnceDone = true;
                return true;
            }
            bool all = Has("dxgi-map-fail-all");
            if (!all && !Has("dxgi-map-fail")) return false;
            if (s_mapFailTarget == null) { s_mapFailTarget = capture; s_mapFailFirst = Stopwatch.GetTimestamp(); }
            return (all || ReferenceEquals(capture, s_mapFailTarget)) && Stopwatch.GetElapsedTime(s_mapFailFirst).TotalMilliseconds >= 2000;
        }

        /// <summary>[HUD 루프] dxgi-map-once-static · dxgi-map-retry-late: 매핑 실패가 시작된 뒤로 늘 참 — 부르는 쪽이 받은 화면을 새 화면으로 치지 않는다(화면이 멈춘 것처럼 — 새 화면 없이 돌아간다)</summary>
        public static bool DxgiStaticScreen() => s_mapOnceDone;

        /// <summary>[HUD 루프] dxgi-map-once-resize: 그 한 번의 매핑 실패 뒤 처음 한 번 참 — 부르는 쪽이 복제를 버리고(접근 상실처럼) 다시 복제가 해상도가 바뀐 것처럼
        /// 스테이징(복사해 둔 화면)을 새로 만든다(만들기는 된다). 그 뒤는 dxgi-map-once-static 처럼 멈춘 화면</summary>
        public static bool DxgiResizeAfterMapFail()
        {
            if (!s_mapOnceDone || s_resizeDone || !Has("dxgi-map-once-resize")) return false;
            s_resizeDone = true;
            return true;
        }

        private enum FakeVlmMode { Answer, Down, Absent }

        // 정해진 답 — 받은 JPEG 를 풀어 그 크기를 설명에 넣는다: 테스트가 크롭(긴 변 512)과 그림이 실제로 갔는지까지 본다.
        // 0.6초 기다리는 것은 테스트가 '분석 중'을 볼 틈
        private sealed class FakeVlm(FakeVlmMode mode) : IVlmClient
        {
            public string Model => "가짜 VLM (시험용)";

            public Task<string?> CheckAsync(CancellationToken ct) =>
                Task.FromResult(mode == FakeVlmMode.Absent ? $"Ollama 가 꺼져 있음 (시험용 결함 {EnvVar}=vlm-absent)" : null);

            // vlm-down 은 Ollama 가 꺼진 것 — 미리 올리기·내리기도 실패한다(그 알림 문구를 Test-VlmAnnotation 5 가 본다)
            public Task LoadAsync(CancellationToken ct) => DownOrDone();

            public Task UnloadAsync(CancellationToken ct) => DownOrDone();

            private Task DownOrDone() => mode == FakeVlmMode.Down
                ? Task.FromException(new VlmException($"Ollama 연결 안 됨 (시험용 결함 {EnvVar}=vlm-down)"))
                : Task.CompletedTask;

            public async Task<VlmObservation> ObserveAsync(byte[] jpeg, CancellationToken ct)
            {
                await Task.Delay(mode == FakeVlmMode.Down ? 100 : 600, ct);
                if (mode == FakeVlmMode.Down) throw new VlmException($"Ollama 연결 안 됨 (시험용 결함 {EnvVar}=vlm-down)");
                using var img = Cv2.ImDecode(jpeg, ImreadModes.Color);
                var answers = VlmPrompt.Fields.ToDictionary(f => f.Key, f => f.Key switch
                {
                    "image_usable" or "vehicle_in_box" or "emergency_vehicle_near" or "people_on_road" or "vehicles_stopped_ahead" => "yes",
                    "vehicle_type" => "truck",
                    _ => "no",
                });
                return new VlmObservation($"시험용 가짜 VLM 답 — 그림 {img.Width}×{img.Height}", answers);
            }
        }

        private static readonly HashSet<string> s_faults = new(
            (Environment.GetEnvironmentVariable(EnvVar) ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            StringComparer.OrdinalIgnoreCase);

        private static bool Has(string fault) => s_faults.Contains(fault);

        private static object? s_lostTarget;   // 상실을 일으킬 DXGI 캡처 (TryCapture 가 처음 불린 것)
        private static long s_lostFirstCall, s_lostFirstFrame;
        private static bool s_lostDone;        // 프로세스당 한 번
        private static long s_detectFirst;
        private static bool s_fileOnceDone;    // file-detect-once — 프로세스당 한 번
        private static int s_fileFails;        // file-detect-fail — 지금까지 던진 수
        private static bool s_fileStepDone;    // file-detect-step — 프로세스당 한 번
        private static bool s_fileLoopDone;    // file-loop-throw — 프로세스당 한 번
        private static bool s_sahiWaitDone;    // sahi-wait-swap — 프로세스당 한 번
        private static int s_monitorLists;     // monitors-gone — 지금까지 낸 목록 수 (UI 스레드만)
        private static bool s_sahiStopDone;    // sahi-analysis-stop — 프로세스당 한 번
        private static volatile bool s_stepReading;   // step-read-late — 재생 루프가 한 장 보기의 읽기를 붙들고 있다 (UI 의 길이 다시 재기가 읽는다)
        private static object? s_redupTarget;  // dxgi-redup-fail 의 대상 캡처 (HUD 루프 스레드만)
        private static long s_redupFirstCall;
        private static bool s_redupDropped, s_redupFailDone;

        /// <summary>[UI] HUD 진단 값 끝에 붙이는 글 — 화면에 흔적이 안 남는 결함이 정말 걸렸는지 테스트가 알 수 있게. dxgi-redup-fail 은 0.25초 뒤 되살아나
        /// 상태 · FPS 칸으로는 걸렸는지 알 수 없었다 (2026-12-24 코드 리뷰 14번 — Test-ScreenHud 2b). 안 걸렸으면 빈 글</summary>
        public static string HudNote => s_redupFailDone ? " · 시험용 결함: 스테이징 만들기 실패" : "";
        private static bool s_sparseFlip;         // dxgi-map-sparse 의 번갈이 (HUD 루프 스레드만)
        private static object? s_mapFailTarget;   // dxgi-map-fail 의 대상 캡처 — 처음 매핑한 것 (HUD 루프 스레드만). dxgi-map-fail-all 은 그 첫 매핑 시각만 쓴다
        private static long s_mapFailFirst;
        private static bool s_mapOnceDone;        // dxgi-map-once-static — 한 번 실패시켰다 (HUD 루프 스레드만)
        private static bool s_fileSeekDone;       // file-detect-seek — 프로세스당 한 번
        private static bool s_replayVfrDone;      // replay-vfr-reseek — 프로세스당 한 번
        private static bool s_replaySeekLateDone; // replay-seek-late — 프로세스당 한 번
        private static bool s_analysisStopLateDone; // analysis-stop-late — 프로세스당 한 번
        private static bool s_vlmOffDone;         // vlm-off-late — 프로세스당 한 번
        private static bool s_probePauseDone;     // dxgi-probe-pause — 프로세스당 한 번
        private static bool s_resizeDone;         // dxgi-map-once-resize — 한 번 (HUD 루프 스레드만)
#endif
    }
}

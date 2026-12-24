# 파일 재생 중 검출(추론)이 실패할 때 (2026-11-28 ChatGPT 리뷰 6번) — Debug 빌드의 결함 주입(TestFaults.cs, 환경 변수 DETECTVIEW_TEST_FAULTS)으로 본다.
# 예전엔 검출 예외가 나면 디버그 출력만 남기고 표시·기다림 없이 다음 프레임으로 넘어가, 이어서 실패하면(장치 제거·드라이버 오류 등) 마지막으로 그린 화면이
# 남은 채 파일 끝까지 내달려 '재생 완료'로 끝났다.
#   1) file-detect-once: 영상 3초 넘어 한 프레임의 검출이 실패 → 그 프레임만 건너뛰고 이어 재생한다 (멈추지 않고 상태바 그대로)
#   2) file-detect-fail: 5초 넘어 12번 이어서 실패 → 10번째에 재생이 멈추고(버튼 '재생') 상태바에 '분석 중단 — 00:05.0 부터 …' 와 사유(툴팁에 전문),
#      슬라이더는 실패가 시작된 5.0초로 돌아간다. 그대로 두어도 파일 끝으로 가지 않는다
#   3) 다시 재생 → 결함이 풀려(12번 뒤) 5초 구간부터 이어 분석한다: 슬라이더 5~7.5초, 상태바 '파일: …'
#   3b) 끝 1초 앞으로 옮겨 끝에 닿으면 '재생 완료 — 검출 실패로 2장 건너뜀 (처음 00:03.0)'(사유 전문은 툴팁) — 3초의 한 장 + 분석 중단 뒤 다시 재생에서 건너뛴 한 장
#      (12번째 — 11번째는 멈춘 곳의 한 장 보기가 받았다). 분석 중단이 되돌린 열 장은 다시 분석하니 세지 않는다. 옮겨도 수는 이어 센다(파일을 열 때 · 끝을 알린 뒤 새로)
#      (2026-12-18 둘째 리뷰 18번, 사용자 선택 '건너뛴 장 수 모두' — 예전엔 열 번 안쪽으로 이어진 실패는 중간이든 끝이든 알림 없이 '재생 완료'였다)
#   4) file-detect-step(앱을 새로 띄움): 멈춘 채 9.5초로 옮긴 한 장의 검출이 실패 → 그 위치의 프레임을 박스 없이 보이고(검출 수 칸 '검출 실패') 상태바에 위치·사유,
#      [정밀 분석]은 그 프레임(9초대 — 결과 시각은 0.1초까지, 2026-12-01)을 분석한다 (2026-11-28 GPT-6.2 Astra 리뷰 2번 — 예전엔 그 한 장을 건너뛰어 화면·SAHI 대상은 옮기기 전 프레임, 시각 표시만 새 위치였다).
#      다음에 옮긴 한 장이 검출되면 검출 수 칸이 되돌아온다(상태바는 그사이 [정밀 분석]이 덮어 여기선 보지 않는다 — 5)
#   4b) file-detect-seek(앱을 새로 띄움): 재생 중 9.5초로 옮기고 그 프레임을 검출하는 사이 일시정지 → 그 검출이 실패해도 4) 와 같이 그 위치의 프레임을 박스 없이 보이고
#      [정밀 분석]도 그 프레임을 분석한다 (2026-12-20 여섯째 리뷰 40번 — 예전엔 '멈춘 채 옮긴 한 장'만 그렇게 보여, 재생 중 옮긴 프레임은 재생 중 프레임처럼 건너뛰었다:
#      멈췄으니 다음 프레임도 안 와서 화면 · [정밀 분석]의 대상은 옮기기 전 프레임에 남고 시각 표시만 새 위치였다. 평소엔 옮긴 프레임 하나를 검출하는 사이)
#   5) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 유고 후보가 떠 있는 첫 화면(V1)에서 멈추고 카메라가 돈 뒤의 화면(15초)으로 옮긴 한 장의 검출이 실패해도
#      그 화면의 뷰로 바뀌고(V1 의 구역 Z1·편집이 남지 않는다) 유고 후보는 '관찰 끊김 (시크)'로 끝난다 (2026-12-01 리뷰 1번 — 예전엔 'V1 · 1개'·'⚠ 유고 후보 1'·구역 편집이 그대로 남아
#      새 화면을 보며 그린 구역이 V1 에 저장될 수 있었다). 다음에 옮긴 한 장(16초)이 검출되면 실패 알림이 걷혀 상태바·툴팁이 앞 문구로 돌아온다(ClearFrameFailNote —
#      2026-12-12 리뷰: 예전 검사는 4)에서 [정밀 분석]이 상태바를 먼저 덮어 이 길을 한 번도 지나지 않았다)
#   5b) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 후보가 뜬 뒤 멈추고 9초로 옮긴 한 장의 검출이 실패한 알림이 떠 있는 채 그 후보의 [다시 보기] →
#      다시 보기가 끝나고 이어 재생하면 상태바가 파일 이름 · 툴팁 없음 (2026-12-21 Gemini 12-20 밤 6번 — 예전엔 다시 보기 알림이 실패 알림을 '앞 문구'로 받아 두었다가
#      끝난 뒤 재생하면 그것을 되돌려, 옛 실패 알림이 툴팁과 함께 재생 내내 남았다)
#   5c) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 다시 보는 중에 멈추고 8초로 옮긴 한 장의 검출이 실패, 8.5초의 한 장은 검출됨 → 실패 알림이 걷히면
#      그만둔 다시 보기의 문구가 아니라 파일 이름이고 이어 재생해도 그대로 (2026-12-24 코드 리뷰 4번 — 예전엔 실패 알림이 다시 보기 문구를 '앞 문구'로 받아 두었다가
#      되돌려, '이 동안의 이벤트는 로그에 쌓지 않음'이 평소대로 기록하며 재생하는 내내 남았다)
#   5d) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 다시 보기가 구간 끝에서 멈춘 뒤 8초로 옮긴 한 장의 검출이 실패 → 이어 재생하면 파일 이름
#      (2026-12-24 코드 리뷰 4번 — 예전엔 '다시 보기 끝 — … 에서 멈춤'이 되살아나 재생 내내 남았다)
#   5e) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 검출하지 못한 한 장의 알림(사유는 툴팁)이 떠 있는 채 [CSV 저장] → 바뀐 문구 '이벤트 저장: …' 엔 툴팁이 없다
#      (2026-12-24 코드 리뷰 8번 — 예전엔 글자만 바뀌고 옛 실패 사유가 툴팁으로 남았다)
#   6) file-detect-stuck(앱을 새로 띄움): 5초 넘으면 검출이 늘 실패(장치를 잃은 것처럼 — 한 장 보기도)
#      가) 5초 전에 멈추고 실패하는 자리(5.3 · 5.6 … 8.0초)로 한 장씩 10번 옮긴다 → 장마다 그 위치의 실패 알림, '분석 중단'으로 바뀌어 첫 자리로 되돌아가지 않는다
#          (2026-12-12 리뷰 — 예전엔 실패한 한 장도 재생 중 실패처럼 연속 실패로 세어, 10번째에 분석을 멈추고 첫 실패 자리로 되돌렸다)
#      나) 다시 재생 → 10번 이어서 실패해 분석 중단
#      라) 끝 바로 앞에서 재생해 몇 번 실패한 채 파일 끝에 닿으면 '재생 완료 — 검출 실패로 N장 건너뜀 (처음 00:30.x)'(N 은 열 번 안쪽 — 나)의 중단된 열 장은 빼고, 3b 와 같다).
#          그 뒤 6초로 옮겨 재생 → 6초부터 다시 열 번 실패해 멈추고 6초로 되돌아간다 (2026-12-18 —
#          예전엔 연속 실패 수와 첫 실패 위치를 시크 · 파일 끝에서 비우지 않아 열 번을 채우기 전에 멈추고 '분석 중단 — <끝 위치> 부터'로 끝으로 되돌아갔다)
#      다) [화면 HUD]로 바꾸고 일시정지·재개 → 상태바에 옛 파일의 문구가 되살아나지 않는다 (2026-12-12 리뷰 — 예전엔 '분석 중단' 깃발이 소스를 바꿔도 남아
#          HUD·카메라를 재개하면 상태바가 멈추기 전 파일의 문구로 덮이고 툴팁이 지워졌다)
#      마) analysis-stop-late(앱을 새로 띄움): 열 번째 실패 뒤 루프가 '분석 중단'을 알리기 전에 2초로 옮긴다 → 옮긴 자리에서 이어 분석하고(멈추지 않음)
#          상태바엔 실패 알림만 (2026-12-21 일곱째 리뷰 53번 — 예전엔 알림이 그 시크를 덮어 실패한 자리(5초)로 되돌리고 멈췄다. 평소엔 알림을 보내는 수 ms 틈).
#          그 알림은 3초쯤 읽을 시간을 둔 뒤 검출한 프레임이 걷는다 (2026-12-24 코드 리뷰 1번 — 예전엔 걷는 곳이 없어 정상으로 검출돼도 파일 끝까지 남았다)
#   7) close-log(앱을 새로 띄움): 재생 중에 창을 닫으면(테스트의 다른 곳처럼 프로세스를 죽이지 않고 창 닫기로) 정리(OnClosed)가 끝까지 돌고 끝난다 — 종료 코드 77
#      (2026-12-12 리뷰 — 예전엔 WPF 가 마지막 창이 닫힐 때 종료를 먼저 걸어, 정리가 재생 루프를 기다리는 사이 프로세스가 끝나 VLM 모델 내리기 등이 돌지 않았다)
#   8) file-show-late(앱을 새로 띄움): 재생 중 [정밀 분석] — 루프가 '멈췄나'를 막 본 뒤 0.6초 늦게 내보내는 프레임이 SAHI 결과를 덮지 않는다:
#      0.9초 뒤에도 검출 수 칸 '(SAHI)' · 추적 번호 없음 · 슬라이더가 분석한 프레임 위치 그대로 (2026-12-12 Run-All — 예전엔 그 프레임이 결과 뒤에 나가
#      화면이 다음 프레임으로 넘어가고 검출 수가 번호 붙은 재생 값으로 덮였다. 평소엔 수 ms 틈이라 Test-FilePlayback 에서 가끔만 걸렸다)
#   9) file-seek-late(앱을 새로 띄움, test4 + 차로 구역): 유고 후보의 [다시 보기]를 누른 직후(루프가 그 시크를 꺼내기 전) 슬라이더를 8.5초로 옮긴다 →
#      다시 보기 없이 8.5초부터 이어 재생한다 (2026-12-18 리뷰 10번 — 예전엔 다시 보기 구간이 새 시크에 실려 가, 옮긴 자리에서 '다시 보기 끝'으로 멈추거나
#      그 자리부터 구간 끝까지 이벤트를 로그에 쌓지 않았다. 평소엔 한 프레임 남짓한 틈이다)
#   9f) replay-vfr-reseek(앱을 새로 띄움, test4 + 차로 구역): [다시 보기]의 시크에서 파일이 VFR 로 드러나 루프가 다시 시크를 걸기 직전에 [다시 보기]를 다시 누른다 →
#      새 다시 보기의 알림이 남고 그 구간 끝에서 판정 줄이 그 후보를 묻는다 (2026-12-20 여섯째 리뷰 41번 — 다섯째 리뷰 LM6 에서 들어온 회귀: 옛 구간을 덮어 놓아
#      새 다시 보기의 구간이 지워지고 그만둔 알림이 새 다시 보기를 걷어, 다시 보기 없이 이어 재생했다. 평소엔 VFR 로 드러나는 그 한 프레임을 읽는 사이)
#   9g) stop-late(앱을 새로 띄움, test4 + 차로 구역): [정지]를 누르고 내리기가 끝나기 전에 유고 후보 칩의 '정상'을 고른다(저장은 임시 파일 자리의 폴더로 막음) →
#      내리는 동안은 고르지 못해 '검수를 저장하지 못한 채 영상을 내렸습니다'가 남지 않는다 (2026-12-20 여섯째 리뷰 39번 — 예전엔 내리기 전 확인을 지난 뒤에도 고를 수 있어,
#      저장이 막혀 있으면 고른 것을 묻지도 않고 버리고 그 알림만 남았다. 평소엔 재생 루프가 내려가는 수십 ms 틈)
#   9h) replay-seek-late(앱을 새로 띄움, test4 + 차로 구역): [다시 보기]의 시크를 파일에 건 직후(그 구간을 꺼내 보이기 전) 같은 후보의 [다시 보기]를 다시 누른다 →
#      새 다시 보기가 이어지고 그 구간 끝에서 판정 줄이 그 후보를 묻는다 (2026-12-21 일곱째 리뷰 51번 — 예전엔 시크와 구간을 따로 넘겨, 루프가 옛 시크에 새 구간을 실어
#      보이고 새 시크는 구간 없이 꺼내 다시 보기를 그만둔 것으로 쳤다. 평소엔 한 프레임 남짓한 틈 — grab 으로 시크하는 VFR 파일은 수 초)
#   10) file-loop-throw(앱을 새로 띄움): 3초 넘은 첫 프레임에서 루프가 받아 두지 않던 자리(분석 단계 직전)의 예외 → 재생을 멈춘 것으로 되돌리고(버튼 '재생')
#      상태바에 '재생 중 오류로 멈췄습니다 …'(툴팁에 전문). 다시 재생하면 이어 가고 알림이 걷힌다 (2026-12-18 리뷰 11번 — 예전엔 루프가 조용히 끝나
#      버튼은 '일시정지'인 채 화면이 멈췄고 재생을 눌러도 돌지 않았다)
#   10b) file-loop-throw(앱을 새로 띄움): 3초 전에 멈추고 4초로 옮긴 한 장에서 그 예외가 난다 → [정밀 분석]은 화면에 보이던(멈춘 곳의) 프레임을 분석한다
#      (2026-12-18 리뷰 15번 — 예전엔 분석 대상(_lastFrame)을 화면에 내보내기 전에 바꿔, 그 사이에서 터지면 화면엔 나온 적 없는 4초 프레임을 분석하고 그 시각을 적었다)
#   10c) file-loop-throw + file-loop-seek(앱을 새로 띄움, test4 + 차로 구역): 그 예외가 나는 순간 15초로 옮겨 둔 시크가 있으면 멈춘 채 그 자리의 한 장을 보인다 — 구역 칸이
#      15초 화면의 뷰로 바뀐다. 알림은 그 한 장엔 남고 다시 재생하면 걷힌다 (2026-12-24 코드 리뷰 5번 — 예전엔 슬라이더 · 시각은 15초인데 화면 · 구역은 3초의 것에 머물렀다.
#      평소엔 그 한 프레임을 처리하는 수십 ms 틈)
#   9b) replay-seek-slow(앱을 새로 띄움, test4 + 차로 구역): [다시 보기]의 시크를 루프가 꺼낸 뒤 그 첫 읽기가 1.5초 붙들린 사이(grab 으로 시크하는 파일처럼) 8.5초로 옮긴다 →
#      다시 보기 알림이 걷히고 그 자리부터 이어 재생한다 (2026-12-19 셋째 리뷰를 보다 찾음 — 예전엔 실려 온 구간만 버리고 알리지 않아 상태바에 '다시 보기 — … 로그에 쌓지 않음'이
#      남은 채 평소대로 기록됐고, 재생 버튼으로도 걷히지 않았다)
#   9c) replay-end-late(앱을 새로 띄움, test4 + 차로 구역): 다시 보기가 구간 끝에서 멈추는 순간(루프가 끝 알림을 보내기 전) 같은 후보의 [다시 보기]를 다시 누른다 →
#      새 다시 보기가 처음부터 재생되고 그 구간 끝에서 다시 멈춘다 (2026-12-19 넷째 리뷰 30번 — 예전엔 옛 끝 알림이 새 다시 보기를 '재생'으로 멈춰 세우고
#      '다시 보기 끝'을 띄워, 새 시크를 꺼내지 않은 채 화면이 구간 끝에 멈춰 있었다. 평소엔 한 프레임 남짓한 틈)
#   9d) replay-cancel-late(앱을 새로 띄움, test4 + 차로 구역): 다시 보는 중에 슬라이더를 8.5초로 옮기고, 루프가 그만둔 알림을 보내기 전에 [다시 보기]를 다시 누른다 →
#      새 다시 보기의 알림이 남고 그 구간 끝에서 판정 줄이 그 후보를 묻는다 (2026-12-19 다섯째 리뷰 MH2 — 예전엔 옛 다시 보기를 그만둔 알림이 새 다시 보기의
#      알림과 판정 줄 대상을 지워, 다시 보는 동안 상태바가 '파일: …'이고 끝나도 판정 줄이 뜨지 않았다. 평소엔 옮긴 프레임을 처리하는 수십 ms 틈)
#   9e) 같은 앱: 다시 보는 중에 끝으로 옮겨(파일 끝 — 프레임 없음) 루프가 그만둔 알림을 보내기 전에 [다시 보기]를 다시 누른다 → 9d 와 같다
#   11) box-tiny-hidpi(앱을 새로 띄움): 박스를 배율 450% 인 것처럼 · 가장 작은 상자(4 장치 픽셀)로 그린다 → 앱이 꺼지지 않고 재생이 이어진다
#      (2026-12-19 셋째 리뷰 High 3 — 예전엔 테두리(5 장치 픽셀)를 뺀 폭이 음수라 사각형을 만들다 예외가 났고, 받는 곳이 없어 앱이 꺼졌다)
#   12) sahi-analysis-stop(앱을 새로 띄움): [정밀 분석]이 검출 한 번을 마친 뒤 재생 루프가 '분석 중단'(1초 자리로 되돌림)을 알린 것처럼 → 옛 프레임의 분석 결과가
#      되돌린 화면·상태바를 덮지 않는다 (2026-12-19 셋째 리뷰 — 예전엔 결과가 뒤에 나와 화면·상태바는 분석한 옛 프레임, 슬라이더는 1초로 어긋났다)
#   13) file-seek-late + close-log(앱을 새로 띄움): 재생 루프가 내려가는 데 1초 걸리는 사이 [화면 HUD] 를 누르고 곧바로 창을 닫는다 → 정리가 끝까지 돌고 끝난다(종료 코드 77).
#      새 소스를 세우지 않는다 (2026-12-19 셋째 리뷰 High 1 — 예전엔 내리기를 기다리던 버튼이 창 정리와 같이 깨어나 닫히는 창에 오버레이·HUD 루프를 세웠다.
#      프로세스는 그래도 끝나 이 검사는 고치기 전에도 통과한다 — 고친 길이 닫기를 막지 않는지 본다)
#   14) file-end-late(앱을 새로 띄움): 파일 끝을 읽은 순간(루프가 '재생 완료'를 알리기 전) 슬라이더를 2.5초로 옮긴다 → 끝으로 멈추지 않고 그 자리부터 이어 재생한다
#      (2026-12-19 넷째 리뷰 31번 — 예전엔 끝 알림이 그 시크를 보지 않고 '재생 완료'로 끝에 멈춰, 재생하면 옮긴 자리가 아니라 처음부터였다. 평소엔 수 ms 틈)
# Release(배포본)엔 결함 주입이 없어 건너뛴다 ([INFO])
#
#   pwsh tests\ui\Test-FileDetectFault.ps1
param(
    [string]$ExeDir,
    [string]$Video   # 생략 시 publish\test1.mp4 (30fps — 3초·5초 지점이 프레임 90·150)
)
. (Join-Path $PSScriptRoot 'Common.ps1')

$ExeDir = Resolve-ExeDir $ExeDir
if ($ExeDir -notlike '*\bin\Debug\*') {
    Note '검출 실패 처리' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    Complete-Test
    return
}
$given = @($Video)
if (-not $Video) { $Video = Join-Path $RepoRoot 'publish\test1.mp4' }
Confirm-TestVideos '검출 실패 처리' $Video $given   # 기본 영상이 없으면 [INFO] 로 건너뛰고 끝낸다 (Common.ps1)
$Video = New-TestVideo $Video   # 임시 폴더의 하드 링크 — 원본 영상 옆의 파일을 읽거나 건드리지 않는다 (Common.ps1)
$name = Split-Path $Video -Leaf

# 슬라이더가 $from 을 넘은 뒤 $stillMs 동안 그대로면 참 — 재생 루프가 프레임을 내보내다 멈춘 순간(파일 끝 · 다시 보기 구간 끝)을 잡는다
function Wait-SliderStill($range, [double]$from, [int]$timeoutMs = 15000, [int]$stillMs = 120) {
    if (-not (WaitFor { $range.Current.Value -ge $from } $timeoutMs 20)) { return $false }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $last = $range.Current.Value
    $since = 0
    while ($sw.ElapsedMilliseconds -lt 3000) {
        Start-Sleep -Milliseconds 20
        $v = $range.Current.Value
        if ($v -ne $last) { $last = $v; $since = $sw.ElapsedMilliseconds }
        elseif ($sw.ElapsedMilliseconds - $since -ge $stillMs) { return $true }
    }
    $false
}

# 열린 메뉴(ContextMenu — 앱 창 밖의 팝업 창)의 항목을 AutomationId 로 찾아 누른다 (Test-Incident 와 같은 도우미). 못 찾거나 꺼져 있으면 $false
function Invoke-MenuItem([string]$Id, [int]$TimeoutMs = 3000) {
    $itemCond = New-Object System.Windows.Automation.AndCondition((New-Object $PC ($AE::ProcessIdProperty, $proc.Id)), (New-Object $PC ($AE::AutomationIdProperty, $Id)))
    $found = @{}
    $ok = WaitFor {
        foreach ($w in $AE::RootElement.FindAll($Tree::Children, (New-Object $PC ($AE::ProcessIdProperty, $proc.Id)))) {
            $e = $w.FindFirst($Tree::Descendants, $itemCond)
            if ($e) { $found.El = $e; return $true }
        }
        $false
    } $TimeoutMs
    if (-not $ok -or -not $found.El.Current.IsEnabled) { return $false }
    Click $found.El
    Start-Sleep -Milliseconds 250
    $true
}

# 이벤트 로그를 펼쳐(접혀 있을 때 부른다) 첫 유고 후보 행의 [다시 보기] 버튼을 찾는다. 후보 행이 없으면 $null
function Open-ReplayButton($Root) {
    Click (Need $Root 'Btn_EventToggle')
    $null = WaitFor { $null -ne (ById $Root 'EventList') } 3000
    $item = @((Need $Root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
    if ($item) { $item.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) }
}

$proc = $null
try {
    $proc = Start-DetectView $ExeDir -Faults 'file-detect-once,file-detect-fail'   # 환경 변수는 띄우는 순간만 바꾼다 (Common.ps1)
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $count = Need $root 'Txt_DetectionCount'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)

    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -eq "파일: $name" } 10000
    Check '재생 시작' $ok "상태='$(NameOf $status)'"

    # 1) 3초 넘어 한 프레임 실패 — 4.2초까지 멈추지 않고 이어 간다
    $ok = WaitFor { $range.Current.Value -gt 4200 } 8000
    Check '한 프레임 검출 실패 → 건너뛰고 이어 재생' ($ok -and (NameOf $play) -eq '일시정지' -and (NameOf $status) -eq "파일: $name") `
        ('위치 {0:N0} ms · 버튼 {1} · 상태 {2}' -f $range.Current.Value, (NameOf $play), (NameOf $status))

    # 2) 5초 넘어 이어서 실패 — 멈추고 알린다
    $ok = WaitFor { (NameOf $status) -like '분석 중단*' } 5000
    $st = NameOf $status
    Check '이어서 실패 → 재생이 멈추고 위치·사유를 알림' ($ok -and $st -like '분석 중단 — 00:05.0 부터 검출이 계속 실패했습니다: 시험용 결함: 검출 예외 (*' -and (NameOf $play) -eq '재생') `
        "상태='$st' · 버튼 $(NameOf $play)"
    Check '사유 전문은 상태바 툴팁' ($status.Current.HelpText -like '*file-detect-fail*') "툴팁='$($status.Current.HelpText)'"
    $ok = WaitFor { [Math]::Abs($range.Current.Value - 5000) -le 1 } 2000
    Check '슬라이더는 실패가 시작된 곳(5.0초)으로' $ok ('{0:N0} ms' -f $range.Current.Value)
    Start-Sleep -Milliseconds 1500
    Check '멈춘 채 그대로 — 파일 끝까지 가지 않음' ((NameOf $status) -like '분석 중단*' -and $range.Current.Value -lt 5100 -and (NameOf $play) -eq '재생') `
        ('1.5초 뒤 위치 {0:N0} ms · 상태 {1}' -f $range.Current.Value, (NameOf $status))

    # 3) 다시 재생 — 결함이 풀려 5초 구간부터 이어 분석한다
    Click $play
    $ok = WaitFor { $range.Current.Value -gt 5500 } 5000
    Start-Sleep -Milliseconds 300
    $v = $range.Current.Value
    Check '다시 재생 → 그 구간부터 이어 분석' ($ok -and $v -lt 7500 -and (NameOf $status) -eq "파일: $name" -and (NameOf $play) -eq '일시정지' -and (NameOf $count) -match '^검출 \d+') `
        ('위치 {0:N0} ms · 상태 {1} · {2}' -f $v, (NameOf $status), (NameOf $count))

    # 3b) 끝에 닿으면 이번 재생에서 검출 실패로 건너뛴 프레임 수와 처음 실패한 시각을 '재생 완료' 뒤에 붙인다 (2026-12-18 둘째 리뷰 18번)
    #     3초의 한 장 + 다시 재생에서 건너뛴 12번째 = 2장. 분석 중단의 열 장은 그 자리부터 다시 분석했으니 빼고, 옮겨도 수는 이어 센다
    $range.SetValue([double]$range.Current.Maximum - 1000)
    $ended = WaitFor { (NameOf $status) -like '재생 완료*' } 5000
    Check '3b) 끝에 닿으면 건너뛴 장 수 · 처음 실패 시각 (중단된 열 장은 빼고) · 사유는 툴팁' `
        ($ended -and (NameOf $status) -eq '재생 완료 — 검출 실패로 2장 건너뜀 (처음 00:03.0)' -and $status.Current.HelpText -like '*file-detect-fail*') `
        "상태='$(NameOf $status)' · 툴팁='$($status.Current.HelpText)'"

    # 4) 멈춘 채 옮긴 한 장의 검출 실패 — 결함이 다른 앱을 새로 띄운다
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $count = Need $root 'Txt_DetectionCount'
    $sahi = Need $root 'Btn_Sahi'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    # 검출한 프레임이 보인 뒤에 멈춘다 — 한 장 보기만 결함이 나고 재생 중 프레임은 멀쩡하다. 첫 프레임 전에 멈추면 실패한 한 장 뒤에 보일 프레임이 아예 없어
    # 예전 코드에선 [정밀 분석]이 '분석할 프레임이 없습니다' 창을 띄웠다(같은 결함의 다른 모습 — 이 검사는 옛 프레임이 남는 쪽을 본다)
    $null = WaitFor { (NameOf $status) -eq "파일: $name" -and (NameOf $count) -match '^검출 \d+' -and $range.Current.Value -gt 0 } 10000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $range.SetValue(9500)
    $ok = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000
    $st = NameOf $status
    Check '멈춘 채 옮긴 한 장의 검출 실패 → 그 위치를 박스 없이 보이고 위치·사유를 알림' `
        ($ok -and $st -like '00:09.5 프레임을 검출하지 못해 박스 없이 보입니다: 시험용 결함: 한 장 보기 검출 예외 (*' -and (NameOf $count) -eq '검출 실패' -and [Math]::Abs($range.Current.Value - 9500) -le 50) `
        ('상태={0} · {1} · 위치 {2:N0} ms' -f $st, (NameOf $count), $range.Current.Value)
    Click $sahi
    $ok = WaitFor { (NameOf $status) -like '정밀 분석 완료*' } 30000
    Check '[정밀 분석]은 옮긴 위치(9초대)의 프레임을 분석' ($ok -and (NameOf $status) -match '^정밀 분석 완료: \d+개 \(00:09\.\d\)$') "상태='$(NameOf $status)'"
    $range.SetValue(6000)   # 다음 한 장은 결함이 없다 — 검출되고 '검출 실패' 가 걷힌다
    $ok = WaitFor { (NameOf $count) -match '^검출 \d+$' } 5000
    Check '다음에 옮긴 한 장은 검출됨 (검출 수 칸이 되돌아옴)' ($ok -and [Math]::Abs($range.Current.Value - 6000) -le 50) ('{0} · 위치 {1:N0} ms · 상태 {2}' -f (NameOf $count), $range.Current.Value, (NameOf $status))

    # 4b) 재생 중 옮긴 한 장의 검출이 그 사이 누른 일시정지 뒤 실패 (file-detect-seek — 옮긴 프레임의 검출이 일시정지를 3초까지 기다린 뒤 한 번 예외).
    #     4) 와 같이 그 위치의 프레임을 박스 없이 보이고 [정밀 분석]도 그 프레임을 쓴다 (2026-12-20 여섯째 리뷰 40번)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-detect-seek'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $count = Need $root 'Txt_DetectionCount'
    $sahi = Need $root 'Btn_Sahi'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $playing = WaitFor { (NameOf $status) -eq "파일: $name" -and (NameOf $play) -eq '일시정지' -and $range.Current.Value -gt 1000 } 10000
    $range.SetValue(9500)
    Start-Sleep -Milliseconds 300   # 루프가 그 시크를 꺼내 옮긴 프레임을 검출하는 중 — 결함이 일시정지를 기다린다
    Click $play
    $ok = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000
    $st = NameOf $status
    Check '4b) 재생 중 옮긴 한 장의 검출이 일시정지 뒤 실패 → 그 위치를 박스 없이 보이고 위치·사유를 알림' `
        ($playing -and $ok -and $st -like '00:09.5 프레임을 검출하지 못해 박스 없이 보입니다: 시험용 결함: 옮긴 프레임 검출 예외 (*' -and (NameOf $count) -eq '검출 실패' -and (NameOf $play) -eq '재생') `
        ('재생 중 {0} · 상태={1} · {2} · 버튼 {3} · 위치 {4:N0} ms' -f $playing, $st, (NameOf $count), (NameOf $play), $range.Current.Value)
    Click $sahi
    $ok = WaitFor { (NameOf $status) -like '정밀 분석 완료*' } 30000
    Check '4b) [정밀 분석]은 옮긴 위치(9초대)의 프레임을 분석' ($ok -and (NameOf $status) -match '^정밀 분석 완료: \d+개 \(00:09\.\d\)$') "상태='$(NameOf $status)'"

    $incSrc = Join-Path $RepoRoot 'publish\test4.mp4'
    # 이 단계만 test4 를 쓴다 — 없으면 이 단계만 건너뛴다(1~4 는 test1 로 이미 봤다)
    if (-not (Test-Path -LiteralPath $incSrc)) { Add-VideoSkip '5) 다른 화면으로 옮긴 한 장의 검출 실패' $incSrc }
    else {
        # 5) 다른 화면으로 옮긴 한 장의 검출 실패 — 시크 뒤 정리·화면 식별은 검출과 상관없이 그 프레임으로 한다 (2026-12-01 리뷰 1번)
        Stop-DetectView $proc
        $proc = $null
        $incVideo = New-TestVideo $incSrc
        # Test-Incident 와 같은 차로 구역 — 0~10.5초에 멈춘 덤프트럭이 약 5.2초에 유고 후보, 10.5초에 카메라가 돌아 15초는 다른 화면
        '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
            Set-Content -Encoding utf8 "$incVideo.roi.json"
        $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $count = Need $root 'Txt_DetectionCount'
        $zoneCount = Need $root 'Txt_ZoneCount'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $ok = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        $pausedAt = [int]$range.Current.Value
        $ind = ById $root 'Txt_EventIncident'
        Check '첫 화면에서 유고 후보가 뜬 채 멈춤 (뷰 V1 · 구역 1개)' ($ok -and $pausedAt -lt 10300 -and (NameOf $zoneCount) -eq 'V1 · 1개' -and $null -ne $ind -and (NameOf $ind) -eq '⚠ 유고 후보 1') `
            "위치 $pausedAt ms · 구역 '$(NameOf $zoneCount)' · 표시 '$(if ($ind) { NameOf $ind })'"
        $range.SetValue(15000)
        $ok = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000
        $null = WaitFor { (NameOf $zoneCount) -ne 'V1 · 1개' -and $null -eq (ById $root 'Txt_EventIncident') } 3000
        $zc = NameOf $zoneCount
        $add = Need $root 'Btn_ZoneAdd'
        $z1 = (Need $root 'ZoneList').FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, 'Z1 차로')))
        Check '15초 한 장의 검출 실패 → 그 화면의 뷰로 (V1 의 구역·편집이 남지 않음)' `
            ($ok -and (NameOf $count) -eq '검출 실패' -and $zc -ne 'V1 · 1개' -and $null -eq $z1 -and ($zc -match '^V([2-9]|\d\d+) · 0개$' -or -not $add.Current.IsEnabled)) `
            "구역 '$zc' · Z1 $(if ($z1) { '보임' } else { '없음' }) · [추가] 켜짐=$($add.Current.IsEnabled) · $(NameOf $count) · 위치 $([int]$range.Current.Value) ms · 상태 '$(NameOf $status)'"
        $toggle = Need $root 'Btn_EventToggle'
        Click $toggle
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $rows = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | ForEach-Object { $_.Current.Name })
        $ind = ById $root 'Txt_EventIncident'
        Check '유고 후보는 시크로 끝남 (헤더 표시 사라짐 · 관찰 끊김 (시크) 행)' ($null -eq $ind -and @($rows | Where-Object { $_ -like '*관찰 끊김 (시크)*' }).Count -eq 1) `
            "표시 '$(if ($ind) { NameOf $ind })' · 유고 행: $(@($rows | Where-Object { $_ -like '*유고*' }) -join ' | ')"
        # 다음에 옮긴 한 장(결함은 한 번뿐)이 검출되면 실패 알림이 걷혀 상태바·툴팁이 앞 문구로 돌아온다 (ClearFrameFailNote)
        $incName = Split-Path $incVideo -Leaf
        $range.SetValue(16000)
        $ok = WaitFor { (NameOf $count) -match '^검출 \d+$' -and (NameOf $status) -eq "파일: $incName" } 5000
        $tip = $status.Current.HelpText
        Check '다음 한 장이 검출되면 실패 알림이 걷힘 (상태바 · 툴팁)' ($ok -and [string]::IsNullOrEmpty($tip)) `
            "상태='$(NameOf $status)' · 툴팁='$tip' · $(NameOf $count) · 위치 $([int]$range.Current.Value) ms"

        # 5b) 검출하지 못한 한 장의 알림이 떠 있는 채 [다시 보기] — 결함은 프로세스당 한 번이라 앱을 새로 띄운다
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        $range.SetValue(9000)   # 카메라가 돌기 전(10.5초)의 같은 화면 — 후보는 '관찰 끊김 (시크)'로 끝나고 행은 남는다
        $failed = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        $armed = WaitFor { (NameOf $status) -like '다시 보기 — *' } 3000 20
        $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
        if ($ended) { Click $play }
        $resumed = WaitFor { (NameOf $play) -eq '일시정지' } 3000
        Start-Sleep -Milliseconds 1500
        $st = NameOf $status
        $tip = $status.Current.HelpText
        Check '5b) 검출하지 못한 한 장의 알림이 떠 있는 채 [다시 보기] → 끝난 뒤 이어 재생하면 옛 실패 알림이 되살아나지 않음 (상태바 파일 이름 · 툴팁 없음)' `
            ($declared -and $failed -and $null -ne $replayBtn -and $armed -and $ended -and $resumed -and $st -eq "파일: $incName" -and [string]::IsNullOrEmpty($tip)) `
            "후보 $declared · 실패 알림 $failed · 버튼 $($null -ne $replayBtn) · 다시 보기 $armed · 끝 $ended · 이어 재생 $resumed · 상태='$st' · 툴팁='$tip' · 위치 $([int]$range.Current.Value) ms"

        # 5c) 다시 보는 중에 멈추고 옮긴 한 장의 검출이 실패 → 실패 알림이 걷힐 때 그만둔 다시 보기의 문구가 되살아나지 않는다 (2026-12-24 코드 리뷰 4번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $count = Need $root 'Txt_DetectionCount'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        $replayBtn = Open-ReplayButton $root
        if ($replayBtn) { Click $replayBtn }
        $armed = WaitFor { (NameOf $status) -like '다시 보기 — *' } 3000 20
        Start-Sleep -Milliseconds 800
        Click $play   # 구간 안에서 멈춘다 — 다시 보기는 아직 살아 있고, 옮기면 그만둔 것이 된다
        $paused = WaitFor { (NameOf $play) -eq '재생' } 3000
        $range.SetValue(8000)
        $failed = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000 20
        $range.SetValue(8500)   # 결함은 한 번뿐이라 이 한 장은 검출된다
        $stepped = WaitFor { (NameOf $count) -match '^검출 \d+$' -and (NameOf $status) -notlike '*검출하지 못해*' } 5000 20
        Start-Sleep -Milliseconds 300
        $stStep = NameOf $status
        Click $play
        $resumed = WaitFor { (NameOf $play) -eq '일시정지' } 3000
        Start-Sleep -Milliseconds 1200
        $st = NameOf $status
        $tip = $status.Current.HelpText
        Check '5c) 다시 보는 중에 옮긴 한 장의 검출 실패 → 알림이 걷히면 그만둔 다시 보기의 문구가 아니라 파일 이름 (이어 재생해도 그대로)' `
            ($declared -and $null -ne $replayBtn -and $armed -and $paused -and $failed -and $stepped -and $stStep -eq "파일: $incName" -and $resumed -and $st -eq "파일: $incName" -and [string]::IsNullOrEmpty($tip)) `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · 다시 보기 $armed · 멈춤 $paused · 실패 알림 $failed · 다음 한 장 $stepped (상태='$stStep') · 이어 재생 $resumed (상태='$st' · 툴팁='$tip') · 위치 $([int]$range.Current.Value) ms"

        # 5d) 다시 보기가 구간 끝에서 멈춘 뒤 옮긴 한 장의 검출이 실패 → 이어 재생하면 '다시 보기 끝 …' 이 되살아나지 않는다 (2026-12-24 코드 리뷰 4번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        $replayBtn = Open-ReplayButton $root
        if ($replayBtn) { Click $replayBtn }
        $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 20000
        $range.SetValue(8000)
        $failed = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000 20
        Click $play
        $resumed = WaitFor { (NameOf $play) -eq '일시정지' } 3000
        Start-Sleep -Milliseconds 1200
        $st = NameOf $status
        $tip = $status.Current.HelpText
        Check '5d) 다시 보기가 끝난 뒤 옮긴 한 장의 검출 실패 → 이어 재생하면 다시 보기 끝 문구가 되살아나지 않고 파일 이름' `
            ($declared -and $null -ne $replayBtn -and $ended -and $failed -and $resumed -and $st -eq "파일: $incName" -and [string]::IsNullOrEmpty($tip)) `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · 다시 보기 끝 $ended · 실패 알림 $failed · 이어 재생 $resumed · 상태='$st' · 툴팁='$tip' · 위치 $([int]$range.Current.Value) ms"

        # 5e) 검출하지 못한 한 장의 알림(사유는 툴팁)이 떠 있는 채 다른 문구로 바뀜([CSV 저장]) → 옛 사유가 그 문구의 툴팁으로 남지 않는다 (2026-12-24 코드 리뷰 8번).
        #     저장할 이벤트는 처음부터 구역 안에 선 트럭의 '이미 안에 있음' 행이면 된다 — 후보가 선언될 때까지 기다리지 않는다
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'file-detect-step'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $playing = WaitFor { (NameOf $status) -eq "파일: $incName" -and $range.Current.Value -ge 1500 } 10000
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        $range.SetValue(9000)
        $failed = WaitFor { (NameOf $status) -like '*검출하지 못해*' } 5000 20
        $tipFail = $status.Current.HelpText
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        Click (Need $root 'Btn_EventSave')
        $saved = WaitFor { (NameOf $status) -like '이벤트 저장: *' } 3000 20
        $st = NameOf $status
        $tip = $status.Current.HelpText
        Check '5e) 검출 실패 알림이 떠 있는 채 [CSV 저장] → 바뀐 문구에 옛 실패 사유가 툴팁으로 남지 않음' `
            ($playing -and $failed -and $tipFail -like '*file-detect-step*' -and $saved -and [string]::IsNullOrEmpty($tip)) `
            "재생 $playing · 실패 알림 $failed (툴팁='$tipFail') · 저장 $saved · 상태='$st' · 툴팁='$tip'"
    }

    # 6) 검출이 늘 실패할 때(장치를 잃은 것처럼) — 멈춘 채 옮긴 한 장 · 분석 중단 뒤 소스 바꾸기
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-detect-stuck'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $count = Need $root 'Txt_DetectionCount'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $null = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 1000 } 10000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $pausedAt = [int]$range.Current.Value
    # 가) 실패하는 자리로 한 장씩 10번 — 장마다 새 위치의 알림이 뜰 때까지 기다린다(한꺼번에 옮기면 루프가 마지막 것만 보인다).
    #     알림의 시각은 그 프레임의 PTS 를 0.1초에서 버린 것이라 옮긴 값보다 0.1초 작게 찍힐 수 있다(7.4초 → '00:07.3') — 글자가 바뀌었는지만 본다
    $stepsOk = $pausedAt -lt 4500
    $miss = ''
    $prev = NameOf $status
    for ($i = 1; $i -le 10 -and $stepsOk; $i++) {
        $ms = 5000 + 300 * $i
        $range.SetValue($ms)
        if (WaitFor { $s = NameOf $status; $s -ne $prev -and $s -like '00:0?.? 프레임을 검출하지 못해 박스 없이 보입니다*' } 5000) { $prev = NameOf $status }
        else { $stepsOk = $false; $miss = " · $i 번째($ms ms)에서 상태='$(NameOf $status)'" }
    }
    Start-Sleep -Milliseconds 800
    $st = NameOf $status
    Check '6) 멈춘 채 실패한 한 장을 10번 옮겨도 장마다 그 위치를 알리고 분석 중단으로 바뀌지 않음' `
        ($stepsOk -and $st -like '00:0[78].? 프레임을 검출하지 못해*' -and [Math]::Abs($range.Current.Value - 8000) -le 50 -and (NameOf $count) -eq '검출 실패') `
        ("멈춘 곳 $pausedAt ms · 마지막 상태='$st' · 위치 {0:N0} ms · {1}$miss" -f $range.Current.Value, (NameOf $count))
    # 나) 다시 재생 — 재생 중 프레임은 10번 이어서 실패하면 멈춘다
    Click $play
    $ok = WaitFor { (NameOf $status) -like '분석 중단*' } 8000
    Check '6) 다시 재생 → 이어서 실패해 분석 중단' ($ok -and (NameOf $status) -like '분석 중단 — 00:08.* 부터 검출이 계속 실패했습니다: 시험용 결함: 검출이 계속 실패 (*' -and (NameOf $play) -eq '재생') `
        "상태='$(NameOf $status)' · 버튼 $(NameOf $play)"
    # 라) 끝에서 실패한 수가 시크 뒤로 이어지지 않는다 — 끝 0.15초 앞(30fps 로 남은 프레임 넷쯤: 열 번이 안 된다)에서 재생해 실패한 채 끝에 닿고, 6초로 옮겨 재생한다.
    #     옮긴 한 장의 실패는 세지 않으니 6초 뒤로 열 번 실패해야 멈춘다 — 예전엔 끝에서 센 수에 이어 세어 일찍 멈추고 끝 위치로 되돌아갔다
    $end = [double]$range.Current.Maximum
    $range.SetValue($end - 150)
    Start-Sleep -Milliseconds 800   # 멈춘 채 옮긴 한 장 (분석 중단 알림 중이라 상태바는 그대로다)
    Click $play
    $ended = WaitFor { (NameOf $status) -like '재생 완료*' } 8000
    $endNote = NameOf $status
    Check '6) 끝에서 실패한 채 닿으면 재생 완료에 건너뛴 장 수 (나)의 중단된 열 장은 빼고 열 번 안쪽 · 처음은 끝 0.2초 안)' `
        ($ended -and $endNote -match '^재생 완료 — 검출 실패로 [1-9]장 건너뜀 \(처음 00:30\.[7-9]\)$' -and $status.Current.HelpText -like '*file-detect-stuck*') `
        "상태='$endNote' · 툴팁='$($status.Current.HelpText)' · 끝 $([int]$end) ms"
    $range.SetValue(6000)
    $stepped = WaitFor { (NameOf $status) -like '00:0[56].? 프레임을 검출하지 못해*' } 5000
    Click $play
    $ok = WaitFor { (NameOf $status) -like '분석 중단*' } 8000
    Check '6) 끝에서 실패한 수가 시크 뒤로 이어지지 않음 — 6초부터 다시 열 번 실패해 멈추고 6초로 되돌아감' `
        ($ended -and $stepped -and $ok -and (NameOf $status) -like '분석 중단 — 00:06.* 부터 검출이 계속 실패했습니다:*' -and [Math]::Abs($range.Current.Value - 6000) -le 150) `
        "끝 $([int]$end) ms · 재생 완료 $ended · 6초 한 장 $stepped · 상태='$(NameOf $status)' · 위치 $([int]$range.Current.Value) ms"
    # 다) HUD 로 바꾸고 일시정지·재개 — 파일의 '분석 중단' 이 되살아나지 않는다
    Click (Need $root 'Btn_Screen')
    $ok = WaitFor { (NameOf $status) -like '*캡처 *' } 10000
    $hudSt = NameOf $status
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '일시정지' } 3000
    Start-Sleep -Milliseconds 500
    $st = NameOf $status
    Check '6) 분석 중단 뒤 HUD 로 바꿔 일시정지·재개 → 상태바는 HUD 문구 그대로 (옛 파일 문구 없음)' `
        ($ok -and $st -like '*캡처 *' -and $st -notlike '*파일:*' -and $st -notlike '*검출하지 못해*' -and $st -notlike '분석 중단*') "HUD 시작 때='$hudSt' · 재개 뒤='$st'"
    # 마) 분석 중단을 알리기 직전에 옮긴 자리 (analysis-stop-late — 루프가 열 번째 실패를 보고 알림을 보내기 전에 새 시크를 5초까지 기다린다) →
    #     옮긴 자리(2초)에서 이어 분석한다: 실패한 자리로 되돌아가 멈추지 않고 상태바에 실패 알림만 (2026-12-21 일곱째 리뷰 53번)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-detect-stuck,analysis-stop-late'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $reached = WaitFor { $range.Current.Value -ge 4800 } 15000
    Start-Sleep -Milliseconds 1500   # 5초 뒤 열 번 실패하면(0.4초 남짓) 루프가 알림 앞에서 새 시크를 기다린다 — 실패한 프레임은 보이지 않아 슬라이더는 5초 앞에 선다
    $range.SetValue(2000)
    $warned = WaitFor { (NameOf $status) -like '*검출이 계속 실패*옮긴 자리*' } 3000 20
    $warnSt = NameOf $status
    Start-Sleep -Milliseconds 600
    $v = $range.Current.Value
    Check '6) 분석 중단을 알리기 직전에 2초로 옮김 → 옮긴 자리에서 이어 분석 (실패한 5초로 되돌아가 멈추지 않음 · 상태바에 실패 알림)' `
        ($reached -and $warned -and $warnSt -like '*00:0[45].* 부터*' -and $v -ge 2000 -and $v -lt 4500 -and (NameOf $play) -eq '일시정지') `
        "5초 닿음 $reached · 알림 $warned ('$warnSt') · 0.6초 뒤 위치 $([int]$v) ms · 버튼 $(NameOf $play) · 상태='$(NameOf $status)'"
    # 그 알림은 읽을 시간(FailNoteHoldMs 3초)을 둔 뒤 검출한 프레임이 걷는다 — 예전엔 글자만 쓰고 걷는 곳이 없어 파일 끝까지 남았다 (2026-12-24 코드 리뷰 1번).
    # 이 결함은 5초부터 늘 실패하니 처음 쪽으로 다시 옮겨, 걷히는 때(알림에서 3초 뒤 — 영상 2.8초쯤)가 그 앞이 되게 한다
    $held = (NameOf $status) -like '*옮긴 자리*'
    $range.SetValue(500)
    $cleared = WaitFor { (NameOf $status) -eq "파일: $name" } 6000 20
    $v = $range.Current.Value
    Check '6) 옮긴 자리에서 정상으로 검출되면 그 실패 알림이 3초쯤 뒤 걷힘 (상태바 · 툴팁)' `
        ($held -and $cleared -and [string]::IsNullOrEmpty($status.Current.HelpText) -and $v -lt 4900 -and (NameOf $play) -eq '일시정지') `
        "0.6초 뒤엔 아직 있음 $held · 걷힘 $cleared (위치 $([int]$v) ms) · 상태='$(NameOf $status)' · 툴팁='$($status.Current.HelpText)' · 버튼 $(NameOf $play)"

    # 7) 재생 중에 창 닫기 — 정리가 끝까지 돌았으면 종료 코드 77 (close-log)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'close-log'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $playing = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 1500 } 10000
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $null = $proc.CloseMainWindow()
    $exited = $proc.WaitForExit(15000)
    $code = if ($exited) { $proc.ExitCode } else { '(안 끝남)' }
    Check '7) 재생 중에 창을 닫아도 정리가 끝까지 돌고 끝남 (종료 코드 77)' ($playing -and $exited -and $code -eq 77) `
        "재생 중 닫음=$playing · 종료 코드 $code · $([int]$sw.ElapsedMilliseconds) ms"
    if ($exited) { $proc = $null }

    # 8) 재생 중 [정밀 분석] — '멈췄나'를 막 지난 프레임이 결과를 덮지 않는다 (file-show-late 가 그 틈을 0.6초로 늘린다)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-show-late'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $count = Need $root 'Txt_DetectionCount'
    $sahi = Need $root 'Btn_Sahi'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    # 2초부터 프레임마다 문을 지난 뒤 0.6초씩 늦는다. 한 프레임이 화면에 나온 순간을 잡고 0.25초 뒤에 누른다 — 루프는 그사이 다음 프레임을 읽고 검출해(수십 ms)
    # 문을 지나 늦추는 중이다. 곧바로 누르면 루프가 아직 문 앞이라 그 프레임을 들고 있어 경쟁이 안 난다(처음 짠 검사가 고치기 전 빌드에서도 통과했다)
    $playing = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 2500 } 15000
    $v0 = $range.Current.Value
    $moved = WaitFor { $range.Current.Value -ne $v0 } 3000 20
    Start-Sleep -Milliseconds 250
    Click $sahi
    $done = WaitFor { (NameOf $status) -like '정밀 분석 완료*' } 30000
    $st = NameOf $status
    $atDone = $range.Current.Value
    Start-Sleep -Milliseconds 900   # 늦게 나가는 프레임이 있었다면 이미 나왔을 시간
    $after = $range.Current.Value
    $cnt = NameOf $count
    $marks = $count.Current.ItemType
    $cc = @{}
    $sameCounts = Test-ClassCountsMatch $count $cc
    # 분석한 프레임 위치(상태바, 0.1초)와 슬라이더 위치가 같아야 한다 — 화면에 보이던 프레임을 분석했다
    $shown = if ($st -match '\((\d+):(\d+)\.(\d)\)$') { [int]$Matches[1] * 60000 + [int]$Matches[2] * 1000 + [int]$Matches[3] * 100 } else { -1 }
    Check '8) 재생 중 [정밀 분석] → 늦게 나가는 프레임이 결과를 덮지 않음 (검출 수 (SAHI) · 추적 번호 없음 · 화면이 다음 프레임으로 안 넘어감)' `
        ($playing -and $moved -and $done -and $cnt -like '*(SAHI)*' -and [string]::IsNullOrEmpty($marks) -and $sameCounts -and $after -eq $atDone) `
        "상태='$st' · 검출='$cnt' 범례='$($cc.Counts.Text)' · 번호='$marks' · 슬라이더 완료 때 $([int]$atDone) ms → 0.9초 뒤 $([int]$after) ms"
    Check '8) [정밀 분석]은 화면에 보이던 프레임을 분석 (상태바 위치 = 슬라이더, 0.1초 단위)' `
        ($shown -ge 0 -and [Math]::Abs($shown - $after) -lt 100) "상태바 위치 $shown ms · 슬라이더 $([int]$after) ms"
    # 9) [다시 보기]를 누른 직후(루프가 그 시크를 꺼내기 전) 다른 곳으로 옮김 — 다시 보기 구간이 새 시크에 실려 가지 않는다 (file-seek-late 가 그 틈을 1초로 늘린다)
    if (-not (Test-Path -LiteralPath $incSrc)) { Add-VideoSkip '9) 다시 보기 직후 다른 곳으로 옮김' $incSrc }
    else {
        Stop-DetectView $proc
        $proc = $null
        $incVideo = New-TestVideo $incSrc
        $incName = Split-Path $incVideo -Leaf
        '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
            Set-Content -Encoding utf8 "$incVideo.roi.json"
        $proc = Start-DetectView $ExeDir -Faults 'file-seek-late'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        # 버튼이 처리된 것(상태바에 구간)을 본 뒤에 옮긴다 — 루프는 [다시 보기]의 시크를 꺼내기 전 1초 쉬는 중이다
        $armed = WaitFor { (NameOf $status) -like '다시 보기 — *' } 800 20
        $range.SetValue(8500)
        $moved = WaitFor { $range.Current.Value -gt 9000 } 5000
        $st = NameOf $status
        Check '9) [다시 보기] 직후 다른 곳(8.5초)으로 옮김 → 다시 보기 없이 그 자리부터 이어 재생 (구간이 새 시크에 실려 가지 않음)' `
            ($declared -and $null -ne $replayBtn -and $armed -and $moved -and $st -eq "파일: $incName" -and (NameOf $play) -eq '일시정지') `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · 구간 표시 $armed · 상태='$st' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"

        # 9b) [다시 보기]의 시크를 루프가 꺼낸 뒤 그 첫 읽기 사이에 옮김 (replay-seek-slow 가 그 읽기를 1.5초 붙든다 — grab 으로 시크하는 파일이 목표를 따라가는 동안처럼)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'replay-seek-slow'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        # 버튼이 처리된 뒤 루프가 그 시크를 꺼내 첫 읽기에 붙들릴 틈을 두고 옮긴다
        $armed = WaitFor { (NameOf $status) -like '다시 보기 — *' } 800 20
        Start-Sleep -Milliseconds 400
        $range.SetValue(8500)
        $moved = WaitFor { $range.Current.Value -gt 9000 } 5000
        Start-Sleep -Milliseconds 300
        $st = NameOf $status
        Check '9b) [다시 보기]의 시크를 읽는 사이 다른 곳(8.5초)으로 옮김 → 다시 보기 알림이 걷히고 그 자리부터 이어 재생' `
            ($declared -and $null -ne $replayBtn -and $armed -and $moved -and $st -eq "파일: $incName" -and (NameOf $play) -eq '일시정지') `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · 구간 표시 $armed · 상태='$st' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"

        # 9c) 다시 보기가 구간 끝에서 멈추는 순간 [다시 보기]를 다시 누름 (replay-end-late 가 끝 알림을 UI 로 보내기 전 틈을 1.5초로 늘린다 — 평소엔 한 프레임 남짓)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'replay-end-late'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        $armed = WaitFor { (NameOf $status) -like '다시 보기 — *' } 3000 20
        $endMs = if ((NameOf $status) -match '~ (\d+):(\d+)\.(\d)') { [int]$Matches[1] * 60000 + [int]$Matches[2] * 1000 + [int]$Matches[3] * 100 } else { -1 }
        # 구간 끝 프레임이 나와 슬라이더가 멈추면 루프는 다시 보기를 끝내고 그 알림을 보내기 전이다 — 버튼은 아직 '일시정지'
        $atEnd = $endMs -gt 0 -and (Wait-SliderStill $range $endMs)
        $stillOn = (NameOf $play) -eq '일시정지'
        if ($atEnd -and $replayBtn) { Click $replayBtn }
        $back = WaitFor { $range.Current.Value -lt 3000 } 3000 20
        Start-Sleep -Milliseconds 1500
        $v = $range.Current.Value
        $st = NameOf $status
        Check '9c) 다시 보기가 구간 끝에서 멈추는 순간 [다시 보기]를 다시 누름 → 새 다시 보기가 처음부터 재생 (옛 끝 알림이 멈춰 세우지 않음)' `
            ($declared -and $null -ne $replayBtn -and $armed -and $atEnd -and $stillOn -and $back -and $v -gt 700 -and $v -lt 4000 -and (NameOf $play) -eq '일시정지' -and $st -like '다시 보기 — *') `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · 구간 끝 $endMs ms 에서 멈춤 $atEnd (그때 버튼 일시정지 $stillOn) · 처음으로 $back · 1.5초 뒤 $([int]$v) ms · 버튼 $(NameOf $play) · 상태='$st'"
        $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
        Check '9c) 새 다시 보기도 구간 끝에서 멈춤 (다시 보기 끝 · 버튼 재생)' ($ended -and (NameOf $play) -eq '재생') "상태='$(NameOf $status)' · 버튼 $(NameOf $play)"

        # 9d · 9e) 다시 보는 중에 다른 곳으로 옮긴 뒤, 루프가 그만둔 알림을 UI 로 보내기 전에 [다시 보기]를 다시 누름
        #   (replay-cancel-late 가 그 틈을 새 [다시 보기]가 올 때까지 1.5초로 늘린다 — 평소엔 옮긴 프레임을 처리하는 수십 ms)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'replay-cancel-late'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        foreach ($case in @(@{ Tag = '9d'; Label = '8.5초로'; To = 'mid' }, @{ Tag = '9e'; Label = '끝으로'; To = 'end' })) {
            $t = $case.Tag
            if ($replayBtn) { Click $replayBtn }
            # 다시 보기 A 가 구간 처음부터 재생 중일 때 옮긴다
            $started = WaitFor { (NameOf $status) -like '다시 보기 — *' -and $range.Current.Value -lt 3000 } 3000 20
            $playingA = $started -and (WaitFor { $range.Current.Value -gt 800 -and $range.Current.Value -lt 3000 } 5000 20)
            # 루프가 그 시크를 꺼내 옮긴 프레임을 보이거나(8.5초) 끝을 읽을 틈을 둔다 — 그 뒤 루프는 다시 보기를 그만둔 알림을 보내기 전에 새 [다시 보기]를 1.5초까지 기다린다.
            # 슬라이더로는 못 본다: 옮기는 순간 슬라이더가 먼저 그 값이 된다(처음 짠 9d 는 그걸 보고 곧바로 눌러, 루프가 시크를 꺼내기 전에 새 다시 보기가 그 시크를 덮어 고치기 전 빌드에서도 통과했다)
            $target = if ($case.To -eq 'mid') { 8500 } else { $range.Current.Maximum }
            $range.SetValue($target)
            Start-Sleep -Milliseconds 400
            $moved = $range.Current.Value -ge $target - 100
            if ($moved -and $replayBtn) { Click $replayBtn }
            # 새 다시 보기 B 의 시크를 루프가 꺼내 처음부터 재생한다
            $restarted = WaitFor { $range.Current.Value -lt 3000 } 4000 20
            Start-Sleep -Milliseconds 500
            $stB = NameOf $status
            Check "$t) 다시 보는 중에 $($case.Label) 옮긴 뒤 그만둔 알림 전에 [다시 보기] → 새 다시 보기의 알림이 남음 (옛 알림이 지우지 않음)" `
                ($declared -and $null -ne $replayBtn -and $started -and $playingA -and $moved -and $restarted -and $stB -like '다시 보기 — *' -and (NameOf $play) -eq '일시정지') `
                "후보 $declared · 버튼 $($null -ne $replayBtn) · A 시작 $started · A 재생 $playingA · 옮김 $moved · B 처음부터 $restarted · 상태='$stB' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"
            $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
            $q = ById $root 'Txt_ReviewQuestion'
            Check "$t) 새 다시 보기가 구간 끝에서 멈추면 판정 줄이 그 후보를 묻는다" ($ended -and (NameOf $play) -eq '재생' -and $null -ne $q -and (NameOf $q) -match ' — 이 후보는\?$') `
                "상태='$(NameOf $status)' · 버튼 $(NameOf $play) · 판정 줄='$(if ($q) { NameOf $q })'"
        }

        # 9f) [다시 보기]의 시크에서 파일이 VFR 로 드러나 루프가 다시 시크를 걸기 직전에 [다시 보기]를 다시 누름 (replay-vfr-reseek — 그 읽기를 'VFR 로 드러남'으로 바꾸고
        #     다시 시크를 걸기 직전에 새 다시 보기를 3초까지 기다린다). 새 다시 보기의 알림이 남고 그 구간 끝에서 판정 줄이 묻는다 (2026-12-20 여섯째 리뷰 41번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'replay-vfr-reseek'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        $startedA = WaitFor { (NameOf $status) -like '다시 보기 — *' } 3000 20
        Start-Sleep -Milliseconds 400   # 루프가 그 시크를 꺼내 첫 프레임을 읽고 'VFR 로 드러남'에서 새 다시 보기를 기다린다
        if ($replayBtn) { Click $replayBtn }
        $restarted = WaitFor { $range.Current.Value -gt 300 -and $range.Current.Value -lt 3000 } 6000 20
        Start-Sleep -Milliseconds 500
        $stB = NameOf $status
        Check '9f) VFR 로 드러나 다시 시크를 걸기 직전에 누른 새 [다시 보기] → 그 알림이 남음 (옛 구간이 덮지 않음)' `
            ($declared -and $null -ne $replayBtn -and $startedA -and $restarted -and $stB -like '다시 보기 — *' -and (NameOf $play) -eq '일시정지') `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · A 시작 $startedA · B 재생 $restarted · 상태='$stB' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"
        $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
        $q = ById $root 'Txt_ReviewQuestion'
        Check '9f) 새 다시 보기가 구간 끝에서 멈추면 판정 줄이 그 후보를 묻는다' ($ended -and (NameOf $play) -eq '재생' -and $null -ne $q -and (NameOf $q) -match ' — 이 후보는\?$') `
            "상태='$(NameOf $status)' · 버튼 $(NameOf $play) · 판정 줄='$(if ($q) { NameOf $q })'"

        # 9g) 소스를 내리는 사이 고른 검수 (stop-late — 재생 정지가 1.5초 늦게 시작한다). 저장은 임시 파일 자리에 폴더를 두어 막는다 →
        #     내리는 동안은 고르지 못해 저장하지 못한 검수를 잃었다는 알림이 남지 않는다 (2026-12-20 여섯째 리뷰 39번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'stop-late'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $block = "$incVideo.label.json.tmp"
        try {
            Open-VideoFile $root $incVideo
            $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
            Click (Need $root 'Btn_EventToggle')
            $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
            $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
            $chip = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReview'))) } else { $null }
            $null = New-Item -ItemType Directory -Path $block -Force
            Click (Need $root 'Btn_Stop')
            Start-Sleep -Milliseconds 250   # 내리기가 시작돼 재생 정지를 기다리는 중 (1.5초)
            $picked = $false
            if ($chip) { Click $chip; $picked = Invoke-MenuItem 'Mnu_ReviewNormal' 1000 }
            $stopped = WaitFor { (NameOf $status) -like '정지됨*' } 8000
            $st = NameOf $status
            Check '9g) 소스를 내리는 사이 칩에서 고른 검수 → 내리는 동안은 고르지 못함 · 저장하지 못한 채 내렸다는 알림 없음' `
                ($declared -and $null -ne $chip -and $stopped -and -not $picked -and $st -notlike '*저장하지 못한 채*') `
                "후보 $declared · 칩 $($null -ne $chip) · 메뉴에서 고름 $picked · 정지 $stopped · 상태='$st'"
        }
        finally { Remove-Item -LiteralPath $block -Recurse -Force -ErrorAction SilentlyContinue }

        # 9h) [다시 보기]의 시크를 파일에 건 직후(구간을 꺼내 보이기 전) 같은 후보의 [다시 보기]를 다시 누름 (replay-seek-late — 그 틈을 새 시크가 올 때까지 3초로 늘린다) →
        #     새 다시 보기가 이어지고 그 구간 끝에서 판정 줄이 묻는다 (2026-12-21 일곱째 리뷰 51번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'replay-seek-late'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        $declared = WaitFor { $null -ne (ById $root 'Txt_EventIncident') -and $range.Current.Value -ge 6000 } 20000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $incItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
        $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        if ($replayBtn) { Click $replayBtn }
        $startedA = WaitFor { (NameOf $status) -like '다시 보기 — *' } 3000 20
        Start-Sleep -Milliseconds 400   # 루프가 그 시크를 파일에 걸고, 구간을 꺼내기 전에 새 시크를 기다린다
        # 결함이 정말 루프를 붙들고 있는지 — 그동안은 재생 위치가 서 있다. 안 걸렸으면 이미 다시 보는 중이라 위치가 나아간다(예전엔 그래도 통과했다 — 2026-12-24 코드 리뷰 14번)
        $h1 = $range.Current.Value; Start-Sleep -Milliseconds 150; $h2 = $range.Current.Value
        if ($replayBtn) { Click $replayBtn }
        $restarted = WaitFor { $range.Current.Value -gt 300 -and $range.Current.Value -lt 3000 } 6000 20
        Start-Sleep -Milliseconds 800
        $stB = NameOf $status
        Check '9h) 다시 보기의 시크를 건 직후 누른 새 [다시 보기] → 그 다시 보기가 이어짐 (그만둔 것으로 치지 않음)' `
            ($declared -and $null -ne $replayBtn -and $startedA -and $h1 -eq $h2 -and $restarted -and $stB -like '다시 보기 — *' -and (NameOf $play) -eq '일시정지') `
            "후보 $declared · 버튼 $($null -ne $replayBtn) · A 시작 $startedA · 누르기 전 위치 $([int]$h1) → $([int]$h2) ms · B 재생 $restarted · 상태='$stB' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"
        $ended = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
        $q = ById $root 'Txt_ReviewQuestion'
        Check '9h) 새 다시 보기가 구간 끝에서 멈추면 판정 줄이 그 후보를 묻는다' ($ended -and (NameOf $play) -eq '재생' -and $null -ne $q -and (NameOf $q) -match ' — 이 후보는\?$') `
            "상태='$(NameOf $status)' · 버튼 $(NameOf $play) · 판정 줄='$(if ($q) { NameOf $q })'"
    }

    # 10) 재생 루프가 받아 두지 않던 자리의 예외 (file-loop-throw — 3초 넘은 첫 프레임의 분석 단계 직전에 한 번) → 멈춘 것으로 되돌리고 사유를 알린다. 다시 재생하면 이어 간다
    #     (2026-12-18 리뷰 11번 — 예전엔 루프가 조용히 끝나 버튼은 '일시정지'인 채 화면이 멈췄고, 재생을 눌러도 다시 돌지 않았다)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-loop-throw'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '재생 중 오류로 멈췄습니다*' } 12000
    $at = $range.Current.Value
    Check '10) 재생 루프의 예상 못 한 예외 → 재생을 멈춘 것으로 되돌리고 상태바에 사유 (툴팁에 전문)' `
        ($ok -and (NameOf $play) -eq '재생' -and $status.Current.HelpText -like '*file-loop-throw*' -and $at -ge 2500 -and $at -le 3200) `
        "상태='$(NameOf $status)' · 툴팁='$($status.Current.HelpText)' · 버튼 $(NameOf $play) · 위치 $([int]$at) ms"
    Click $play
    $ok = WaitFor { $range.Current.Value -gt 4500 } 8000
    Check '10) 다시 재생 → 이어서 재생하고 알림이 걷힘' ($ok -and (NameOf $play) -eq '일시정지' -and (NameOf $status) -eq "파일: $name" -and [string]::IsNullOrEmpty($status.Current.HelpText)) `
        "상태='$(NameOf $status)' · 툴팁='$($status.Current.HelpText)' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"

    # 10b) 멈춘 채 옮긴 한 장에서 그 예외가 나면 그 한 장은 화면에 나오지 않는다 — [정밀 분석]은 화면에 보이던(멈춘 곳의) 프레임을 분석한다 (2026-12-18 리뷰 15번 —
    #      예전엔 분석 대상(_lastFrame)을 화면에 내보내기 전에 바꿔, 그 사이에서 터지면 나온 적 없는 4초 프레임을 분석하고 상태바에도 그 시각을 적었다)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-loop-throw'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $null = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 1000 } 10000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $shownAt = [double]$range.Current.Value
    $range.SetValue(4000)
    $faulted = WaitFor { (NameOf $status) -like '재생 중 오류로 멈췄습니다*' } 5000
    Click (Need $root 'Btn_Sahi')
    $done = WaitFor { (NameOf $status) -like '정밀 분석 완료*' } 20000
    $st = NameOf $status
    $sahiAt = if ($st -match '\((\d+):(\d+)\.(\d)\)$') { [int]$Matches[1] * 60000 + [int]$Matches[2] * 1000 + [int]$Matches[3] * 100 } else { -1 }
    Check '10b) 멈춘 채 옮긴 한 장에서 루프 예외 → [정밀 분석]은 화면에 보이던 프레임 (멈춘 곳 — 나온 적 없는 4초 프레임이 아님)' `
        ($shownAt -lt 2900 -and $faulted -and $done -and $sahiAt -ge 0 -and [Math]::Abs($sahiAt - $shownAt) -lt 200) `
        "멈춘 곳 $([int]$shownAt) ms · 오류 알림 $faulted · 상태='$st' · 분석한 위치 $sahiAt ms"

    # 10c) 그 예외가 나는 순간 옮겨 둔 시크가 기다리고 있음 (file-loop-seek — 예외를 던지기 직전에 새 시크를 5초까지 기다린다) → 멈춘 채 옮긴 자리의 한 장을 보인다.
    #      그림이 옮겨 갔는지는 구역 칸으로 본다 — 15초는 카메라가 돈 뒤의 다른 화면이라 그 프레임이 나오면 뷰가 V1 에서 바뀐다 (2026-12-24 코드 리뷰 5번)
    if (-not (Test-Path -LiteralPath $incSrc)) { Add-VideoSkip '10c) 재생 중 오류로 멈추는 순간 옮김' $incSrc }
    else {
        Stop-DetectView $proc
        $proc = $null
        $incVideo = New-TestVideo $incSrc
        $incName = Split-Path $incVideo -Leaf
        '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
            Set-Content -Encoding utf8 "$incVideo.roi.json"
        $proc = Start-DetectView $ExeDir -Faults 'file-loop-throw,file-loop-seek'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $zoneCount = Need $root 'Txt_ZoneCount'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $incVideo
        # 3초 넘은 첫 프레임에서 루프가 새 시크를 기다린다 — 그동안 슬라이더가 선다. 잠깐 버벅인 것을 그것으로 보지 않게 0.3초 그대로인지 본다
        # (일찍 옮기면 15초의 첫 프레임이 결함에 걸려 화면에 나오지 못한다)
        $held = Wait-SliderStill $range 2800 15000 300
        $zc0 = NameOf $zoneCount
        $range.SetValue(15000)
        $faulted = WaitFor { (NameOf $status) -like '재생 중 오류로 멈췄습니다*' } 5000 20
        $shown = WaitFor { (NameOf $zoneCount) -ne $zc0 } 5000 50
        Start-Sleep -Milliseconds 300
        $zc = NameOf $zoneCount
        $st = NameOf $status
        Check '10c) 재생 루프의 예외로 멈추는 순간 15초로 옮김 → 멈춘 채 그 자리의 한 장이 나오고(뷰가 바뀜) 오류 알림은 그대로' `
            ($held -and $zc0 -eq 'V1 · 1개' -and $faulted -and $shown -and $zc -ne 'V1 · 1개' -and $st -like '재생 중 오류로 멈췄습니다*' -and
                $status.Current.HelpText -like '*file-loop-throw*' -and (NameOf $play) -eq '재생' -and [Math]::Abs($range.Current.Value - 15000) -le 50) `
            "3초에서 붙듦 $held · 오류 알림 $faulted · 구역 '$zc0' → '$zc' · 상태='$st' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"
        Click $play
        $ok = WaitFor { $range.Current.Value -gt 15500 } 5000
        Check '10c) 다시 재생 → 그 자리부터 이어 재생하고 알림이 걷힘' `
            ($ok -and (NameOf $play) -eq '일시정지' -and (NameOf $status) -eq "파일: $incName" -and [string]::IsNullOrEmpty($status.Current.HelpText)) `
            "상태='$(NameOf $status)' · 툴팁='$($status.Current.HelpText)' · 버튼 $(NameOf $play) · 위치 $([int]$range.Current.Value) ms"
    }

    # 11) 배율 450% 에서 4 장치 픽셀보다 작은 물체 (box-tiny-hidpi) — 그리기가 터지지 않고 재생이 이어진다
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'box-tiny-hidpi'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $count = Need $root 'Txt_DetectionCount'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $ran = WaitFor { $proc.HasExited -or ((NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 2500) } 10000
    Start-Sleep -Milliseconds 300
    $alive = -not $proc.HasExited
    $cnt = if ($alive) { NameOf $count } else { '' }
    $at = if ($alive) { [int]$range.Current.Value } else { -1 }
    Check '11) 배율 450% 에서 아주 작은 상자도 그림 — 앱이 꺼지지 않고 재생이 이어짐' ($ran -and $alive -and $at -gt 2500 -and $cnt -match '^검출 [1-9]\d*$') `
        "살아 있음 $alive · 위치 $at ms · 검출 칸 '$cnt'"
    if (-not $alive) { $proc = $null }

    # 12) [정밀 분석] 중에 재생 루프가 '분석 중단'을 알림 (sahi-analysis-stop — 검출 한 번 뒤 1초 자리로 되돌린 것처럼) → 옛 프레임의 결과가 덮지 않는다
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'sahi-analysis-stop'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $count = Need $root 'Txt_DetectionCount'
    $sahiBtn = Need $root 'Btn_Sahi'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $null = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 3000 } 10000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $pausedAt = [double]$range.Current.Value
    Click $sahiBtn
    $stopped = WaitFor { (NameOf $status) -like '분석 중단 — *' } 10000
    $done = WaitFor { $sahiBtn.Current.IsEnabled } 20000
    Start-Sleep -Milliseconds 500
    $st = NameOf $status
    $cnt = NameOf $count
    Check '12) [정밀 분석] 중 분석 중단 → 되돌린 1초 화면·상태바를 옛 프레임의 결과가 덮지 않음' `
        ($pausedAt -gt 2900 -and $stopped -and $done -and $st -like '분석 중단 — 00:01.0 부터*' -and $cnt -notlike '*SAHI*' -and [Math]::Abs($range.Current.Value - 1000) -lt 150) `
        "멈춘 곳 $([int]$pausedAt) ms · 중단 알림 $stopped · 분석 끝 $done · 상태='$st' · 검출 칸 '$cnt' · 위치 $([int]$range.Current.Value) ms"

    # 13) 소스를 바꾸는 사이 창 닫기 (file-seek-late — 재생 루프가 시크를 꺼내기 전 1초 쉬어 내려가는 데 그만큼 걸린다 + close-log)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-seek-late,close-log'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $playing = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 1500 } 10000
    $range.SetValue(5000)
    Click (Need $root 'Btn_Screen')
    Start-Sleep -Milliseconds 150
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $null = $proc.CloseMainWindow()
    $exited = $proc.WaitForExit(15000)
    $code = if ($exited) { $proc.ExitCode } else { '(안 끝남)' }
    Check '13) 소스를 바꾸는 사이 창을 닫아도 정리가 끝까지 돌고 끝남 (종료 코드 77)' ($playing -and $exited -and $code -eq 77) `
        "재생 중 $playing · 종료 코드 $code · $([int]$sw.ElapsedMilliseconds) ms"
    if ($exited) { $proc = $null }

    # 14) 파일 끝을 읽은 순간 다른 곳으로 옮김 (file-end-late 가 '재생 완료' 알림을 UI 로 보내기 전 틈을 1.5초로 늘린다 — 평소엔 수 ms)
    Stop-DetectView $proc
    $proc = $null
    $proc = Start-DetectView $ExeDir -Faults 'file-end-late'
    $root = $proc.Root
    $status = Need $root 'Txt_Status'
    $play = Need $root 'Btn_PlayPause'
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $Video
    $playing = WaitFor { (NameOf $status) -eq "파일: $name" -and $range.Current.Value -gt 1000 } 10000
    $max = $range.Current.Maximum
    $range.SetValue($max - 1500)
    # 마지막 프레임이 나와 슬라이더가 멈추면 루프는 파일 끝을 읽고 그 알림을 보내기 전이다
    $atEnd = Wait-SliderStill $range ($max - 200) 8000
    $before = NameOf $status
    if ($atEnd) { $range.SetValue(2500) }
    $resumed = WaitFor { $range.Current.Value -gt 3300 -and $range.Current.Value -lt 6000 } 4000
    $v = $range.Current.Value
    $st = NameOf $status
    Check '14) 파일 끝을 읽은 순간 2.5초로 옮김 → 재생 완료로 멈추지 않고 그 자리부터 이어 재생' `
        ($playing -and $atEnd -and $before -notlike '재생 완료*' -and $resumed -and (NameOf $play) -eq '일시정지' -and $st -eq "파일: $name") `
        "재생 중 $playing · 끝에서 멈춤 $atEnd (그때 상태='$before') · 이어 감 $resumed ($([int]$v) / $([int]$max) ms) · 버튼 $(NameOf $play) · 상태='$st'"
}
catch { Check '예외' $false (Format-Error $_) }
finally { Stop-DetectView $proc; Remove-TestVideos }

Complete-Test

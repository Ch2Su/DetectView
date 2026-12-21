# 유고 규칙 UI 테스트 — 차로에 멈춘 차량이 정지로 5초 이어지면 유고 후보 (2026-11-03, IncidentRules.cs · MainWindow.Events.cs)
#   test4.mp4 옆에 구역 파일(차로 Z1 하나 — 0~10.5초에 차로 한가운데 고장 정차한 덤프트럭의 발 위치를 품는다)을 써 두고 연다.
#   추적기가 멈춘 물체를 '정지'로 판정하고(관측이 짧으면 0.2초부터) 그 위에 5초가 더해져 약 5.2초에 유고 후보가 선언된다. 그 뒤 10.5초에 카메라가 돌아 화면이 전환된다.
#   재생하면서 0.03초 간격으로 위치·헤더의 유고 표시(Txt_EventIncident — 없으면 UIA 에서 사라짐)·박스 번호(검출 수 칸 UIA ItemType 의 '정지 유고')를 기록한다.
#
#   1) 선언 전(5초 전): 유고 표시·박스 강조 없음 (멈춘 트럭에 '정지'만)
#   2) 선언 뒤(약 5.2초): 헤더에 '⚠ 유고 후보 1', 그 차의 박스 번호에 '유고'가 붙음 — 같은 번호가 '정지'이기도 하다
#   3) 로그(펼침): '⚠ TRUCK #14 Z1 차로 유고 후보 — 차로 정차 (높음)' 행 (5~9초 사이)
#   4) 카메라가 돈 뒤(11.7초~): 유고 표시·박스 강조가 사라지고 로그에 그 차(같은 번호)의 '관찰 끊김 (화면 전환) — 확인 필요' 행 — 열린 채 남지 않는다(카메라가 돌았을 뿐 풀린 게 아니라 '해소'가 아니다 — 2026-12-01)
#      로그 라벨은 그 순간의 클래스라 같은 차가 TRUCK → BUS 처럼 바뀔 수 있다(추적기는 차량 8종을 한 묶음으로 본다) — 라벨이 아니라 번호로 맞춘다.
#      2026-11-05 배포 모델(09-17)에 쌍선형 입력을 넣자 카메라가 돌기 시작하는 10.5초의 덤프트럭이 BUS 로 잡혀 'BUS #10 … 유고 해소' 가 됐다
#   4b) 다시 보기(2026-12-01): 유고 후보 행의 [다시 보기] → 0초부터 약 7.2초(선언 2초 뒤)까지 재생하고 멈춤 — 다시 선언된 판정은 보이고 로그는 그대로, 멈춘 시간은 0.1초까지
#   4c) 검수(2026-12-12 — MainWindow.Review.cs): 다시 보기가 끝나면 판정 줄이 그 후보를 묻는다 → [돌발] · 칩 메뉴의 '돌발 — 출동 차량' · [정상] · 행에 숫자 3 · 0 —
#      매번 칩 글자와 영상 옆 <영상>.label.json(role · src · track · box · incident · unmarked)을 본다. 지우면 파일이 사라진다
#   4c-2) 검수 저장 실패(2026-12-13 UI/UX 리뷰 P1): 임시 파일 자리(<영상>.label.json.tmp)에 폴더를 두면 저장이 실패한다 → 칩 '⚠ 돌발' · [검수] 상태 '저장 실패' ·
#      판정 줄 '· 저장 안 됨' · 닫기 툴팁 '저장하지 못했습니다' · 파일 없음. 막힌 채 [검수] → 다시 저장은 그대로 실패, 풀린 뒤엔 파일에 쓰이고 표시가 사라진다.
#      예전엔 상태바 한 줄뿐이라 칩·진행률이 저장된 것과 같았고, 닫기 툴팁은 '고른 것은 이미 저장됐습니다'였다.
#      잠깐의 잠김(다른 프로그램이 label 파일을 지우기 공유 없이 연 채 — 0.12초)은 저장이 다시 해 봐 실패가 안 된다
#   4d) 놓친 사고 표시: [검수] 메뉴 → 멈춘 화면의 트럭을 실제 마우스로 누름 → '✚ … 놓친 사고 — 사용자 표시' 행 · 파일에 manual 표시(상자). 같은 차를 또 누르면 새로 안 생김,
#      박스 밖을 누르면 점 표시(x·y) → 칩 메뉴로 지우면 행·표시가 사라짐. Esc 로 그만
#   4e) [검수 끝]: 파일에서 unmarked 가 빠지고 다시 누르면 돌아옴
#   7b) 저장 실패가 남은 채 같은 영상을 다시 열면(8) 내리기 전에 다시 쓴다 — [검수 끝]이 막혀 실패한 뒤 막힘을 풀고 연다
#   9) 막힌 채 다시 열면 한 번 더 써 보고도 실패 → 묻는 창(검수 줄만) → [저장하지 않고 열기]면 고른 것을 버리고 파일의 기록으로 열림(저장 못 했다는 문구 없음).
#      그 뒤 다시 막힌 채 고르고 막힘을 풀어 창을 닫으면 닫기 전에 다시 쓴다 (테스트 끝에서 앱을 닫는 Stop-DetectView 는 강제 종료라 닫기를 안 탄다)
#   9a-2) 표시한 프레임으로 곧바로 옮기면(멈춘 채 시크) 그 사용자 표시 행이 보인다 (2026-12-18 리뷰 9번)
#      — 카메라가 돈 뒤의 화면(15초 — Z1 이 없는 화면)에서 옮겨 와도 그 행의 구역은 옮겨 간 화면의 Z1 차로다 (2026-12-18 리뷰 19번 — 예전엔 행을 넣은 뒤에
#      그 프레임의 뷰로 구역 표시를 바꿔, 떠나온 화면의 구역으로 찾아 행에 구역이 비었다). 7 에서 지운 구역 파일을 9a 앞에서 다시 써 둔다
#   10) 잠긴 검수 파일(2026-12-18 리뷰 1번): 다른 프로그램이 label.json 을 혼자 쥔 채 영상을 열면 사유를 알리고 파일은 그대로 둔다 → 가) 잠긴 채 [검수 끝]은 저장 실패(원본 그대로 · .bad 없음)
#      나) 잠금이 풀린 뒤 [다시 저장]은 원본을 .bad 로 남긴 뒤에 쓴다 다) 잠근 채 다시 열고 잠금을 푼 뒤 고르면 파일을 다시 읽어 지난 표시가 남는다
#      라) 검수 끝이던 파일(돌발 아님 · 표시 없음)을 잠근 채 열고 잠금을 푼 뒤 [검수 끝]을 누르면 검수 끝 그대로 · 파일이 남는다 (2026-12-19 넷째 리뷰 29번 —
#          예전엔 누르기 직전에 다시 읽은 '검수 끝'을 뒤집어 빈 기록이 되고 파일이 지워졌다. 메뉴는 읽지 못한 채의 '검수 전'이라 누른 뜻은 '검수 끝')
#      마) 잠근 채 다시 열고 잠금을 푼 뒤 '검수 전'으로 보이는 후보 행에 0 → 파일에 있던 그 후보의 검수를 지우지 않는다(다시 읽어 이은 것을 상태바에 알림 — 2026-12-20 여섯째 리뷰 37번.
#          예전엔 누르기 직전에 다시 읽어 이은 검수를 곧바로 지웠다: 메뉴의 [검수 지우기]는 꺼져 있던 행이다)
#      바) 마) 와 같은 꼴에서 그 후보를 다시 본 뒤(판정 줄 '이 후보는?') 0 을 누른 채 둔다 → 첫 0 은 이은 검수를 알리고 판정 줄도 그 검수로 바뀐다.
#          눌린 채 이어 오는 0(키 반복)은 받지 않는다 (2026-12-21 일곱째 리뷰 48번 — 예전엔 판정 줄이 '이 후보는?'인 채 남고 반복된 0 이 방금 이은 검수를 지웠다)
#   11) 손으로 쓴 사용자 표시의 라벨에 쉼표가 있어도(truck,heavy) CSV 의 열이 밀리지 않는다 (2026-12-18 리뷰 26번 — 예전엔 label 칸만 따옴표로 감싸지 않았다)
#   12) 다시 보는 구간이 파일 끝에 닿아 끝남(Debug 만 — 결함 replay-to-end 가 구간 끝을 영상 길이로): 끝 프레임은 영상 길이보다 앞이라 구간 끝에 못 닿고 끝에 닿는다 →
#      보통 다시 보기 끝처럼 판정 줄이 그 후보를 묻고, 상태바 '다시 보기 끝 — 영상 끝 00:30.x 에서 멈춤 (재생하면 처음부터)', 다시 재생하면 처음부터
#      (2026-12-18 둘째 리뷰 20번, 사용자 선택 — 예전엔 다시 보기를 그만둔 것으로 쳐 판정 줄 없이 '재생 완료'였다. 영상 끝 2초 안에 선언된 후보에서 난다)
#   13) 목록에서 밀려난 사용자 표시 행(Debug 만 — 결함 event-rows-2 로 목록을 2행으로): 손으로 쓴 사용자 표시 셋(1 · 2 · 3초)을 재생이 지나 첫 행이 밀려난 뒤
#      멈춰 1초로 옮기면 그 표시의 행이 다시 목록에 보인다 (2026-12-20 여섯째 리뷰 45번 — 예전엔 밀려난 행도 검수 행으로 남아 '이미 행이 있다'로 보고 다시 넣지 않았다)
#   14) 목록에서 밀려난 후보를 [검수] → '검수 전 후보 다시 보기'로 다시 본 뒤 목록에서 1(Debug 만 — event-rows-2): 그 후보 행이 다시 목록에 보이고 골라져 '정상'이 그 후보에 간다
#      (2026-12-21 일곱째 리뷰 49번 — 예전엔 밀려난 행은 고르지 못해, 골라 두었던 사용자 표시 행이 '정상'이 되고 후보는 검수 전으로 남았다)
#   5) CSV: incident 행(Z1 · lane · 멈춤 5000ms 이상)과 incident_end 행 (다시 보기는 CSV 에도 안 쌓인다) · 사용자 표시는 user_mark 행
#   6) 시크(2초): 그 위치에서 다시 세어 8초 안에 유고 후보가 다시 선언되고(그 행엔 고른 검수 '돌발'이 그대로 — 같은 후보를 자리·멈춘 구간으로 알아본다 ·
#      저장된 사용자 표시는 재생이 지나면 다시 행으로), 선언 중에 다시 시크하면 '관찰 끊김 (시크)' 행
#   8) 같은 영상을 다시 열면: 검수 파일을 읽고(사유 없음) 저장된 사용자 표시가 재생이 지날 때 행으로 돌아온다
#   7) 멈춘 채 구역 편집(2026-11-25): 다시 선언된 뒤 일시정지하고 그 구역을 지우면 재개를 기다리지 않고 그 자리에서 풀린다 — 헤더 표시·박스 강조가 사라지고
#      '관찰 끊김 (구역 변경)' 행이 남는다. 예전엔 다음 프레임이 나올 때까지 그대로 남아, 멈춘 채 [CSV 저장]하면 해소 행 없이 저장됐다
#
#   pwsh tests\ui\Test-Incident.ps1                              # bin\Debug 빌드
#   pwsh tests\ui\Test-Incident.ps1 -ExeDir publish      # 배포본
param(
    [string]$ExeDir,
    [string]$Video   # 생략 시 publish\test4.mp4
)
. (Join-Path $PSScriptRoot 'Common.ps1')

$ExeDir = Resolve-ExeDir $ExeDir
$given = @($Video)
if (-not $Video) { $Video = Join-Path $RepoRoot 'publish\test4.mp4' }
Confirm-TestVideos '유고 규칙' $Video $given   # 기본 영상이 없으면 [INFO] 로 건너뛰고 끝낸다 (Common.ps1)
$Video = New-TestVideo $Video   # 임시 폴더의 하드 링크 — 구역 파일·CSV 를 원본 영상 옆이 아니라 거기에 쓰고 지운다 (Common.ps1 New-TestVideo)
$roiFile = "$Video.roi.json"
$csvFile = "$Video.events.csv"
$labelFile = "$Video.label.json"   # 검수 (MainWindow.Review.cs)

'{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
    Set-Content -Encoding utf8 $roiFile

$INC = '⚠ 유고 후보 1'

function Sample-Playback($Root, $Range, $Count, [double]$FromMs, [double]$ToMs, [int]$TimeoutMs) {
    if ($FromMs -gt 0) { $Range.SetValue($FromMs) }
    $samples = [System.Collections.Generic.List[object]]::new()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $i1 = ById $Root 'Txt_EventIncident'
        $ind1 = if ($i1) { try { $i1.Current.Name } catch { $null } } else { '' }
        $pos = $Range.Current.Value
        $marks = Get-TrackMarks $Count
        $i2 = ById $Root 'Txt_EventIncident'
        $ind2 = if ($i2) { try { $i2.Current.Name } catch { $null } } else { '' }
        if ($null -ne $marks -and $null -ne $ind1 -and $ind1 -eq $ind2) {
            $samples.Add([pscustomobject]@{ Pos = $pos; Indicator = $ind1; Ids = @($marks.Ids); Stationary = @($marks.Stationary); Incidents = @($marks.Incidents); Marks = $marks.Text })
        }
        if ($pos -ge $ToMs) { break }
        Start-Sleep -Milliseconds 30
    }
    , $samples
}
if (-not ('DetectViewTest.Input' -as [type])) {
    Add-Type -Namespace DetectViewTest -Name Input -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, UIntPtr extra);
[DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
[DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
'@
}
$In = [DetectViewTest.Input]
# 놓친 사고 표시는 실제 마우스로 누른다(MarkLayer 는 UIA 에 안 보이는 Border) — 이 단계 동안 포인터가 움직인다 (Test-Roi 와 같은 도우미)
function Click-At([double]$X, [double]$Y) {
    $null = $In::SetCursorPos([int][Math]::Round($X), [int][Math]::Round($Y)); Start-Sleep -Milliseconds 40
    $In::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30
    $In::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 150
}
function Press-Key([byte]$Vk) { $In::keybd_event($Vk, 0, 0, [UIntPtr]::Zero); $In::keybd_event($Vk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 200 }
# 누른 채 둔 키 — 떼기 전에 누름이 한 번 더 온다(WPF 는 그것을 키 반복 IsRepeat 로 받는다)
function Hold-Key([byte]$Vk) {
    $In::keybd_event($Vk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 150
    $In::keybd_event($Vk, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
    $In::keybd_event($Vk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 200
}
# 영상 칸(ZoneLayer 의 UIA 영역) 안에 프레임(test4 1280×720)이 Uniform 으로 가운데 놓인다 — 프레임 0~1 좌표 → 화면 좌표
function Get-FrameMap($Layer, [double]$FrameW = 1280, [double]$FrameH = 720) {
    $r = $Layer.Current.BoundingRectangle
    $s = [Math]::Min($r.Width / $FrameW, $r.Height / $FrameH)
    @{ Ox = $r.X + ($r.Width - $FrameW * $s) / 2; Oy = $r.Y + ($r.Height - $FrameH * $s) / 2; W = $FrameW * $s; H = $FrameH * $s }
}
function To-Screen($Map, [double]$Nx, [double]$Ny) { , @(($Map.Ox + $Nx * $Map.W), ($Map.Oy + $Ny * $Map.H)) }
function Read-Label { if (-not (Test-Path $labelFile)) { return $null }; try { Get-Content -Raw -Encoding utf8 $labelFile | ConvertFrom-Json } catch { $null } }
function Get-Marks($Doc, [string]$Src) { if ($null -eq $Doc) { @() } else { @($Doc.marks | Where-Object { $_.src -eq $Src }) } }
# 열린 메뉴(ContextMenu — 앱 창 밖의 팝업 창)의 항목을 AutomationId 로 찾아 누른다. 닫히지 않으면 Esc
function Invoke-MenuItem([string]$Id) {
    $itemCond = New-Object System.Windows.Automation.AndCondition((New-Object $PC ($AE::ProcessIdProperty, $proc.Id)), (New-Object $PC ($AE::AutomationIdProperty, $Id)))
    $found = @{}
    $ok = WaitFor {
        foreach ($w in $AE::RootElement.FindAll($Tree::Children, (New-Object $PC ($AE::ProcessIdProperty, $proc.Id)))) {
            $e = $w.FindFirst($Tree::Descendants, $itemCond)
            if ($e) { $found.El = $e; return $true }
        }
        $false
    } 3000
    if (-not $ok) { return $false }
    if (-not $found.El.Current.IsEnabled) { Press-Key 0x1B; return $false }
    Click $found.El
    Start-Sleep -Milliseconds 250
    foreach ($w in $AE::RootElement.FindAll($Tree::Children, (New-Object $PC ($AE::ProcessIdProperty, $proc.Id)))) {
        if ($w.FindFirst($Tree::Descendants, $itemCond)) { Press-Key 0x1B; break }
    }
    $true
}
function Find-Row($List, [string]$Pattern) {
    @($List.FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match $Pattern }) | Select-Object -First 1
}
function Get-Chip($Row) { if ($Row) { $c = $Row.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReview'))); if ($c) { NameOf $c } } }
function Get-LogItems($List) {
    @($List.FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | ForEach-Object {
        $n = $_.Current.Name
        $ms = if ($n -match '^(\d+):(\d\d)\.(\d) ') { ([int]$Matches[1] * 60 + [int]$Matches[2]) * 1000 + [int]$Matches[3] * 100 } else { -1 }
        [pscustomobject]@{ Ms = $ms; Name = $n }
    })
}

$proc = $null
try {
    $proc = Start-DetectView $ExeDir
    $root = $proc.Root
    $play   = ById $root 'Btn_PlayPause'
    $status = ById $root 'Txt_Status'
    $count  = ById $root 'Txt_DetectionCount'
    $range  = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)

    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '파일:*' -and (NameOf $play) -eq '일시정지' } 10000
    Check '파일 재생 시작 (구역 파일을 읽음)' $ok "상태='$(NameOf $status)'"

    # 13.6초까지 — 예전엔 12.6초에서 멈춰 '카메라가 돈 뒤'(11.7초~) 구간이 1초도 안 됐고, 표본(UIA 읽기 속도에 달렸다)이 실행마다 7~12개라
    # 8개 기준에 부하가 큰 실행에선 하나씩 모자랐다(2026-11-08 Run-All 두 번 — 남은 표시는 0개로 맞았다). 두 번째 화면은 20.5초까지 그대로고
    # 구역은 첫 화면(V1)의 것이라 그사이 새 유고 후보는 없다
    $s = Sample-Playback $root $range $count 0 13600 30000
    Check '표본을 충분히 모음' ($s.Count -ge 80 -and $s[-1].Pos -ge 13500) "표본 $($s.Count)개 · 마지막 위치 $([int]$s[-1].Pos) ms"

    # 1) 선언 전 — 정지는 붙지만 유고는 아직
    $early = @($s | Where-Object { $_.Pos -ge 1500 -and $_.Pos -lt 4800 })
    Check '5초 전: 유고 표시·박스 강조 없음' ($early.Count -ge 10 -and @($early | Where-Object { $_.Indicator -ne '' -or $_.Incidents.Count -gt 0 }).Count -eq 0) "표본 $($early.Count)개 · 유고 있던 표본 $(@($early | Where-Object { $_.Indicator -ne '' -or $_.Incidents.Count -gt 0 }).Count)개"
    Check '멈춘 트럭엔 정지 번호가 붙어 있음' (@($early | Where-Object { $_.Stationary.Count -gt 0 }).Count -gt 0) "정지 표본 $(@($early | Where-Object { $_.Stationary.Count -gt 0 }).Count)/$($early.Count)"

    # 2) 선언 뒤 — 헤더 표시와 박스 강조
    $during = @($s | Where-Object { $_.Pos -ge 7000 -and $_.Pos -lt 10300 })
    $withInd = @($during | Where-Object { $_.Indicator -eq $INC })
    $withBox = @($during | Where-Object { $_.Incidents.Count -gt 0 })
    $incId = if ($withBox.Count) { $withBox[0].Incidents[0] } else { 0 }
    # 선언 뒤 표본 모두에 그 트럭의 박스 번호와 표시가 있어야 한다 — 선언된 후보의 박스는 검출이 잠깐 빠져도 그려 둔다(AnalysisPipeline.HeldBoxMs 0.3초, 2026-12-18).
    # 지금 모델은 이 구간 99프레임 중 셋(8.63 · 8.77 · 8.80초)에서 트럭을 놓쳐(신뢰도 0.10~0.13) 표본 0~2개가 거기 걸린다 — 그 프레임에도 같은 번호의 박스가 있어야 한다.
    # 박스가 없는 표본이 나오면: 그려 두기가 깨졌거나 모델이 0.3초 넘게 놓친 것이다(모델을 바꿨다면 TrackerCheck detect 로 그 구간의 검출을 본다)
    $visible = @($during | Where-Object { $_.Ids -contains $incId })
    $noMark = @($visible | Where-Object { -not ($_.Incidents -contains $incId -and $_.Stationary -contains $incId) })
    $hidden = @($during | Where-Object { $_.Ids -notcontains $incId })
    Check '선언 뒤(7~10.3초): 헤더에 ⚠ 유고 후보 1' ($during.Count -ge 10 -and $withInd.Count -ge [Math]::Floor($during.Count * 0.9)) "표본 $($during.Count)개 중 $($withInd.Count)개 · 표시='$($withInd[0].Indicator)'"
    Check '선언 뒤: 멈춘 트럭의 박스 번호에 유고가 붙음 (같은 번호가 정지이기도 함)' ($during.Count -ge 10 -and $hidden.Count -eq 0 -and $noMark.Count -eq 0) "유고 번호 #$incId · 박스가 보인 표본 $($visible.Count)/$($during.Count) · 그중 표시 없는 것 $($noMark.Count)개$(if ($noMark.Count) { ' — ' + (@($noMark | ForEach-Object { "$([int]$_.Pos) ms [$($_.Marks)]" }) -join ', ') })$(if ($hidden.Count) { ' · 박스가 없던 위치 ' + (@($hidden | ForEach-Object { [int]$_.Pos }) -join ', ') + ' ms' })"
    $firstAt = @($s | Where-Object { $_.Indicator -eq $INC } | Select-Object -First 1)
    Check '선언 시각이 약 5.2초 (정지 판정이 0.2초쯤에 나오고 그 위에 5초)' ($firstAt.Count -eq 1 -and $firstAt[0].Pos -ge 5000 -and $firstAt[0].Pos -le 7000) "처음 보인 위치 $(if ($firstAt.Count) { [int]$firstAt[0].Pos }) ms"

    # 4) 카메라가 돈 뒤 — 표시·강조가 사라진다
    $after = @($s | Where-Object { $_.Pos -ge 11700 })
    Check '카메라가 돈 뒤(11.7초~): 유고 표시·박스 강조가 사라짐' ($after.Count -ge 8 -and @($after | Where-Object { $_.Indicator -ne '' -or $_.Incidents.Count -gt 0 }).Count -eq 0) "표본 $($after.Count)개 · 남은 표본 $(@($after | Where-Object { $_.Indicator -ne '' -or $_.Incidents.Count -gt 0 }).Count)개"

    # 3)·4) 로그
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $toggle = ById $root 'Btn_EventToggle'
    Click $toggle
    $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
    $list = ById $root 'EventList'
    $items = Get-LogItems $list
    $veh = '(CAR|TRUCK|BUS|MOTORCYCLE|SCOOTER|BICYCLE|PICKUP|RESPONDER)'   # 차량 8종 — 로그 라벨은 그 순간의 클래스라 같은 차라도 바뀔 수 있다(머리말 4)
    $incRow = @($items | Where-Object { $_.Name -match "^\d\d:\d\d\.\d ⚠ $veh #(\d+) Z1 차로 유고 후보 — 차로 정차 \(높음\)$" })
    Check '로그: 유고 후보 행 한 줄 (5~9초 사이)' ($incRow.Count -eq 1 -and $incRow[0].Ms -ge 5000 -and $incRow[0].Ms -le 9000) "행 $($incRow.Count)개 · $($incRow | ForEach-Object { $_.Name })"
    $incNo = if ($incRow.Count -eq 1 -and $incRow[0].Name -match ' #(\d+) ') { $Matches[1] } else { 'x' }
    $endRow = @($items | Where-Object { $_.Name -match "^\d\d:\d\d\.\d $veh #$incNo Z1 차로 관찰 끊김 \(화면 전환\) — 확인 필요 · 멈춤 \d+\.\d초$" })
    # 실패하면 해소 사유가 달랐는지(추적 끝 등)·번호가 달랐는지·목록에서 안 보였는지 가르게 '유고' 가 든 행을 모두 보인다
    $incLines = @($items | Where-Object { $_.Name -like '*유고*' } | ForEach-Object { $_.Name }) -join ' | '
    Check '로그: 화면 전환에서 그 차(같은 번호)의 관찰 끊김 — 확인 필요 행이 남음 (열린 채 안 남는다)' ($endRow.Count -eq 1) "행 $($endRow.Count)개 · $($endRow | ForEach-Object { $_.Name })$(if ($endRow.Count -ne 1) { " — 목록 $($items.Count)행, 유고 행: $incLines" })"

    # 4b) 후보 장면 다시 보기 (2026-12-01 — MainWindow.Replay.cs): 유고 후보 행의 [다시 보기] → 멈추기 시작 2초 전(0초)부터 선언 2초 뒤(약 7.2초)까지 재생하고 멈춘다.
    #     다시 보는 동안 다시 선언돼도(박스 강조·헤더는 보임) 로그엔 쌓지 않는다(시크하면 새 번호로 또 선언돼 중복 행이 생긴다). 멈춘 뒤 시간 칸은 0.1초까지
    # 행 수는 헤더 '이벤트 N건'으로 견준다 — 목록은 보이는 행만 UIA 에 올라와(가상화) 스크롤·행 높이에 따라 읽히는 행이 달라진다
    $toggleEl = Need $root 'Btn_EventToggle'
    $headBefore = NameOf $toggleEl
    $before = @(Get-LogItems $list | ForEach-Object { $_.Name })
    $incItem = @($list.FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | Where-Object { $_.Current.Name -match ' 유고 후보 — ' }) | Select-Object -First 1
    $replayBtn = if ($incItem) { $incItem.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
    Check '유고 후보 행에 [다시 보기] 버튼' ($null -ne $replayBtn -and (NameOf $replayBtn) -eq '다시 보기') "행 '$(if ($incItem) { $incItem.Current.Name })'"
    if ($replayBtn) {
        Click $replayBtn
        $ok = WaitFor { (NameOf $status) -like '다시 보기 — 00:00.0 ~ 00:07.*' -and (NameOf $play) -eq '일시정지' } 3000
        Check '[다시 보기]: 멈추기 시작 2초 전(0초)부터 재생 · 상태바에 구간' $ok "상태='$(NameOf $status)' · 버튼 $(NameOf $play)"
        $ok = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 15000
        $pos = [int]$range.Current.Value
        $ind = ById $root 'Txt_EventIncident'
        $time = NameOf (Need $root 'Txt_Time')
        Check '선언 2초 뒤(약 7.2초)에 멈춤 · 다시 선언된 판정은 보임 · 시간은 0.1초까지' ($ok -and (NameOf $play) -eq '재생' -and $pos -ge 7000 -and $pos -le 8000 -and $null -ne $ind -and (NameOf $ind) -eq $INC -and $time -match '^00:0\d\.\d / \d\d:\d\d\.\d$') `
            "상태='$(NameOf $status)' · 위치 $pos ms · 표시='$(if ($ind) { NameOf $ind })' · 시간 '$time'"
        $after = @(Get-LogItems $list | ForEach-Object { $_.Name })
        $headAfter = NameOf $toggleEl
        $newRows = @($after | Where-Object { $before -notcontains $_ })
        # 새로 보인 행은 참고로만 — 가상화로 전엔 안 읽힌 옛 행이 읽힐 수 있다. 행이 쌓였는지는 헤더 개수(모든 이벤트)로 본다
        Check '다시 보는 동안의 이벤트는 로그에 안 쌓임 (헤더 개수 그대로)' ($headBefore -eq $headAfter) `
            "헤더 '$headBefore' → '$headAfter' · 새로 읽힌 행 $($newRows.Count)개$(if ($newRows.Count) { ': ' + ($newRows -join ' | ') }) · 보이는 행 $($before.Count) → $($after.Count)"
    }

    # 4c) 검수 (2026-12-12 — MainWindow.Review.cs · ReviewLabels.cs): 판정 줄 · 칩 메뉴 · 숫자 키. 고를 때마다 영상 옆 <영상>.label.json 에 바로 쓴다
    $candPat = ' 유고 후보 — '
    $reviewBtn = Need $root 'Btn_Review'
    $q = ById $root 'Txt_ReviewQuestion'
    Check '다시 보기 끝: 판정 줄이 그 후보를 묻는다 (검수 전 · 파일 없음)' ($null -ne $q -and (NameOf $q) -match "#$incNo · 선언 \d\d:\d\d\.\d · 멈춤 \d+\.\d초 — 이 후보는\?$" -and (Get-Chip (Find-Row $list $candPat)) -eq '검수 전' -and -not (Test-Path $labelFile) -and (NameOf $reviewBtn) -eq '검수 0/1') `
        "질문='$(if ($q) { NameOf $q })' · 칩='$(Get-Chip (Find-Row $list $candPat))' · 파일 $(Test-Path $labelFile) · 버튼 '$(NameOf $reviewBtn)'"
    Click (Need $root 'Btn_ReviewIncident')
    $ok = WaitFor { $d = Read-Label; $null -ne $d -and @(Get-Marks $d 'candidate').Count -eq 1 -and (Get-Chip (Find-Row $list $candPat)) -eq '돌발' } 3000
    $d = Read-Label
    $cm = @(Get-Marks $d 'candidate')
    $cb = if ($cm.Count) { @($cm[0].box) } else { @() }
    # 상자의 발(아래 가운데)이 차로 Z1 안 — 그 트럭이다. t 는 선언 시각, from 은 멈추기 시작한 때
    $boxOk = $cb.Count -eq 4 -and ($cb[0] + $cb[2]) / 2 -ge 0.30 -and ($cb[0] + $cb[2]) / 2 -le 0.55 -and $cb[3] -ge 0.45 -and $cb[3] -le 0.62
    Check '[돌발]: 칩 돌발 · 파일에 subject · candidate · 그 번호 · 트럭 상자 · incident true · unmarked unknown · 줄은 남음' `
        ($ok -and $cm[0].role -eq 'subject' -and "$($cm[0].track)" -eq $incNo -and $boxOk -and $cm[0].t -ge 5 -and $cm[0].t -le 9 -and $cm[0].from -ge 0 -and $cm[0].from -lt $cm[0].t -and
         $d.incident -eq $true -and $d.unmarked -eq 'unknown' -and $null -ne (ById $root 'Txt_ReviewQuestion') -and (NameOf $reviewBtn) -eq '검수 1/1') `
        "칩='$(Get-Chip (Find-Row $list $candPat))' · 버튼 '$(NameOf $reviewBtn)' · 파일: $(if (Test-Path $labelFile) { (Get-Content -Raw -Encoding utf8 $labelFile) -replace '\s+', ' ' })"

    # 칩 메뉴의 '돌발 — 출동 차량' (판정 줄의 [돌발]은 문제 차량)
    Click (Find-Row $list $candPat).FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReview')))
    $menuOk = Invoke-MenuItem 'Mnu_ReviewResponder'
    $ok = WaitFor { $d = Read-Label; (Get-Chip (Find-Row $list $candPat)) -eq '돌발 · 출동' -and @(Get-Marks $d 'candidate')[0].role -eq 'responder' } 3000
    Check '칩 메뉴 → 돌발 — 출동 차량: 칩 돌발 · 출동 · role responder' ($menuOk -and $ok) "메뉴 $menuOk · 칩='$(Get-Chip (Find-Row $list $candPat))' · role '$(@(Get-Marks (Read-Label) 'candidate')[0].role)'"

    Click (Need $root 'Btn_ReviewNormal')
    $ok = WaitFor { $d = Read-Label; (Get-Chip (Find-Row $list $candPat)) -eq '정상' -and @(Get-Marks $d 'candidate')[0].role -eq 'normal' -and $d.incident -eq $false } 3000
    $nb = Need $root 'Btn_ReviewNormal'
    Check '[정상]: 칩 정상 · role normal · incident false · 판정 줄에 고른 값' ($ok -and $nb.Current.ItemStatus -eq '고름' -and (NameOf (Need $root 'Txt_ReviewQuestion')) -like '* — 정상 (오경보)') `
        "칩='$(Get-Chip (Find-Row $list $candPat))' · 정상 버튼 상태='$($nb.Current.ItemStatus)' · 질문='$(NameOf (Need $root 'Txt_ReviewQuestion'))'"

    # 숫자 키 — 행을 고른 채 3(판단 보류) · 0(지우기). 지우면 남길 것이 없어 파일이 사라진다
    $null = $In::SetForegroundWindow($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 300
    $row = Find-Row $list $candPat
    $row.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $row.SetFocus()
    Press-Key 0x33
    $ok3 = WaitFor { (Get-Chip (Find-Row $list $candPat)) -eq '보류' -and @(Get-Marks (Read-Label) 'candidate')[0].role -eq 'unsure' } 3000
    Press-Key 0x30
    $ok0 = WaitFor { (Get-Chip (Find-Row $list $candPat)) -eq '검수 전' -and -not (Test-Path $labelFile) } 3000
    Check '행에 숫자 3 → 보류 (unsure), 0 → 검수 전 · 파일이 사라짐' ($ok3 -and $ok0 -and (NameOf $reviewBtn) -eq '검수 0/1') "3: $ok3 · 0: $ok0 · 칩='$(Get-Chip (Find-Row $list $candPat))' · 파일 $(Test-Path $labelFile) · 버튼 '$(NameOf $reviewBtn)'"
    # 4c-2) 검수 저장 실패 (2026-12-13 UI/UX 리뷰 P1): 임시 파일 자리에 폴더를 두면 저장이 실패한다(UnauthorizedAccess — 결함 주입 없이 배포본에서도).
    #       고른 것은 화면에 남되 '저장 안 됨'이 칩 · [검수] 버튼 · 판정 줄에 남고 [검수] → 다시 저장으로 다시 쓴다
    $block = "$labelFile.tmp"
    $null = New-Item -ItemType Directory -Path $block -Force
    $close = Need $root 'Btn_ReviewClose'
    Click (Need $root 'Btn_ReviewIncident')
    $ok = WaitFor { (Get-Chip (Find-Row $list $candPat)) -eq '⚠ 돌발' -and $reviewBtn.Current.ItemStatus -eq '저장 실패' } 3000
    $qText = NameOf (Need $root 'Txt_ReviewQuestion')
    Check '저장 실패: 칩 ⚠ 돌발 · [검수] 상태 저장 실패 · 판정 줄 저장 안 됨 · 닫기 툴팁도 · 파일 없음 · 상태바' `
        ($ok -and $qText -like '* — 돌발 — 문제 차량 · 저장 안 됨' -and $close.Current.HelpText -like '*저장하지 못했습니다*' -and -not (Test-Path $labelFile) -and
         (NameOf $status) -like '검수 저장 실패*' -and (NameOf $reviewBtn) -eq '검수 1/1') `
        "칩='$(Get-Chip (Find-Row $list $candPat))' · 버튼 '$(NameOf $reviewBtn)' 상태='$($reviewBtn.Current.ItemStatus)' · 질문='$qText' · 닫기 툴팁='$($close.Current.HelpText)' · 파일 $(Test-Path $labelFile) · 상태바='$(NameOf $status)'"
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewRetry'
    Start-Sleep -Milliseconds 400
    Check '막힌 채 [검수] → 다시 저장: 그대로 실패 (칩 ⚠ 돌발 · 파일 없음)' ($menuOk -and (Get-Chip (Find-Row $list $candPat)) -eq '⚠ 돌발' -and $reviewBtn.Current.ItemStatus -eq '저장 실패' -and -not (Test-Path $labelFile)) `
        "메뉴 $menuOk · 칩='$(Get-Chip (Find-Row $list $candPat))' · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 파일 $(Test-Path $labelFile) · 상태바='$(NameOf $status)'"
    Remove-Item $block -Force
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewRetry'
    $ok = WaitFor { (Get-Chip (Find-Row $list $candPat)) -eq '돌발' -and @(Get-Marks (Read-Label) 'candidate')[0].role -eq 'subject' } 3000
    $qText = NameOf (Need $root 'Txt_ReviewQuestion')
    Check '풀린 뒤 [검수] → 다시 저장: 파일에 subject · 칩 돌발 · 버튼 상태 비움 · 판정 줄·닫기 툴팁 되돌아옴' `
        ($menuOk -and $ok -and $reviewBtn.Current.ItemStatus -eq '' -and $qText -notlike '*저장 안 됨*' -and $close.Current.HelpText -like '*이미 저장됐습니다*') `
        "메뉴 $menuOk · 칩='$(Get-Chip (Find-Row $list $candPat))' · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 질문='$qText' · 닫기 툴팁='$($close.Current.HelpText)' · 상태바='$(NameOf $status)'"
    # 잠깐의 잠김: label 파일을 Get-Content 처럼(읽기·쓰기 공유 — 지우기 공유 없이) 연 채 고르면 바꿔 끼우기가 막힌다 — 0.12초 뒤 놓으면 저장이 다시 해 봐서 된다
    # (2026-12-13 — 이 테스트의 Read-Label 이 앱의 저장과 겹쳐 4d 에서 '저장 실패'가 한 번 났다. FileSaveRetry.Locked — Roi.cs)
    $lock = [IO.File]::Open($labelFile, 'Open', 'Read', 'ReadWrite')
    try {
        Click (Need $root 'Btn_ReviewUnsure')
        Start-Sleep -Milliseconds 120
    }
    finally { $lock.Dispose() }
    $ok = WaitFor { (Get-Chip (Find-Row $list $candPat)) -eq '보류' -and @(Get-Marks (Read-Label) 'candidate')[0].role -eq 'unsure' } 3000
    Check '잠깐 잠긴 label 파일: 놓으면 저장됨 (칩 보류 · role unsure · 저장 실패 아님)' ($ok -and $reviewBtn.Current.ItemStatus -eq '') `
        "칩='$(Get-Chip (Find-Row $list $candPat))' · role '$(@(Get-Marks (Read-Label) 'candidate')[0].role)' · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 상태바='$(NameOf $status)'"
    Click (Need $root 'Btn_ReviewIncident')   # 아래 단계(다시 선언된 후보에 이어지는지)를 위해 '돌발'로 둔다
    $null = WaitFor { @(Get-Marks (Read-Label) 'candidate').Count -eq 1 } 3000
    $cb = @(@(Get-Marks (Read-Label) 'candidate')[0].box)

    # 4d) 놓친 사고 표시 — [검수] 메뉴로 켜고, 멈춘 화면의 트럭(위 상자의 가운데)을 실제 마우스로 누른다
    $null = $In::SetForegroundWindow($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 300
    $pausedMs = [double]$range.Current.Value
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewMark'
    $ok = WaitFor { $null -ne (ById $root 'Txt_MarkHint') } 2000
    # 표시 중엔 구역 편집이 꺼진다 — 표시 층이 마우스를 다 받아 구역을 못 그리고, 구역 안내('끌기: 점 추가')가 표시 안내와 겹쳤다
    $zoneAdd = Need $root 'Btn_ZoneAdd'
    Check '[검수] → 놓친 사고 표시: 안내가 뜨고 버튼에 표시 중 · 구역 편집은 꺼짐' ($menuOk -and $ok -and $reviewBtn.Current.ItemStatus -eq '놓친 사고 표시 중' -and -not $zoneAdd.Current.IsEnabled -and $zoneAdd.Current.HelpText -like '놓친 사고 표시를 그만두면*') `
        "메뉴 $menuOk · 안내 $ok · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 구역 [추가] 켜짐=$($zoneAdd.Current.IsEnabled) '$($zoneAdd.Current.HelpText)' · 상태바='$(NameOf $status)'"
    $map = Get-FrameMap (Need $root 'ZoneLayer')
    $p = To-Screen $map (($cb[0] + $cb[2]) / 2) (($cb[1] + $cb[3]) / 2)
    Click-At $p[0] $p[1]
    $userPat = ' 놓친 사고 — 사용자 표시$'
    $ok = WaitFor { @(Get-Marks (Read-Label) 'manual').Count -eq 1 -and $null -ne (Find-Row $list "✚ $veh #\d+ .*$userPat") } 3000
    $mm = @(Get-Marks (Read-Label) 'manual')
    $mb = if ($mm.Count) { @($mm[0].box) } else { @() }
    $iou = if ($mb.Count -eq 4 -and $cb.Count -eq 4) {
        $iw = [Math]::Max(0.0, [Math]::Min($mb[2], $cb[2]) - [Math]::Max($mb[0], $cb[0])); $ih = [Math]::Max(0.0, [Math]::Min($mb[3], $cb[3]) - [Math]::Max($mb[1], $cb[1]))
        $inter = $iw * $ih; $inter / (($mb[2] - $mb[0]) * ($mb[3] - $mb[1]) + ($cb[2] - $cb[0]) * ($cb[3] - $cb[1]) - $inter)
    } else { 0 }
    $mrow = Find-Row $list "✚ $veh #\d+ .*$userPat"
    Check '트럭을 누름: ✚ 행(칩 돌발) · 파일에 manual · subject · 트럭 상자 · 멈춘 화면의 시각' `
        ($ok -and $mm[0].role -eq 'subject' -and $iou -ge 0.7 -and [Math]::Abs($mm[0].t * 1000 - $pausedMs) -le 100 -and (Get-Chip $mrow) -eq '돌발' -and (NameOf $reviewBtn) -eq '검수 2/2') `
        "행='$(if ($mrow) { NameOf $mrow })' · 칩='$(Get-Chip $mrow)' · 상자 IoU $([Math]::Round($iou, 2)) · t $(if ($mm.Count) { $mm[0].t }) (멈춘 곳 $pausedMs ms) · 버튼 '$(NameOf $reviewBtn)' · 상태바='$(NameOf $status)'"
    Click-At $p[0] $p[1]
    Start-Sleep -Milliseconds 400
    Check '같은 차를 또 누르면 새 표시가 안 생김' (@(Get-Marks (Read-Label) 'manual').Count -eq 1 -and (NameOf $status) -like '이미 표시한 차입니다*') "manual $(@(Get-Marks (Read-Label) 'manual').Count)개 · 상태바='$(NameOf $status)'"
    # 박스 밖(프레임 왼쪽 위 모서리) → 점 표시
    $p0 = To-Screen $map 0.01 0.01
    Click-At $p0[0] $p0[1]
    $ok = WaitFor { @(Get-Marks (Read-Label) 'manual').Count -eq 2 -and $null -ne (Find-Row $list "✚ 점 .*$userPat|✚ 점$userPat") } 3000
    $pt = @(Get-Marks (Read-Label) 'manual' | Where-Object { $null -eq $_.box }) | Select-Object -First 1
    Check '박스 밖을 누름: ✚ 점 행 · 파일에 x·y 점' ($ok -and $null -ne $pt -and [Math]::Abs($pt.x - 0.01) -le 0.01 -and [Math]::Abs($pt.y - 0.01) -le 0.01) `
        "manual $(@(Get-Marks (Read-Label) 'manual').Count)개 · 점 $(if ($pt) { "$($pt.x),$($pt.y)" }) · 상태바='$(NameOf $status)'"
    $ptRow = Find-Row $list '✚ 점'
    if ($ptRow) {
        Click $ptRow.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReview')))
        $menuOk = Invoke-MenuItem 'Mnu_ReviewClear'
        $ok = WaitFor { @(Get-Marks (Read-Label) 'manual').Count -eq 1 -and $null -eq (Find-Row $list '✚ 점') } 3000
        Check '칩 메뉴 → 0 · 표시 지우기: 점 행·표시가 사라짐' ($menuOk -and $ok -and (NameOf $reviewBtn) -eq '검수 2/2') "메뉴 $menuOk · manual $(@(Get-Marks (Read-Label) 'manual').Count)개 · 버튼 '$(NameOf $reviewBtn)'"
    }
    $null = $In::SetForegroundWindow($proc.MainWindowHandle)
    Press-Key 0x1B
    $ok = WaitFor { $null -eq (ById $root 'Txt_MarkHint') } 2000
    Check 'Esc: 놓친 사고 표시를 그만둠 · 구역 편집이 돌아옴' ($ok -and $reviewBtn.Current.ItemStatus -eq '' -and $zoneAdd.Current.IsEnabled) "안내 $(if (ById $root 'Txt_MarkHint') { '남음' } else { '사라짐' }) · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 구역 [추가] 켜짐=$($zoneAdd.Current.IsEnabled)"

    # 4e) 검수 끝 — 표시 안 한 차는 '아님'(unmarked 키가 빠진다). 다시 누르면 돌아온다
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $d = Read-Label; $null -ne $d -and $null -eq $d.unmarked -and $d.incident -eq $true } 3000
    Check '[검수 끝]: 파일에서 unmarked 가 빠짐 · 버튼 상태 검수 끝' ($menuOk -and $ok -and $reviewBtn.Current.ItemStatus -eq '검수 끝') "메뉴 $menuOk · unmarked='$((Read-Label).unmarked)' · 버튼 상태='$($reviewBtn.Current.ItemStatus)'"
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { (Read-Label).unmarked -eq 'unknown' } 3000
    Check '[검수 끝]을 다시 누르면 unmarked unknown 이 돌아옴' ($menuOk -and $ok -and $reviewBtn.Current.ItemStatus -eq '') "메뉴 $menuOk · unmarked='$((Read-Label).unmarked)'"

    # 5) CSV
    Click (ById $root 'Btn_EventSave')
    $ok = WaitFor { Test-Path $csvFile } 3000
    $lines = if ($ok) { @(Get-Content $csvFile -Encoding utf8) } else { @() }
    # 끝의 빈 열 넷 — note · vlm · vlm_cues · vlm_desc (VLM 설명은 꺼져 있다 — Test-VlmAnnotation)
    $incCsv = @($lines | Where-Object { $_ -match '^\d+,[\d:.]+,incident,\d+,(car|truck|bus|motorcycle|scooter|bicycle|pickup|responder),Z1,lane,(\d+),,,,$' })
    $dwellOk = $incCsv.Count -eq 1 -and [int]($incCsv[0] -split ',')[7] -ge 5000
    Check 'CSV: incident 행(Z1 · lane · 멈춤 5000ms 이상)과 incident_end 행' ($ok -and $dwellOk -and @($lines | Where-Object { $_ -match ',incident_end,' }).Count -eq 1) "incident $($incCsv.Count)행 · incident_end $(@($lines | Where-Object { $_ -match ',incident_end,' }).Count)행 · $(if ($incCsv.Count) { $incCsv[0] })"
    # 사용자 표시(4d — 트럭 하나, 지운 점은 빠진다)는 user_mark 행 — 멈춤 시간 칸은 비고 열은 그대로
    $userCsv = @($lines | Where-Object { $_ -match ',user_mark,' })
    Check 'CSV: 사용자 표시는 user_mark 행 하나 (Z1 · lane · 열 수 그대로)' ($userCsv.Count -eq 1 -and $userCsv[0] -match '^\d+,[\d:.]+,user_mark,\d+,(car|truck|bus|motorcycle|scooter|bicycle|pickup|responder),Z1,lane,,,,,$') "user_mark $($userCsv.Count)행 · $($userCsv -join ' | ')"

    # 6) 시크: 다시 세어 선언하고, 선언 중에 다시 시크하면 '시크' 해소 행이 남는다
    Click (ById $root 'Btn_EventClear')
    $null = WaitFor { (Get-LogItems $list).Count -eq 0 } 3000
    Click $play
    $s2 = Sample-Playback $root $range $count 2000 9300 20000
    # 첫 표본은 시크가 적용되기 전에 읽힐 수 있다(위치는 방금 넣은 2000, 헤더는 다시 보기가 남긴 옛 표시 — 드물게 그렇게 읽힌다) — 시크한 자리의 표본은 선언으로 세지 않는다
    $declared = @($s2 | Where-Object { $_.Pos -gt 2000 -and $_.Indicator -eq $INC })
    Check '시크(2초) 뒤 다시 세어 8초 안에 유고 후보가 다시 선언됨' ($declared.Count -gt 0 -and $declared[0].Pos -ge 7000 -and $declared[0].Pos -le 9300) "처음 보인 위치 $(if ($declared.Count) { [int]$declared[0].Pos }) ms · 표본 $($s2.Count)개"
    # 검수: 다시 선언된 후보(새 번호)엔 고른 '돌발'이 그대로 붙고(자리 · 멈춘 구간으로 같은 후보를 알아본다), 저장된 사용자 표시는 재생이 지나며 다시 행으로
    $null = WaitFor { $null -ne (Find-Row $list $candPat) -and $null -ne (Find-Row $list $userPat) } 3000
    $cRow = Find-Row $list $candPat
    $uRow = Find-Row $list $userPat
    Check '다시 선언된 후보 행에 고른 검수(돌발)가 이어지고 사용자 표시 행이 돌아옴' ((Get-Chip $cRow) -eq '돌발' -and (Get-Chip $uRow) -eq '돌발' -and (NameOf $reviewBtn) -eq '검수 2/2' -and @((Read-Label).marks).Count -eq 2) `
        "후보 '$(if ($cRow) { NameOf $cRow })' 칩='$(Get-Chip $cRow)' · 표시 '$(if ($uRow) { NameOf $uRow })' · 버튼 '$(NameOf $reviewBtn)' · 파일 표시 $(@((Read-Label).marks).Count)개"
    $range.SetValue(2000)   # 선언돼 있는 중에 시크
    $ok = WaitFor { @(Get-LogItems $list | Where-Object { $_.Name -like '*관찰 끊김 (시크)*' }).Count -eq 1 } 5000
    Check '선언 중에 시크하면 관찰 끊김 (시크) 행이 남음' $ok "로그: $((Get-LogItems $list | ForEach-Object { $_.Name }) -join ' | ')"

    # 7) 멈춘 채 구역을 지운다 — 위 시크(2초)에서 이어 재생해 약 7.2초에 다시 선언된 뒤(카메라가 도는 10.5초 전에) 멈춘다
    $s3 = Sample-Playback $root $range $count 0 8300 20000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $ind = ById $root 'Txt_EventIncident'
    $marks = Get-TrackMarks $count
    $pausedAt = [int]$range.Current.Value
    Check '다시 선언된 뒤 일시정지: 유고 표시·박스 강조가 남아 있음 (보이는 프레임의 상태)' ($null -ne $ind -and (NameOf $ind) -eq $INC -and $marks.Incidents.Count -eq 1 -and $pausedAt -lt 10300) "위치 $pausedAt ms · 표시='$(if ($ind) { NameOf $ind })' · 번호 '$($marks.Text)'"
    # 멈춘 채 [비우기] (2026-11-28 GPT-6.2 Astra 리뷰 3번): 로그만 비우고 헤더의 유고 표시·박스 강조는 그대로 — 판정기엔 후보가 남아 있다.
    # 예전엔 비우기가 헤더 표시까지 지워, 멈춰 있는 동안(다음 프레임이 안 온다) 빨간 박스는 있는데 헤더엔 후보가 없었다
    Click (ById $root 'Btn_EventClear')
    $null = WaitFor { (Get-LogItems $list).Count -eq 0 } 3000
    Start-Sleep -Milliseconds 300
    $ind2 = ById $root 'Txt_EventIncident'
    $marks2 = Get-TrackMarks $count
    Check '멈춘 채 [비우기]: 로그만 비고 유고 표시·박스 강조는 그대로' ((Get-LogItems $list).Count -eq 0 -and $null -ne $ind2 -and (NameOf $ind2) -eq $INC -and $null -ne $marks2 -and $marks2.Incidents.Count -eq 1) `
        "로그 $((Get-LogItems $list).Count)행 · 표시='$(if ($ind2) { NameOf $ind2 })' · 번호 '$(if ($marks2) { $marks2.Text })'"
    $zoneItem = (ById $root 'ZoneList').FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, 'Z1 차로')))
    $zoneItem.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $del = ById $root 'Btn_ZoneDelete'
    $null = WaitFor { $del.Current.IsEnabled } 2000
    Click $del
    $ok = WaitFor {
        $m = Get-TrackMarks $count
        $null -eq (ById $root 'Txt_EventIncident') -and $null -ne $m -and $m.Incidents.Count -eq 0 -and
            @(Get-LogItems $list | Where-Object { $_.Name -like '*관찰 끊김 (구역 변경)*' }).Count -eq 1
    } 3000
    $m = Get-TrackMarks $count
    Check '멈춘 채 구역을 지우면 그 자리에서 유고가 풀림 (헤더 표시·박스 강조 사라짐 · 관찰 끊김 (구역 변경) 행)' ($ok -and (NameOf $play) -eq '재생' -and [int]$range.Current.Value -eq $pausedAt) "재생 버튼='$(NameOf $play)' · 위치 $([int]$range.Current.Value) ms · 번호 '$(if ($m) { $m.Text })' · 유고 행: $(@(Get-LogItems $list | Where-Object { $_.Name -like '*유고*' } | ForEach-Object { $_.Name }) -join ' | ')"
    Check '멈춘 트럭의 박스는 그대로 (번호·정지는 남고 유고만 빠짐)' ($null -ne $m -and $marks.Incidents.Count -eq 1 -and $m.Stationary -contains $marks.Incidents[0]) "지우기 전 '$($marks.Text)' → 뒤 '$(if ($m) { $m.Text })'"

    # 7b) 저장 실패가 남은 채 영상을 바꾸면 내리기 전에 다시 쓴다 (2026-12-13 UI/UX 리뷰 P1) — [검수 끝]을 막힌 채 누른 뒤 막힘을 풀고 8 에서 같은 영상을 연다
    $null = New-Item -ItemType Directory -Path $block -Force
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -eq '저장 실패' } 3000
    Check '[검수 끝]도 막히면 저장 실패 (파일엔 unmarked unknown 그대로)' ($menuOk -and $ok -and (Read-Label).unmarked -eq 'unknown') "메뉴 $menuOk · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · unmarked='$((Read-Label).unmarked)'"
    Remove-Item $block -Force

    # 8) 같은 영상을 다시 열면 검수 파일을 읽는다 — 사유 없이 열리고, 저장된 사용자 표시는 재생이 그 시각을 지날 때 행으로 (구역은 7 에서 지웠다)
    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '파일:*' -and (NameOf $play) -eq '일시정지' } 10000
    Check '다시 열기: 검수 파일을 사유 없이 읽음' ($ok -and (NameOf $status) -notlike '*검수 파일을 읽지 못했습니다*') "상태='$(NameOf $status)'"
    Check '7b 의 저장 실패는 영상을 내리기 전에 다시 써짐 (unmarked 가 빠짐 · 버튼 상태 검수 끝)' ($null -ne (Read-Label) -and $null -eq (Read-Label).unmarked -and $reviewBtn.Current.ItemStatus -eq '검수 끝') `
        "unmarked='$((Read-Label).unmarked)' · 버튼 상태='$($reviewBtn.Current.ItemStatus)'"
    $fileBefore = Get-Content -Raw -Encoding utf8 $labelFile
    $list = Need $root 'EventList'
    $ok = WaitFor { $null -ne (Find-Row $list $userPat) } 15000
    $uRow = Find-Row $list $userPat
    Click $play
    Check '다시 열어 재생: 저장된 사용자 표시가 그 시각에 행으로 돌아옴 (칩 돌발) · 파일은 그대로' ($ok -and (Get-Chip $uRow) -eq '돌발' -and (Get-Content -Raw -Encoding utf8 $labelFile) -eq $fileBefore) `
        "행 '$(if ($uRow) { NameOf $uRow })' · 칩='$(Get-Chip $uRow)' · 위치 $([int]$range.Current.Value) ms"

    # 9a) 막힌 채 영상을 바꾸면 한 번 더 써 보고도 실패하니 묻는다 (2026-12-13 시안 '저장하지 못한 채 닫기 · 영상 바꾸기' 안 1 — 예전엔 고른 것을 잃고 다음 상태 문구에만 남았다).
    #     [검수 끝]을 막힌 채 거두고(파일은 검수 끝 그대로) 막힌 채 같은 영상을 연다 → [저장하지 않고 열기] → 파일의 기록(검수 끝)으로 열린다
    $null = New-Item -ItemType Directory -Path $block -Force
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -eq '저장 실패' } 3000
    # 9a-2 가 구역을 쓴다 — 7 에서 지워 구역 파일이 없다. 다시 써 두면 이번 열기가 읽는다 (화면 식별이 첫 뷰 V1 에 맡긴다)
    '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
        Set-Content -Encoding utf8 $roiFile
    Open-VideoFile $root $Video
    $dlg = Wait-UnsavedDialog $root
    $rev = if ($dlg) { ById $dlg 'Txt_UnsavedReview' }
    $zrow = if ($dlg) { ById $dlg 'Txt_UnsavedZones' }
    $discardName = if ($dlg) { NameOf (Need $dlg 'Btn_UnsavedDiscard') } else { '' }
    $dlgOk = $null -ne $dlg -and $null -ne $rev -and (NameOf $rev) -like '고른 것 *건*' -and $null -eq $zrow -and $discardName -eq '저장하지 않고 열기'
    $dlgText = "창 $($null -ne $dlg) · 검수 줄='$(if ($rev) { NameOf $rev })' · 구역 줄 $($null -ne $zrow) · 버튼='$discardName'"
    if ($dlg) { Click (Need $dlg 'Btn_UnsavedDiscard') }
    $opened = WaitFor { (NameOf $status) -like '파일:*' } 10000
    Check '막힌 채 다시 열기: 묻는 창(검수 줄만) → [저장하지 않고 열기] → 파일의 기록(검수 끝)으로 열림 · 저장 못 했다는 문구 없음' `
        ($menuOk -and $ok -and $dlgOk -and $opened -and (NameOf $status) -notlike '*저장하지 못한 채*' -and $reviewBtn.Current.ItemStatus -eq '검수 끝' -and $null -eq (Read-Label).unmarked) `
        "메뉴 $menuOk · 막힌 동안 실패 $ok · $dlgText · 상태='$(NameOf $status)' · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · unmarked='$((Read-Label).unmarked)'"

    # 9a-2) 표시한 프레임으로 곧바로 옮기면 그 행이 보인다 (2026-12-18 리뷰 9번 — 예전엔 재생이 그 시각을 '지날' 때만, 그것도 앞 프레임과 1.5초 안일 때만 넣어
    #       옮겨 간 프레임의 표시가 안 보였다). 9a 에서 막 다시 열어 로그가 비었다 — 표시(7초대)보다 한참 앞에서 멈추고 그 시각으로 옮긴다
    #       먼저 카메라가 돈 뒤의 화면(15초 — 첫 화면의 Z1 이 없다)으로 옮겨 둔 뒤 표시한 프레임(첫 화면)으로 옮긴다 — 그 행의 구역은 옮겨 간 화면의 Z1 (리뷰 19번)
    $list = Need $root 'EventList'
    $zoneCount = Need $root 'Txt_ZoneCount'
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $pausedEarly = [int]$range.Current.Value
    # 막 다시 연 첫 프레임의 화면 식별이 표시에 닿기 전에 읽으면 '뷰 확인 중'이다 — 배포본에선 멈춘 직후 그렇게 읽혔다(12-18, 15초에선 'V2 · 0개' 라 V1 은 등록돼 있었다)
    $null = WaitFor { (NameOf $zoneCount) -eq 'V1 · 1개' } 5000
    $firstView = NameOf $zoneCount
    $markMs = [double]$mm[0].t * 1000
    $noRowYet = $null -eq (Find-Row $list $userPat)
    $range.SetValue(15000)
    $left = WaitFor { (NameOf $zoneCount) -ne 'V1 · 1개' } 5000
    $otherView = NameOf $zoneCount
    $range.SetValue($markMs)
    $ok = WaitFor { $null -ne (Find-Row $list $userPat) } 3000
    $uRow = Find-Row $list $userPat
    $rowName = if ($uRow) { NameOf $uRow } else { '' }
    Check '표시한 프레임으로 옮기면 그 사용자 표시 행이 보임 (칩 돌발)' ($noRowYet -and $ok -and (Get-Chip $uRow) -eq '돌발') `
        "멈춘 곳 $pausedEarly ms → 15초 → 표시 $([int]$markMs) ms · 옮기기 전 행 없음 $noRowYet · 행 '$rowName' · 위치 $([int]$range.Current.Value) ms"
    Check '다른 화면에서 옮겨 와도 그 행의 구역은 옮겨 간 화면의 것 (Z1 차로)' ($firstView -eq 'V1 · 1개' -and $left -and $ok -and $rowName -like '* Z1 차로 *' -and (NameOf $zoneCount) -eq 'V1 · 1개') `
        "처음 '$firstView' → 15초 '$otherView' → 표시 프레임 '$(NameOf $zoneCount)' · 행 '$rowName'"

    # 9b) 저장 실패가 남은 채 창을 닫으면 닫기 전에 다시 쓴다 — [검수 끝]을 막힌 채 다시 거둔 뒤 막힘을 풀고 창을 닫는다(Stop-DetectView 는 강제 종료라 닫기를 안 탄다)
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -eq '저장 실패' } 3000
    $stillDone = $null -eq (Read-Label).unmarked
    Remove-Item $block -Force
    $null = $proc.CloseMainWindow()
    $exited = $proc.WaitForExit(20000)
    Check '저장 실패가 남은 채 창을 닫으면 닫기 전에 다시 써짐 (unmarked unknown 이 돌아옴)' ($menuOk -and $ok -and $stillDone -and $exited -and (Read-Label).unmarked -eq 'unknown') `
        "메뉴 $menuOk · 막힌 동안 실패 $ok · 막힌 동안 파일 그대로 $stillDone · 닫힘 $exited · unmarked='$((Read-Label).unmarked)'"
    # 10) 다른 프로그램이 검수 파일을 쥔 채 영상을 열었을 때 (2026-12-18 리뷰 1번 — 예전엔 읽지 못하면 빈 기록으로 시작해, 하나만 고쳐도 저장이 원본을 덮어썼다:
    #     표시 5건 → 1건). 9b 에서 앱이 닫혔다 — 파일엔 후보 검수와 사용자 표시가 있다. 파일을 혼자 쥐고(공유 없음) 앱을 새로 띄워 연다
    $proc = $null
    $orig = Get-Content -Raw -Encoding utf8 $labelFile
    $origMarks = @((Read-Label).marks).Count
    Remove-Item "$labelFile.bad" -ErrorAction SilentlyContinue
    $lock = [IO.File]::Open($labelFile, 'Open', 'ReadWrite', 'None')
    try {
        $proc = Start-DetectView $ExeDir
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        Open-VideoFile $root $Video
        $ok = WaitFor { (NameOf $status) -like '*검수 파일을 읽지 못했습니다*그대로 두고*' } 10000
        $reviewBtn = Need $root 'Btn_Review'   # 이벤트 패널은 영상을 열어야 보인다
        Check '잠긴 검수 파일: 영상은 열리고 상태바에 사유 (파일은 그대로 둔다고 알림)' $ok "상태='$(NameOf $status)'"
        # 가) 잠긴 채 [검수 끝] → 원본을 따로 남길 수도 없으니 덮어쓰지 않고 저장 실패로 남는다
        Click $reviewBtn
        $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
        $failed = WaitFor { $reviewBtn.Current.ItemStatus -eq '저장 실패' } 5000
        $failSt = NameOf $status
    }
    finally { $lock.Dispose() }
    Check '잠긴 채 [검수 끝] → 저장 실패 · 원본 그대로 · .bad 없음' ($menuOk -and $failed -and (Get-Content -Raw -Encoding utf8 $labelFile) -eq $orig -and -not (Test-Path "$labelFile.bad")) `
        "메뉴 $menuOk · 실패 $failed · 상태='$failSt' · 원본 그대로 $((Get-Content -Raw -Encoding utf8 $labelFile) -eq $orig) · .bad $(Test-Path "$labelFile.bad")"
    # 나) 잠금이 풀린 뒤 [다시 저장] → 읽지 못했던 원본을 .bad 로 남긴 뒤에 쓴다 (이번엔 이미 고른 것이 있어 다시 읽어 합치지 않는다)
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewRetry'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -ne '저장 실패' -and (Test-Path "$labelFile.bad") } 5000
    $bad = if (Test-Path "$labelFile.bad") { Get-Content -Raw -Encoding utf8 "$labelFile.bad" } else { '' }
    Check '잠금이 풀린 뒤 [다시 저장] → 원본은 .bad 로 남고(내용 같음) 상태바에 알림' ($menuOk -and $ok -and $bad -eq $orig -and (NameOf $status) -like '*.bad 로 남겼습니다*') `
        "메뉴 $menuOk · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · .bad 가 원본과 같음 $($bad -eq $orig) · 상태='$(NameOf $status)'"
    # 다) 원본을 되돌려 놓고 잠근 채 다시 연 뒤, 잠금을 풀고 고르면 — 고르기 직전에 파일을 다시 읽어 지난 표시를 잃지 않는다
    if ($bad -eq $orig) { Copy-Item "$labelFile.bad" $labelFile -Force }
    Remove-Item "$labelFile.bad" -ErrorAction SilentlyContinue
    $lock = [IO.File]::Open($labelFile, 'Open', 'ReadWrite', 'None')
    try {
        Open-VideoFile $root $Video
        $warned = WaitFor { (NameOf $status) -like '*검수 파일을 읽지 못했습니다*그대로 두고*' } 10000
    }
    finally { $lock.Dispose() }
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -eq '검수 끝' } 5000
    $doc = Read-Label
    Check '잠금이 풀린 뒤 고르면 파일을 다시 읽어 지난 표시가 남음 (표시 수 그대로 · 검수 끝만 더해짐 · .bad 없음)' `
        ($warned -and $menuOk -and $ok -and $null -ne $doc -and @($doc.marks).Count -eq $origMarks -and $origMarks -ge 2 -and $null -eq $doc.unmarked -and -not (Test-Path "$labelFile.bad")) `
        "잠긴 채 열림 $warned · 메뉴 $menuOk · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 표시 $(if ($doc) { @($doc.marks).Count }) (원래 $origMarks) · unmarked='$(if ($doc) { $doc.unmarked })' · .bad $(Test-Path "$labelFile.bad") · 상태='$(NameOf $status)'"
    # 라) 검수 끝이던 파일(돌발 아님 · 표시 없음)을 잠근 채 열고, 잠금을 푼 뒤 [검수 끝] — 메뉴는 읽지 못한 채의 '검수 전'이라 누른 뜻은 '검수 끝'이다
    $v10 = New-TestVideo $Video
    $lf10 = "$v10.label.json"
    '{ "incident": false, "marks": [] }' | Set-Content -Encoding utf8 $lf10
    $lock = [IO.File]::Open($lf10, 'Open', 'ReadWrite', 'None')
    try {
        Open-VideoFile $root $v10
        $warned = WaitFor { (NameOf $status) -like '*검수 파일을 읽지 못했습니다*그대로 두고*' } 10000
        $wasSt = $reviewBtn.Current.ItemStatus
    }
    finally { $lock.Dispose() }
    Click $reviewBtn
    $menuOk = Invoke-MenuItem 'Mnu_ReviewDone'
    $ok = WaitFor { $reviewBtn.Current.ItemStatus -eq '검수 끝' } 5000
    Start-Sleep -Milliseconds 300
    $kept = Test-Path -LiteralPath $lf10
    $doc10 = if ($kept) { Get-Content -Raw -Encoding utf8 $lf10 | ConvertFrom-Json } else { $null }
    Check '잠긴 채 연 검수 끝 파일: 잠금이 풀린 뒤 [검수 끝] → 검수 끝 그대로 · 파일이 남음 (돌발 아님 · unmarked 없음)' `
        ($warned -and $menuOk -and $ok -and $kept -and $null -ne $doc10 -and $doc10.incident -eq $false -and $null -eq $doc10.unmarked) `
        "잠긴 채 열림 $warned (그때 버튼 상태='$wasSt') · 메뉴 $menuOk · 버튼 상태='$($reviewBtn.Current.ItemStatus)' · 파일 남음 $kept · incident=$(if ($doc10) { $doc10.incident }) · unmarked='$(if ($doc10) { $doc10.unmarked })' · 상태='$(NameOf $status)'"

    # 마) '검수 전'으로 보이는 후보 행에 0 (2026-12-20 여섯째 리뷰 37번) — 잠근 채 다시 열면 후보 행은 '검수 전'으로 보이지만 파일엔 그 후보의 검수가 있다.
    #     0 은 지울 것이 없는 행의 키라 아무것도 지우지 않고, 누르기 직전에 다시 읽어 이은 검수를 알린다
    $candE0 = @(Get-Marks (Read-Label) 'candidate' | Where-Object { $_.role })
    $lock = [IO.File]::Open($labelFile, 'Open', 'ReadWrite', 'None')
    try {
        Open-VideoFile $root $Video
        $warned = WaitFor { (NameOf $status) -like '*검수 파일을 읽지 못했습니다*그대로 두고*' } 10000
    }
    finally { $lock.Dispose() }
    if (-not (ById $root 'EventList')) { Click (Need $root 'Btn_EventToggle') }
    $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
    $listE = Need $root 'EventList'
    $shownE = WaitFor { (Get-Chip (Find-Row $listE $candPat)) -eq '검수 전' } 15000
    $playE = Need $root 'Btn_PlayPause'
    if ((NameOf $playE) -eq '일시정지') { Click $playE; $null = WaitFor { (NameOf $playE) -eq '재생' } 3000 }
    $null = $In::SetForegroundWindow($proc.MainWindowHandle); Start-Sleep -Milliseconds 300
    $rowE = Find-Row $listE $candPat
    if ($rowE) { $rowE.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); $rowE.SetFocus(); Press-Key 0x30 }
    Start-Sleep -Milliseconds 700
    $candE1 = @(Get-Marks (Read-Label) 'candidate' | Where-Object { $_.role })
    $chipE = Get-Chip (Find-Row $listE $candPat)
    Check "마) '검수 전'으로 보이던 후보 행에 0 → 다시 읽어 이은 검수를 지우지 않음 (파일의 후보 검수 수 그대로 · 칩은 이은 검수 · 상태바에 알림)" `
        ($warned -and $shownE -and $null -ne $rowE -and $candE0.Count -ge 1 -and $candE1.Count -eq $candE0.Count -and $chipE -ne '검수 전' -and (NameOf $status) -like '*다시 읽어 지난 검수를 이었습니다*') `
        "잠긴 채 열림 $warned · 검수 전 칩 $shownE · 행 $($null -ne $rowE) · 후보 검수 $($candE0.Count) → $($candE1.Count) · 칩='$chipE' · 상태='$(NameOf $status)'"

    # 바) 같은 꼴에서 후보를 다시 본 뒤 0 을 누른 채 둠 (2026-12-21 일곱째 리뷰 48번) — 첫 0 은 다시 읽어 이은 검수를 알리고(마) 판정 줄도 그 검수로 바뀐다.
    #     눌린 채 이어 오는 0(키 반복)은 받지 않는다
    $candF0 = @(Get-Marks (Read-Label) 'candidate' | Where-Object { $_.role })
    $lock = [IO.File]::Open($labelFile, 'Open', 'ReadWrite', 'None')
    try {
        Open-VideoFile $root $Video
        $warned = WaitFor { (NameOf $status) -like '*검수 파일을 읽지 못했습니다*그대로 두고*' } 10000
    }
    finally { $lock.Dispose() }
    if (-not (ById $root 'EventList')) { Click (Need $root 'Btn_EventToggle') }
    $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
    $listF = Need $root 'EventList'
    $shownF = WaitFor { (Get-Chip (Find-Row $listF $candPat)) -eq '검수 전' } 15000
    $rowF = Find-Row $listF $candPat
    $replayF = if ($rowF) { $rowF.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
    if ($replayF) { Click $replayF }
    $endedF = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 20000
    $qF = ById $root 'Txt_ReviewQuestion'
    $askF = $null -ne $qF -and (NameOf $qF) -match ' — 이 후보는\?$'
    $null = $In::SetForegroundWindow($proc.MainWindowHandle); Start-Sleep -Milliseconds 300
    $rowF = Find-Row $listF $candPat
    if ($rowF) { $rowF.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); $rowF.SetFocus(); Hold-Key 0x30 }
    Start-Sleep -Milliseconds 700
    $candF1 = @(Get-Marks (Read-Label) 'candidate' | Where-Object { $_.role })
    $chipF = Get-Chip (Find-Row $listF $candPat)
    $qF = ById $root 'Txt_ReviewQuestion'
    $qTextF = if ($qF) { NameOf $qF } else { '' }
    Check "바) 다시 본 '검수 전' 후보 행에 0 을 누른 채 둠 → 이은 검수를 지우지 않음 (키 반복은 받지 않음) · 판정 줄도 이은 검수로 바뀜" `
        ($warned -and $shownF -and $endedF -and $askF -and $null -ne $rowF -and $candF0.Count -ge 1 -and $candF1.Count -eq $candF0.Count -and $chipF -ne '검수 전' `
         -and $qTextF -ne '' -and $qTextF -notmatch '이 후보는\?$' -and (NameOf $status) -like '*다시 읽어 지난 검수를 이었습니다*') `
        "잠긴 채 열림 $warned · 검수 전 칩 $shownF · 다시 보기 끝 $endedF (판정 줄이 물음 $askF) · 후보 검수 $($candF0.Count) → $($candF1.Count) · 칩='$chipF' · 판정 줄='$qTextF' · 상태='$(NameOf $status)'"

    # 11) 손으로 쓴 사용자 표시의 라벨에 쉼표가 있어도 CSV 열이 밀리지 않는다 (2026-12-18 리뷰 26번 — 예전엔 label 칸만 따옴표로 감싸지 않아
    #     'truck,heavy' 가 label 'truck' · zone 'heavy' 로 읽혔다). 새 하드 링크(구역 없음) 옆에 표시 하나뿐인 검수 파일을 써 두고 1초를 지나 저장한다
    $v11 = New-TestVideo $Video
    '{ "marks": [ { "t": 1.0, "box": [0.40, 0.40, 0.50, 0.50], "role": "subject", "src": "manual", "label": "truck,heavy" } ] }' | Set-Content -Encoding utf8 "$v11.label.json"
    $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
    Open-VideoFile $root $v11
    $passed = WaitFor { (NameOf $status) -like '파일:*' -and $range.Current.Value -gt 1500 } 10000
    Click (ById $root 'Btn_EventSave')
    $saved = WaitFor { Test-Path "$v11.events.csv" } 3000
    $rows = if ($saved) { @(Import-Csv -Encoding utf8 "$v11.events.csv") } else { @() }
    $u = @($rows | Where-Object { $_.event -eq 'user_mark' }) | Select-Object -First 1
    $raw = if ($saved) { @(Get-Content -Encoding utf8 "$v11.events.csv" | Where-Object { $_ -match ',user_mark,' }) -join ' | ' } else { '' }
    Check '11) 사용자 표시 라벨의 쉼표가 CSV 열을 밀지 않음 (label 은 truck,heavy 그대로 · zone 은 빈칸)' ($passed -and $saved -and $null -ne $u -and $u.label -eq 'truck,heavy' -and $u.zone -eq '' -and $u.zone_kind -eq '') `
        "1초 지남 $passed · 저장 $saved · 행 '$raw'"

    # 12) 다시 보는 구간이 파일 끝에 닿아 끝남 (2026-12-18 둘째 리뷰 20번) — 결함 replay-to-end 가 구간 끝을 영상 길이(30.5초)로 늘린다.
    #     끝 프레임(30.5초)은 영상 길이보다 앞이라 구간 끝에 못 닿고 파일 끝에 닿는다 — 영상 끝 2초 안에 선언된 후보를 다시 볼 때와 같은 길
    if ($ExeDir -notlike '*\bin\Debug\*') {
        Note '12) 다시 보기가 파일 끝에 닿음' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    }
    else {
        Stop-DetectView $proc; $proc = $null
        $v12 = New-TestVideo $Video
        '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
            Set-Content -Encoding utf8 "$v12.roi.json"
        $proc = Start-DetectView $ExeDir -Faults 'replay-to-end'
        $root = $proc.Root
        $play = Need $root 'Btn_PlayPause'
        $status = Need $root 'Txt_Status'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $v12
        $null = WaitFor { $range.Current.Value -gt 8500 } 15000   # 선언(약 7.2초) 뒤 — 카메라가 도는 10.5초 전
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $list = Need $root 'EventList'
        $toggleEl = Need $root 'Btn_EventToggle'
        $headPaused = NameOf $toggleEl
        $inc12 = Find-Row $list ' 유고 후보 — '
        $no12 = if ($inc12 -and $inc12.Current.Name -match ' #(\d+) ') { $Matches[1] } else { 'x' }
        $btn12 = if ($inc12) { $inc12.FindFirst($Tree::Descendants, (New-Object $PC ($AE::AutomationIdProperty, 'Btn_EventReplay'))) } else { $null }
        $started = $false
        if ($btn12) {
            Click $btn12
            $started = WaitFor { (NameOf $status) -like '다시 보기 — 00:00.0 ~ 00:30.*' -and (NameOf $play) -eq '일시정지' } 3000
        }
        # 헤더는 다시 보기가 시작된 뒤에 읽는다 — 0초로 옮기며 아직 열린 후보(5.2초 선언)의 '관찰 끊김 (시크)' 행이 하나 남는다(다시 보기 전 상태의 행 — 4b 는 화면 전환 뒤라 열린 후보가 없다)
        Start-Sleep -Milliseconds 700
        $head12 = NameOf $toggleEl
        $done = $started -and (WaitFor { $s = NameOf $status; $s -like '다시 보기 끝*' -or $s -like '재생 완료*' } 45000)
        $st12 = NameOf $status
        $q12 = ById $root 'Txt_ReviewQuestion'
        $qName = if ($q12) { NameOf $q12 } else { '' }
        Check '12) 다시 보는 구간이 파일 끝에 닿으면 다시 보기 끝 — 판정 줄이 그 후보를 묻고 상태바는 영상 끝 · 재생하면 처음부터 · 로그는 그대로' `
            ($null -ne $btn12 -and $started -and $done -and $st12 -match '^다시 보기 끝 — 영상 끝 00:30\.\d 에서 멈춤 \(재생하면 처음부터\)$' -and (NameOf $play) -eq '재생' -and
             $qName -match "#$no12 · 선언 \d\d:\d\d\.\d · 멈춤 \d+\.\d초 — 이 후보는\?$" -and (NameOf $toggleEl) -eq $head12) `
            "행 '$(if ($inc12) { $inc12.Current.Name })' · 시작 $started · 상태='$st12' · 버튼 $(NameOf $play) · 질문='$qName' · 헤더 '$headPaused' → 시작 뒤 '$head12' → 끝 '$(NameOf $toggleEl)'"
        Click $play
        $ok = WaitFor { $range.Current.Value -lt 3000 -and (NameOf $play) -eq '일시정지' } 5000
        Check '12) 그 뒤 재생하면 처음부터' ($ok -and (NameOf $status) -notlike '다시 보기 끝*') `
            ('위치 {0:N0} ms · 버튼 {1} · 상태={2}' -f $range.Current.Value, (NameOf $play), (NameOf $status))
    }

    # 13) 목록에서 밀려난 사용자 표시 행 (2026-12-20 여섯째 리뷰 45번) — 결함 event-rows-2 가 목록을 2행으로 줄인다. 새 하드 링크(구역 없음) 옆에 사용자 표시 셋(1 · 2 · 3초)을 써 두고
    #     3.5초까지 재생하면 셋째 행이 들어오며 첫 행이 밀려난다 → 멈춰 1초로 옮기면 그 표시의 행이 다시 보인다
    if ($ExeDir -notlike '*\bin\Debug\*') {
        Note '13) 목록에서 밀려난 사용자 표시 행' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    }
    else {
        Stop-DetectView $proc; $proc = $null
        $v13 = New-TestVideo $Video
        ('{ "marks": [ ' +
            '{ "t": 1.0, "box": [0.10, 0.10, 0.20, 0.20], "role": "subject", "src": "manual", "label": "car" }, ' +
            '{ "t": 2.0, "box": [0.30, 0.10, 0.40, 0.20], "role": "subject", "src": "manual", "label": "car" }, ' +
            '{ "t": 3.0, "box": [0.50, 0.10, 0.60, 0.20], "role": "subject", "src": "manual", "label": "car" } ] }') | Set-Content -Encoding utf8 "$v13.label.json"
        $proc = Start-DetectView $ExeDir -Faults 'event-rows-2'
        $root = $proc.Root
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $v13
        $passed = WaitFor { $range.Current.Value -gt 3500 } 10000
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $list13 = Need $root 'EventList'
        $marks13 = @(Get-LogItems $list13 | Where-Object { $_.Name -like '*✚*' })
        $evicted = $marks13.Count -eq 2 -and @($marks13 | Where-Object { $_.Ms -eq 1000 }).Count -eq 0
        $range.SetValue(1000)
        $back = WaitFor { @(Get-LogItems $list13 | Where-Object { $_.Name -like '*✚*' -and $_.Ms -eq 1000 }).Count -eq 1 } 5000
        Check '13) 목록에서 밀려난 사용자 표시 행 → 표시한 프레임(1초)으로 옮기면 다시 목록에 보임' ($passed -and $evicted -and $back) `
            "3.5초 지남 $passed · 멈춘 때 ✚ 행 [$(($marks13 | ForEach-Object { $_.Name }) -join ' | ')] · 1초로 옮긴 뒤 [$((@(Get-LogItems $list13 | Where-Object { $_.Name -like '*✚*' }) | ForEach-Object { $_.Name }) -join ' | ')]"

        # 14) 목록에서 밀려난 후보를 [검수] → '검수 전 후보 다시 보기'로 다시 본 뒤 목록에서 1 (2026-12-21 일곱째 리뷰 49번) — 같은 결함(목록 2행).
        #     차로 구역이 있는 새 하드 링크 옆에 사용자 표시 둘(8.8 · 9.2초 — 돌발)을 써 두고 9.25초까지 재생하면 후보 행(선언 약 7초)이 밀려난다.
        #     사용자 표시 행을 골라 둔 채 다시 보면 그 후보 행이 다시 목록에 보이고 골라져, 목록에서 누른 1(정상)이 그 후보에 간다
        Stop-DetectView $proc; $proc = $null
        $v14 = New-TestVideo $Video
        $lf14 = "$v14.label.json"
        '{ "version": 1, "nextId": 2, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] } ] }' |
            Set-Content -Encoding utf8 "$v14.roi.json"
        ('{ "marks": [ ' +
            '{ "t": 8.8, "box": [0.10, 0.10, 0.20, 0.20], "role": "subject", "src": "manual", "label": "car" }, ' +
            '{ "t": 9.2, "box": [0.30, 0.10, 0.40, 0.20], "role": "subject", "src": "manual", "label": "car" } ] }') | Set-Content -Encoding utf8 $lf14
        $proc = Start-DetectView $ExeDir -Faults 'event-rows-2'
        $root = $proc.Root
        $play = Need $root 'Btn_PlayPause'
        $status = Need $root 'Txt_Status'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $v14
        $declared14 = WaitFor { $null -ne (ById $root 'Txt_EventIncident') } 15000
        $passed14 = WaitFor { $range.Current.Value -gt 9250 } 10000 20
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        Click (Need $root 'Btn_EventToggle')
        $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
        $list14 = Need $root 'EventList'
        $evicted14 = $null -eq (Find-Row $list14 $candPat)
        $mark14 = Find-Row $list14 '✚'
        $null = $In::SetForegroundWindow($proc.MainWindowHandle); Start-Sleep -Milliseconds 300
        if ($mark14) { $mark14.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select(); $mark14.SetFocus() }
        Click (Need $root 'Btn_Review')
        $menu14 = Invoke-MenuItem 'Mnu_ReviewNext'
        $ended14 = WaitFor { (NameOf $status) -like '다시 보기 끝*' } 20000
        # 목록에서 골라진 행에 키를 누른다(메뉴가 닫히며 포커스가 목록 밖으로 갔다)
        $null = $In::SetForegroundWindow($proc.MainWindowHandle); Start-Sleep -Milliseconds 300
        $sel14 = @($list14.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
        $selName = if ($sel14.Count) { $sel14[0].Current.Name } else { '' }
        if ($sel14.Count) { $sel14[0].SetFocus(); Press-Key 0x31 }
        Start-Sleep -Milliseconds 700
        $doc14 = if (Test-Path -LiteralPath $lf14) { Get-Content -Raw -Encoding utf8 $lf14 | ConvertFrom-Json } else { $null }
        $candNormal = @(Get-Marks $doc14 'candidate' | Where-Object { $_.role -eq 'normal' })
        $manual14 = @(Get-Marks $doc14 'manual')
        Check '14) 밀려난 후보를 [검수] → 검수 전 후보 다시 보기 → 목록에서 1 → 그 후보가 정상 (골라 둔 사용자 표시 행은 그대로 돌발)' `
            ($declared14 -and $passed14 -and $evicted14 -and $null -ne $mark14 -and $menu14 -and $ended14 -and $selName -match $candPat -and $candNormal.Count -eq 1 `
             -and $manual14.Count -eq 2 -and @($manual14 | Where-Object { $_.role -eq 'subject' }).Count -eq 2) `
            "선언 $declared14 · 9.25초 지남 $passed14 · 후보 행 밀려남 $evicted14 · 표시 행 $($null -ne $mark14) · 메뉴 $menu14 · 다시 보기 끝 $ended14 · 골라진 행='$selName' · 정상 후보 검수 $($candNormal.Count) · 사용자 표시 역할 [$(($manual14 | ForEach-Object { $_.role }) -join ', ')]"
    }
}
catch { Check '예외' $false (Format-Error $_) }
finally {
    Stop-DetectView $proc
    Remove-TestVideos
}

Complete-Test

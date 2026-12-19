# 관심 구역(ROI) 편집 UI 테스트 — 왼쪽 패널 '구역' 절 + 영상 위 RoiLayer (2026-11-03, 시안 안 2)
#   파일을 멈춘 채로 영상 위를 마우스로 눌러 구역을 그리고, 점을 끌고, 변 가운데 ○ 를 끌어 점을 넣고, Delete 로 점을 지우고,
#   유형을 바꾸고, 구역을 지운다. 바뀔 때마다 영상 옆 <영상>.roi.json 에 바로 저장되므로 그 파일을 읽어 점 좌표까지 확인한다.
#   마우스는 실제 입력(SetCursorPos + mouse_event)이라 이 테스트 동안 포인터가 움직인다 — 사용자가 PC 를 쓰는 중이면 흔들릴 수 있다.
#   그림 자체(색·모양)는 UIA 로 안 보여서 보지 않는다 — 그리기가 예외 없이 돌고 마우스가 구역에 닿는지만 본다.
#
#   1) 재생 중엔 편집이 막힌다 (추가·목록·지우기 꺼짐, 사유는 툴팁) — 구역 파일 이름은 보인다
#   2) 일시정지 → 추가 → 점 4개 → 첫 점을 눌러 닫기: 목록 'Z1 차로'·개수·파일(점 4개)
#   3) 점 끌기 / 변 가운데 ○ 끌기(점이 5개) / Delete(점이 4개로) — 매번 파일의 좌표로 확인
#   3b) 점을 누른 채(끄는 중) Delete → 움직이고 놓기: 그 점만 지워지고 이웃 점은 제자리 (2026-12-19 — 예전엔 번호가 당겨진 이웃 점이 끌려가 저장됐다)
#   3c) 넓이가 없어지는 편집은 알림 없이 거절 (2026-12-19 넷째 리뷰 35번 — 예전엔 새 구역만 넓이를 봐서 끌기·지우기로 일직선 구역이 저장됐다):
#       점 셋을 차례로 프레임 아래 밖으로 끌면(0~1 로 잘려 아래 끝 한 줄) 마지막 끌기만 놓을 때 되돌려지고 저장 안 됨 ·
#       넷 중 셋이 아래 끝에 놓인 구역에서 나머지 한 점을 Delete 하면 지우지 않음
#   4) 유형 바꾸기 → 파일·목록 이름이 바뀜
#   5) 그리다가 Esc · 재생하면 그리던 것을 버림
#   6) 구역 지우기 → 목록·파일이 비고 파일이 지워짐
#   7) 다시 그려 두고(번호는 Z2 — 지운 번호를 안 씀) 정지 → 패널이 비고 편집이 막힘 → 같은 영상을 다시 열면 구역이 돌아옴
#   7b) 구역 저장 실패(2026-12-13 — 검수와 같은 식): 임시 파일 자리(<영상>.roi.json.tmp)에 폴더를 두면 저장이 실패한다(결함 주입 없이 — 배포본에서도) →
#       개수 칸 '⚠ 저장 안 됨 · V1 · 1개' · 툴팁에 사유 · 상태바 · 파일 그대로 → 막힘을 풀고 [정지]하면 내리기 전에 다시 쓴다
#   7c) 막힌 채 다시 열면 한 번 더 써 보고도 실패 → 묻는 창(시안 안 1 — 구역 줄만 · 저장하지 않고 열기) → [다시 저장]은 막힌 동안 창이 남고 사유 줄이 '(1번)' →
#       [취소]면 그대로(고친 구역은 화면에 · 파일은 옛것) → 다시 열어 [저장하지 않고 열기]면 고친 것을 버리고 파일의 구역으로 열림(저장 못 했다는 문구 없음)
#   8) 깨진 구역 파일: 상태바에 사유, 빈 구역으로 시작, 옛 파일은 .bad 로 남김 — 8b) 형식은 맞는데 뷰의 기준 화면(ref)이 그림이 아닌 파일도 같다
#   9) 막힌 채 그린 구역 → 막힌 채 창을 닫으면 묻는 창(창을 닫으면 · 저장하지 않고 닫기) → 막힘을 풀고 [다시 저장]하면 써지고 창이 닫힌다
#      (테스트 끝의 Stop-DetectView 는 강제 종료라 닫기를 안 탄다)
#
#   pwsh tests\ui\Test-Roi.ps1                              # bin\Debug 빌드
#   pwsh tests\ui\Test-Roi.ps1 -ExeDir publish      # 배포본
param(
    [string]$ExeDir,
    [string]$Video,        # 생략 시 publish\test4.mp4
    [int]$FrameW = 1280,   # 영상 해상도 (화면 위 좌표를 프레임 0~1 좌표로 옮기는 데 쓴다)
    [int]$FrameH = 720
)
. (Join-Path $PSScriptRoot 'Common.ps1')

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

$ExeDir = Resolve-ExeDir $ExeDir
$given = @($Video)
if (-not $Video) { $Video = Join-Path $RepoRoot 'publish\test4.mp4' }
Confirm-TestVideos '관심 구역' $Video $given   # 기본 영상이 없으면 [INFO] 로 건너뛰고 끝낸다 (Common.ps1)
$Video = New-TestVideo $Video   # 임시 폴더의 하드 링크 — 구역 파일·CSV 를 원본 영상 옆이 아니라 거기에 쓰고 지운다 (Common.ps1 New-TestVideo)
$roiFile = "$Video.roi.json"

# ---- 마우스·키보드 도우미 ----
function Move-Mouse([double]$X, [double]$Y) { $null = $In::SetCursorPos([int][Math]::Round($X), [int][Math]::Round($Y)); Start-Sleep -Milliseconds 40 }
function Click-At([double]$X, [double]$Y, [switch]$Right) {
    Move-Mouse $X $Y
    $down, $up = if ($Right) { 0x0008, 0x0010 } else { 0x0002, 0x0004 }
    $In::mouse_event($down, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 30
    $In::mouse_event($up, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 120
}
# 누른 채 여러 걸음으로 옮겼다 놓는다 (한 번에 건너뛰면 MouseMove 가 한 번뿐이다)
function Drag-Mouse([double]$X0, [double]$Y0, [double]$X1, [double]$Y1) {
    Move-Mouse $X0 $Y0
    $In::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    for ($i = 1; $i -le 8; $i++) { Move-Mouse ($X0 + ($X1 - $X0) * $i / 8) ($Y0 + ($Y1 - $Y0) * $i / 8) }
    $In::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 150
}
function Press-Key([byte]$Vk) { $In::keybd_event($Vk, 0, 0, [UIntPtr]::Zero); $In::keybd_event($Vk, 0, 2, [UIntPtr]::Zero); Start-Sleep -Milliseconds 150 }
$VK_DELETE = 0x2E; $VK_ESCAPE = 0x1B

# ---- 구역 상태 읽기 ----
function Get-ZoneNames($List) {
    @($List.FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) | ForEach-Object { $_.Current.Name })
}
function Read-RoiFile {
    if (-not (Test-Path $roiFile)) { return $null }
    try { Get-Content -Raw -Encoding utf8 $roiFile | ConvertFrom-Json } catch { $null }
}
function Select-ComboItem($Combo, [string]$Name) {
    $ec = $Combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $ec.Expand()
    $found = @{}
    if (-not (WaitFor { $found.Item = ByName $Combo $Name; $null -ne $found.Item } 3000)) { $ec.Collapse(); return $false }
    $found.Item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    Start-Sleep -Milliseconds 100
    $ec.Collapse()
    return $true
}
function Get-ComboSelection($Combo) {
    $sel = @($Combo.GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection())
    if ($sel.Count -eq 0) { '' } else { $sel[0].Current.Name }
}
# 영상 칸(RoiLayer 의 UIA 영역) 안에서 프레임이 Uniform 으로 가운데 놓인다 — RoiLayer 와 같은 식으로 프레임 0~1 좌표를 화면 좌표로 옮긴다
function Get-FrameMap($Layer) {
    $r = $Layer.Current.BoundingRectangle
    if ($r.IsEmpty -or $r.Width -le 0) { throw '구역 편집 영역(ZoneLayer)의 화면 영역을 읽지 못함' }
    $s = [Math]::Min($r.Width / $FrameW, $r.Height / $FrameH)
    $w = $FrameW * $s; $h = $FrameH * $s
    @{ Ox = $r.X + ($r.Width - $w) / 2; Oy = $r.Y + ($r.Height - $h) / 2; W = $w; H = $h }
}
function To-Screen($Map, [double]$Nx, [double]$Ny) { , @(($Map.Ox + $Nx * $Map.W), ($Map.Oy + $Ny * $Map.H)) }
function Near($P, [double]$Nx, [double]$Ny, [double]$Tol = 0.012) { [Math]::Abs($P[0] - $Nx) -le $Tol -and [Math]::Abs($P[1] - $Ny) -le $Tol }
# 구역 파일의 점들(0~1)로 넓이 — RoiGeometry.Area 와 같은 신발끈 공식. 앱이 새 구역을 닫는 문턱은 1e-4(RoiLayer.MinArea)
function Get-PolyArea($Pts) {
    $a = 0.0
    for ($i = 0; $i -lt $Pts.Count; $i++) {
        $p = $Pts[$i]; $q = $Pts[($i + 1) % $Pts.Count]
        $a += [double]$p[0] * [double]$q[1] - [double]$q[0] * [double]$p[1]
    }
    [Math]::Abs($a) / 2
}
function Format-Points($Pts) { ($Pts | ForEach-Object { $_ -join ',' }) -join ' / ' }
function At-Bottom($P) { [Math]::Abs([double]$P[1] - 1.0) -le 0.001 }   # 프레임 밖으로 끌어 아래 끝(y=1)으로 잘린 점

$proc = $null
try {
    $proc = Start-DetectView $ExeDir
    $root = $proc.Root

    $play    = ById $root 'Btn_PlayPause'
    $stop    = ById $root 'Btn_Stop'
    $status  = ById $root 'Txt_Status'
    $layer   = ById $root 'ZoneLayer'
    $add     = ById $root 'Btn_ZoneAdd'
    $del     = ById $root 'Btn_ZoneDelete'
    $list    = ById $root 'ZoneList'
    $kind    = ById $root 'ZoneKindSelector'
    $zcount  = ById $root 'Txt_ZoneCount'
    $got = @{}

    # 시작 — 소스가 없으면 편집할 수 없고 사유는 툴팁에
    Check '소스 없음: 구역 편집이 막힘' (-not $add.Current.IsEnabled -and -not $list.Current.IsEnabled -and -not $kind.Current.IsEnabled -and $add.Current.HelpText -like '*파일을 열면*') "추가 툴팁='$($add.Current.HelpText)'"

    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '파일:*' -and (NameOf $play) -eq '일시정지' } 10000
    Check '파일 재생 시작' $ok "상태='$(NameOf $status)'"

    # 1) 재생 중엔 편집이 막힌다
    Check '재생 중: 추가·목록·유형이 꺼지고 사유는 툴팁에' (-not $add.Current.IsEnabled -and -not $list.Current.IsEnabled -and -not $kind.Current.IsEnabled -and $add.Current.HelpText -like '*일시정지*') "추가 툴팁='$($add.Current.HelpText)'"
    $null = WaitFor { (NameOf $zcount) -like 'V*' } 5000   # 첫 화면을 알아보는 데 잠깐 걸린다 ('뷰 확인 중' → 'V1 · 0개')
    Check '구역 개수가 보이고 툴팁에 구역 파일 경로' ($zcount.Current.HelpText -eq "구역 파일: $roiFile" -and (NameOf $zcount) -eq 'V1 · 0개') "툴팁='$($zcount.Current.HelpText)' 개수='$(NameOf $zcount)'"

    # 2) 일시정지 → 구역 그리기
    Click $play
    $ok = WaitFor { (NameOf $play) -eq '재생' -and $add.Current.IsEnabled } 3000
    Check '일시정지: 추가가 켜짐 (목록·지우기·유형은 구역을 고를 때까지 꺼짐)' ($ok -and $list.Current.IsEnabled -and -not $del.Current.IsEnabled -and -not $kind.Current.IsEnabled) "추가=$($add.Current.IsEnabled) 목록=$($list.Current.IsEnabled)"

    $null = $In::SetForegroundWindow($proc.MainWindowHandle)
    Start-Sleep -Milliseconds 400
    $fg = $In::GetForegroundWindow()
    Check '앱 창이 맨 앞 (마우스 입력이 앱으로 간다)' ($fg -eq $proc.MainWindowHandle) "앞 창=$fg 앱=$($proc.MainWindowHandle)"
    $map = Get-FrameMap $layer
    Note '영상 사각형(화면)' ("{0:N0},{1:N0} {2:N0}x{3:N0}" -f $map.Ox, $map.Oy, $map.W, $map.H)

    $quad = @(@(0.30, 0.80), @(0.60, 0.80), @(0.55, 0.40), @(0.35, 0.40))
    Click $add
    Start-Sleep -Milliseconds 200
    foreach ($q in $quad) { $s = To-Screen $map $q[0] $q[1]; Click-At $s[0] $s[1] }
    $s = To-Screen $map $quad[0][0] $quad[0][1]
    Click-At $s[0] $s[1]   # 첫 점을 눌러 닫기
    $ok = WaitFor { (Get-ZoneNames $list) -contains 'Z1 차로' } 3000
    Check '점 4개 + 첫 점 클릭 → 목록에 Z1 차로' $ok "목록=[$((Get-ZoneNames $list) -join ', ')] 개수='$(NameOf $zcount)'"
    Check '새 구역이 선택됨: 지우기·유형이 켜지고 유형 콤보가 차로' ($del.Current.IsEnabled -and $kind.Current.IsEnabled -and (Get-ComboSelection $kind) -eq '차로' -and (NameOf $zcount) -eq 'V1 · 1개') "유형='$(Get-ComboSelection $kind)' 개수='$(NameOf $zcount)'"

    $ok = WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones).Count -eq 1 } 3000
    $j = Read-RoiFile
    $pts = if ($j) { @($j.zones[0].points) } else { @() }
    $okPts = $pts.Count -eq 4
    for ($i = 0; $okPts -and $i -lt 4; $i++) { $okPts = Near $pts[$i] $quad[$i][0] $quad[$i][1] }
    Check '구역 파일에 바로 저장: lane · 점 4개가 찍은 자리' ($ok -and $j.zones[0].kind -eq 'lane' -and $okPts) "kind=$($j.zones[0].kind) 점=$($pts.Count) nextId=$($j.nextId)"

    # 3) 점 끌기 → 변 가운데 ○ 끌기(점 추가) → Delete(점 지우기)
    $a = To-Screen $map 0.30 0.80; $b = To-Screen $map 0.25 0.85
    Drag-Mouse $a[0] $a[1] $b[0] $b[1]
    $ok = WaitFor { $j = Read-RoiFile; $null -ne $j -and (Near @($j.zones[0].points)[0] 0.25 0.85) } 3000
    Check '점 끌기: 첫 점이 끈 자리로 (저장됨)' $ok "첫 점=$((Read-RoiFile).zones[0].points[0] -join ',')"

    $m = To-Screen $map ((0.25 + 0.60) / 2) ((0.85 + 0.80) / 2)   # 변 0(점 0 → 점 1)의 가운데 ○
    $t = To-Screen $map 0.43 0.95
    Drag-Mouse $m[0] $m[1] $t[0] $t[1]
    $ok = WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones[0].points).Count -eq 5 } 3000
    $j = Read-RoiFile
    Check '변 가운데 ○ 끌기: 점이 하나 늘고(5개) 새 점이 끈 자리' ($ok -and (Near @($j.zones[0].points)[1] 0.43 0.95)) "점=$(@($j.zones[0].points).Count) 새 점=$(@($j.zones[0].points)[1] -join ',')"

    Press-Key $VK_DELETE   # 방금 끈 점이 선택돼 있다
    $ok = WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones[0].points).Count -eq 4 } 3000
    Check 'Delete: 고른 점이 지워져 다시 4개' $ok "점=$(@((Read-RoiFile).zones[0].points).Count)"

    Press-Key $VK_DELETE   # 고른 점이 없으니 아무 일도 없어야 한다 (구역을 지우지 않는다)
    Start-Sleep -Milliseconds 300
    Check '점을 안 고르고 Delete: 구역·점이 그대로' ((Get-ZoneNames $list) -contains 'Z1 차로' -and @((Read-RoiFile).zones[0].points).Count -eq 4) "목록=[$((Get-ZoneNames $list) -join ', ')]"

    # 3b) 점을 끄는 중에 Delete (2026-12-19 리뷰): 지금 점은 (0.25,0.85) (0.60,0.80) (0.55,0.40) (0.35,0.40). 셋째 점을 누른 채 Delete → 움직이고 놓는다.
    #     끌기를 끝내고 그 점을 지워야 한다 — 고치기 전엔 점을 지운 뒤에도 끄는 번호(2)가 남아, 번호가 당겨진 넷째 점 (0.35,0.40) 이 마우스를 따라 끌려가 저장됐다
    $hold = To-Screen $map 0.55 0.40; $to = To-Screen $map 0.70 0.25
    Move-Mouse $hold[0] $hold[1]
    $In::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 120   # 누른 채 (Drag-Mouse 의 앞 절반)
    Press-Key $VK_DELETE
    for ($i = 1; $i -le 8; $i++) { Move-Mouse ($hold[0] + ($to[0] - $hold[0]) * $i / 8) ($hold[1] + ($to[1] - $hold[1]) * $i / 8) }
    $In::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Milliseconds 600   # 놓은 뒤의 저장까지 기다린다 — 고치기 전엔 놓을 때의 저장이 끌려간 이웃 점을 썼다 (Delete 때의 저장은 아직 맞다)
    $null = WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones[0].points).Count -eq 3 } 3000
    $pts = @((Read-RoiFile).zones[0].points)
    $okPts = $pts.Count -eq 3 -and (Near $pts[0] 0.25 0.85) -and (Near $pts[1] 0.60 0.80) -and (Near $pts[2] 0.35 0.40)
    Check '점을 끄는 중 Delete: 그 점만 지워지고(3개) 이웃 점은 끌려가지 않음 — 나머지 셋이 제자리' $okPts "점=[$(($pts | ForEach-Object { $_ -join ',' }) -join ' / ')]"

    # 3c) 넓이가 없어지는 편집은 알림 없이 거절한다 (2026-12-19 넷째 리뷰 35번 · 사용자 결정 — 새 구역을 닫을 때와 같은 문턱 1e-4, 새 문구·화면 변화 없음).
    #     예전엔 새 구역만 넓이를 봐서 점 끌기·점 지우기로 일직선(넓이 0) 구역이 저장됐다 — 선만 보이고 아무것도 잡지 않는다(RoiGeometry.Contains 가 늘 거짓).
    #     점은 3b 가 남긴 파일에서 읽는다(지금 (0.25,0.85) (0.60,0.80) (0.35,0.40)). 프레임 아래 밖(y 1.1)으로 끈 점은 0~1 로 잘려 아래 끝(y=1)에 놓인다.
    #     아래 끝의 점·○ 를 누를 땐 4px 위(영상 안쪽)를 누른다 — 아래 끝은 영상 칸 마지막 줄 바로 밖일 수 있고, 4px 는 집는 반경(점 9 · ○ 8 DIP) 안이다
    $edgeIn = 1.0 - 4 / $map.H
    $zcount3c = NameOf $zcount
    $pts0 = @((Read-RoiFile).zones[0].points)
    # (가) 끌기: 앞 두 점은 아래 끝으로 저장되고(아직 넓이가 있다), 셋째 점까지 끌면 세 점이 한 줄 — 놓을 때 누르기 전 자리로 되돌리고 저장하지 않는다
    $dragOk = $false; $dragNote = ''
    if ($pts0.Count -ne 3) { $dragNote = "3b 뒤 점이 3개가 아님: [$(Format-Points $pts0)]" }
    else {
        $firstTwo = $true
        foreach ($k in 0, 1) {
            $a = To-Screen $map $pts0[$k][0] $pts0[$k][1]; $b = To-Screen $map $pts0[$k][0] 1.1
            Drag-Mouse $a[0] $a[1] $b[0] $b[1]
            $firstTwo = $firstTwo -and (WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones[0].points).Count -eq 3 -and (At-Bottom (@($j.zones[0].points)[$k])) } 3000)
        }
        $a = To-Screen $map $pts0[2][0] $pts0[2][1]; $b = To-Screen $map $pts0[2][0] 1.1
        Drag-Mouse $a[0] $a[1] $b[0] $b[1]
        Start-Sleep -Milliseconds 600   # 놓을 때의 저장(있다면)까지 기다린다 — 고치기 전엔 일직선이 된 구역이 저장됐다
        $pts1 = @((Read-RoiFile).zones[0].points)
        $area1 = Get-PolyArea $pts1
        $dragOk = $firstTwo -and $pts1.Count -eq 3 -and (At-Bottom $pts1[0]) -and (At-Bottom $pts1[1]) -and (Near $pts1[2] $pts0[2][0] $pts0[2][1]) -and $area1 -ge 1e-4
        $dragNote = "앞 두 점 저장 $firstTwo · 점=[$(Format-Points $pts1)] 넓이 $($area1.ToString('0.######')) · 개수 칸 '$(NameOf $zcount)'(전 '$zcount3c')"
    }
    Check '점을 끌어 넓이가 없어지면(세 점이 아래 끝 한 줄): 놓을 때 되돌리고 저장 안 함 — 앞 두 끌기는 저장' $dragOk $dragNote

    # (나) 지우기: 넷 중 셋이 아래 끝(한 줄)인 구역에서 나머지 한 점을 Delete 하면 남을 셋이 한 줄이라 지우지 않는다.
    #      아래 끝의 두 점 사이 변(변 0)의 가운데 ○ 를 아래 밖으로 끌어 아래 끝에 점을 하나 넣고(넣은 점은 순번 1 — 위의 점은 넷째로 밀린다), 위의 점을 눌러 고른 뒤 Delete.
    #      앞 끌기가 일직선으로 저장됐으면(고치기 전 빌드) 셋째 점을 먼저 원래 자리로 끌어 올린다 — 지우기를 끌기와 따로 보려고
    $delOk = $false; $delNote = ''
    $pts2 = @((Read-RoiFile).zones[0].points)
    if ($pts0.Count -ne 3 -or $pts2.Count -ne 3) { $delNote = "점이 3개가 아님: [$(Format-Points $pts2)]" }
    else {
        if (At-Bottom $pts2[2]) {
            $a = To-Screen $map $pts2[2][0] $edgeIn; $b = To-Screen $map $pts0[2][0] $pts0[2][1]
            Drag-Mouse $a[0] $a[1] $b[0] $b[1]
            $null = WaitFor { $j = Read-RoiFile; $null -ne $j -and -not (At-Bottom (@($j.zones[0].points)[2])) } 3000
            $pts2 = @((Read-RoiFile).zones[0].points)
        }
        $mx = ([double]$pts2[0][0] + [double]$pts2[1][0]) / 2
        $a = To-Screen $map $mx $edgeIn; $b = To-Screen $map $mx 1.1
        Drag-Mouse $a[0] $a[1] $b[0] $b[1]
        $four = WaitFor { $j = Read-RoiFile; $null -ne $j -and @($j.zones[0].points).Count -eq 4 } 3000
        $pts3 = @((Read-RoiFile).zones[0].points)
        $lineOk = $four -and $pts3.Count -eq 4 -and (At-Bottom $pts3[0]) -and (At-Bottom $pts3[1]) -and (At-Bottom $pts3[2]) -and -not (At-Bottom $pts3[3])
        if ($pts3.Count -eq 4) {
            $s = To-Screen $map $pts3[3][0] $pts3[3][1]
            Click-At $s[0] $s[1]   # 위의 점을 고른다 (누르고 놓기)
            Press-Key $VK_DELETE
            Start-Sleep -Milliseconds 600   # 지웠다면 저장까지 기다린다 — 고치기 전엔 한 줄로 남은 세 점이 저장됐다
        }
        $pts4 = @((Read-RoiFile).zones[0].points)
        $delOk = $lineOk -and $pts4.Count -eq 4 -and (Get-PolyArea $pts4) -ge 1e-4 -and (Get-ZoneNames $list) -contains 'Z1 차로'
        $delNote = "넣은 뒤 점=[$(Format-Points $pts3)](셋이 아래 끝 $lineOk) → Delete 뒤 점=[$(Format-Points $pts4)] · 개수 칸 '$(NameOf $zcount)'"
    }
    Check '넷 중 셋이 아래 끝 한 줄인 구역에서 나머지 점 Delete: 남을 셋이 한 줄이라 지우지 않음 (점 4개 그대로)' $delOk $delNote

    # 4) 유형 바꾸기
    $ok = Select-ComboItem $kind '갓길'
    $ok2 = WaitFor { $j = Read-RoiFile; $null -ne $j -and $j.zones[0].kind -eq 'shoulder' -and (Get-ZoneNames $list) -contains 'Z1 갓길' } 3000
    Check '유형을 갓길로: 파일 kind·목록 이름이 바뀜' ($ok -and $ok2) "kind=$((Read-RoiFile).zones[0].kind) 목록=[$((Get-ZoneNames $list) -join ', ')] 콤보='$(Get-ComboSelection $kind)'"

    # 5) 그리다가 Esc · 재생
    Click $add
    $s = To-Screen $map 0.10 0.20; Click-At $s[0] $s[1]
    $s = To-Screen $map 0.20 0.20; Click-At $s[0] $s[1]
    Press-Key $VK_ESCAPE
    Start-Sleep -Milliseconds 300
    Check '그리다가 Esc: 새 구역이 안 생김 (목록·파일 그대로)' ((Get-ZoneNames $list).Count -eq 1 -and @((Read-RoiFile).zones).Count -eq 1 -and $add.Current.IsEnabled) "목록=[$((Get-ZoneNames $list) -join ', ')]"

    Click $add
    $s = To-Screen $map 0.10 0.20; Click-At $s[0] $s[1]
    Click $play
    $ok = WaitFor { (NameOf $play) -eq '일시정지' -and -not $add.Current.IsEnabled } 3000
    Check '그리는 중 재생: 편집이 막히고 그리던 점은 버려짐' ($ok -and (Get-ZoneNames $list).Count -eq 1 -and @((Read-RoiFile).zones).Count -eq 1) "추가=$($add.Current.IsEnabled) 목록 $((Get-ZoneNames $list).Count)개"
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' -and $add.Current.IsEnabled } 3000

    # 6) 구역 지우기 → 목록·파일이 빔 (파일은 지워진다)
    $null = ($list.FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, 'Z1 갓길')))).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $ok = WaitFor { $del.Current.IsEnabled } 2000
    Click $del
    $ok2 = WaitFor { (Get-ZoneNames $list).Count -eq 0 -and (NameOf $zcount) -eq 'V1 · 0개' -and -not (Test-Path $roiFile) } 3000
    Check '지우기: 목록이 비고 개수 0개, 구역 파일이 지워짐' ($ok -and $ok2) "목록 $((Get-ZoneNames $list).Count)개 개수='$(NameOf $zcount)' 파일=$(Test-Path $roiFile)"

    # 7) 다시 그려 두고 정지 → 패널이 빔 → 같은 영상을 다시 열면 구역이 돌아온다
    $tri = @(@(0.20, 0.70), @(0.50, 0.70), @(0.35, 0.30))
    Click $add
    Start-Sleep -Milliseconds 200
    foreach ($q in $tri) { $s = To-Screen $map $q[0] $q[1]; Click-At $s[0] $s[1] }
    Press-Key 0x0D   # Enter 로 닫기
    # 번호는 지운 Z1 을 다시 쓰지 않고(Z2), 유형은 마지막으로 쓴 갓길을 기억한다 ([추가] 가 만드는 구역의 유형)
    $ok = WaitFor { (Get-ZoneNames $list) -contains 'Z2 갓길' -and (Test-Path $roiFile) } 3000
    $j = Read-RoiFile
    Check 'Enter 로 닫기: 점 3개 구역이 생기고 저장됨 — 번호는 지운 Z1 을 다시 쓰지 않고(Z2) 유형은 마지막에 쓴 갓길' ($ok -and @($j.zones[0].points).Count -eq 3 -and $j.zones[0].id -eq 2 -and $j.nextId -eq 3 -and $j.zones[0].kind -eq 'shoulder') "목록=[$((Get-ZoneNames $list) -join ', ')] nextId=$($j.nextId)"

    Click $stop
    $ok = WaitFor { (NameOf $status) -eq '정지됨' } 5000
    Check '정지: 구역 목록·개수·파일 경로가 비고 편집이 막힘' ($ok -and (Get-ZoneNames $list).Count -eq 0 -and (NameOf $zcount) -eq '' -and $zcount.Current.HelpText -eq '' -and -not $add.Current.IsEnabled -and $add.Current.HelpText -like '*파일을 열면*') "목록 $((Get-ZoneNames $list).Count)개 개수='$(NameOf $zcount)' 툴팁='$($zcount.Current.HelpText)'"
    Check '정지해도 구역 파일은 영상 옆에 남음' (Test-Path $roiFile) ''

    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '파일:*' } 10000
    $ok2 = WaitFor { (Get-ZoneNames $list) -contains 'Z2 갓길' -and (NameOf $zcount) -eq 'V1 · 1개' } 3000
    Check '같은 영상을 다시 열면 구역이 돌아옴' ($ok -and $ok2) "목록=[$((Get-ZoneNames $list) -join ', ')] 개수='$(NameOf $zcount)'"

    # 7b) 구역 저장 실패 (2026-12-13 — 검수와 같은 식): 임시 파일 자리에 폴더를 두면 저장이 실패한다(UnauthorizedAccess).
    #     고친 구역은 화면에만 남는다는 것을 개수 칸에 남기고 구역을 다시 고칠 때 · 영상을 내리기 전 · 창을 닫기 전에 다시 쓴다
    $block = "$roiFile.tmp"
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' -and $add.Current.IsEnabled } 3000
    $null = ($list.FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, 'Z2 갓길')))).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $null = WaitFor { $kind.Current.IsEnabled } 2000
    $null = New-Item -ItemType Directory -Path $block -Force
    $ok = Select-ComboItem $kind '차로'
    $ok2 = WaitFor { (Get-ZoneNames $list) -contains 'Z2 차로' -and (NameOf $zcount) -eq '⚠ 저장 안 됨 · V1 · 1개' } 3000
    Check '구역 저장 실패: 목록은 Z2 차로 · 개수 칸 ⚠ 저장 안 됨 · 툴팁에 사유 · 상태바 · 파일은 갓길 그대로' `
        ($ok -and $ok2 -and $zcount.Current.HelpText -like '*구역을 저장하지 못했습니다*' -and (NameOf $status) -like '구역 저장 실패*' -and (Read-RoiFile).zones[0].kind -eq 'shoulder') `
        "목록=[$((Get-ZoneNames $list) -join ', ')] 개수='$(NameOf $zcount)' 툴팁='$($zcount.Current.HelpText)' 상태='$(NameOf $status)' kind=$((Read-RoiFile).zones[0].kind)"
    Remove-Item $block -Force
    Click $stop
    $ok = WaitFor { (NameOf $status) -eq '정지됨' } 5000
    Check '막힘을 풀고 [정지]: 내리기 전에 다시 써져 파일이 차로' ($ok -and (Read-RoiFile).zones[0].kind -eq 'lane') "상태='$(NameOf $status)' kind=$((Read-RoiFile).zones[0].kind)"

    # 7c) 막힌 채 영상을 바꾸면 한 번 더 써 보고도 실패하니 묻는다 (2026-12-13 시안 '저장하지 못한 채 닫기 · 영상 바꾸기' 안 1 — 예전엔 고친 구역을 잃고 다음 상태 문구에만 남았다)
    Open-VideoFile $root $Video
    $null = WaitFor { (Get-ZoneNames $list) -contains 'Z2 차로' } 10000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' -and $add.Current.IsEnabled } 3000
    $null = ($list.FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, 'Z2 차로')))).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
    $null = WaitFor { $kind.Current.IsEnabled } 2000
    $null = New-Item -ItemType Directory -Path $block -Force
    $ok = Select-ComboItem $kind '갓길'
    $ok2 = WaitFor { (NameOf $zcount) -like '⚠ 저장 안 됨*' } 3000
    Open-VideoFile $root $Video
    $dlg = Wait-UnsavedDialog $root
    $body = if ($dlg) { NameOf (Need $dlg 'Txt_UnsavedBody') } else { '' }
    $zrow = if ($dlg) { ById $dlg 'Txt_UnsavedZones' }
    $rrow = if ($dlg) { ById $dlg 'Txt_UnsavedReview' }
    $reason = if ($dlg) { NameOf (Need $dlg 'Txt_UnsavedReason') } else { '' }
    $discardName = if ($dlg) { NameOf (Need $dlg 'Btn_UnsavedDiscard') } else { '' }
    Check '막힌 채 다시 열기: 묻는 창 (영상 이름 · 구역 줄만 · 사유 · 저장하지 않고 열기)' `
        ($ok -and $ok2 -and $null -ne $dlg -and $body -like 'test4.mp4 옆에 쓰지 못했습니다*다른 영상을 열면*' -and $null -ne $zrow -and (NameOf $zrow) -eq '화면의 구역 1개' -and
         $null -eq $rrow -and $reason -like '사유: *방금 한 번 더 써 봤지만 실패했습니다*' -and $discardName -eq '저장하지 않고 열기') `
        "콤보 $ok · 막힌 동안 실패 $ok2 · 창 $($null -ne $dlg) · 본문='$body' · 구역 줄='$(if ($zrow) { NameOf $zrow })' · 검수 줄 $($null -ne $rrow) · 사유='$reason' · 버튼='$discardName'"
    if ($dlg) {
        Click (Need $dlg 'Btn_UnsavedRetry')
        $ok = WaitFor { (NameOf (ById $dlg 'Txt_UnsavedReason')).Contains('[다시 저장]도 실패했습니다 (1번)') } 3000   # -like 는 [ ] 를 글자 묶음으로 읽는다
        Check '묻는 창의 [다시 저장]: 막힌 동안엔 창이 남고 사유 줄이 (1번)으로' ($ok -and $null -ne (Find-UnsavedDialog $root)) "사유='$(NameOf (ById $dlg 'Txt_UnsavedReason'))'"
        Click (Need $dlg 'Btn_UnsavedCancel')
        $gone = WaitFor { $null -eq (Find-UnsavedDialog $root) } 3000
        $ok3 = WaitFor { (Get-ZoneNames $list) -contains 'Z2 갓길' -and (NameOf $zcount) -eq '⚠ 저장 안 됨 · V1 · 1개' } 3000
        Check '[취소]: 창이 닫히고 그대로 (목록 Z2 갓길 · 개수 칸 ⚠ · 파일은 차로)' ($gone -and $ok3 -and (Read-RoiFile).zones[0].kind -eq 'lane') `
            "창 닫힘 $gone · 목록=[$((Get-ZoneNames $list) -join ', ')] 개수='$(NameOf $zcount)' kind=$((Read-RoiFile).zones[0].kind)"

        Open-VideoFile $root $Video
        $dlg = Wait-UnsavedDialog $root
        if ($dlg) { Click (Need $dlg 'Btn_UnsavedDiscard') }
        $ok = WaitFor { (NameOf $status) -like '파일:*' } 10000
        $ok4 = WaitFor { (Get-ZoneNames $list) -contains 'Z2 차로' -and (NameOf $zcount) -eq 'V1 · 1개' } 5000
        Check '[저장하지 않고 열기]: 고친 것을 버리고 열림 (파일의 구역 Z2 차로 · 저장 못 했다는 문구 없음 · 파일은 차로)' `
            ($null -ne $dlg -and $ok -and $ok4 -and (NameOf $status) -notlike '*저장하지 못한 채*' -and (Read-RoiFile).zones[0].kind -eq 'lane') `
            "창 $($null -ne $dlg) · 상태='$(NameOf $status)' · 목록=[$((Get-ZoneNames $list) -join ', ')] 개수='$(NameOf $zcount)' kind=$((Read-RoiFile).zones[0].kind)"
    }
    Remove-Item $block -Force

    # 8) 깨진 구역 파일
    Click $stop
    $null = WaitFor { (NameOf $status) -eq '정지됨' } 5000
    [IO.File]::WriteAllText($roiFile, '{ 깨진 구역 파일')
    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '구역 파일을 읽지 못했습니다*' } 10000
    $null = WaitFor { (NameOf $zcount) -eq 'V1 · 0개' } 5000
    Check '깨진 구역 파일: 상태바에 사유, 빈 구역으로 시작' ($ok -and (Get-ZoneNames $list).Count -eq 0 -and (NameOf $zcount) -eq 'V1 · 0개') "상태='$(NameOf $status)' 목록 $((Get-ZoneNames $list).Count)개"
    Check '옛 파일은 .bad 로 복사해 둠' ((Test-Path "$roiFile.bad") -and (Get-Content -Raw -Encoding utf8 "$roiFile.bad").Contains('깨진')) ''

    # 8b) 형식은 맞는데 뷰의 기준 화면(ref)이 그림이 아닌 파일 (2026-11-25) — 예전엔 그대로 읽어 그 뷰가 영영 안 맞았다(구역이 주인 없이 남음). 깨진 파일과 같이 다룬다
    Click $stop
    $null = WaitFor { (NameOf $status) -eq '정지됨' } 5000
    Remove-Item "$roiFile.bad" -ErrorAction SilentlyContinue
    [IO.File]::WriteAllText($roiFile, '{ "version": 2, "nextId": 2, "nextView": 2, "views": [ { "id": 1, "ref": "QUJDREVGR0g=" } ], "zones": [ { "id": 1, "view": 1, "kind": "lane", "points": [[0.3, 0.45], [0.55, 0.45], [0.55, 0.62], [0.3, 0.62]] } ] }')
    Open-VideoFile $root $Video
    $ok = WaitFor { (NameOf $status) -like '구역 파일을 읽지 못했습니다*기준 화면*' } 10000
    $null = WaitFor { (NameOf $zcount) -eq 'V1 · 0개' } 5000
    Check '기준 화면이 그림이 아닌 구역 파일: 상태바에 사유, 빈 구역으로 시작, .bad 로 남김' ($ok -and (Get-ZoneNames $list).Count -eq 0 -and (NameOf $zcount) -eq 'V1 · 0개' -and (Test-Path "$roiFile.bad")) "상태='$(NameOf $status)' 목록 $((Get-ZoneNames $list).Count)개 · .bad $(Test-Path "$roiFile.bad")"

    # 9) 막힌 채 창을 닫으면 묻는다 — 막힘을 풀고 [다시 저장]하면 써지고 창이 닫힌다 (2026-12-13) — Stop-DetectView 는 강제 종료라 닫기를 안 탄다
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' -and $add.Current.IsEnabled } 3000
    $null = New-Item -ItemType Directory -Path $block -Force
    $map = Get-FrameMap $layer   # 다시 연 뒤라 영상 칸 자리를 다시 잰다
    Click $add
    Start-Sleep -Milliseconds 200
    foreach ($q in $tri) { $s = To-Screen $map $q[0] $q[1]; Click-At $s[0] $s[1] }
    Press-Key 0x0D
    $ok = WaitFor { (Get-ZoneNames $list).Count -eq 1 -and (NameOf $zcount) -eq '⚠ 저장 안 됨 · V1 · 1개' } 3000
    $badRef = @((Read-RoiFile).views).Count -eq 1   # 파일은 아직 8b 의 것 (막혀서 못 썼다)
    $null = $proc.CloseMainWindow()
    $dlg = Wait-UnsavedDialog $root
    $body = if ($dlg) { NameOf (Need $dlg 'Txt_UnsavedBody') } else { '' }
    $discardName = if ($dlg) { NameOf (Need $dlg 'Btn_UnsavedDiscard') } else { '' }
    Check '막힌 채 창 닫기: 묻는 창 (창을 닫으면 · 저장하지 않고 닫기) · 앱은 아직 떠 있음' ($ok -and $badRef -and $null -ne $dlg -and $body -like '*창을 닫으면*' -and $discardName -eq '저장하지 않고 닫기' -and -not $proc.HasExited) `
        "막힌 동안 실패 $ok · 막힌 동안 파일 그대로 $badRef · 창 $($null -ne $dlg) · 본문='$body' · 버튼='$discardName' · 끝남 $($proc.HasExited)"
    Remove-Item $block -Force
    if ($dlg) { Click (Need $dlg 'Btn_UnsavedRetry') }
    $exited = $proc.WaitForExit(20000)
    $j = Read-RoiFile
    Check '막힘을 풀고 [다시 저장]: 써지고 창이 닫힘 (점 3개 구역)' ($null -ne $dlg -and $exited -and @($j.zones).Count -eq 1 -and @($j.zones[0].points).Count -eq 3) `
        "닫힘 $exited · 구역 $(@($j.zones).Count)개 · 점 $(if ($j) { @($j.zones[0].points).Count })"
}
catch { Check '예외' $false (Format-Error $_) }
finally {
    Stop-DetectView $proc
    Remove-TestVideos
}

Complete-Test

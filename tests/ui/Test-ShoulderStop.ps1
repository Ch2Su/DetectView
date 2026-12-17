# 갓길 정차 UI 테스트 — 갓길 구역에 멈춘 차량도 정지로 5초 이어지면 한 단계 낮은 유고 후보 (2026-12-12, IncidentRules.cs · MainWindow.Events.cs · BoxLayer.cs)
#   test4.mp4 옆에 구역 파일을 써 두고 연다 — 차로 Z1(Test-Incident 와 같은 사각형)과 그 안에 따로 그린 갓길 Z2. 0~10.5초에 멈춘 덤프트럭의 발 위치는 둘 다에 들지만
#   발을 품은 차로·갓길 구역 가운데 가장 작은 것(Z2 갓길)이 이긴다 → '갓길 정차 (낮음)'. 시안 '갓길 정차 알림' 안 2(사용자 선택): 빨강 = 차로, 호박 = 갓길.
#   재생하면서 0.03초 간격으로 위치·헤더의 두 표시(Txt_EventIncident 빨강 · Txt_EventShoulder 호박 — 없으면 UIA 에서 사라짐)·박스 번호(검출 수 칸 UIA ItemType 의 '정지 갓길')를 기록한다.
#
#   1) 선언 전(0.5~4.8초): 두 표시·박스 표시 없음
#   2) 선언 뒤(7~10.3초): 헤더에 '갓길 정차 1' 만('⚠ 유고 후보' 는 없음), 그 차의 박스 번호에 '갓길'(차로 후보의 '유고' 가 아님)
#   3) 로그: '⚠ TRUCK #14 Z2 갓길 갓길 정차 (낮음)' 행 (5~9초 사이), 카메라가 돈 뒤 그 차의 '관찰 끊김 (화면 전환) — 확인 필요' 행도 Z2 갓길
#   4) 카메라가 돈 뒤(11.7~16초): 두 표시·박스 표시가 사라짐
#   5) CSV: incident 행이 Z2 · shoulder (event 이름은 차로 후보와 같은 incident — 구역 유형 열로 가른다)
#   색(호박 행 바탕·막대·박스)은 UIA 로 읽을 수 없다 — -Shot 을 주면 선언 뒤 멈춘 화면(로그 펼침)을 PNG 로 남긴다
#
#   pwsh tests\ui\Test-ShoulderStop.ps1                         # bin\Debug 빌드
#   pwsh tests\ui\Test-ShoulderStop.ps1 -ExeDir publish         # 배포본
#   pwsh tests\ui\Test-ShoulderStop.ps1 -Shot C:\temp\shoulder.png
param(
    [string]$ExeDir,
    [string]$Video,   # 생략 시 publish\test4.mp4
    [string]$Shot     # 주면 선언 뒤 멈춘 창을 이 PNG 로
)
. (Join-Path $PSScriptRoot 'Common.ps1')

$ExeDir = Resolve-ExeDir $ExeDir
$given = @($Video)
if (-not $Video) { $Video = Join-Path $RepoRoot 'publish\test4.mp4' }
Confirm-TestVideos '갓길 정차' $Video $given   # 기본 영상이 없으면 [INFO] 로 건너뛰고 끝낸다 (Common.ps1)
$Video = New-TestVideo $Video   # 임시 폴더의 하드 링크 — 구역 파일·CSV 를 원본 영상 옆이 아니라 거기에 쓰고 지운다 (Common.ps1 New-TestVideo)
$roiFile = "$Video.roi.json"
$csvFile = "$Video.events.csv"

# Z1 차로는 Test-Incident 와 같다. Z2 갓길은 그 안 — 트럭 발 위치(약 0.42, 0.52)를 넉넉히 품고 Z1 보다 작다
'{ "version": 1, "nextId": 3, "zones": [ { "id": 1, "kind": "lane", "points": [[0.30, 0.45], [0.55, 0.45], [0.55, 0.62], [0.30, 0.62]] }, { "id": 2, "kind": "shoulder", "points": [[0.34, 0.46], [0.50, 0.46], [0.50, 0.60], [0.34, 0.60]] } ] }' |
    Set-Content -Encoding utf8 $roiFile

$SH = '갓길 정차 1'

function Read-Indicator($Root, [string]$Id) {
    $el = ById $Root $Id
    if ($el) { try { $el.Current.Name } catch { $null } } else { '' }
}
function Sample-Playback($Root, $Count, [double]$ToMs, [int]$TimeoutMs) {
    $samples = [System.Collections.Generic.List[object]]::new()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $inc1 = Read-Indicator $Root 'Txt_EventIncident'; $sh1 = Read-Indicator $Root 'Txt_EventShoulder'
        $pos = $range.Current.Value
        $marks = Get-TrackMarks $Count
        $inc2 = Read-Indicator $Root 'Txt_EventIncident'; $sh2 = Read-Indicator $Root 'Txt_EventShoulder'
        if ($null -ne $marks -and $null -ne $inc1 -and $null -ne $sh1 -and $inc1 -eq $inc2 -and $sh1 -eq $sh2) {
            $samples.Add([pscustomobject]@{ Pos = $pos; Incident = $inc1; Shoulder = $sh1; Stationary = @($marks.Stationary); IncBoxes = @($marks.Incidents); ShBoxes = @($marks.Shoulder); Ids = @($marks.Ids); Marks = $marks.Text })
        }
        if ($pos -ge $ToMs) { break }
        Start-Sleep -Milliseconds 30
    }
    , $samples
}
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

    # 9.5초까지 재생하고 멈춰(카메라가 도는 10.5초 전) 선언된 화면을 본 뒤, 이어 16초까지 재생한다.
    # 표본 수는 UIA 읽기 속도에 달렸다 — 이 테스트는 표본 하나에 드는 읽기가 많아 초당 3~5개뿐이다(Test-Incident 의 절반쯤).
    # 그래서 전체 표본 수엔 문턱을 두지 않고(구간별 최소 수가 늘 먼저 걸린다) 값을 보는 구간마다 최소 수만 요구하며(10 · 10 · 8),
    # 느린 날(초당 3개)에도 모자라지 않게 구간을 넉넉히 잡는다: 선언 전은 0.5초부터, 카메라가 돈 뒤는 16초까지
    # (1.5초부터 · 14.6초까지일 땐 느린 날 10개 · 7개로 문턱에 걸치거나 모자랐다)
    $s = Sample-Playback $root $count 9500 20000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    $toggle = Need $root 'Btn_EventToggle'
    Click $toggle
    $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
    if ($Shot) {
        Add-Type -AssemblyName System.Drawing
        # 로그는 최근 행이 위라 5초의 갓길 정차 행이 아래로 밀려 있다 — 그 행이 보이게 굴린다 (호박 바탕·막대를 화면에 담으려고)
        $shItem = @((Need $root 'EventList').FindAll($Tree::Descendants, (New-Object $PC ($AE::ControlTypeProperty, [System.Windows.Automation.ControlType]::ListItem))) |
            Where-Object { $_.Current.Name -like '*갓길 정차 (낮음)*' }) | Select-Object -First 1
        if ($shItem) { try { $shItem.GetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern).ScrollIntoView() } catch { } }
        Start-Sleep -Milliseconds 400
        $r = $root.Current.BoundingRectangle
        $bmp = [System.Drawing.Bitmap]::new([int]$r.Width, [int]$r.Height)
        try {
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            try { $g.CopyFromScreen([int]$r.X, [int]$r.Y, 0, 0, $bmp.Size) } finally { $g.Dispose() }
            $bmp.Save($Shot, [System.Drawing.Imaging.ImageFormat]::Png)
            Note '화면 저장' $Shot
        } finally { $bmp.Dispose() }
        # 맨 위로 되돌린다 — 목록은 보이는 행(과 그 둘레)만 UIA 에 올라와(가상화) 아래로 굴린 채면 3) 의 끝 행(10.5초)을 못 읽는다
        try { (Need $root 'EventList').GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, 0) } catch { }
    }
    Click $toggle
    Click $play
    $null = WaitFor { (NameOf $play) -eq '일시정지' } 3000
    $s2 = Sample-Playback $root $count 16000 20000
    $all = @($s) + @($s2)
    Check '16초까지 재생하며 표본을 모음' ($all[-1].Pos -ge 15900) "표본 $($all.Count)개 · 마지막 위치 $([int]$all[-1].Pos) ms"

    # 1) 선언 전
    $early = @($all | Where-Object { $_.Pos -ge 500 -and $_.Pos -lt 4800 })
    $earlyOn = @($early | Where-Object { $_.Incident -ne '' -or $_.Shoulder -ne '' -or $_.IncBoxes.Count -gt 0 -or $_.ShBoxes.Count -gt 0 })
    Check '5초 전(0.5~4.8초): 두 표시·박스 표시 없음 · 멈춘 트럭엔 정지 번호' ($early.Count -ge 10 -and $earlyOn.Count -eq 0 -and @($early | Where-Object { $_.Stationary.Count -gt 0 }).Count -gt 0) `
        "표본 $($early.Count)개 · 표시 있던 표본 $($earlyOn.Count)개 · 정지 표본 $(@($early | Where-Object { $_.Stationary.Count -gt 0 }).Count)개"

    # 2) 선언 뒤 — 헤더는 갓길 정차만, 박스 번호엔 '갓길'
    $during = @($all | Where-Object { $_.Pos -ge 7000 -and $_.Pos -lt 10300 })
    $withSh = @($during | Where-Object { $_.Shoulder -eq $SH -and $_.Incident -eq '' })
    $withBox = @($during | Where-Object { $_.ShBoxes.Count -gt 0 -and $_.IncBoxes.Count -eq 0 })
    $shId = if ($withBox.Count) { $withBox[0].ShBoxes[0] } else { 0 }
    Check "선언 뒤(7~10.3초): 헤더에 '$SH' 만 (⚠ 유고 후보 없음)" ($during.Count -ge 10 -and $withSh.Count -ge [Math]::Floor($during.Count * 0.9)) `
        "표본 $($during.Count)개 중 $($withSh.Count)개 · 처음 표본 '$(if ($during.Count) { $during[0].Incident })' / '$(if ($during.Count) { $during[0].Shoulder })'"
    # 선언 뒤 표본 모두에 그 트럭의 박스 번호와 표시가 있어야 한다 — 선언된 후보의 박스는 검출이 잠깐 빠져도 그려 둔다(AnalysisPipeline.HeldBoxMs 0.3초, 2026-12-18).
    # 지금 모델은 이 구간 99프레임 중 셋(8.63 · 8.77 · 8.80초)에서 트럭을 놓쳐(신뢰도 0.10~0.13) 표본 0~2개가 거기 걸린다 — 그 프레임에도 같은 번호의 박스가 있어야 한다.
    # 박스가 없는 표본이 나오면: 그려 두기가 깨졌거나 모델이 0.3초 넘게 놓친 것이다(모델을 바꿨다면 TrackerCheck detect 로 그 구간의 검출을 본다)
    $visible = @($during | Where-Object { $_.Ids -contains $shId })
    $noMark = @($visible | Where-Object { -not ($_.ShBoxes -contains $shId -and $_.IncBoxes.Count -eq 0 -and $_.Stationary -contains $shId) })
    $hidden = @($during | Where-Object { $_.Ids -notcontains $shId })
    Check "선언 뒤: 멈춘 트럭의 박스 번호에 '갓길' (같은 번호가 정지이기도 함)" ($during.Count -ge 10 -and $hidden.Count -eq 0 -and $noMark.Count -eq 0) `
        "갓길 번호 #$shId · 박스가 보인 표본 $($visible.Count)/$($during.Count) · 그중 표시 없는 것 $($noMark.Count)개$(if ($noMark.Count) { ' — ' + (@($noMark | ForEach-Object { "$([int]$_.Pos) ms [$($_.Marks)]" }) -join ', ') })$(if ($hidden.Count) { ' · 박스가 없던 위치 ' + (@($hidden | ForEach-Object { [int]$_.Pos }) -join ', ') + ' ms' })"
    $firstAt = @($all | Where-Object { $_.Shoulder -eq $SH } | Select-Object -First 1)
    Check '선언 시각이 약 5.2초 (차로와 같은 5초)' ($firstAt.Count -eq 1 -and $firstAt[0].Pos -ge 5000 -and $firstAt[0].Pos -le 7000) "처음 보인 위치 $(if ($firstAt.Count) { [int]$firstAt[0].Pos }) ms"

    # 4) 카메라가 돈 뒤
    $after = @($all | Where-Object { $_.Pos -ge 11700 })
    $afterOn = @($after | Where-Object { $_.Incident -ne '' -or $_.Shoulder -ne '' -or $_.IncBoxes.Count -gt 0 -or $_.ShBoxes.Count -gt 0 })
    Check '카메라가 돈 뒤(11.7초~): 두 표시·박스 표시가 사라짐' ($after.Count -ge 8 -and $afterOn.Count -eq 0) "표본 $($after.Count)개 · 남은 표본 $($afterOn.Count)개"

    # 3) 로그
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 3000
    Click $toggle
    $null = WaitFor { $null -ne (ById $root 'EventList') } 3000
    $list = Need $root 'EventList'
    $items = Get-LogItems $list
    $veh = '(CAR|TRUCK|BUS|MOTORCYCLE|SCOOTER|BICYCLE|PICKUP|RESPONDER)'   # 로그 라벨은 그 순간의 클래스 — 번호로 맞춘다 (Test-Incident 머리말 4)
    $shRow = @($items | Where-Object { $_.Name -match "^\d\d:\d\d\.\d ⚠ $veh #(\d+) Z2 갓길 갓길 정차 \(낮음\)$" })
    $incLines = @($items | Where-Object { $_.Name -like '*유고*' -or $_.Name -like '*정차*' -or $_.Name -like '*관찰 끊김*' } | ForEach-Object { $_.Name }) -join ' | '
    Check '로그: 갓길 정차 행 한 줄 (5~9초 사이 · 차로 후보 행은 없음)' ($shRow.Count -eq 1 -and $shRow[0].Ms -ge 5000 -and $shRow[0].Ms -le 9000 -and @($items | Where-Object { $_.Name -like '*유고 후보 —*' }).Count -eq 0) `
        "행 $($shRow.Count)개 · 후보·끝 행: $incLines"
    $shNo = if ($shRow.Count -eq 1 -and $shRow[0].Name -match ' #(\d+) ') { $Matches[1] } else { 'x' }
    $endRow = @($items | Where-Object { $_.Name -match "^\d\d:\d\d\.\d $veh #$shNo Z2 갓길 관찰 끊김 \(화면 전환\) — 확인 필요 · 멈춤 \d+\.\d초$" })
    Check '로그: 화면 전환에서 그 차의 관찰 끊김 — 확인 필요 행 (Z2 갓길)' ($endRow.Count -eq 1) "행 $($endRow.Count)개$(if ($endRow.Count -ne 1) { " — 후보·끝 행: $incLines" })"

    # 5) CSV
    Click (Need $root 'Btn_EventSave')
    $ok = WaitFor { Test-Path $csvFile } 3000
    $lines = if ($ok) { @(Get-Content $csvFile -Encoding utf8) } else { @() }
    $incCsv = @($lines | Where-Object { $_ -match '^\d+,[\d:.]+,incident,\d+,(car|truck|bus|motorcycle|scooter|bicycle|pickup|responder),Z2,shoulder,(\d+),,,,$' })
    $endCsv = @($lines | Where-Object { $_ -match ',incident_end,\d+,\w+,Z2,shoulder,' })
    Check 'CSV: incident 행이 Z2 · shoulder (멈춤 5000ms 이상) · incident_end 도 Z2 · shoulder' ($ok -and $incCsv.Count -eq 1 -and [int]($incCsv[0] -split ',')[7] -ge 5000 -and $endCsv.Count -eq 1) `
        "incident $($incCsv.Count)행 · incident_end $($endCsv.Count)행 · $(@($lines | Where-Object { $_ -match ',incident' }) -join ' | ')"
}
catch { Check '예외' $false (Format-Error $_) }
finally {
    Stop-DetectView $proc
    Remove-TestVideos
}

Complete-Test

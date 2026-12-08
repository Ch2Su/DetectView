# 파일 재생 중 검출(추론)이 실패할 때 (2026-11-28 ChatGPT 리뷰 6번) — Debug 빌드의 결함 주입(TestFaults.cs, 환경 변수 DETECTVIEW_TEST_FAULTS)으로 본다.
# 예전엔 검출 예외가 나면 디버그 출력만 남기고 표시·기다림 없이 다음 프레임으로 넘어가, 이어서 실패하면(장치 제거·드라이버 오류 등) 마지막으로 그린 화면이
# 남은 채 파일 끝까지 내달려 '재생 완료'로 끝났다.
#   1) file-detect-once: 영상 3초 넘어 한 프레임의 검출이 실패 → 그 프레임만 건너뛰고 이어 재생한다 (멈추지 않고 상태바 그대로)
#   2) file-detect-fail: 5초 넘어 12번 이어서 실패 → 10번째에 재생이 멈추고(버튼 '재생') 상태바에 '분석 중단 — 00:05.0 부터 …' 와 사유(툴팁에 전문),
#      슬라이더는 실패가 시작된 5.0초로 돌아간다. 그대로 두어도 파일 끝으로 가지 않는다
#   3) 다시 재생 → 결함이 풀려(12번 뒤) 5초 구간부터 이어 분석한다: 슬라이더 5~7.5초, 상태바 '파일: …'
#   4) file-detect-step(앱을 새로 띄움): 멈춘 채 9.5초로 옮긴 한 장의 검출이 실패 → 그 위치의 프레임을 박스 없이 보이고(검출 수 칸 '검출 실패') 상태바에 위치·사유,
#      [정밀 분석]은 그 프레임(9초대 — 결과 시각은 0.1초까지, 2026-12-01)을 분석한다 (2026-11-28 GPT-6.2 Astra 리뷰 2번 — 예전엔 그 한 장을 건너뛰어 화면·SAHI 대상은 옮기기 전 프레임, 시각 표시만 새 위치였다).
#      다음에 옮긴 한 장이 검출되면 상태바 알림은 걷힌다
#   5) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 유고 후보가 떠 있는 첫 화면(V1)에서 멈추고 카메라가 돈 뒤의 화면(15초)으로 옮긴 한 장의 검출이 실패해도
#      그 화면의 뷰로 바뀌고(V1 의 구역 Z1·편집이 남지 않는다) 유고 후보는 '관찰 끊김 (시크)'로 끝난다 (2026-12-01 리뷰 1번 — 예전엔 'V1 · 1개'·'⚠ 유고 후보 1'·구역 편집이 그대로 남아
#      새 화면을 보며 그린 구역이 V1 에 저장될 수 있었다)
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

$proc = $null
$origFaults = $env:DETECTVIEW_TEST_FAULTS
try {
    $env:DETECTVIEW_TEST_FAULTS = 'file-detect-once,file-detect-fail'   # 앱은 띄울 때만 읽는다 — 띄운 뒤 곧바로 되돌린다
    try { $proc = Start-DetectView $ExeDir }
    finally { if ($origFaults) { $env:DETECTVIEW_TEST_FAULTS = $origFaults } else { Remove-Item Env:DETECTVIEW_TEST_FAULTS -ErrorAction SilentlyContinue } }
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

    # 4) 멈춘 채 옮긴 한 장의 검출 실패 — 결함이 다른 앱을 새로 띄운다
    Stop-DetectView $proc
    $proc = $null
    $env:DETECTVIEW_TEST_FAULTS = 'file-detect-step'
    try { $proc = Start-DetectView $ExeDir }
    finally { if ($origFaults) { $env:DETECTVIEW_TEST_FAULTS = $origFaults } else { Remove-Item Env:DETECTVIEW_TEST_FAULTS -ErrorAction SilentlyContinue } }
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
        $env:DETECTVIEW_TEST_FAULTS = 'file-detect-step'
        try { $proc = Start-DetectView $ExeDir }
        finally { if ($origFaults) { $env:DETECTVIEW_TEST_FAULTS = $origFaults } else { Remove-Item Env:DETECTVIEW_TEST_FAULTS -ErrorAction SilentlyContinue } }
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
    }
}
catch { Check '예외' $false (Format-Error $_) }
finally { Stop-DetectView $proc; Remove-TestVideos }

Complete-Test

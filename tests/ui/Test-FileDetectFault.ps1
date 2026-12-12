# 파일 재생 중 검출(추론)이 실패할 때 (2026-11-28 ChatGPT 리뷰 6번) — Debug 빌드의 결함 주입(TestFaults.cs, 환경 변수 DETECTVIEW_TEST_FAULTS)으로 본다.
# 예전엔 검출 예외가 나면 디버그 출력만 남기고 표시·기다림 없이 다음 프레임으로 넘어가, 이어서 실패하면(장치 제거·드라이버 오류 등) 마지막으로 그린 화면이
# 남은 채 파일 끝까지 내달려 '재생 완료'로 끝났다.
#   1) file-detect-once: 영상 3초 넘어 한 프레임의 검출이 실패 → 그 프레임만 건너뛰고 이어 재생한다 (멈추지 않고 상태바 그대로)
#   2) file-detect-fail: 5초 넘어 12번 이어서 실패 → 10번째에 재생이 멈추고(버튼 '재생') 상태바에 '분석 중단 — 00:05.0 부터 …' 와 사유(툴팁에 전문),
#      슬라이더는 실패가 시작된 5.0초로 돌아간다. 그대로 두어도 파일 끝으로 가지 않는다
#   3) 다시 재생 → 결함이 풀려(12번 뒤) 5초 구간부터 이어 분석한다: 슬라이더 5~7.5초, 상태바 '파일: …'
#   4) file-detect-step(앱을 새로 띄움): 멈춘 채 9.5초로 옮긴 한 장의 검출이 실패 → 그 위치의 프레임을 박스 없이 보이고(검출 수 칸 '검출 실패') 상태바에 위치·사유,
#      [정밀 분석]은 그 프레임(9초대 — 결과 시각은 0.1초까지, 2026-12-01)을 분석한다 (2026-11-28 GPT-6.2 Astra 리뷰 2번 — 예전엔 그 한 장을 건너뛰어 화면·SAHI 대상은 옮기기 전 프레임, 시각 표시만 새 위치였다).
#      다음에 옮긴 한 장이 검출되면 검출 수 칸이 되돌아온다(상태바는 그사이 [정밀 분석]이 덮어 여기선 보지 않는다 — 5)
#   5) file-detect-step(앱을 새로 띄움, test4 + 차로 구역): 유고 후보가 떠 있는 첫 화면(V1)에서 멈추고 카메라가 돈 뒤의 화면(15초)으로 옮긴 한 장의 검출이 실패해도
#      그 화면의 뷰로 바뀌고(V1 의 구역 Z1·편집이 남지 않는다) 유고 후보는 '관찰 끊김 (시크)'로 끝난다 (2026-12-01 리뷰 1번 — 예전엔 'V1 · 1개'·'⚠ 유고 후보 1'·구역 편집이 그대로 남아
#      새 화면을 보며 그린 구역이 V1 에 저장될 수 있었다). 다음에 옮긴 한 장(16초)이 검출되면 실패 알림이 걷혀 상태바·툴팁이 앞 문구로 돌아온다(ClearFrameFailNote —
#      2026-12-12 리뷰: 예전 검사는 4)에서 [정밀 분석]이 상태바를 먼저 덮어 이 길을 한 번도 지나지 않았다)
#   6) file-detect-stuck(앱을 새로 띄움): 5초 넘으면 검출이 늘 실패(장치를 잃은 것처럼 — 한 장 보기도)
#      가) 5초 전에 멈추고 실패하는 자리(5.3 · 5.6 … 8.0초)로 한 장씩 10번 옮긴다 → 장마다 그 위치의 실패 알림, '분석 중단'으로 바뀌어 첫 자리로 되돌아가지 않는다
#          (2026-12-12 리뷰 — 예전엔 실패한 한 장도 재생 중 실패처럼 연속 실패로 세어, 10번째에 분석을 멈추고 첫 실패 자리로 되돌렸다)
#      나) 다시 재생 → 10번 이어서 실패해 분석 중단
#      다) [화면 HUD]로 바꾸고 일시정지·재개 → 상태바에 옛 파일의 문구가 되살아나지 않는다 (2026-12-12 리뷰 — 예전엔 '분석 중단' 깃발이 소스를 바꿔도 남아
#          HUD·카메라를 재개하면 상태바가 멈추기 전 파일의 문구로 덮이고 툴팁이 지워졌다)
#   7) close-log(앱을 새로 띄움): 재생 중에 창을 닫으면(테스트의 다른 곳처럼 프로세스를 죽이지 않고 창 닫기로) 정리(OnClosed)가 끝까지 돌고 끝난다 — 종료 코드 77
#      (2026-12-12 리뷰 — 예전엔 WPF 가 마지막 창이 닫힐 때 종료를 먼저 걸어, 정리가 재생 루프를 기다리는 사이 프로세스가 끝나 VLM 모델 내리기 등이 돌지 않았다)
#   8) file-show-late(앱을 새로 띄움): 재생 중 [정밀 분석] — 루프가 '멈췄나'를 막 본 뒤 0.6초 늦게 내보내는 프레임이 SAHI 결과를 덮지 않는다:
#      0.9초 뒤에도 검출 수 칸 '(SAHI)' · 추적 번호 없음 · 슬라이더가 분석한 프레임 위치 그대로 (2026-12-12 Run-All — 예전엔 그 프레임이 결과 뒤에 나가
#      화면이 다음 프레임으로 넘어가고 검출 수가 번호 붙은 재생 값으로 덮였다. 평소엔 수 ms 틈이라 Test-FilePlayback 에서 가끔만 걸렸다)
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
}
catch { Check '예외' $false (Format-Error $_) }
finally { Stop-DetectView $proc; Remove-TestVideos }

Complete-Test

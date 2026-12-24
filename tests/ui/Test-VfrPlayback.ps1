# VFR 파일 재생 테스트 — 화면녹화 webm 처럼 메타데이터를 믿을 수 없는 파일의 경로
#   - 재생부터 시작하고 길이는 백그라운드 분석(ScanFrames)으로 확정되는지
#   - 원본 속도로 재생되는지 (예전엔 임시값 30fps 로 고정돼 60fps 파일이 0.41배속이었다)
#   - 앞·뒤 시크가 목표 시각에 서는지 — 길이 정보가 없는 파일이라 프레임 시크 대신 grab·다시 열기로 간다
#     (예전엔 Set(PosFrames) 가 스트림을 망가뜨려 시크하면 곧바로 EOF 였다)
#   - 재생 중 뒤로 시크(다시 열어 처음부터 따라감) 직후 SAHI → 그 위치의 프레임을 분석하는지
#   - EOF 뒤 재생 → 처음부터 (EOF 상태의 캡처는 더 못 읽으므로 다시 열어야 한다)
#   - 길이는 있고 fps 가 타임베이스 값(1000)으로 읽히는 VFR 녹화도 같은 grab 경로로 목표 시각에 서는지 (이슈 #7, 두 번째 파일)
#   - 열리지만 프레임이 없는 파일(media\noframes.avi — make_noframes.py)을 열면 앞 영상의 화면·검출 수가 남지 않고 '재생 완료' 대신 못 읽었다고 알리는지
#     (2026-12-12 GPT-6.3 Astra 리뷰 P2 — 예전엔 앞 영상의 마지막 화면이 새 영상인 것처럼 남고 '재생 완료'였다)
#   - (Debug 만) VFR 로 드러난 파일의 길이를 다시 재는 사이 끝에 닿으면(결함 vfr-scan-late) 줄어든 길이로 바뀌어도 '재생 완료'가 풀리지 않고 재생하면 처음부터
#     (2026-12-19 셋째 리뷰 — 예전엔 줄어든 최댓값에 따라 준 슬라이더 값을 사용자가 옮긴 것으로 받아 끝 자리로 시크했다)
#   - (Debug 만) 길이를 모르는 동안 멈추면 시각 칸이 멈춘 프레임 시각이고, 길이 분석이 멈춘 뒤에 끝나도(결함 scan-late) 시각 칸 · 슬라이더가 그 자리다
#     (2026-12-19 넷째 리뷰 33번 — 예전엔 둘 다 00:00.0 이었다: 길이를 모르는 동안 슬라이더는 0~1 이라 그 값을 읽었다)
#   - (Debug 만) 길이 분석이 다른 알림(재생 중 오류 — 결함 file-loop-throw)이 상태바를 덮고 있는 사이에 끝나면(결함 scan-late) 그 알림이 걷힐 때 '분석 중(재생 가능)'이
#     되살아나지 않고 파일 이름이다 (2026-12-24 코드 리뷰 7번 — 예전엔 떠 있는 글자만 바꿔, 받아 둔 '앞 문구'가 되돌아와 끝난 분석이 계속되는 것처럼 남았다)
#   - (Debug 만) 재생 중 옮긴 곳에서 VFR 로 드러나 grab 으로 다시 시크하는 사이 일시정지 · [정밀 분석]을 누르면(결함 vfr-reseek-late) 목표 자리의 프레임을 보이고 분석한다
#     (2026-12-19 다섯째 리뷰 MH3 — 예전엔 다시 시크에 한 장 보기를 멈춘 채 옮겼을 때만 다시 걸어, 화면이 옮기기 전에 머물고 [정밀 분석]은 10초 기다리다 그만뒀다)
#   - (Debug 만) 멈춘 채 옮긴 한 장을 읽는 사이 길이 다시 재기가 끝나도(결함 step-read-late) 슬라이더가 옛 프레임 자리로 돌아가지 않는지
#     (다섯째 리뷰 '봐 줄 것' ② — 예전엔 길이를 쓰며 엄지를 보이던 프레임 자리로 옮겨, 한 장이 나올 때까지 옮기기 전 자리를 가리켰다)
#
# media\vfr60_nodur.webm: OpenCV 로 만든 60fps VP8 webm(20초, 1200프레임)의 Segment Info Duration(0x4489)
#   요소를 같은 길이의 Void(0xEC)로 덮은 것. FRAME_COUNT 가 쓰레기값(-5.5e17)이 되어 metaReliable=false 로 간다.
#   원래의 실제 화면녹화 테스트 파일(recording.webm)은 없어져서 대신 쓴다
# media\vfr_fps1000_dur.webm (2026-10-31, 0.86 MB): 길이는 있는 옛 화면 녹화 꼴 — OpenCV 가 FPS=1000·FRAME_COUNT=24007 로 읽는다.
#   PyAV 19.0.2(FFmpeg 8) 로 VP8 640x360 을 타임베이스 1 ms 에 누적 지터 시각(간격 정규분포 33.3±9 ms, 16~60 ms 로 자름, 난수 씨앗 20261031)으로
#   인코딩했다: 0~6초 움직임(~30fps) · 6~12초 정지 화면(커서 깜빡임만, 0.5초마다 1장 — 6,000·6,507·…·9,015·9,490·…·11,989) ·
#   12~24초 움직임, 모두 550장(마지막 23,974 ms). 키프레임 60장마다, alt-ref·lag 없음. 지터 때문에 FFmpeg 가 표준 프레임레이트를
#   못 맞춰 r_frame_rate = 1000/1 이 된다. Matroska 먹서가 쓴 TrackEntry DefaultDuration(0x23E383, 30fps)은 그대로 두면 OpenCV 가
#   FPS=30·FRAME_COUNT=720 으로 읽어 CFR 경로로 가므로, 같은 길이의 Void(0xEC)로 덮었다. 화면엔 시각·프레임 번호·진행 막대가 찍혀 있다
#   (같은 방법으로 다시 만들면 Matroska 의 무작위 UID 16바이트만 다르다). 만든 스크립트와 판을 고정한 명령: media\make_vfr_fps1000_dur.py
#   — 아래 검사는 이 파일의 프레임 시각(9,015·9,490·13,024·13,521·16,009 ms)에 기대므로 다시 만들면 그 스크립트가 찍는 시각과 맞춰 볼 것
#
#   pwsh tests\ui\Test-VfrPlayback.ps1
#   pwsh tests\ui\Test-VfrPlayback.ps1 -ExeDir publish
param([string]$ExeDir)
. (Join-Path $PSScriptRoot 'Common.ps1')

$ExeDir = Resolve-ExeDir $ExeDir
$video = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr60_nodur.webm')   # 임시 폴더의 하드 링크 (Common.ps1)
$name = Split-Path $video -Leaf

# 화면에 보인 프레임의 실제 시각(ms) — vfr_cfrmeta.mp4 맨 위 띠(프레임 640x360 의 y 0~47)의 16칸 막대 부호를 화면에서 읽는다(make_vfr_cfrmeta.py).
# 0번 칸(늘 흰색)이 흰색이 아니면 -1. 영상은 구역 편집 층(ZoneLayer)의 UIA 영역 안에 Uniform 으로 가운데 놓인다 (Test-Roi 의 Get-FrameMap 과 같은 식).
# 화면을 그대로 찍으므로 앱 창이 가려지면 못 읽는다
Add-Type -AssemblyName System.Drawing
function Get-ShownFrameMs($Layer) {
    $r = $Layer.Current.BoundingRectangle
    if ($r.IsEmpty -or $r.Width -le 0) { return -1 }
    $s = [Math]::Min($r.Width / 640, $r.Height / 360)
    $ox = $r.X + ($r.Width - 640 * $s) / 2; $oy = $r.Y + ($r.Height - 360 * $s) / 2
    $bw = [int][Math]::Ceiling(640 * $s); $bh = [int][Math]::Ceiling(48 * $s)
    $bmp = [System.Drawing.Bitmap]::new($bw, $bh)
    try {
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        try { $g.CopyFromScreen([int][Math]::Floor($ox), [int][Math]::Floor($oy), 0, 0, [System.Drawing.Size]::new($bw, $bh)) } finally { $g.Dispose() }
        $bits = foreach ($c in 0..15) {
            $sum = 0.0; $n = 0
            foreach ($dx in -3..3) { foreach ($dy in -3..3) {
                $p = $bmp.GetPixel([int](($c * 40 + 20) * $s) + $dx, [int](24 * $s) + $dy)
                $sum += ($p.R + $p.G + $p.B) / 3; $n++
            } }
            [int]($sum / $n -gt 128)
        }
    }
    finally { $bmp.Dispose() }
    if ($bits[0] -ne 1) { return -1 }
    $ms = 0
    foreach ($c in 1..15) { $ms = $ms * 2 + $bits[$c] }
    $ms
}

$proc = $null
try {
    # 기본 장치(인자 없음 — TensorRT 를 쓸 수 있으면 TensorRT)로 띄운다: 2026-12-06 부터 루트 모델이 1280×736 이라 GPU(DirectML)로는 한 장 약 20 ms,
    # 이 60fps 파일이 0.67~0.70배속이다. 이 테스트가 보려는 건 처리량이 아니라 VFR 재생 시계라 앱의 기본 장치로 잰다
    $proc = Start-DetectView $ExeDir -Device Default
    $root = $proc.Root
    $status = ById $root 'Txt_Status'
    $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)

    Open-VideoFile $root $video
    # 분석이 끝나면 "분석 중(재생 가능): …" 이 "파일: …" 로 바뀐다
    $ok = WaitFor { (NameOf $status) -eq "파일: $name" } 20000
    Check 'VFR 분석 완료' $ok "상태='$(NameOf $status)'"

    $max = $range.Current.Maximum
    Check '길이 실측' ([Math]::Abs($max - 20000) -lt 300) ('{0:N0} ms (실제 20,000)' -f $max)

    $rate = Measure-PlaybackRate $range 2000
    Check '재생 속도' ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)

    # 시크: 이 파일은 길이 정보가 없어 프레임 시크 대신 grab 으로 따라간다 (예전엔 시크하면 스트림이 망가져 곧바로 EOF).
    # 슬라이더는 시크가 적용된 뒤에야 재생 루프가 다시 움직이므로, 목표를 지나 움직이기 시작할 때까지 기다린 뒤 본다
    $status0 = { NameOf $status }
    foreach ($t in @(@{ Target = 12000; Label = '앞으로' }, @{ Target = 3000; Label = '뒤로(다시 열기)' })) {
        $range.SetValue($t.Target)
        $moved = WaitFor { $range.Current.Value -gt $t.Target + 100 } 5000
        $v = $range.Current.Value
        # 시크 직후엔 재생 시계를 새로 맞추는 첫 몇 프레임이 몰려 나와 배속이 들쭉날쭉하다 — 가라앉은 뒤 잰다
        Start-Sleep -Milliseconds 400
        Check "VFR 시크 $($t.Label)" ($moved -and $v -lt $t.Target + 1500 -and (& $status0) -ne '재생 완료') `
            ('{0:N0} ms (목표 {1:N0}), 상태={2}' -f $v, $t.Target, (& $status0))
        $rate = Measure-PlaybackRate $range 2000
        Check "시크($($t.Label)) 후 재생 속도" ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)
    }

    # 재생 중 뒤로 시크 직후 SAHI → 시크한 위치를 분석한다. 이 파일은 뒤로 가면 다시 열어 처음부터 따라가서 시크 처리가 길다 —
    # 예전엔 그 사이 누르면 시크 전 프레임을 분석했다. 분석한 위치는 상태 문구 끝 (mm:ss).
    # 뒤쪽(14초 넘어)에서 12.5초로 되감아 처음부터 따라갈 거리(750프레임)를 늘리고, 루프가 시크를 꺼낸 뒤에 누르도록 35ms 기다린다.
    # 다만 이 합성 파일은 다시 열기 + 750장 grab 이 수십 ms 로 짧아서, 대기 논리만 옛것으로 되돌린 빌드로 재 보니(10-31, 5번씩)
    # 35ms 에서 1번, 70·120ms 에선 0번만 옛 버그를 잡았다 — 회귀 판별은 Test-FilePlayback 2-2(35ms 에서 5번 모두)가 맡고,
    # 여기선 되감은 위치를 분석하는지를 본다
    $play = ById $root 'Btn_PlayPause'
    $sahi = ById $root 'Btn_Sahi'
    $count = ById $root 'Txt_DetectionCount'
    $range.SetValue(14000)
    $past = WaitFor { $range.Current.Value -gt 14100 } 5000
    $range.SetValue(12500)
    Start-Sleep -Milliseconds 35
    # Test-FilePlayback 2-2 와 같다 — 되감기가 끝나 재생이 이어졌으면 12,500 을 넘어 있다(시크한 프레임 자체가 12,500 이라 그 한 장만 보인 때는 못 가린다)
    $pre = $range.Current.Value
    Click $sahi
    $ok = WaitFor { (NameOf $count) -like '*(SAHI)*' -and (& $status0) -like '정밀 분석 완료*' } 30000
    $st = & $status0
    $sec = if ($st -match '\((\d+):(\d\d)\.(\d)\)$') { [int]$Matches[1] * 60 + [int]$Matches[2] + [int]$Matches[3] / 10.0 } else { -1 }   # 결과 시각은 0.1초까지 (2026-12-01)
    # 시크 전 프레임(14초 넘음)을 분석했으면 (00:14.x) 라 걸린다
    Check '뒤로 시크 직후 SAHI → 그 위치 분석' ($ok -and $sec -ge 12 -and $sec -lt 14) "상태='$st' (시크 12,500 ms)"
    if (-not $past) { Note '뒤로 시크 직후 SAHI 판별력' '14초를 못 넘긴 채 되감음 — 시크 전 프레임도 12~13초일 수 있어 옛 버그를 가리지 못함' }
    elseif ([Math]::Abs($pre - 12500) -gt 0.5) { Note '뒤로 시크 직후 SAHI 판별력' "누르기 전에 되감기가 끝남(슬라이더 $([int]$pre) ms) — 이번 실행은 옛 버그를 가리지 못함" }
    $null = WaitFor { $play.Current.IsEnabled } 30000
    Click $play   # SAHI 가 멈춘 재생을 다시 — 아래 EOF 단계는 재생 중이어야 한다

    # EOF 뒤 재생 → 처음부터: 이 파일은 다시 열어서 돌아가야 한다 (EOF 상태의 캡처는 더 읽을 수 없음)
    $range.SetValue(19000)
    $ok = WaitFor { (& $status0) -eq '재생 완료' } 10000
    Check 'EOF 도달' $ok "상태='$(& $status0)'"
    Click $play
    $ok = WaitFor { $range.Current.Value -gt 300 -and $range.Current.Value -lt 5000 } 5000
    Start-Sleep -Milliseconds 1000
    Check 'EOF 후 재생 → 처음부터 계속 재생' ($ok -and (NameOf $play) -eq '일시정지' -and $range.Current.Value -lt 5000) `
        ('위치={0:N0} ms 버튼={1} 상태={2}' -f $range.Current.Value, (NameOf $play), (& $status0))

    # ---- 길이는 있고 fps 가 타임베이스 값(1000)으로 읽히는 VFR 녹화 (이슈 #7) ----
    # 메타데이터를 못 믿어 분석으로 가고, 시크 탐침이 어긋나(OpenCV 가 파일 끝까지 따라감) 길이는 grab 스캔으로 잰다.
    # 예전엔 분석 뒤 실측 평균 fps(22.9)로 Set(PosFrames) 해 OpenCV 가 '처음부터 N번째 프레임'에 섰다 — 6~12초 정지 구간 뒤의 목표는
    # 2~3.5초 지나쳤고 정밀화는 앞으로만 가서 되돌아오지 못했다 (콘솔로 같은 흐름을 재 보니(10-31) 16초 → 18.06, 13초 → 15.76,
    # 9초 → 12.51, 멈춘 채 13.5초 → 16.23). 지금은 길이 없는 파일처럼 grab·다시 열기로 간다 (16.009 · 13.024 · 9.015 · 13.521)
    $video2 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr_fps1000_dur.webm')
    $name2 = Split-Path $video2 -Leaf
    Open-VideoFile $root $video2
    $ok = WaitFor { (NameOf $status) -eq "파일: $name2" } 20000
    Check 'fps1000 분석 완료' $ok "상태='$(NameOf $status)'"
    $max = $range.Current.Maximum
    Check 'fps1000 길이 실측' ([Math]::Abs($max - 24000) -lt 300) ('{0:N0} ms (마지막 프레임 23,974 · 컨테이너 24,007)' -f $max)
    # 슬라이더는 분석이 끝난 뒤의 프레임부터 움직인다 — 막 바뀐 문구를 보고 곧바로 재면 시작값이 0 에 머문 채라 배속이 부푼다
    Start-Sleep -Milliseconds 300
    $rate = Measure-PlaybackRate $range 2000   # 0~6초는 움직임 구간(~30fps) — 정지 구간에선 슬라이더가 0.5초씩 건너뛰어 배속을 못 잰다
    Check 'fps1000 재생 속도' ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)

    # 앞·뒤 시크 — 목표를 정지 구간 뒤 움직임 구간에 둔다. 옛 방식은 2초 넘게 지나쳐 '목표 + 1.5초' 를 넘는다(위치로 가린다 —
    # 이 360p 합성 파일은 grab 이 장당 0.1 ms 안팎이라 옛 방식도 시크가 50 ms 안에 끝나 걸린 시간으로는 못 가린다)
    foreach ($t in @(@{ Target = 16000; Label = '앞으로' }, @{ Target = 13000; Label = '뒤로(다시 열기)' })) {
        $range.SetValue($t.Target)
        $moved = WaitFor { $range.Current.Value -gt $t.Target + 100 } 5000
        $v = $range.Current.Value
        Start-Sleep -Milliseconds 400
        Check "fps1000 시크 $($t.Label)" ($moved -and $v -lt $t.Target + 1500 -and (& $status0) -ne '재생 완료') `
            ('{0:N0} ms (목표 {1:N0}), 상태={2}' -f $v, $t.Target, (& $status0))
        $rate = Measure-PlaybackRate $range 2000
        Check "fps1000 시크($($t.Label)) 후 재생 속도" ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)
    }

    # 정지 구간으로 되감기: 9,015 ms 프레임에 서고 다음 프레임 9,490 이 0.5초 뒤에 나오므로, 슬라이더가 목표를 처음 넘는 값은 9.4~10.5초다.
    # 9.4초 아래면 위치를 PosMsec 가 아니라 프레임 수로 세는 경로(메타데이터를 믿는 CFR 경로)로 열린 것 — 이 표본이 이슈 #7 경로를 타지 않는다는 뜻.
    # 옛 방식은 12.5초에 섰다
    $range.SetValue(9000)
    $moved = WaitFor { $range.Current.Value -gt 9100 } 5000
    $v = $range.Current.Value
    Check 'fps1000 정지 구간으로 시크' ($moved -and $v -ge 9400 -and $v -lt 10500) ('{0:N0} ms (목표 9,000 → 9,015 프레임, 다음 프레임 9,490)' -f $v)

    # 멈춘 채 시크 → 한 장 보기 → SAHI 가 그 위치를 분석 (grab 경로에서 한 장 보기와 SAHI 의 기다림이 맞물리는지). 옛 방식은 16초대 프레임이었다
    Click $play   # 일시정지
    $null = WaitFor { (NameOf $play) -eq '재생' } 2000
    $range.SetValue(13500)
    Start-Sleep -Milliseconds 300
    Click $sahi
    $ok = WaitFor { (NameOf $count) -like '*(SAHI)*' -and (& $status0) -like '정밀 분석 완료*' } 30000
    $st = & $status0
    $sec = if ($st -match '\((\d+):(\d\d)\.(\d)\)$') { [int]$Matches[1] * 60 + [int]$Matches[2] + [int]$Matches[3] / 10.0 } else { -1 }   # 결과 시각은 0.1초까지 (2026-12-01)
    Check 'fps1000 멈춘 채 시크 → SAHI 가 그 위치 분석' ($ok -and $sec -ge 13 -and $sec -lt 14) "상태='$st' (시크 13,500 ms → 13,521 프레임)"
    $null = WaitFor { $play.Current.IsEnabled } 30000
    Click $play   # SAHI 가 멈춘 재생을 다시 — 아래 EOF 단계는 재생 중이어야 한다

    # EOF 뒤 재생 → 처음부터: 이 파일도 이제 grab 경로라 다시 열어서 돌아간다 (예전엔 Set(PosFrames, 0) 이었다)
    $range.SetValue(23000)
    $ok = WaitFor { (& $status0) -eq '재생 완료' } 10000
    Check 'fps1000 EOF 도달' $ok "상태='$(& $status0)'"
    Click $play
    $ok = WaitFor { $range.Current.Value -gt 300 -and $range.Current.Value -lt 5000 } 5000
    Start-Sleep -Milliseconds 1000
    Check 'fps1000 EOF 후 재생 → 처음부터 계속 재생' ($ok -and (NameOf $play) -eq '일시정지' -and $range.Current.Value -lt 5000) `
        ('위치={0:N0} ms 버튼={1} 상태={2}' -f $range.Current.Value, (NameOf $play), (& $status0))

    # ---- 평균 fps·프레임 수는 정상으로 보이는 VFR MP4 (2026-11-28 ChatGPT 리뷰 5번) ----
    # OpenCV 가 FPS=23·FRAME_COUNT=552 로 읽어 메타데이터를 믿는(CFR) 경로로 열린다. 예전엔 위치를 프레임 번호/23 으로 세어 12초 프레임을 8.35초로 보이는 등
    # 최대 3.65초 어긋났고(이벤트·CSV 시각도 그 값), 프레임 시크는 엉뚱한 곳에 섰다(9.2초로 시크하면 12.67초 프레임을 보이며 9.2초라 했다).
    # 지금은 위치가 프레임의 PTS 이고, PTS 가 번호로 센 시각과 이어서 어긋나면 VFR 경로(시크 grab)로 넘어가 길이도 다시 잰다(마지막 프레임 23,967 — 메타데이터로는 24,000).
    # 화면에 보인 프레임의 실제 시각은 표본 맨 위 띠의 막대 부호(make_vfr_cfrmeta.py)로 앱과 무관하게 읽어 슬라이더(앱이 아는 위치)와 견준다
    $video3 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr_cfrmeta.mp4')
    $name3 = Split-Path $video3 -Leaf
    $zone = Need $root 'ZoneLayer'
    Open-VideoFile $root $video3
    $ok = WaitFor { [Math]::Abs($range.Current.Maximum - 23967) -lt 5 -and (NameOf $status) -eq "파일: $name3" } 10000
    Check 'VFR(평균 fps 정상) 알아봄 → 길이 다시 잼' $ok ('길이 {0:N0} ms (메타데이터 24,000 · 마지막 프레임 23,967), 상태={1}' -f $range.Current.Maximum, (NameOf $status))
    Click $play   # 일시정지 — 멈춘 채 시크하면 그 위치 한 장을 보인다
    $null = WaitFor { (NameOf $play) -eq '재생' } 2000
    foreach ($t in @(@{ Target = 9200; Want = 9500; Label = '드문 구간으로 (9,000 · 9,500 프레임 사이)' },
                     @{ Target = 15000; Want = 15000; Label = '드문 구간 뒤로' },
                     @{ Target = 3000; Want = 3000; Label = '앞쪽으로 되감기' })) {
        $range.SetValue($t.Target)
        $seen = @{ Ms = -1 }
        $ok = WaitFor { $seen.Ms = Get-ShownFrameMs $zone; $seen.Ms -eq $t.Want -and [Math]::Abs($range.Current.Value - $seen.Ms) -le 1 } 5000 150
        Check "VFR(평균 fps 정상) 멈춘 채 시크 $($t.Label)" $ok ('목표 {0:N0} → 보인 프레임 {1:N0} ms (막대 부호, 기대 {2:N0}) · 슬라이더 {3:N0} ms' -f $t.Target, $seen.Ms, $t.Want, $range.Current.Value)
    }
    # 이어서 재생해도 위치가 보인 프레임의 시각과 같은가 (30fps 구간 3초 → 4초쯤)
    Click $play
    Start-Sleep -Milliseconds 1000
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 2000
    Start-Sleep -Milliseconds 300
    $s = Get-ShownFrameMs $zone
    $v = $range.Current.Value
    Check 'VFR(평균 fps 정상) 재생 뒤 위치 = 보인 프레임의 시각' ($s -ge 3500 -and [Math]::Abs($v - $s) -le 1) ('보인 프레임 {0:N0} ms (막대 부호) · 슬라이더 {1:N0} ms' -f $s, $v)

    # 열자마자 멈추고 시크 — VFR 을 알아보기 전에 프레임 시크를 하면 엉뚱한 곳에 선다: 첫 프레임에서 어긋남을 보고 grab 으로 목표에 다시 간다
    # (이미 알아본 뒤였어도 결과는 같아야 한다 — 어느 쪽이었는지는 화면으로 못 가린다)
    Open-VideoFile $root $video3
    Click $play
    $null = WaitFor { (NameOf $play) -eq '재생' } 2000
    $range.SetValue(9200)
    $seen = @{ Ms = -1 }
    $ok = WaitFor { $seen.Ms = Get-ShownFrameMs $zone; $seen.Ms -eq 9500 -and [Math]::Abs($range.Current.Value - $seen.Ms) -le 1 } 5000 150
    Check 'VFR(평균 fps 정상) 열자마자 멈추고 시크' $ok ('보인 프레임 {0:N0} ms (막대 부호, 기대 9,500) · 슬라이더 {1:N0} ms · 길이 {2:N0}' -f $seen.Ms, $range.Current.Value, $range.Current.Maximum)

    # ---- 열리지만 프레임이 없는 파일 (2026-12-12 GPT-6.3 Astra 리뷰 P2) ----
    # 위 단계가 남긴 화면(9,500 ms 프레임 — 막대 부호를 읽을 수 있다)을 보는 채로 연다. 소스를 내릴 때 화면·박스·상태 칸을 지우고,
    # 첫 프레임부터 못 읽으면 '재생 완료'가 아니라 못 읽었다고 알려야 한다. 끝 뒤 다시 재생해도 같은 알림
    $before = Get-ShownFrameMs $zone
    $video4 = New-TestVideo (Join-Path $PSScriptRoot 'media\noframes.avi')
    $name4 = Split-Path $video4 -Leaf
    Open-VideoFile $root $video4
    $want4 = "프레임을 읽지 못했습니다 — 영상이 비었거나 디코딩할 수 없습니다: $name4"
    $ok = WaitFor { (& $status0) -eq $want4 } 10000
    Start-Sleep -Milliseconds 300   # 화면이 다시 그려질 틈
    $after = Get-ShownFrameMs $zone
    Check '프레임 없는 파일: 못 읽었다고 알림 · 앞 영상 화면·검출 수가 남지 않음' ($ok -and $before -ge 0 -and $after -eq -1 -and (NameOf $count) -eq '' -and (NameOf $play) -eq '재생') `
        ('상태={0} · 앞 영상 화면 {1:N0} ms → 연 뒤 {2} · 검출 수 칸={3} · 버튼={4}' -f (& $status0), $before, $(if ($after -lt 0) { '(막대 부호 없음)' } else { "$after ms" }), (NameOf $count), (NameOf $play))
    Click $play
    $ok = WaitFor { (& $status0) -eq $want4 -and (NameOf $play) -eq '재생' } 5000
    Check '프레임 없는 파일: 다시 재생해도 같은 알림' $ok ('상태={0} · 버튼={1}' -f (& $status0), (NameOf $play))

    # ---- 길이를 다시 재는 사이 끝에 닿음 (Debug 만 — 결함 vfr-scan-late 가 VFR 로 드러난 뒤의 다시 재기를 파일 끝에 닿을 때까지 미룬다) ----
    # 다시 잰 길이(23,967)가 메타데이터(24,000)보다 짧아 슬라이더 최댓값이 줄면 끝에 서 있던 값도 따라 준다. 예전엔 그 값 바뀜을 사용자가 옮긴 것으로 받아
    # 끝 자리로 시크해 '재생 완료'가 풀렸고, 재생하면 처음부터가 아니라 그 끝을 다시 읽었다 (2026-12-19 셋째 리뷰 — 평소엔 긴 파일에서 재는 동안 끝에 닿을 때)
    if ($ExeDir -notlike '*\bin\Debug\*') {
        Note 'VFR 길이를 다시 재는 사이 끝에 닿음' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    }
    else {
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'vfr-scan-late'
        $root = $proc.Root
        $status = ById $root 'Txt_Status'
        $play = ById $root 'Btn_PlayPause'
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $video5 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr_cfrmeta.mp4')
        Open-VideoFile $root $video5
        $null = WaitFor { $range.Current.Value -gt 1000 } 10000
        $range.SetValue(21500)   # 끝 쪽으로 — 이 시크에서 VFR 로 드러난다(아직이면). 다시 재기는 끝에 닿을 때까지 미뤄진다
        $ended = WaitFor { (NameOf $status) -like '재생 완료*' } 15000
        $rescanned = WaitFor { [Math]::Abs($range.Current.Maximum - 23967) -lt 5 } 15000
        Start-Sleep -Milliseconds 500
        $st = NameOf $status
        Check 'VFR 길이를 다시 재는 사이 끝에 닿음 → 길이가 줄어도 재생 완료 그대로 (위치는 끝)' `
            ($ended -and $rescanned -and $st -like '재생 완료*' -and (NameOf $play) -eq '재생' -and [Math]::Abs($range.Current.Value - $range.Current.Maximum) -lt 1) `
            ('끝 {0} · 다시 잼 {1} · 상태={2} · 버튼={3} · 위치 {4:N0} / {5:N0} ms' -f $ended, $rescanned, $st, (NameOf $play), $range.Current.Value, $range.Current.Maximum)
        Click $play
        $ok = WaitFor { $range.Current.Value -lt 3000 -and (NameOf $play) -eq '일시정지' } 5000
        Check 'VFR 길이를 다시 재는 사이 끝에 닿음 → 그 뒤 재생하면 처음부터' $ok ('위치 {0:N0} ms · 버튼 {1} · 상태={2}' -f $range.Current.Value, (NameOf $play), (NameOf $status))

        # ---- 길이를 모르는 동안 멈춤 · 길이 분석이 멈춘 뒤에 끝남 (Debug 만 — 결함 scan-late 가 길이 분석의 끝을 재생을 멈춘 뒤로 미룬다: 분석이 수 초 걸리는 긴 녹화처럼) ----
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'scan-late'
        $root = $proc.Root
        $status = ById $root 'Txt_Status'
        $play = ById $root 'Btn_PlayPause'
        $time = ById $root 'Txt_Time'
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $video6 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr60_nodur.webm')
        Open-VideoFile $root $video6
        $at3 = WaitFor { (NameOf $time) -like '00:03 / --:--' } 15000 20
        Click $play
        $paused = WaitFor { (NameOf $play) -eq '재생' } 3000
        Start-Sleep -Milliseconds 300
        $t1 = NameOf $time
        $t1ms = if ($t1 -match '^00:(\d\d)\.(\d) ') { [int]$Matches[1] * 1000 + [int]$Matches[2] * 100 } else { -1 }
        Check '길이를 모르는 동안 멈춤 → 시각 칸은 멈춘 프레임의 시각 (00:03.x / --:--)' ($at3 -and $paused -and $t1 -match '^00:0[34]\.\d / --:--$') `
            "3초 지남 $at3 · 멈춤 $paused · 시각='$t1' · 상태='$(NameOf $status)'"
        $scanned = WaitFor { [Math]::Abs($range.Current.Maximum - 20000) -lt 300 } 15000
        Start-Sleep -Milliseconds 300
        $t2 = NameOf $time
        $v = $range.Current.Value
        # 잰 길이는 마지막 프레임까지라 20초보다 조금 짧다(19,983 ms → 00:19.9)
        Check '길이 분석이 멈춘 뒤 끝남 → 시각 칸 · 슬라이더가 멈춘 프레임 자리 (00:03.x / 00:19.9)' `
            ($scanned -and $t1ms -gt 0 -and $t2 -match '^00:0[34]\.\d / 00:(19\.9|20\.0)$' -and $t2.Substring(0, 7) -eq $t1.Substring(0, 7) -and [Math]::Abs($v - $t1ms) -lt 150 -and (NameOf $play) -eq '재생') `
            ('길이 {0} ({1:N0} ms) · 시각=''{2}'' (멈췄을 때 ''{3}'') · 슬라이더 {4:N0} ms · 버튼 {5}' -f $scanned, $range.Current.Maximum, $t2, $t1, $v, (NameOf $play))

        # ---- 길이 분석이 다른 알림 아래에서 끝남 (Debug 만 — file-loop-throw 가 3초에서 재생을 멈추며 상태바를 오류 알림으로 덮고, scan-late 가 분석을 멈춘 뒤 1초에 끝낸다) ----
        # 오류 알림은 덮은 문구('분석 중(재생 가능)')를 받아 두었다가 다시 재생할 때 되돌린다 — 분석이 끝나면 그것도 바뀌어 있어야 한다 (2026-12-24 코드 리뷰 7번)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'scan-late,file-loop-throw'
        $root = $proc.Root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $video6b = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr60_nodur.webm')
        $name6b = Split-Path $video6b -Leaf
        Open-VideoFile $root $video6b
        $analyzing = WaitFor { (NameOf $status) -eq "분석 중(재생 가능): $name6b" } 5000 20
        $faulted = WaitFor { (NameOf $status) -like '재생 중 오류로 멈췄습니다*' } 15000 20
        $unknown = $range.Current.Maximum -le 1   # 아직 길이를 모른다 — 알림이 '분석 중' 문구를 덮었다
        $scanned = WaitFor { [Math]::Abs($range.Current.Maximum - 20000) -lt 300 } 15000
        Start-Sleep -Milliseconds 300
        $kept = (NameOf $status) -like '재생 중 오류로 멈췄습니다*'
        Click $play
        $null = WaitFor { (NameOf $status) -notlike '재생 중 오류*' } 5000 20
        Start-Sleep -Milliseconds 700
        $st = NameOf $status
        Check '길이 분석이 오류 알림 아래에서 끝남 → 다시 재생해 알림이 걷히면 파일 이름 (끝난 분석의 진행 문구가 되살아나지 않음)' `
            ($analyzing -and $faulted -and $unknown -and $scanned -and $kept -and $st -eq "파일: $name6b" -and (NameOf $play) -eq '일시정지') `
            "분석 중 $analyzing · 오류 알림 $faulted (그때 길이 모름 $unknown) · 분석 끝 $scanned · 알림 그대로 $kept · 다시 재생 뒤 상태='$st' · 버튼 $(NameOf $play)"

        # ---- 재생 중 옮긴 곳에서 VFR 로 드러나 다시 시크하는 사이 일시정지 · [정밀 분석] (Debug 만 — 결함 vfr-reseek-late 가 첫 프레임 전에 시크를 기다리고,
        #      다시 시크를 걸기 직전에 멈추기를 1.5초까지 기다린다. 평소엔 그 한 프레임을 읽는 사이) ----
        # 시크를 꺼낸 뒤라 누를 때 시크 대기는 없다. 예전엔 다시 시크가 한 장 보기를 멈춘 채 옮겼을 때만 다시 걸어, 루프는 시크만 다시 걸어 둔 채 멈춰
        # 화면이 옮기기 전(여기선 첫 프레임 전이라 빈 화면)에 머물고, [정밀 분석]은 10초 기다리다 '시크한 위치를 아직 읽는 중'으로 그만뒀다 (2026-12-19 다섯째 리뷰 MH3)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'vfr-reseek-late'
        $root = $proc.Root
        $status = ById $root 'Txt_Status'
        $play = ById $root 'Btn_PlayPause'
        $zone = ById $root 'ZoneLayer'
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $video7 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr_cfrmeta.mp4')
        foreach ($how in @('일시정지', '정밀 분석')) {
            Open-VideoFile $root $video7
            $opened = WaitFor { [Math]::Abs($range.Current.Maximum - 24000) -lt 5 } 5000   # 메타데이터 길이 — 아직 VFR 을 모른다
            $range.SetValue(9200)   # 재생 중 · 첫 프레임 전 — VFR 을 알아보기 전의 프레임 시크라 선 곳이 목표가 아니다(그 자리에서 VFR 로 드러나 다시 시크한다)
            Start-Sleep -Milliseconds 300
            if ($how -eq '일시정지') {
                Click $play
                $seen = @{ Ms = -1 }
                $ok = WaitFor { $seen.Ms = Get-ShownFrameMs $zone; $seen.Ms -eq 9500 -and [Math]::Abs($range.Current.Value - 9500) -le 1 } 5000 150
                Check 'VFR 로 드러난 시크를 다시 거는 사이 일시정지 → 목표 자리의 프레임을 보임 (9,500 ms)' ($opened -and $ok -and (NameOf $play) -eq '재생') `
                    ('보인 프레임 {0} (막대 부호, 기대 9,500) · 슬라이더 {1:N0} ms · 버튼 {2} · 상태={3}' -f $(if ($seen.Ms -lt 0) { '(없음)' } else { '{0:N0} ms' -f $seen.Ms }), $range.Current.Value, (NameOf $play), (NameOf $status))
            }
            else {
                Click (ById $root 'Btn_Sahi')
                $done = WaitFor { $s = NameOf $status; $s -like '정밀 분석 완료*' -or $s -like '시크한 위치를 아직 읽는 중*' } 15000
                $st = NameOf $status
                Check 'VFR 로 드러난 시크를 다시 거는 사이 [정밀 분석] → 목표 자리의 프레임을 분석 (00:09.5)' ($opened -and $done -and $st -match '^정밀 분석 완료: \d+개 \(00:09\.5\)$') `
                    "상태='$st' · 슬라이더 $([int]$range.Current.Value) ms"
            }
        }

        # ---- 멈춘 채 옮긴 한 장을 읽는 사이 길이 다시 재기가 끝남 (Debug 만 — 결함 step-read-late 가 한 장 보기의 읽기를 2.5초 늦추고, VFR 로 드러난 뒤의
        #      길이 다시 재기를 그 읽기가 붙들린 동안으로 미룬다: VFR 을 멀리 grab 으로 따라가는 사이에 끝나는 것처럼) ----
        # 예전엔 길이를 쓰며 '멈춰 있으면 엄지를 보이는 프레임 자리로' 옮겨, 한 장이 나올 때까지 슬라이더가 옮기기 전 자리를 가리켰다 (2026-12-19 다섯째 리뷰 '봐 줄 것' ②)
        Stop-DetectView $proc
        $proc = $null
        $proc = Start-DetectView $ExeDir -Faults 'step-read-late'
        $root = $proc.Root
        $status = ById $root 'Txt_Status'
        $play = ById $root 'Btn_PlayPause'
        $zone = ById $root 'ZoneLayer'
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        $video8 = New-TestVideo (Join-Path $PSScriptRoot 'media\vfr_cfrmeta.mp4')
        Open-VideoFile $root $video8
        $null = WaitFor { $range.Current.Value -gt 1500 } 10000   # 재생 0.4초쯤 VFR 로 알아본다 — 길이 다시 재기는 미뤄져 있다
        Click $play
        $paused = WaitFor { (NameOf $play) -eq '재생' } 2000
        Start-Sleep -Milliseconds 200
        $before = [double]$range.Current.Value
        $range.SetValue(9200)
        $low = @{ Min = [double]::MaxValue }
        $seen = @{ Ms = -1 }
        $ok = WaitFor { $v = [double]$range.Current.Value; if ($v -lt $low.Min) { $low.Min = $v }; $seen.Ms = Get-ShownFrameMs $zone; $seen.Ms -eq 9500 } 10000 50
        $rescanned = [Math]::Abs($range.Current.Maximum - 23967) -lt 5
        Check '멈춘 채 옮긴 한 장을 읽는 사이 길이가 바뀜 → 슬라이더가 옛 프레임 자리로 돌아가지 않음' `
            ($paused -and $ok -and $rescanned -and $low.Min -ge 9100 -and [Math]::Abs($range.Current.Value - 9500) -le 1) `
            ('옮기기 전 {0:N0} ms · 옮긴 뒤 가장 낮은 값 {1:N0} ms · 보인 프레임 {2:N0} ms · 슬라이더 {3:N0} / 길이 {4:N0} ms (다시 잼 {5})' -f $before, $low.Min, $seen.Ms, $range.Current.Value, $range.Current.Maximum, $rescanned)
    }
}
catch { Check '예외' $false (Format-Error $_) }
finally { Stop-DetectView $proc; Remove-TestVideos }

Complete-Test

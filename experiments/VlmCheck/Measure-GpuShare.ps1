# VLM 이 앱과 GPU 를 나눠 쓸 때 — 배포본 재생 처리 FPS 를 기준선 → VLM(GPU) 부하 → VLM(CPU) 부하 → 기준선 순으로 잰다 (2026-11-07, README 결과 6)
#
#   pwsh experiments\VlmCheck\Measure-GpuShare.ps1 [-ExeDir publish] [-Video publish\test1.mp4] [-Runs 3] [-Seconds 15] [-Models qwen3.5:4b,qwen4:35b-a3b] [-Modes gpu]
#
# 12-05(결과 16): 모델 여럿을 차례로 재고(-Models), CPU 단계를 뺄 수 있게(-Modes — 21 GiB 모델을 CPU 로 돌리는 건 의미가 없다) 했다.
# -MainGpu 로 VLM 을 올릴 GPU 를 고른다. 단계마다 GPU 별 사용률·메모리를 1초마다 적어(nvidia-smi -l 1) 요약한다 — 데스크탑이 같은 GPU 두 장이 되며 앱이 어느 장에서 도는지 이것으로 본다.
#
# 필요: Ollama 가 떠 있고 qwen3.5:4b 를 받아 둠 · uv(파이썬 3.12) · out\cases\P7\crop.jpg(make_cases.py) ·
#       배포본과 테스트 영상(worktree 에선 publish 연결 — CLAUDE.md '빌드 · 배포'). 상대 경로는 저장소 루트 기준.
# 앱 창이 실행마다 떴다 닫힌다(tests\ui\Measure-Fps.ps1 — 3단계 × Runs 번 + 기준선 둘). 전원을 연결해 둔다.
# VLM 은 쉬지 않고 부른다 — 실제 앱(유고 후보 하나에 한 번)보다 훨씬 나쁜 조건이다.
param(
    [string]$ExeDir = 'publish',
    [string]$Video = 'publish\test1.mp4',
    [int]$Runs = 3,
    [int]$Seconds = 15,
    [string[]]$Models = @('qwen3.5:4b'),
    [string[]]$Modes = @('gpu', 'cpu'),
    [int]$MainGpu = -1   # Ollama 의 main_gpu — 모델을 올릴 GPU(-1 = Ollama 가 정함. 12-05: 앱은 GPU 0 에서 돈다)
)
$ErrorActionPreference = 'Continue'
# pwsh -File 로 부르면 '-Models a,b' 가 배열이 아니라 글자 하나로 온다(12-05 한 번 — 없는 모델 이름이라 부하 없이 지나갔다) → 쉼표로 다시 나눈다
$Models = @($Models | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$Modes = @($Modes | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
function Abs([string]$p) { if ([IO.Path]::IsPathRooted($p)) { $p } else { Join-Path $repo $p } }
$fpsScript = Join-Path $repo 'tests\ui\Measure-Fps.ps1'
$fpsArgs = @('-ExeDir', (Abs $ExeDir), '-Video', (Abs $Video), '-Runs', $Runs, '-Seconds', $Seconds)
$work = Join-Path ([IO.Path]::GetTempPath()) "vlm_gpu_share_$PID"
New-Item $work -ItemType Directory -Force | Out-Null

# 함수 이름을 'Measure' 로 두면 PowerShell 기본 별칭 measure(Measure-Object)가 먼저 잡혀 아무것도 재지 않고 지나간다 (11-07 한 번 그랬다)
function Run-Fps([string]$tag) {
    "==== $tag ($(Get-Date -Format HH:mm:ss))"
    $smi = Join-Path $work ('smi_' + ($tag -replace '[^\w.]', '_') + '.csv')
    $s = Start-Process nvidia-smi -ArgumentList '--query-gpu=index,utilization.gpu,memory.used', '--format=csv,noheader,nounits', '-l', '1' `
        -RedirectStandardOutput $smi -PassThru -WindowStyle Hidden
    & pwsh -NoProfile -File $fpsScript @fpsArgs 2>&1 | Where-Object { $_ -match 'FPS' }
    Stop-Process -Id $s.Id -Force -ErrorAction SilentlyContinue
    Gpu-Summary $smi
}
# 표본에는 앱을 띄우고 닫는 사이도 섞인다 — 사용률은 중앙과 90% 분위를 같이 본다
function Gpu-Summary([string]$csv) {
    if (-not (Test-Path $csv)) { return }
    $rows = Get-Content $csv | ForEach-Object {
        $f = $_ -split ',\s*'
        if ($f.Count -ge 3 -and $f[1] -match '^\d+$') { [pscustomobject]@{ I = [int]$f[0]; U = [int]$f[1]; M = [int]$f[2] } }
    }
    foreach ($g in ($rows | Group-Object I | Sort-Object Name)) {
        $u = @($g.Group.U | Sort-Object)
        $m = ($g.Group.M | Measure-Object -Maximum).Maximum
        $p90 = $u[[Math]::Min($u.Count - 1, [int][Math]::Floor($u.Count * 0.9))]
        "  GPU $($g.Name): 사용률 중앙 $($u[[int][Math]::Floor($u.Count / 2)])% · 90% 분위 $p90% · 메모리 최대 $m MiB ($($u.Count) 표본)"
    }
}
function Gpu-Memory { try { (nvidia-smi --query-gpu=memory.used --format=csv,noheader) -join ' / ' } catch { '?' } }

$version = try { (Invoke-RestMethod http://127.0.0.1:11434/api/version -TimeoutSec 3).version } catch { $null }
if (-not $version) { 'Ollama 가 떠 있지 않다 — 먼저 띄운다'; exit 1 }
"Ollama $version · GPU 메모리 $(Gpu-Memory)"
Run-Fps '기준선 1'
$image = Join-Path $PSScriptRoot 'out\cases\P7\crop.jpg'
foreach ($model in $Models) {
    foreach ($mode in $Modes) {
        $name = ($model -replace '[^\w.-]', '_') + "_$mode"
        $stop = Join-Path $work "stop_$name"
        $log = Join-Path $work "load_$name.txt"
        $p = Start-Process uv -ArgumentList @('run', '--no-project', '--python', '3.12', 'python', (Join-Path $PSScriptRoot 'gpu_load.py'), $mode, $stop, $log, $image, $model, $MainGpu) -PassThru -WindowStyle Hidden
        # 모델을 올리고 부하가 자리 잡게 — 예전엔 20초를 기다렸는데 큰 모델(qwen4 올리기 27초)은 모자라 첫 호출 뒤 한 번 더 답할 때까지(최대 4분) 기다린다
        $t0 = Get-Date
        while (((Get-Date) - $t0).TotalSeconds -lt 240 -and -not ((Test-Path $log) -and @(Get-Content $log).Count -ge 2)) { Start-Sleep -Seconds 2 }
        if (-not ((Test-Path $log) -and @(Get-Content $log).Count -ge 1)) {
            "  ($model $mode — VLM 이 4분 안에 한 번도 답하지 않아 이 단계를 건너뛴다: 모델 이름 · Ollama 를 본다)"
            New-Item $stop -ItemType File -Force | Out-Null
            if (-not $p.HasExited) { $p.Kill($true) }
            continue
        }
        "  ($model $mode 부하 중 GPU 메모리 $(Gpu-Memory))"
        Run-Fps "VLM $model $mode 부하 중"
        New-Item $stop -ItemType File -Force | Out-Null
        $p.WaitForExit(300000) | Out-Null
        if (Test-Path $log) { Get-Content $log -Encoding utf8 | Select-Object -Last 1 }
    }
}
Run-Fps '기준선 2'
"VLM 호출 기록: $work"

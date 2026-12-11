# 학습 → 시험 세트 평가를 GPU 하나에 줄 세워 돌린다 (experiments/PixelRule — 설명은 README.md).
#   pwsh experiments\PixelRule\Run-Chain.ps1 -Gpu 1 -Runs "xs_video,s_video" [-StepEval]
# 실행 이름은 <크기>_<방식> (xs_video = XS · 한 장씩 쓰기). 끊기면 같은 명령으로 다시 돌린다 —
# 끝난 학습(TRAIN_DONE)·평가(final_test.json)는 건너뛰고, 하다 만 학습은 ckpt.pt 에서 잇는다.
# 목록은 문자열 하나로 받는다(pwsh -File 에 배열 인자를 주면 한 문자열로 넘어온다 — 루트 CLAUDE.md '도구 사용 주의').
param(
    [Parameter(Mandatory)][int]$Gpu,
    [Parameter(Mandatory)][string]$Runs,
    [int]$Batch = 256,
    [int]$Steps = 40000,
    [int]$DecayFrom = 20000,
    [switch]$StepEval   # 학습 도중 평가에 장별 정확도(ps_*)도 남긴다 — 한 장씩 쓰기만 (학습 자체는 같다)
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
# 파이썬이 UTF-8 로 내는 글자를 pwsh 가 그대로 받아 로그에 쓰게 (안 맞추면 한국어가 깨진다)
try { [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false) } catch { }
$py = Join-Path $PSScriptRoot '.venv\Scripts\python.exe'
# 한 걸음의 배치를 몇 조각으로 나눌지 — 16 GB GPU 에 맞춘 값이다(한 조각이 XS 128쌍 · S 64쌍 = 8.8 GiB). 두 방식에 같은 값을 써야 견줄 수 있다
$accumOf = @{ xs = 2; s = 4 }
foreach ($name in $Runs.Split(',')) {
    $name = $name.Trim()
    $size, $arm = $name.Split('_')
    if (-not $accumOf.ContainsKey($size)) { throw "크기 '$size' 의 조각 수를 모른다 — `$accumOf 에 더한다" }
    $run = "out\runs\$name"
    New-Item -ItemType Directory -Force $run | Out-Null
    $more = @(if ($StepEval -and $arm -eq 'video') { '--step-eval' })   # @( ) 로 감싼다 — 안 감싸면 문자열 하나가 돼 @more 가 글자 단위로 흩는다
    if (-not (Test-Path "$run\TRAIN_DONE")) {
        & $py -X utf8 -u train.py train --arm $arm --size $size.ToUpper() --gpu $Gpu --batch $Batch --accum $accumOf[$size] --steps $Steps --decay-from $DecayFrom @more --out $run *>> "$run\train.log"
        if ($LASTEXITCODE -ne 0) { throw "$name 학습 실패 (exit $LASTEXITCODE) — $run\train.log" }
    }
    if (-not (Test-Path "$run\final_test.json")) {
        & $py -X utf8 -u train.py eval --run $run --scenes out\sets\test.jsonl --labels out\sets\test.labels.jsonl --gpu $Gpu *>> "$run\eval.log"
        if ($LASTEXITCODE -ne 0) { throw "$name 평가 실패 (exit $LASTEXITCODE) — $run\eval.log" }
    }
    "$(Get-Date -Format 'HH:mm:ss') $name 끝"
}

# 추론 장치(GPU ↔ TensorRT ↔ NPU) 전환 UI 테스트 — 파일 이름은 NPU 만 있던 때 그대로
#   1) 최소 폭(900)에서 조작 요소가 모두 창 안에 보이는지 (2026-11-01 개편부터 왼쪽 패널 — 예전 가로 툴바는 줄바꿈)
#   2) 툴바 "추론"에서 NPU 선택 → 상태바 진행 표시 → 제목이 NPU 로 → 파일 재생(속도·검출)
#      → 재생 중 GPU 로 되돌리기 → 다시 NPU(캐시) — 재생은 끊기지 않아야 한다.
#      NPU 를 준비하는 동안(① 짝 모델 확인 · ② EP 준비) 창이 멈추지 않는지도 본다 — UI 스레드 응답 시간 (이슈 #4)
#   2b) TensorRT (2026-11-08 — NVIDIA TensorRT for RTX, FP16 짝 best.fp16.onnx): 지금 장치(NPU 를 거쳤으면 NPU)에서 곧바로 TensorRT →
#      창 응답·엔진 캐시 키 → 재생(속도·검출) → 멈춘 프레임 두 곳의 검출 수를 GPU 와 견줌 → SAHI(다른 스레드의 추론) →
#      재생 중 다시 TensorRT(캐시 — '엔진 만드는 중'이 없어야 한다)
#   3) 실패 경로: 짝 모델 없음 · 다른 모델의 짝 · FP32 를 짝 이름으로 — NPU·TensorRT 각각. 항목이 막히고 사유가 툴팁에, GPU 에 머문다.
#      exe 폴더를 하드 링크로 본뜬 옆 폴더(<exe 폴더>.npu-test)에서 파일을 바꾼다 — 원래 폴더(배포 폴더 포함)는 건드리지 않는다
#   3b) 켤 때 확인한 뒤 짝을 바꾸고 고르면 다시 확인해 막는다 (2026-12-14 — 고를 땐 시작 때의 확인을 다시 쓰되 두 파일의 크기·수정 시각이 바뀌면 다시 확인, TensorRT 로 본다)
#   4) 준비하는 사이 다른 장치를 골랐는데 앞 준비가 실패 (2026-11-25 — Debug 빌드의 결함 주입 trt-prep-fail: TensorRT 준비가 2.5초 뒤 실패):
#      GPU 로 물린 뒤엔 실패 문구가 뜨지 않고 선택이 GPU 그대로, 물리지 않은 준비의 실패는 그대로 알린다
#   4b) 정밀 분석(SAHI) 중에 추론 장치가 바뀜 (2026-12-18 리뷰 25번 — Debug 빌드의 결함 주입 sahi-wait-swap: 분석이 검출 한 번을 마친 뒤 장치가 바뀔 때까지 기다린다):
#      멈춘 화면에서 [정밀 분석] → 그사이 TensorRT 를 고름 → 바뀐 것을 알아보고 처음부터 다시 분석한다(상태바에 알림 — 예전엔 한 결과에 두 장치의 검출이 섞였다)
#   5) 기본 장치(2026-12-06): 인자 없이 띄우면 TensorRT 를 쓸 수 있을 때 TensorRT 로, --gpu 면 GPU 그대로 (다른 테스트는 모두 --gpu 로 띄운다 — Common.ps1 Start-DetectView)
#      + 같은 GPU 가 두 장인 PC 에선 추론(TensorRT · DirectML)이 앱이 고른 GPU 한 장에서 도는지 — 앱의 GPU 메모리가 다른 장에 잡히면 안 된다 (2026-12-18)
#   NPU(AMD Ryzen AI · VitisAI)가 없는 PC 거나 짝 모델이 없으면 2) 는, NVIDIA RTX 가 아니거나 FP16 짝이 없으면 2b) 는 [INFO] 로 건너뛴다
#   (1)·3) 은 둘 없이도 돈다)
#
#   pwsh tests\ui\Test-NpuSwitch.ps1                              # bin\Debug 빌드
#   pwsh tests\ui\Test-NpuSwitch.ps1 -ExeDir publish      # 배포본 (짝은 tools\Make-NpuModel.ps1 -Model publish\best.onnx)
#   pwsh tests\ui\Test-NpuSwitch.ps1 -ColdCancel                  # + NPU 컴파일 캐시를 지우고 컴파일 도중 취소 (2분 넘게 걸림)
param(
    [string]$ExeDir,
    [string]$Video,          # 생략 시 publish\test1.mp4
    [switch]$ColdCancel
)
. (Join-Path $PSScriptRoot 'Common.ps1')

$ExeDir = Resolve-ExeDir $ExeDir
$given = @($Video)
if (-not $Video) { $Video = Join-Path $RepoRoot 'publish\test1.mp4' }
Confirm-TestVideos '추론 장치 전환' $Video $given   # 기본 영상이 없으면 [INFO] 로 건너뛰고 끝낸다 (Common.ps1)
$Video = New-TestVideo $Video   # 임시 폴더의 하드 링크 — 원본 영상 옆의 파일을 읽거나 건드리지 않는다 (Common.ps1)

if (-not ('DetectViewTest.Window' -as [type])) {
    Add-Type -Namespace DetectViewTest -Name Window -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int ht, bool repaint);
'@
}

# UI 스레드 응답 시간 (이슈 #4). 스크립트는 한 스레드라 전환을 기다리며 따로 잴 수 없어서, C# 스레드 둘이 50 ms 마다 잰다:
#  - WM_NULL: SendMessageTimeout 왕복 — 창 스레드가 보낸 메시지를 처리할 때까지
#  - UIA: WPF 요소의 Name 읽기 — WPF 는 UIA 요청을 Dispatcher 로 UI 스레드에서 답하므로 Dispatcher 가 막힌 시간이 그대로 보인다
# 둘 다 보는 이유: COM 대기(EP 카탈로그 조회 등) 중에도 창 스레드는 보낸 메시지를 가끔 처리해서 WM_NULL 엔 멈춤의 일부만 보인다.
# Mark() 를 부르면 그때까지의 최대·횟수·실패를 따로 남긴다 — ①② 와 ③(컴파일, CPU 를 많이 씀)을 나눠 보려고
$latencyType = 'DetectViewTest.UiLatency' -as [type]
if ($latencyType -and -not $latencyType.GetField('MarkUiaCount')) {
    # Add-Type 으로 만든 형식은 세션이 끝날 때까지 바꿀 수 없다 — 옛 판이 남은 세션에선 새 필드가 $null 로 읽혀 판정이 엉뚱하게 실패한다
    throw '이 PowerShell 세션에 옛 DetectViewTest.UiLatency 가 남아 있음 — 새 세션(pwsh tests\ui\Test-NpuSwitch.ps1)에서 돌릴 것'
}
if (-not $latencyType) {
    Add-Type -TypeDefinition @'
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace DetectViewTest
{
    // Windows PowerShell 5.1 의 Add-Type(C# 5)로도 컴파일되게 옛 문법만 쓴다. UIA 는 리플렉션으로 부른다 —
    // -ReferencedAssemblies 를 주면 PowerShell 7 은 기본 .NET 참조를 빼서(이름도 5.1 과 다르다) 두 판에 같이 맞추기 번거롭다
    public sealed class UiLatency
    {
        [DllImport("user32.dll")]
        private static extern IntPtr SendMessageTimeoutW(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeoutMs, out IntPtr result);
        private const uint SMTO_ABORTIFHUNG = 0x0002;

        private readonly IntPtr _hwnd;
        private readonly object _probe;          // System.Windows.Automation.AutomationElement
        private readonly MethodInfo _getValue;   // AutomationElement.GetCurrentPropertyValue(AutomationProperty)
        private readonly object[] _nameArg;      // { AutomationElement.NameProperty }
        private readonly int _intervalMs;
        private readonly object _gate = new object();
        private readonly Stopwatch _clock = new Stopwatch();
        private volatile bool _stop;
        private long _wmSince, _uiaSince;   // 진행 중인 호출의 시작 (Stopwatch 틱, 0 = 없음). _gate 안에서
        private Thread _wmThread, _uiaThread;

        public double WmNullMaxMs, UiaMaxMs;
        public int WmNullCount, UiaCount, WmNullFailures, UiaFailures;
        public bool Marked;
        public double MarkAtMs, MarkWmNullMaxMs, MarkUiaMaxMs;
        public int MarkWmNullCount, MarkUiaCount, MarkWmNullFailures, MarkUiaFailures;

        public UiLatency(IntPtr hwnd, object probe, int intervalMs)
        {
            _hwnd = hwnd; _probe = probe; _intervalMs = intervalMs;
            Type t = probe.GetType();
            object nameProperty = t.GetField("NameProperty", BindingFlags.Public | BindingFlags.Static).GetValue(null);
            _getValue = t.GetMethod("GetCurrentPropertyValue", new Type[] { nameProperty.GetType() });
            _nameArg = new object[] { nameProperty };
        }

        public void Start()
        {
            _clock.Start();
            _wmThread = new Thread(LoopWmNull); _wmThread.IsBackground = true; _wmThread.Start();
            _uiaThread = new Thread(LoopUia); _uiaThread.IsBackground = true; _uiaThread.Start();
        }

        // 그때까지의 최대·횟수·실패를 남긴다 (처음 한 번만). 아직 답이 없는 호출은 지금까지 기다린 시간을 최대에 넣는다 —
        // 멈춤이 막 풀려 답이 오는 중일 때 불러도 그 멈춤을 놓치지 않게. 횟수는 끝난 호출만 센다 (0 이면 그 구간을 재지 못한 것)
        public void Mark()
        {
            lock (_gate)
            {
                if (Marked) return;
                Marked = true;
                long now = Stopwatch.GetTimestamp();
                MarkAtMs = _clock.Elapsed.TotalMilliseconds;
                MarkWmNullMaxMs = Math.Max(WmNullMaxMs, _wmSince != 0 ? Ms(now - _wmSince) : 0);
                MarkUiaMaxMs = Math.Max(UiaMaxMs, _uiaSince != 0 ? Ms(now - _uiaSince) : 0);
                MarkWmNullCount = WmNullCount;
                MarkUiaCount = UiaCount;
                MarkWmNullFailures = WmNullFailures;
                MarkUiaFailures = UiaFailures;
            }
        }

        // 끝나지 않는 호출(창이 아주 오래 멈춤)은 기다린 만큼을 실패로 센다 — 테스트가 여기서 멈추지 않게. 여러 번 불러도 된다
        public void Stop()
        {
            _stop = true;
            if (_wmThread != null) _wmThread.Join(15000);
            if (_uiaThread != null) _uiaThread.Join(15000);
            lock (_gate)
            {
                long now = Stopwatch.GetTimestamp();
                if (_wmSince != 0) { Add(true, Ms(now - _wmSince), false); _wmSince = 0; }
                if (_uiaSince != 0) { Add(false, Ms(now - _uiaSince), false); _uiaSince = 0; }
            }
            Mark();   // Mark 없이 끝났으면 전체가 곧 그 구간이다
        }

        private void LoopWmNull()
        {
            while (!_stop)
            {
                long t0 = Begin(true);
                IntPtr r;
                // 실패(0) = 10초 안에 답이 없거나, 5초 넘게 메시지를 안 받아 '응답 없음'으로 보여 바로 돌아옴(SMTO_ABORTIFHUNG)
                bool ok = SendMessageTimeoutW(_hwnd, 0, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 10000, out r) != IntPtr.Zero;
                End(true, t0, ok);
                Thread.Sleep(_intervalMs);
            }
        }

        private void LoopUia()
        {
            while (!_stop)
            {
                long t0 = Begin(false);
                bool ok = true;
                try { _getValue.Invoke(_probe, _nameArg); }
                catch (Exception) { ok = false; }
                End(false, t0, ok);
                Thread.Sleep(_intervalMs);
            }
        }

        private long Begin(bool wmNull)
        {
            long t = Stopwatch.GetTimestamp();
            lock (_gate) { if (wmNull) _wmSince = t; else _uiaSince = t; }
            return t;
        }

        // 기록과 '진행 중' 지우기를 한 락 안에서 — 그 사이에 Mark 가 끼면 둘 다 못 보고 놓친다
        private void End(bool wmNull, long t0, bool ok)
        {
            double ms = Ms(Stopwatch.GetTimestamp() - t0);
            lock (_gate)
            {
                if (wmNull) { if (_wmSince != t0) return; _wmSince = 0; }   // Stop 이 이미 실패로 셌다
                else { if (_uiaSince != t0) return; _uiaSince = 0; }
                Add(wmNull, ms, ok);
            }
        }

        private void Add(bool wmNull, double ms, bool ok)
        {
            if (wmNull) { WmNullCount++; if (!ok) WmNullFailures++; if (ms > WmNullMaxMs) WmNullMaxMs = ms; }
            else { UiaCount++; if (!ok) UiaFailures++; if (ms > UiaMaxMs) UiaMaxMs = ms; }
        }

        private static double Ms(long ticks) { return ticks * 1000.0 / Stopwatch.Frequency; }
    }
}
'@
}

# 기준: 고치기 전엔 ② 가 UI 스레드에서 EP 카탈로그를 조회해(한 번에 수 초) 그동안 Dispatcher 가 내내 막혔다. 같은 조회를
# 보이지 않는 WPF 창의 Dispatcher 스레드에서 하고 이 도우미로 재 보면(2026-10-31, 콘솔·PowerShell 7/5.1) UI 스레드에서는 UIA 가 조회 시간
# 그대로 4~11초, WM_NULL 은 최대 0.7~3.2초, 스레드 풀로 옮기면 둘 다 최대 2~12 ms. 앱에서 이슈 #4 가 잰 창 응답은 0.4~0.5초였다.
# 선은 둘 다 250 ms — 이슈의 0.4~0.5초는 걸리고, 재생 중 프레임 그리기·장치 바꿔 끼우기(_yoloLock)가 섞이는 수십 ms 는 지나가게.
# 앱으로는 아직 재지 않은 선이다 — 옛·새 빌드로 이 테스트를 돌려 맞출 것
$MaxWmNullMs = 250
$MaxUiaMs    = 250

function Start-UiLatency($Proc, $Probe) {
    $l = [DetectViewTest.UiLatency]::new($Proc.MainWindowHandle, [System.Windows.Automation.AutomationElement]$Probe, 50)
    $l.Start()
    return $l
}

# -Mark: Mark() 까지(①②)의 최대·횟수. 없으면 잰 동안 전체
function Format-UiLatency($L, [switch]$Mark) {
    if ($Mark) {
        'WM_NULL 최대 {0:F0} ms ({1}회, 응답 없음 {2}) · UIA 최대 {3:F0} ms ({4}회, 실패 {5}) — 처음 {6:F1}초, 기준 {7} · {8} ms' -f `
            $L.MarkWmNullMaxMs, $L.MarkWmNullCount, $L.MarkWmNullFailures, $L.MarkUiaMaxMs, $L.MarkUiaCount, $L.MarkUiaFailures,
            ($L.MarkAtMs / 1000), $MaxWmNullMs, $MaxUiaMs
    }
    else {
        'WM_NULL 최대 {0:F0} ms ({1}회, 응답 없음 {2}) · UIA 최대 {3:F0} ms ({4}회, 실패 {5})' -f `
            $L.WmNullMaxMs, $L.WmNullCount, $L.WmNullFailures, $L.UiaMaxMs, $L.UiaCount, $L.UiaFailures
    }
}

# ①② 구간 판정: 둘 다 한 번 이상 재었고(0회면 그 구간을 재지 못한 것 — 통과로 치지 않는다) 실패·응답 없음이 없고 최대가 선 아래
function Test-UiResponsive($L) {
    $L.MarkWmNullCount -gt 0 -and $L.MarkUiaCount -gt 0 -and
    $L.MarkWmNullFailures -eq 0 -and $L.MarkUiaFailures -eq 0 -and
    $L.MarkWmNullMaxMs -lt $MaxWmNullMs -and $L.MarkUiaMaxMs -lt $MaxUiaMs
}

# 추론 콤보 툴팁(UIA HelpText)이 채워지면 TensorRT·NPU 가능 여부 확인이 끝난 것이다 (그 전엔 툴팁이 없다 — 둘은 한 번에 채워진다)
function Wait-DeviceCheck($Root) {
    $combo = Need $Root 'InferenceSelector'
    $null = WaitFor { $h = $combo.Current.HelpText; $h -and $h -notmatch 'NPU 확인 중|TensorRT 확인 중' } 20000
    return $combo.Current.HelpText
}

# 콤보를 펼쳐 항목을 고른다. 막힌 항목이면 고르지 않고 $false
function Select-Device($Root, [string]$Name) {
    $combo = Need $Root 'InferenceSelector'
    $ec = $combo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
    $ec.Expand(); Start-Sleep -Milliseconds 300
    $item = $combo.FindFirst($Tree::Descendants, (New-Object $PC ($AE::NameProperty, $Name)))
    $enabled = $null -ne $item -and $item.Current.IsEnabled
    if ($enabled) { $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
    $ec.Collapse(); Start-Sleep -Milliseconds 200
    return $enabled
}

function Get-SelectedDevice($Root) {
    $sel = (Need $Root 'InferenceSelector').GetCurrentPattern([System.Windows.Automation.SelectionPattern]::Pattern).Current.GetSelection()
    if ($sel.Count) { $sel[0].Current.Name } else { '' }
}

# 상태바 진행 표시 (평소엔 숨겨져 UIA 트리에 없다)
function Get-DeviceStatus($Root) {
    $e = ById $Root 'Txt_Device'
    if ($e) { NameOf $e } else { '' }
}

# 제목이 $Pattern 과 맞고 진행 표시가 사라질 때까지. 그동안 본 진행 문구를 모아 돌려준다.
# $Latency 를 주면 ①② 의 문구('NPU 확인 중' · 'TensorRT 확인 중' · '… 내려받는 중')가 아닌 것을 처음 볼 때 Mark() — 그 앞이 ①②.
# ③ 문구('준비 중'·'컴파일 중'·'엔진 만드는 중')만 기다리면 캐시로 ③ 이 폴링 간격(250 ms)보다 짧을 때 그 문구를 못 보고, 바꿔 끼우기·옛 세션 놓기까지
# 끝까지 ①② 로 잡혔다 → 빈 문구(끝남)·실패 문구에서도 끊는다
function Wait-Device($Proc, $Root, [string]$Pattern, [int]$TimeoutSec, $Latency = $null) {
    $seen = [System.Collections.Generic.List[string]]::new()
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $TimeoutSec) {
        $d = Get-DeviceStatus $Root
        if ($d) { $s = $d -replace '\s*\d+초$', ''; if (-not $seen.Contains($s)) { $seen.Add($s) } }
        if ($Latency -and $d -notlike '*확인 중*' -and $d -notlike '*내려받는 중*') { $Latency.Mark() }
        $Proc.Refresh()
        if ($Proc.MainWindowTitle -match $Pattern -and -not $d) {
            return @{ Ok = $true; Seconds = $sw.Elapsed.TotalSeconds; Seen = $seen }
        }
        Start-Sleep -Milliseconds 250
    }
    return @{ Ok = $false; Seconds = $sw.Elapsed.TotalSeconds; Seen = $seen }
}

# 앱 프로세스의 어댑터(LUID)별 전용 GPU 메모리(MiB) — 성능 카운터 'GPU Process Memory'. 못 읽으면 $null
function Get-AppGpuMemory([int]$ProcId) {
    $bs = [char]92
    try { $c = Get-Counter ("{0}GPU Process Memory(pid_{1}_*){0}Dedicated Usage" -f $bs, $ProcId) -ErrorAction Stop }
    catch { return $null }
    $mem = @{}
    foreach ($s in $c.CounterSamples) {
        if ($s.InstanceName -match 'luid_0x[0-9a-f]+_0x([0-9a-f]+)') { $mem[$Matches[1]] = [double]$mem[$Matches[1]] + $s.CookedValue / 1MB }
    }
    $mem
}

# 추론이 앱이 고른 GPU 에서 도는가 (2026-12-18). 같은 GPU 가 두 장인 PC 에서 Windows ML 의 EP 장치 목록이 DXGI 순서와 달리 나온 날,
# 'PCI ID 가 같은 첫 장치'를 쓰던 앱의 추론(DirectML · TensorRT)이 바탕화면이 없는 장으로 가 '앱과 다른 장'으로 보낸 VLM 과 한 장에 올랐다.
# 그러면 앱의 GPU 메모리가 두 장에 나뉜다(창을 그리는 장 130 MiB + 추론하는 장 180 MiB — 고친 뒤엔 한 장에 310 MiB · 다른 장 0, 데스크탑 실측).
# 같은 이름의 GPU 가 둘 이상일 때만 본다 — 하이브리드 노트북은 창은 내장 · 추론은 외장이라 나뉘는 게 정상이다.
# 목록 순서가 DXGI 와 같은 날엔 고치기 전 코드도 통과한다 (순서는 부팅마다 다를 수 있다 — 규칙 자체는 TrackerCheck gpu 가 만든 목록으로 본다)
function Test-InferenceOnChosenGpu($Proc, [string]$Label) {
    $same = @(Get-CimInstance Win32_VideoController | Group-Object Name | Where-Object { $_.Count -ge 2 })
    if ($same.Count -eq 0) { Note $Label '같은 GPU 가 두 장인 PC 가 아니라 건너뜀'; return }
    $mem = Get-AppGpuMemory $Proc.Id
    if ($null -eq $mem -or $mem.Count -eq 0) { Note $Label 'GPU 메모리 카운터를 못 읽어 건너뜀'; return }
    $used = @($mem.GetEnumerator() | Where-Object { $_.Value -ge 32 })
    Check $Label ($used.Count -eq 1) (($mem.GetEnumerator() | Sort-Object Name | ForEach-Object { 'LUID 0x{0} {1:N0} MiB' -f $_.Name, $_.Value }) -join ' · ')
}

# exe 폴더를 하드 링크로 본뜬다 (같은 볼륨이면 복사 없이 금방). 안 되면 복사. 바꿀 파일은 링크를 지우고 새로 놓는다
function New-ExeMirror([string]$Src) {
    $dst = "$Src.npu-test"
    if (Test-Path $dst) { Remove-Item $dst -Recurse -Force }
    foreach ($f in Get-ChildItem $Src -Recurse -File) {
        $target = Join-Path $dst $f.FullName.Substring($Src.Length).TrimStart('\')
        New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
        try { New-Item -ItemType HardLink -Path $target -Target $f.FullName -ErrorAction Stop | Out-Null }
        catch { Copy-Item $f.FullName $target }
    }
    return $dst
}

function Get-Md5([string]$Path) { (Get-FileHash $Path -Algorithm MD5).Hash }

# 앱의 KeyPart 와 같게 (캐시 키 조각: 영숫자·'.'·'-' 밖은 '-', 48자까지, 끝 '.' 뗌) — 파일 버전을 키 조각과 견주려고
function ConvertTo-KeyPart([string]$Version) {
    $s = $Version.Trim() -replace '[^A-Za-z0-9.\-]', '-'
    $s.Substring(0, [Math]::Min($s.Length, 48)).TrimEnd('.')
}

$proc = $null
$mirror = $null
$lat = $null
try {
    # ---------- 1) 최소 폭 툴바 + 2) 정상 짝으로 전환 ----------
    $proc = Start-DetectView $ExeDir
    $root = $proc.Root
    $play   = ById $root 'Btn_PlayPause'
    $status = ById $root 'Txt_Status'
    # 시작 때 NPU 확인(짝 모델 확인 → EP 카탈로그 조회)이 도는 동안의 창 응답 — 참고용 (창 크기 바꾸기·첫 화면 그리기가 섞인다)
    $lat = Start-UiLatency $proc $status

    # 최소 폭보다 좁게 요청하면 WPF 가 MinWidth(900)로 맞춘다 — 그 폭에서 조작 요소(왼쪽 패널)가 창 밖으로 나가거나 접히면 안 된다
    $null = [DetectViewTest.Window]::MoveWindow($proc.MainWindowHandle, 60, 60, 300, 700, $true)
    Start-Sleep -Milliseconds 800
    $win = $root.Current.BoundingRectangle
    $out = @()
    foreach ($id in 'CameraSelector', 'Btn_RefreshCameras', 'Btn_StartCamera', 'MonitorSelector', 'Btn_Screen', 'Btn_Stop', 'Btn_Sahi', 'InferenceSelector') {
        $r = (ById $root $id).Current.BoundingRectangle
        if ($r.Right -gt $win.Right -or $r.Width -le 0) { $out += $id }
    }
    Check '최소 폭에서 조작 요소가 창 안에' ($out.Count -eq 0) "창 폭 $([int]$win.Width)px, 밖으로 나간 것: $(if ($out) { $out -join ', ' } else { '없음' })"
    $null = [DetectViewTest.Window]::MoveWindow($proc.MainWindowHandle, 60, 60, 1200, 820, $true)
    Start-Sleep -Milliseconds 500

    $help = Wait-DeviceCheck $root
    $lat.Stop()
    Note 'NPU 확인 동안 창 응답 (시작 때, 참고)' (Format-UiLatency $lat)
    $lat = $null
    Check 'NPU 가능 여부 확인' ($help -match 'NPU: ') "툴팁 끝='$(($help -split "`n")[-1])'"
    $npuReady = $false
    if ($help -match 'NPU 를 쓸 수 없음: (.+)') {
        $why = $Matches[1]
        # 건너뛰는 건 NPU(VitisAI 실행 공급자)가 없는 PC 와 짝 모델 파일이 없는 폴더뿐이다. 짝이 낡았거나(best.onnx 를 바꾸고
        # 짝을 다시 안 만듦)·양자화 모델이 아니거나·확인이 예외로 끝나면 실패 — 예전엔 사유를 가리지 않고 건너뛰어 '모두 통과'였다
        if ($why -match '실행 공급자\(VitisAI\)가 없음|\.npu\.onnx 없음') {
            Note 'NPU 전환 건너뜀' "$why — NPU 가 없는 PC 이거나 짝 모델이 없음 (짝은 tools\Make-NpuModel.ps1)"
        }
        else { Check 'NPU 사용 가능' $false $why }
    }
    else { $npuReady = $true }

    if ($npuReady) {
        Check 'NPU 선택' (Select-Device $root 'NPU') ''
        # 캐시가 없으면 첫 컴파일이 1분 넘게 걸린다
        $lat = Start-UiLatency $proc $status
        $r = Wait-Device $proc $root 'VitisAI' 240 $lat
        $lat.Stop()
        $proc.Refresh()
        Check 'NPU 로 전환' $r.Ok ("{0:F1}초 · 제목='{1}'" -f $r.Seconds, $proc.MainWindowTitle)
        Check '준비 진행 표시' ($r.Seen.Count -gt 0 -and ($r.Seen | Where-Object { $_ -like 'NPU*' })) "본 문구: $($r.Seen -join ' → ')"
        Check 'NPU 준비 동안 창 응답 (①②)' (Test-UiResponsive $lat) (Format-UiLatency $lat -Mark)
        Note 'NPU 전환 내내 창 응답 (③ 컴파일 포함)' (Format-UiLatency $lat)
        $lat = $null
        Check '선택 칸 = NPU' ((Get-SelectedDevice $root) -eq 'NPU') "'$(Get-SelectedDevice $root)'"

        # 컴파일 캐시 키 = NPU 모델 MD5 _ EP 버전 _ ONNX Runtime 버전 (이슈 #5 — 예전엔 런타임 버전이 없었다).
        # 앱이 이번에 쓴 키를 NPU 툴팁 끝('컴파일 캐시 키: …')에서 읽어 그 형식과 그 키 폴더(파일이 든)를 본다 — 캐시 폴더 목록만 보면
        # 예전 실행이 남긴 세 조각 폴더 하나로도 늘 통과했다. 버전을 못 읽으면 그 자리가 'unknown' 이고 '버전을 몰라' 안내가 붙는다 —
        # 이 PC 에선 둘 다 읽혀야 한다. ORT 조각은 앱 프로세스에 올라온 onnxruntime.dll 의 파일 버전과 같아야 한다(의미 버전으로 물러나지 않았는지).
        # Claude 도구에서 띄운 앱은 %LOCALAPPDATA% 쓰기가 Packages\Claude_*\LocalCache\Local 로 돌려져 캐시가 그쪽에 생긴다 → 두 곳 다 본다
        $md5 = Get-Md5 (Join-Path $ExeDir 'best.npu.onnx')
        $tip = (Need $root 'InferenceSelector').Current.HelpText
        $key = if ($tip -match '컴파일 캐시 키: (\S+)') { $Matches[1] } else { '' }
        $parts = @($key -split '_')
        # 다른 프로세스의 모듈 목록은 못 읽을 수도 있다(32비트 PowerShell 등) — 그땐 이 비교만 건너뛰고 내용에 '(못 읽음)'
        $ortFiles = @(try { $proc.Modules | Where-Object ModuleName -eq 'onnxruntime.dll' | ForEach-Object { $_.FileVersionInfo.FileVersion } |
                            Where-Object { $_ } } catch { })
        $keyOk = $parts.Count -eq 3 -and $parts[0] -eq $md5 -and $parts -notcontains 'unknown' -and
                 $parts[1] -match '^(\d+(\.\d+)+|lib\d{14}-\S+)$' -and $parts[2] -match '^\d+\.\d+' -and
                 ($ortFiles.Count -eq 0 -or @($ortFiles | ForEach-Object { ConvertTo-KeyPart $_ }) -contains $parts[2])
        $cacheRoots = @(Join-Path $env:LOCALAPPDATA 'DetectView\npu_cache') +
                      @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -Filter 'Claude_*' -ErrorAction SilentlyContinue |
                        ForEach-Object { Join-Path $_.FullName 'LocalCache\Local\DetectView\npu_cache' })
        $keyDir = if ($key) {
            $cacheRoots | ForEach-Object { Join-Path $_ $key } |
                Where-Object { @(Get-ChildItem -LiteralPath $_ -Recurse -File -ErrorAction SilentlyContinue).Count -gt 0 } | Select-Object -First 1
        }
        Check '캐시 키에 EP·런타임 버전 (이번 실행)' ($keyOk -and $keyDir -and $tip -notmatch '버전을 몰라') `
            ("키='{0}' · 올라온 onnxruntime.dll {1} · 폴더: {2}" -f $key,
             $(if ($ortFiles) { $ortFiles -join ', ' } else { '(못 읽음)' }),
             $(if ($keyDir) { $keyDir } elseif ($key) { "파일이 든 폴더 없음 ($($cacheRoots -join ' · '))" } else { '툴팁에 키 없음' }))

        # NPU 로 파일 재생 — 원본 속도(30fps)를 따라가고 검출이 나와야 한다
        Open-VideoFile $root $Video
        $ok = WaitFor { (NameOf $status) -like '파일:*' -and (NameOf $play) -eq '일시정지' } 10000
        Check 'NPU 로 재생 시작' $ok "상태='$(NameOf $status)'"
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Start-Sleep -Seconds 2
        $rate = Measure-PlaybackRate $range 2000
        Check 'NPU 재생 속도' ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)
        $det = ById $root 'Txt_DetectionCount'
        $ok = WaitFor { (NameOf $det) -match '검출 ([1-9]\d*)' } 10000
        Check 'NPU 검출' $ok "'$(NameOf $det)'"
        Note 'NPU 재생 처리 FPS (참고용)' (NameOf (ById $root 'Txt_InferenceFps'))

        # 재생 중 GPU 로 되돌리기 → 다시 NPU (이번엔 캐시) — 재생이 끊기면 안 된다
        Check 'GPU 선택 (재생 중)' (Select-Device $root 'GPU') ''
        $r = Wait-Device $proc $root '\(DirectML\)$' 30
        Check 'GPU 로 되돌림' $r.Ok ("{0:F1}초 · 본 문구: {1}" -f $r.Seconds, ($r.Seen -join ' → '))
        Start-Sleep -Seconds 1
        $rate = Measure-PlaybackRate $range 2000
        Check 'GPU 로 바꾼 뒤 재생 계속' ((NameOf $play) -eq '일시정지' -and $rate -gt 0.5) ('버튼={0} · {1:N2} 배속' -f (NameOf $play), $rate)
        Note 'GPU 재생 처리 FPS (참고용)' (NameOf (ById $root 'Txt_InferenceFps'))

        Check 'NPU 다시 선택 (재생 중)' (Select-Device $root 'NPU') ''
        $lat = Start-UiLatency $proc $status
        $r = Wait-Device $proc $root 'VitisAI' 60 $lat
        $lat.Stop()
        Check '다시 NPU (캐시)' $r.Ok ("{0:F1}초" -f $r.Seconds)
        # 재생 중엔 멈추면 화면이 서므로 사용자 눈에 가장 잘 띄는 경우다
        Check '재생 중 NPU 준비 동안 창 응답 (①②)' (Test-UiResponsive $lat) (Format-UiLatency $lat -Mark)
        Note '재생 중 NPU 전환 내내 창 응답' (Format-UiLatency $lat)
        $lat = $null
        Start-Sleep -Seconds 1
        $rate = Measure-PlaybackRate $range 2000
        Check 'NPU 로 바꾼 뒤 재생 계속' ((NameOf $play) -eq '일시정지' -and $rate -gt 0.5) ('버튼={0} · {1:N2} 배속' -f (NameOf $play), $rate)

        Click (ById $root 'Btn_Stop')
        $ok = WaitFor { (NameOf $status) -eq '정지됨' } 5000
        Check '정지' $ok "상태='$(NameOf $status)'"

        if ($ColdCancel) {
            # 컴파일 도중 GPU 로 되돌리면: 컴파일이 끝나도 GPU 에 머물고, 다시 고르면 그 컴파일이 남긴 캐시로 수 초
            Check 'GPU 로 (취소 시험 준비)' ((Select-Device $root 'GPU') -and (Wait-Device $proc $root '\(DirectML\)$' 30).Ok) ''
            # 캐시가 생길 수 있는 곳 모두(위 $cacheRoots — Claude 도구에서 띄우면 패키지 폴더로 돌려진다). 예전엔 %LOCALAPPDATA% 것만 지워, 돌려진 쪽에 캐시가 남아
            # '캐시 없이 컴파일 시작'이 수 초 만의 '준비 중'으로 끝났다(2026-12-12 리뷰)
            $cacheRoots | ForEach-Object { Remove-Item $_ -Recurse -Force -ErrorAction SilentlyContinue }
            $null = Select-Device $root 'NPU'
            $ok = WaitFor { (Get-DeviceStatus $root) -like 'NPU 컴파일 중*' } 30000
            Check '캐시 없이 컴파일 시작' $ok "상태바='$(Get-DeviceStatus $root)'"
            $null = Select-Device $root 'GPU'
            Start-Sleep -Seconds 120
            $proc.Refresh()
            Check '컴파일 도중 취소 → GPU 유지' ($proc.MainWindowTitle -match '\(DirectML\)$' -and -not (Get-DeviceStatus $root)) "제목='$($proc.MainWindowTitle)'"
            $null = Select-Device $root 'NPU'
            $r = Wait-Device $proc $root 'VitisAI' 60
            Check '취소된 컴파일의 캐시로 다시 NPU' ($r.Ok -and $r.Seconds -lt 30) ("{0:F1}초" -f $r.Seconds)
        }
    }

    # ---------- 2b) TensorRT (NVIDIA TensorRT for RTX — FP16 짝 best.fp16.onnx) ----------
    # 건너뛰는 건 NVIDIA RTX(TensorRT 실행 공급자)가 없는 PC 와 짝 파일이 없는 폴더뿐 — 짝이 낡았거나 확인이 예외로 끝나면 실패 (NPU 와 같은 규칙)
    $help = (Need $root 'InferenceSelector').Current.HelpText
    $trtReady = $false
    if ($help -match 'TensorRT 를 쓸 수 없음: (.+)') {
        $why = $Matches[1]
        if ($why -match 'TensorRT 실행 공급자가 없음|\.fp16\.onnx 없음') {
            Note 'TensorRT 전환 건너뜀' "$why — NVIDIA RTX 가 아니거나 FP16 짝이 없음 (짝은 tools\Make-Fp16Model.ps1)"
        }
        else { Check 'TensorRT 사용 가능' $false $why }
    }
    elseif ($help -match 'TensorRT: ') { $trtReady = $true }
    else { Check 'TensorRT 가능 여부 확인' $false "툴팁에 TensorRT 줄이 없음 — '$help'" }

    if ($trtReady) {
        $from = Get-SelectedDevice $root
        Check "TensorRT 선택 ($from 에서)" (Select-Device $root 'TensorRT') ''
        # 캐시가 없으면 첫 엔진 만들기가 10초쯤 걸린다
        $lat = Start-UiLatency $proc $status
        $r = Wait-Device $proc $root '\(TensorRT · FP16\)$' 120 $lat
        $lat.Stop()
        $proc.Refresh()
        Check 'TensorRT 로 전환' $r.Ok ("{0:F1}초 · 제목='{1}'" -f $r.Seconds, $proc.MainWindowTitle)
        Check 'TensorRT 준비 진행 표시' ($r.Seen.Count -gt 0 -and ($r.Seen | Where-Object { $_ -like 'TensorRT*' })) "본 문구: $($r.Seen -join ' → ')"
        Check 'TensorRT 준비 동안 창 응답 (①②)' (Test-UiResponsive $lat) (Format-UiLatency $lat -Mark)
        Note 'TensorRT 전환 내내 창 응답 (③ 엔진 포함)' (Format-UiLatency $lat)
        $lat = $null
        Check '선택 칸 = TensorRT' ((Get-SelectedDevice $root) -eq 'TensorRT') "'$(Get-SelectedDevice $root)'"

        # 엔진 커널 캐시 키 = FP16 짝 MD5 _ EP 버전 _ ONNX Runtime 버전 — TensorRT 툴팁 끝 '엔진 캐시 키: …'(NPU 의 '컴파일 캐시 키:' 와 같은 꼴)
        $tip = (Need $root 'InferenceSelector').Current.HelpText
        $trtKey = if ($tip -match '엔진 캐시 키: (\S+)') { $Matches[1] } else { '' }
        $parts = @($trtKey -split '_')
        $fp16Md5 = Get-Md5 (Join-Path $ExeDir 'best.fp16.onnx')
        Check 'TensorRT 캐시 키 (FP16 짝 MD5 · EP · 런타임)' ($parts.Count -eq 3 -and $parts[0] -eq $fp16Md5 -and $parts -notcontains 'unknown' -and
                                                        $parts[1] -match '^(\d+(\.\d+)+|lib\d{14}-\S+)$' -and $parts[2] -match '^\d+\.\d+' -and $tip -notmatch '버전을 몰라') "키='$trtKey'"

        Open-VideoFile $root $Video
        $ok = WaitFor { (NameOf $status) -like '파일:*' -and (NameOf $play) -eq '일시정지' } 10000
        Check 'TensorRT 로 재생 시작' $ok "상태='$(NameOf $status)'"
        $range = (ById $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Start-Sleep -Seconds 2
        $rate = Measure-PlaybackRate $range 2000
        Check 'TensorRT 재생 속도' ($rate -gt 0.9 -and $rate -lt 1.1) ('{0:N2} 배속' -f $rate)
        $det = ById $root 'Txt_DetectionCount'
        $ok = WaitFor { (NameOf $det) -match '검출 ([1-9]\d*)' } 10000
        Check 'TensorRT 검출' $ok "'$(NameOf $det)'"
        Note 'TensorRT 재생 처리 FPS (참고용)' (NameOf (ById $root 'Txt_InferenceFps'))

        # 멈춘 프레임 두 곳의 검출 수 — TensorRT(FP16)와 GPU(DirectML FP32). FP16 은 DirectML 과 99.6% 같다(NpuBench 결과 6) → 한 개 차까지 봐준다.
        # 두 곳을 보는 건 엔진이 옛 입력을 다시 쓰는 잘못(CUDA 그래프가 바뀐 입력 주소를 못 따라가는 경우 등)이면 두 프레임 결과가 같아져 드러나게
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 5000
        $frameMs = 3000, 6500
        function Get-StepCount([int]$Ms) {
            $range.SetValue($Ms)
            Start-Sleep -Milliseconds 1500   # 멈춘 채 시크 → 그 프레임 한 장을 검출해 보인다
            $cc = @{}
            $null = WaitFor { Test-ClassCountsMatch $det $cc } 5000
            [pscustomobject]@{ N = (Get-DetectionCount $det); Legend = "$($cc.Counts.Text)" }
        }
        $trtCounts = @($frameMs | ForEach-Object { Get-StepCount $_ })
        # SAHI — 재생 루프가 아니라 SAHI 작업(Task.Run) 스레드에서 같은 세션을 부른다
        Click (ById $root 'Btn_Sahi')
        $null = WaitFor { (NameOf $status) -match '정밀 분석 완료' } 30000
        $sahiOk = (NameOf $status) -match '정밀 분석 완료: (\d+)개' -and [int]$Matches[1] -gt 0
        Check 'TensorRT 로 SAHI' $sahiOk "상태='$(NameOf $status)'"

        Check 'GPU 선택 (멈춘 채)' (Select-Device $root 'GPU') ''
        $r = Wait-Device $proc $root '\(DirectML\)$' 30
        Check 'TensorRT → GPU' $r.Ok ("{0:F1}초 · 본 문구: {1}" -f $r.Seconds, ($r.Seen -join ' → '))
        $gpuCounts = @($frameMs | ForEach-Object { Get-StepCount $_ })
        $same = $true
        for ($i = 0; $i -lt $frameMs.Count; $i++) { if ($trtCounts[$i].N -lt 0 -or [Math]::Abs($trtCounts[$i].N - $gpuCounts[$i].N) -gt 1) { $same = $false } }
        Check '멈춘 프레임 두 곳의 검출 수 TensorRT ≈ GPU (±1)' $same (($frameMs | ForEach-Object -Begin { $i = 0 } -Process {
            '{0:F1}초 TensorRT {1} ({2}) · GPU {3} ({4})' -f ($_ / 1000), $trtCounts[$i].N, $trtCounts[$i].Legend, $gpuCounts[$i].N, $gpuCounts[$i].Legend; $i++ }) -join ' | ')

        # 첫 세션이 남긴 엔진 커널 캐시 — 키 폴더에 파일이 있어야 다음 선택이 빠르다 (Claude 도구에서 띄운 앱은 %LOCALAPPDATA% 가 패키지 쪽으로 돌려진다 — NPU 와 같게 두 곳)
        Start-Sleep -Seconds 2   # GPU 로 바꾸며 놓은 TensorRT 세션이 백그라운드에서 해제될 시간
        $trtRoots = @(Join-Path $env:LOCALAPPDATA 'DetectView\trt_cache') +
                    @(Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -Filter 'Claude_*' -ErrorAction SilentlyContinue |
                      ForEach-Object { Join-Path $_.FullName 'LocalCache\Local\DetectView\trt_cache' })
        $trtDir = if ($trtKey) {
            $trtRoots | ForEach-Object { Join-Path $_ $trtKey } |
                Where-Object { @(Get-ChildItem -LiteralPath $_ -Recurse -File -ErrorAction SilentlyContinue).Count -gt 0 } | Select-Object -First 1
        }
        Check 'TensorRT 엔진 캐시 (키 폴더에 파일)' ([bool]$trtDir) $(if ($trtDir) { "폴더: $trtDir" } else { "파일이 든 키 폴더 없음 ($($trtRoots -join ' · '))" })

        # 재생 중 다시 TensorRT — 이번엔 캐시로 ('엔진 만드는 중'을 거치지 않아야 한다), 재생은 끊기지 않아야 한다
        Click $play
        $null = WaitFor { (NameOf $play) -eq '일시정지' } 5000
        Check 'TensorRT 다시 선택 (재생 중)' (Select-Device $root 'TensorRT') ''
        $lat = Start-UiLatency $proc $status
        $r = Wait-Device $proc $root '\(TensorRT · FP16\)$' 60 $lat
        $lat.Stop()
        Check '다시 TensorRT (캐시)' ($r.Ok -and -not ($r.Seen | Where-Object { $_ -like '*엔진 만드는 중*' })) ("{0:F1}초 · 본 문구: {1}" -f $r.Seconds, ($r.Seen -join ' → '))
        Check '재생 중 TensorRT 준비 동안 창 응답 (①②)' (Test-UiResponsive $lat) (Format-UiLatency $lat -Mark)
        $lat = $null
        Start-Sleep -Seconds 1
        $rate = Measure-PlaybackRate $range 2000
        Check 'TensorRT 로 바꾼 뒤 재생 계속' ((NameOf $play) -eq '일시정지' -and $rate -gt 0.5) ('버튼={0} · {1:N2} 배속' -f (NameOf $play), $rate)

        Click (ById $root 'Btn_Stop')
        $ok = WaitFor { (NameOf $status) -eq '정지됨' } 5000
        Check '정지 (TensorRT)' $ok "상태='$(NameOf $status)'"
    }
    Stop-DetectView $proc; $proc = $null

    # ---------- 3) 실패 경로 (본뜬 폴더에서) ----------
    $mirror = New-ExeMirror $ExeDir
    $twin = Join-Path $mirror 'best.npu.onnx'
    $fp16 = Join-Path $mirror 'best.fp16.onnx'
    $model = Join-Path $mirror 'best.onnx'
    $hasTwin = Test-Path (Join-Path $ExeDir 'best.npu.onnx')
    $hasFp16 = Test-Path (Join-Path $ExeDir 'best.fp16.onnx')

    # 짝과 다른 모델 하나 (저장소 루트·배포 폴더 모델 중 MD5 가 다른 것). 없으면 그 경우만 건너뛴다.
    # 배포 폴더에 이름을 바꿔 보관한 옛 모델(2026-11-06 부터 best.yolo26s-0917.onnx — 짝 *.npu.onnx 는 빼고)도 후보다:
    # 루트와 배포 폴더가 같은 모델이면 그것밖에 없다 (그날 둘 다 YOLO26m 640×384 가 됐다)
    # 짝(*.npu.onnx · *.fp16.onnx)은 뺀다 — FP16 짝을 best.onnx 자리에 두면 DirectML 이 열지 못해 앱이 뜨지 않는다
    $candidates = @((Join-Path $RepoRoot 'best.onnx'), (Join-Path $RepoRoot 'publish\best.onnx')) +
                  @(Get-ChildItem (Join-Path $RepoRoot 'publish') -Filter '*.onnx' -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.Name -notlike '*.npu.onnx' -and $_.Name -notlike '*.fp16.onnx' } | Sort-Object Name | ForEach-Object FullName)
    $other = $candidates |
             Where-Object { (Test-Path $_) -and (Get-Md5 $_) -ne (Get-Md5 (Join-Path $ExeDir 'best.onnx')) } | Select-Object -First 1

    # 본뜬 폴더의 파일은 원래 폴더와 하드 링크다 — 바꿀 땐 늘 지운 뒤 새로 놓는다(덮어쓰면 원래 파일까지 바뀐다). 경우들은 앞 경우가 바꾼 상태에서 이어진다
    $cases = @(
        @{ Name = '짝 모델 없음'; Device = 'NPU'; Expect = 'NPU 를 쓸 수 없음: best\.npu\.onnx 없음'; Prepare = { Remove-Item $twin -Force -ErrorAction SilentlyContinue } }
        @{ Name = '다른 모델의 짝'; Device = 'NPU'; Expect = 'NPU 를 쓸 수 없음: .*best\.npu\.onnx 와 짝이 안 맞음'; Skip = if (-not $hasTwin) { '원래 폴더에 짝이 없음' } elseif (-not $other) { 'MD5 가 다른 모델이 없음' };
           Prepare = { Copy-Item (Join-Path $ExeDir 'best.npu.onnx') $twin -Force; Remove-Item $model -Force; Copy-Item $other $model } }
        @{ Name = 'FP32 를 짝 이름으로'; Device = 'NPU'; Expect = 'NPU 를 쓸 수 없음: best\.npu\.onnx 가 양자화 모델이 아님';
           Prepare = { Remove-Item $model -Force; Copy-Item (Join-Path $ExeDir 'best.onnx') $model; Remove-Item $twin -Force -ErrorAction SilentlyContinue; Copy-Item $model $twin } }
        # TensorRT 의 FP16 짝 (2026-11-08) — 사유는 'TensorRT 를 쓸 수 없음: …' 줄에서 본다(NPU 줄과 섞이지 않게)
        @{ Name = 'TensorRT 짝 없음'; Device = 'TensorRT'; Expect = 'TensorRT 를 쓸 수 없음: best\.fp16\.onnx 없음';
           Prepare = { Remove-Item $fp16 -Force -ErrorAction SilentlyContinue } }
        @{ Name = 'TensorRT 다른 모델의 짝'; Device = 'TensorRT'; Expect = 'TensorRT 를 쓸 수 없음: .*best\.fp16\.onnx 와 짝이 안 맞음';
           Skip = if (-not $hasFp16) { '원래 폴더에 FP16 짝이 없음' } elseif (-not $other) { 'MD5 가 다른 모델이 없음' };
           Prepare = { Copy-Item (Join-Path $ExeDir 'best.fp16.onnx') $fp16 -Force; Remove-Item $model -Force; Copy-Item $other $model } }
        @{ Name = 'FP32 를 TensorRT 짝 이름으로'; Device = 'TensorRT'; Expect = 'TensorRT 를 쓸 수 없음: best\.fp16\.onnx 가 FP16 짝 모델이 아님';
           Prepare = { Remove-Item $model -Force; Copy-Item (Join-Path $ExeDir 'best.onnx') $model; Remove-Item $fp16 -Force -ErrorAction SilentlyContinue; Copy-Item $model $fp16 } }
    )
    foreach ($c in $cases) {
        if ($c.Skip) { Note "실패 경로: $($c.Name)" "건너뜀 — $($c.Skip)"; continue }
        & $c.Prepare
        $proc = Start-DetectView $mirror
        $root = $proc.Root
        $help = Wait-DeviceCheck $root
        $enabled = Select-Device $root $c.Device   # 막혀 있으면 고르지 못한다
        $proc.Refresh()
        $line = @($help -split "`n" | Where-Object { $_ -like "$($c.Device): *" -or $_ -like "$($c.Device) 를 쓸 수 없음*" -or $_ -like "*$($c.Device) 를 쓸 수 없음*" }) | Select-Object -Last 1
        Check "실패 경로: $($c.Name)" ((-not $enabled) -and $help -match $c.Expect -and $proc.MainWindowTitle -match '\(DirectML\)$') `
            "$($c.Device) 항목 열림=$enabled · 툴팁 줄='$(if ($line) { $line } else { ($help -split "`n")[-1] })'"
        Stop-DetectView $proc; $proc = $null
    }

    # ---------- 3b) 켤 때 확인한 뒤 짝을 바꾸고 고른다 ----------
    # 고를 땐 시작 때 확인한 결과를 다시 쓰고(다시 확인하면 켤 때 TensorRT 로 바뀌는 것이 0.4~0.6초 늦었다) 두 파일(best.onnx · 짝)의 크기·수정 시각이
    # 바뀌었을 때만 다시 확인한다(PairStamp). 다시 확인하지 않으면 옛 확인(옛 짝의 MD5 = 캐시 키)으로 바뀐 파일을 TensorRT 에 넣는다 —
    # 앱이 떠 있는 채 FP32 원본을 짝 이름으로 바꿔 넣고, 고르면 '짝이 아님'으로 막히는지 본다(도장을 안 보게 바꾸면 TensorRT 로 바뀌어 실패한다 — 결함 주입으로 확인)
    if (-not $hasFp16) { Note '켤 때 확인한 뒤 짝을 바꿈' '건너뜀 — 원래 폴더에 FP16 짝이 없음' }
    else {
        Remove-Item $model -Force; Copy-Item (Join-Path $ExeDir 'best.onnx') $model
        Remove-Item $fp16 -Force -ErrorAction SilentlyContinue; Copy-Item (Join-Path $ExeDir 'best.fp16.onnx') $fp16
        $proc = Start-DetectView $mirror
        $root = $proc.Root
        $help = Wait-DeviceCheck $root
        $trtLine = @($help -split "`n" | Where-Object { $_ -like '*TensorRT*' }) | Select-Object -First 1
        if ($help -match 'TensorRT 를 쓸 수 없음') { Note '켤 때 확인한 뒤 짝을 바꿈' "건너뜀 — TensorRT 항목이 막혀 있음 ('$trtLine')" }
        else {
            Remove-Item $fp16 -Force; Copy-Item $model $fp16   # 시작 때 확인은 끝났다 — 크기·수정 시각이 다른 파일(FP32 원본)로
            $picked = Select-Device $root 'TensorRT'
            $failed = WaitFor { (Get-DeviceStatus $root) -eq '추론 장치 전환 실패 (툴팁)' } 15000
            $after = (Need $root 'InferenceSelector').Current.HelpText
            $line = @($after -split "`n" | Where-Object { $_ -like '*TensorRT 를 쓸 수 없음*' }) | Select-Object -Last 1
            $proc.Refresh()
            Check '켤 때 확인한 뒤 짝을 바꾸고 고르면 다시 확인해 막음 (FP32 를 짝 이름으로 — 상태바 실패 · 항목 사유 · GPU 그대로)' `
                ($picked -and $failed -and $after -match 'TensorRT 를 쓸 수 없음: best\.fp16\.onnx 가 FP16 짝 모델이 아님' -and
                 (Get-SelectedDevice $root) -eq 'GPU' -and $proc.MainWindowTitle -match '\(DirectML\)$') `
                "고름=$picked · 상태바='$(Get-DeviceStatus $root)' · 툴팁 줄='$line' · 선택='$(Get-SelectedDevice $root)' · 제목='$($proc.MainWindowTitle)'"
        }
        Stop-DetectView $proc; $proc = $null
    }

    # ---------- 4) 준비하는 사이 다른 장치를 골랐는데 앞 준비가 실패 ----------
    # 예전엔 실패한 준비의 catch 가 무조건 '지금 장치'로 의향을 되돌리고 실패 문구를 남겼다: GPU 로 물렸는데도 상태바에 물린 장치의 '전환 실패'가 뜨고,
    # 다른 가속 장치를 골라 '준비 대기' 중이었으면 그 준비가 시작도 못 하고 사라졌다 (가속 장치가 둘인 PC 에서만 — 여기선 GPU 로 물리는 쪽을 본다)
    if ($ExeDir -notlike '*\bin\Debug\*') {
        Note '준비 중 장치 바꿈 + 앞 준비 실패' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    }
    else {
        $proc = Start-DetectView $ExeDir -Faults 'trt-prep-fail'
        $root = $proc.Root
        $null = Wait-DeviceCheck $root
        if (-not (Select-Device $root 'TensorRT')) {
            Note '준비 중 장치 바꿈 + 앞 준비 실패' '건너뜀 — TensorRT 항목이 막혀 있음 (NVIDIA RTX 가 아니거나 FP16 짝이 없음)'
        }
        else {
            # (a) 실패가 오기 전에 GPU 로 물린다 → 실패가 지나가도 상태바에 실패 문구가 없고 선택은 GPU
            $sawPrep = Get-DeviceStatus $root
            $null = Select-Device $root 'GPU'
            $early = Get-DeviceStatus $root
            Start-Sleep -Milliseconds 3500
            $st = Get-DeviceStatus $root
            $proc.Refresh()
            Check '준비 중 GPU 로 물린 뒤 앞 준비가 실패: 실패 문구 없음 · 선택 GPU' ($sawPrep -like 'TensorRT*' -and $early -ne '추론 장치 전환 실패 (툴팁)' -and $st -eq '' -and (Get-SelectedDevice $root) -eq 'GPU' -and $proc.MainWindowTitle -match '\(DirectML\)$') `
                "고른 직후 '$sawPrep' · 물린 직후 '$early' · 3.5초 뒤 '$st' · 선택='$(Get-SelectedDevice $root)'"
            # (b) 물리지 않으면 실패를 그대로 알린다 — 선택은 지금 장치(GPU)로 돌아온다
            $null = Select-Device $root 'TensorRT'
            $ok = WaitFor { (Get-DeviceStatus $root) -eq '추론 장치 전환 실패 (툴팁)' } 8000
            $tip = (ById $root 'Txt_Device')
            Check '물리지 않은 준비의 실패는 그대로 알림: 상태바 실패 문구 · 선택은 GPU 로' ($ok -and (Get-SelectedDevice $root) -eq 'GPU') `
                "상태바='$(Get-DeviceStatus $root)' · 선택='$(Get-SelectedDevice $root)' · 툴팁 첫 줄='$(if ($tip) { ($tip.Current.HelpText -split "`n")[0] })'"
        }
        Stop-DetectView $proc; $proc = $null
    }

    # ---------- 4b) 정밀 분석(SAHI) 중에 추론 장치가 바뀜 ----------
    # 예전엔 타일마다 그때의 장치(_yolo)로 검출해, 분석하는 사이 장치가 바뀌면(고른 장치 · 켠 뒤의 TensorRT 자동 전환) 한 결과에 두 장치의 검출이 섞였다.
    # sahi-wait-swap 이 검출 한 번 뒤 장치가 바뀔 때까지 기다린다 → 바뀐 것을 알아보고 처음부터 다시 분석한다
    if ($ExeDir -notlike '*\bin\Debug\*') {
        Note '정밀 분석 중 장치 바뀜' "Debug 빌드가 아니라 건너뜀 — 결함 주입(TestFaults.cs)은 Release 에선 컴파일되지 않는다 ($ExeDir)"
    }
    else {
        $proc = Start-DetectView $ExeDir -Faults 'sahi-wait-swap'
        $root = $proc.Root
        $null = Wait-DeviceCheck $root
        $status = Need $root 'Txt_Status'
        $play = Need $root 'Btn_PlayPause'
        $range = (Need $root 'VideoSlider').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern)
        Open-VideoFile $root $Video
        $null = WaitFor { $range.Current.Value -gt 1500 } 10000
        Click $play
        $null = WaitFor { (NameOf $play) -eq '재생' } 3000
        Click (Need $root 'Btn_Sahi')
        $busy = WaitFor { (NameOf $status) -like '정밀 분석(SAHI) 중*' } 3000
        if (-not (Select-Device $root 'TensorRT')) {
            Note '정밀 분석 중 장치 바뀜' '건너뜀 — TensorRT 항목이 막혀 있음 (NVIDIA RTX 가 아니거나 FP16 짝이 없음)'
        }
        else {
            $swapped = WaitFor { $proc.Refresh(); $proc.MainWindowTitle -match '\(TensorRT · FP16\)$' } 25000
            $done = WaitFor { (NameOf $status) -like '정밀 분석 완료*' } 30000
            $st = NameOf $status
            Check '4b) 정밀 분석 중 추론 장치가 바뀜 → 처음부터 다시 분석 (상태바에 알림)' ($busy -and $swapped -and $done -and $st -like '정밀 분석 완료: *개 (*) — 분석 중 추론 장치가 바뀌어 다시 분석했습니다') `
                "분석 중 $busy · TensorRT 로 바뀜 $swapped · 상태='$st' · 제목='$($proc.MainWindowTitle)'"
        }
        Stop-DetectView $proc; $proc = $null
    }

    # 5) 기본 장치 (2026-12-06 — 1280×736 모델이라 DirectML 로는 60fps 영상이 반쯤 빠르기라 사용자가 TensorRT 를 기본으로 골랐다):
    #    인자 없이 띄우면 확인 뒤 TensorRT 를 쓸 수 있을 때 TensorRT 로 바꾸고(못 쓰면 GPU 에 머묾), --gpu 로 띄우면 확인이 끝나도 GPU 그대로
    $proc = Start-DetectView $ExeDir -Device Default
    $root = $proc.Root
    $proc.Refresh()
    $help = (Need $root 'InferenceSelector').Current.HelpText
    $title = $proc.MainWindowTitle
    if ($help -notmatch 'TensorRT 를 쓸 수 없음') {
        Check '기본 장치: 인자 없이 띄우면 TensorRT 로' ($title -match '\(TensorRT · FP16\)$' -and (Get-SelectedDevice $root) -eq 'TensorRT' -and -not (Get-DeviceStatus $root)) `
            "제목='$title' · 선택='$(Get-SelectedDevice $root)' · 상태바='$(Get-DeviceStatus $root)'"
        Test-InferenceOnChosenGpu $proc 'TensorRT 가 앱이 고른 GPU 한 장에서 (GPU 메모리가 다른 장에 없음)'
    }
    else {
        Check '기본 장치: TensorRT 를 못 쓰면 GPU 에 머묾' ($title -match '\(DirectML\)$' -and (Get-SelectedDevice $root) -eq 'GPU') `
            "제목='$title' · TensorRT 사유='$((($help -split "`n") | Where-Object { $_ -like 'TensorRT:*' }) -join '')'"
    }
    Stop-DetectView $proc; $proc = $null
    $proc = Start-DetectView $ExeDir   # --gpu
    $root = $proc.Root
    $null = Wait-DeviceCheck $root
    Start-Sleep -Seconds 3
    $proc.Refresh()
    Check '--gpu 로 띄우면 확인 뒤에도 GPU 그대로' ($proc.MainWindowTitle -match '\(DirectML\)$' -and (Get-SelectedDevice $root) -eq 'GPU' -and -not (Get-DeviceStatus $root)) `
        "제목='$($proc.MainWindowTitle)' · 선택='$(Get-SelectedDevice $root)'"
    Test-InferenceOnChosenGpu $proc 'DirectML 이 앱이 고른 GPU 한 장에서 (GPU 메모리가 다른 장에 없음)'
    Stop-DetectView $proc; $proc = $null
}
catch { Check '예외' $false (Format-Error $_) }
finally {
    if ($lat) { $lat.Stop() }   # 재는 스레드가 Run-All 의 다음 테스트까지 남지 않게
    Stop-DetectView $proc
    if ($mirror -and (Test-Path $mirror)) { Remove-Item $mirror -Recurse -Force -ErrorAction SilentlyContinue }
    Remove-TestVideos
}

Complete-Test

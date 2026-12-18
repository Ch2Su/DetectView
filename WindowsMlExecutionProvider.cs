// SPDX-License-Identifier: MIT
// 바탕: YoloDotNet.ExecutionProvider.DirectML 1.0 의 DirectMLExecutionProvider
//       (MIT, Copyright (c) Niklas Swärd, https://github.com/NickSwardh/YoloDotNet — 라이선스 전문은 THIRD-PARTY-NOTICES.md).
//       세션에 실행 공급자를 붙이는 부분만 Windows ML 의 EP 장치 API 로 바꿨다.

using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using YoloDotNet.Core;
using YoloDotNet.Enums;
using YoloDotNet.Extensions;
using YoloDotNet.Models;
using YoloDotNet.Models.Interfaces;

namespace DetectView
{
    /// <summary>
    /// Windows ML 에 들어 있는 ONNX Runtime 으로 도는 YoloDotNet 실행 공급자.
    /// 패키지 YoloDotNet.ExecutionProvider.DirectML 은 Microsoft.ML.OnnxRuntime.DirectML 1.23 에 묶여 있는데,
    /// Windows ML 은 같은 이름·같은 서명의 Microsoft.ML.OnnxRuntime(버전 0.0.0.0)과 onnxruntime.dll(지금 1.30)을 가져와
    /// 한 프로세스에 둘 수 없다 → 같은 일을 하는 공급자를 직접 둔다.
    /// GPU 는 Windows ML 에 들어 있는 DirectML 을 쓴다 (EP 카탈로그에서 내려받을 필요 없음).
    /// YoloDotNet 의 ParseOnnx 는 세션을 리플렉션으로 읽으므로(InputMetadata 등 속성 이름만 맞으면 됨) 그대로 쓸 수 있다.
    /// </summary>
    public sealed class WindowsMlExecutionProvider : IExecutionProvider, IDisposable
    {
        private const string DmlEpName = "DmlExecutionProvider";

        public OnnxModel OnnxData { get; }
        public object Session => _session;

        private readonly InferenceSession _session;
        private readonly RunOptions _runOptions = new();
        private readonly long[] _inputShape;
        private readonly string[] _inputNames;
        private readonly string[] _outputNames;
        private readonly int _inputShapeSize;
        private float[] _outputBuffer0 = [];
        private float[] _outputBuffer1 = [];
        private IDisposableReadOnlyCollection<OrtValue>? _currentResult;

        public WindowsMlExecutionProvider(string modelPath, OrtEpDevice device,
                                          IReadOnlyDictionary<string, string>? epOptions = null)
        {
            EnsureEnv();
            using var options = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                // DirectML 은 병렬 실행·메모리 패턴을 지원하지 않는다
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                EnableMemoryPattern = device.EpName != DmlEpName,
                EnableCpuMemArena = true,
            };
            options.AppendExecutionProvider(OrtEnv.Instance(), [device], epOptions ?? new Dictionary<string, string>());
            _session = new InferenceSession(modelPath, options);

            // 세션을 만든 뒤 모델 해석에서 실패하면 세션(GPU·NPU 자원)을 놓고 넘긴다 — 생성자가 실패하면 Dispose 를 부를 곳이 없다
            try
            {
                OnnxData = _session.ParseOnnx();
                var firstInput = OnnxData.InputShapes.FirstOrDefault();
                if (firstInput.Key is null)
                    throw new InvalidOperationException("모델에 입력이 없습니다 (손상됐거나 호환되지 않는 모델).");
                _inputNames = [firstInput.Key];
                _inputShape = firstInput.Value;
                _inputShapeSize = OnnxData.InputShapeSize;
                _outputNames = [.. OnnxData.OutputShapes.Keys];
                AllocateOutputBuffers();
            }
            catch
            {
                _session.Dispose();
                _runOptions.Dispose();
                throw;
            }
        }

        /// <summary>
        /// 고른 DXGI 어댑터와 같은 장의 DirectML EP 장치 (<see cref="FindGpuDevice"/> — LUID 로 맞춘다).
        /// DirectML 장치가 여럿일 수 있다(하이브리드 노트북은 AMD 내장·NVIDIA 둘, 데스크탑은 같은 GPU 두 장).
        /// 못 찾으면 null (호출 측이 대체 장치를 고른다)
        /// </summary>
        internal static OrtEpDevice? FindDmlDevice(GpuAdapters.Adapter adapter) => FindGpuDevice(DmlEpName, adapter);

        /// <summary>고른 어댑터의 장치를 못 찾았을 때의 대체: 첫 DirectML GPU (없으면 null)</summary>
        public static OrtEpDevice? FirstDmlDevice()
        {
            EnsureEnv();
            return OrtEnv.Instance().GetEpDevices().FirstOrDefault(d => d.EpName == DmlEpName);
        }

        /// <summary>EP 장치 하나에서 '어느 장인가'를 가리는 데 쓰는 값. LUID · DXGI 순번은 못 읽으면 null</summary>
        internal readonly record struct DeviceKey(uint VendorId, uint DeviceId, long? Luid, int? AdapterNumber);

        /// <summary>
        /// EP 장치의 하드웨어 메타데이터에서 LUID · DXGI 순번을 읽는다(<see cref="ParseLuid"/> · <see cref="ParseAdapterNumber"/>). 메타데이터가 없으면 ID 만.
        /// 두 값은 따로 읽는다 — 한쪽이 없거나(값이 null 포함) 꼴이 낯설어도 다른 쪽으로 맞출 수 있게(<see cref="PickFor"/> ②는 LUID 를 못 읽은 장치를 DXGI 순번으로 맞춘다).
        /// 예전엔 한 블록에서 읽어 LUID 값의 Trim 이 던지면 순번까지 버렸다 (2026-12-19 리뷰)
        /// </summary>
        internal static DeviceKey KeyOf(OrtEpDevice device)
        {
            var hw = device.HardwareDevice;
            long? luid = null;
            int? number = null;
            IReadOnlyDictionary<string, string>? meta = null;
            try { meta = hw.Metadata.Entries; }
            catch { /* 메타데이터를 안 주는 런타임 — PCI ID 로만 맞춘다 */ }
            if (meta != null)
            {
                try { if (meta.TryGetValue("LUID", out var l)) luid = ParseLuid(l); }
                catch { /* LUID 만 모름 — 순번 · PCI ID 로 */ }
                try { if (meta.TryGetValue("DxgiAdapterNumber", out var n)) number = ParseAdapterNumber(n); }
                catch { /* 순번만 모름 — LUID · PCI ID 로 */ }
            }
            return new(hw.VendorId, hw.DeviceId, luid, number);
        }

        /// <summary>
        /// LUID 글자 → DXGI 의 LUID 와 같은 64비트 값(<c>GpuAdapters.Adapter.Luid</c> — HighPart 를 위 32비트에 부호째, LowPart 를 아래 32비트에). 못 읽으면 null.
        /// 10진수는 부호 없는 꼴과 부호 있는 꼴을 다 받는다 — HighPart(LONG)가 음수면 합친 값을 부호 없는 수(2^63 이상)로도, 음수로도 적을 수 있다. '0x' 로 시작하면 16진수
        /// </summary>
        internal static long? ParseLuid(string? text)
        {
            var s = text?.Trim();
            if (string.IsNullOrEmpty(s)) return null;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return ulong.TryParse(s.AsSpan(2), System.Globalization.NumberStyles.AllowHexSpecifier, inv, out ulong h) ? unchecked((long)h) : null;
            if (ulong.TryParse(s, System.Globalization.NumberStyles.None, inv, out ulong u)) return unchecked((long)u);
            if (long.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign, inv, out long v)) return v;
            return null;
        }

        /// <summary>DXGI 어댑터 순번 글자 → 순번(0 이상). 부호가 붙은 꼴도 읽되 음수는 순번이 아니라 모름(null)으로 본다</summary>
        internal static int? ParseAdapterNumber(string? text)
        {
            var s = text?.Trim();
            if (string.IsNullOrEmpty(s)) return null;
            return int.TryParse(s, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out int i) && i >= 0 ? i : null;
        }

        /// <summary>
        /// EP 장치 목록에서 이 DXGI 어댑터와 <b>같은 장</b>을 고른다 (목록의 순번 — 없으면 -1).
        /// EP 장치 목록의 순서는 DXGI 열거 순서가 아니고, 같은 GPU 가 두 장이면 PCI 벤더·장치 ID 도 같아 ID 로는 못 가른다 —
        /// 데스크탑(RTX 5060 Ti 두 장, 2026-12-18)에서 목록이 어댑터 1 부터 나와 'ID 가 같은 첫 장치'가 앱이 고른 장(바탕화면이 있는 GPU 0)이 아닌
        /// GPU 1 이 됐다. 앱은 자기가 GPU 0 에 있다고 보고 VLM 을 '다른 장'인 GPU 1 로 보내므로(<c>OllamaVlmClient.MainGpuFor</c>) 둘이 한 장에 올라가 서로 느려졌다.
        /// ① LUID 가 같은 장치 ② LUID 를 못 읽은 장치 가운데 DXGI 순번·PCI ID 가 같은 것 ③ PCI ID 가 같은 첫 장치(예전 동작 — 어느 장인지는 모른다)
        /// </summary>
        internal static int PickFor(IReadOnlyList<DeviceKey> devices, GpuAdapters.Adapter adapter)
        {
            for (int i = 0; i < devices.Count; i++)
                if (devices[i].Luid == adapter.Luid) return i;
            for (int i = 0; i < devices.Count; i++)
                if (devices[i].Luid == null && devices[i].AdapterNumber == adapter.Index
                    && devices[i].VendorId == adapter.VendorId && devices[i].DeviceId == adapter.DeviceId) return i;
            for (int i = 0; i < devices.Count; i++)
                if (devices[i].VendorId == adapter.VendorId && devices[i].DeviceId == adapter.DeviceId) return i;
            return -1;
        }

        /// <summary>
        /// 고른 DXGI 어댑터와 같은 장의 EP 장치 (<see cref="PickFor"/> — DirectML · TensorRT 가 같이 쓴다). 그 장에 이 EP 의 장치가 없으면 null (호출 측이 대체 장치를 고른다).
        /// EP 카탈로그에서 받는 공급자(TensorRT)는 등록한 뒤에야 보인다
        /// </summary>
        internal static OrtEpDevice? FindGpuDevice(string epName, GpuAdapters.Adapter adapter)
        {
            EnsureEnv();
            var devices = OrtEnv.Instance().GetEpDevices().Where(d => d.EpName == epName).ToList();
            int i = PickFor(devices.ConvertAll(KeyOf), adapter);
            return i >= 0 ? devices[i] : null;
        }

        /// <summary>등록된 실행 공급자의 장치 (예: VitisAIExecutionProvider · NPU). EP 카탈로그에서 등록한 뒤에야 보인다</summary>
        public static OrtEpDevice? FindEpDevice(string epName, OrtHardwareDeviceType type)
        {
            EnsureEnv();
            return OrtEnv.Instance().GetEpDevices().FirstOrDefault(d => d.EpName == epName && d.HardwareDevice.Type == type);
        }

        // 오류·치명만 로그로 남긴다 (YoloDotNet 공급자와 같게). 장치를 찾을 때 OrtEnv 가 기본 설정으로 먼저 만들어지지 않도록
        // 장치 조회·세션 생성·EP 카탈로그 등록 모두 여기를 먼저 거친다
        internal static void EnsureEnv()
        {
            try
            {
                var envOptions = new EnvironmentCreationOptions { logLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR };
                OrtEnv.CreateInstanceWithOptions(ref envOptions);
            }
            catch (OnnxRuntimeException ex) when (ex.Message.Contains("already exists"))
            {
                // 이미 만들어져 있으면 그대로 쓴다
            }
        }

        public unsafe InferenceResult Run<T>(T[] normalizedPixels) where T : unmanaged
        {
            fixed (T* pData = normalizedPixels)
            {
                var elementType = typeof(T) == typeof(float) ? TensorElementType.Float : TensorElementType.Float16;
                using var input = OrtValue.CreateTensorValueWithData(
                    OrtMemoryInfo.DefaultInstance, elementType, _inputShape, (IntPtr)pData, _inputShapeSize * sizeof(T));

                // 앞 결과의 스팬은 YoloDotNet 이 이미 다 읽었다 — 새 추론 전에 해제
                _currentResult?.Dispose();
                _currentResult = _session.Run(_runOptions, _inputNames, [input], _outputNames);

                if (elementType == TensorElementType.Float)
                {
                    var out0 = _currentResult[0].GetTensorDataAsSpan<float>();
                    var out1 = _currentResult.Count == 2 ? _currentResult[1].GetTensorDataAsSpan<float>() : ReadOnlySpan<float>.Empty;
                    return new InferenceResult(out0, out1);
                }

                // FP16 모델: 결과를 미리 잡아 둔 float 버퍼로 옮긴다
                var h0 = _currentResult[0].GetTensorDataAsSpan<Float16>();
                var h1 = _currentResult.Count == 2 ? _currentResult[1].GetTensorDataAsSpan<Float16>() : ReadOnlySpan<Float16>.Empty;
                for (int i = 0; i < h0.Length; i++) _outputBuffer0[i] = (float)h0[i];
                for (int i = 0; i < h1.Length; i++) _outputBuffer1[i] = (float)h1[i];
                return new InferenceResult(_outputBuffer0, _outputBuffer1);
            }
        }

        // FP16 모델일 때만 출력 버퍼를 미리 잡는다 (프레임마다 할당하지 않게). 크기는 모든 차원의 곱 —
        // YoloDotNet 원본 공급자처럼 앞 차원 두 개만 곱하면 분할 마스크 [1,32,160,160] 같은 4차원 출력에서 Run 이 범위를 넘는다
        private void AllocateOutputBuffers()
        {
            if (OnnxData.ModelDataType == ModelDataType.Float) return;

            _outputBuffer0 = new float[ElementCount(OnnxData.OutputShapes.ElementAt(0).Value)];
            if (OnnxData.OutputShapes.Count == 2)
                _outputBuffer1 = new float[ElementCount(OnnxData.OutputShapes.ElementAt(1).Value)];
        }

        // 동적 차원(-1·0)은 1 로 본다 — 이 앱의 모델은 입출력이 고정이다
        private static int ElementCount(int[] shape) => shape.Aggregate(1, (n, d) => n * Math.Max(1, d));

        public void Dispose()
        {
            _currentResult?.Dispose();
            _session.Dispose();
            _runOptions.Dispose();
        }
    }
}

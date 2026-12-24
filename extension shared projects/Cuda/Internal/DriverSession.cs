using System.Reflection;
using System.Runtime.InteropServices;
using Vorcyc.Mathematics.Extensions.Cuda.Interop;

namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>
/// Process-wide CUDA driver session.
/// </summary>
/// <remarks>
/// The driver is probed once and the result is cached. Calls are serialized on one primary context.
/// Nested <see cref="Open"/> calls on the same thread share the lock.
/// <c>dsp.ptx</c> joined with <c>dsp_extra.ptx</c> is the main image. <c>dsp_bf16.ptx</c> loads only for bfloat16 and requires compute capability 8.0.
/// </remarks>
internal static class DriverSession
{
    const int AttributeMultiprocessors = 16;
    const int AttributeComputeMajor = 75;
    const int AttributeComputeMinor = 76;
    const int PartialCapacity = 8192;

    static readonly object Gate = new();
    [ThreadStatic] static int _depth;

    static int _state;
    static string? _reason;
    static IntPtr _context;
    static CudaDeviceInfo? _info;
    static IntPtr _module;
    static readonly Dictionary<string, IntPtr> Functions = new(StringComparer.Ordinal);

    static ulong _swapRe, _swapIm, _dataRe, _dataIm;
    static int _workspace;
    static ulong _wideSwapRe, _wideSwapIm, _wideDataRe, _wideDataIm;
    static int _workspaceWide;
    static ulong _partialFloat, _resultFloat, _partialDouble, _resultDouble, _partialInt, _resultInt;
    static IntPtr _bf16Module;

    sealed class RotationTable
    {
        public ulong Real;
        public ulong Imag;
    }

    static readonly Dictionary<(int Length, int Width), RotationTable> Rotations = new();
    static readonly Dictionary<(int Length, int Width), ulong> RealTables = new();

    sealed class Twiddle
    {
        public ulong ForwardReal;
        public ulong ForwardImag;
        public ulong InverseReal;
        public ulong InverseImag;
    }

    static readonly Dictionary<int, Twiddle> Twiddles = new();

    internal readonly struct LaunchShape
    {
        public LaunchShape(int blocks, int threads, int trips)
        {
            Blocks = blocks;
            Threads = threads;
            Trips = trips;
        }

        public int Blocks { get; }
        public int Threads { get; }
        public int Trips { get; }

        /// <summary>Grid-stride shape. Reduction kernels require <see cref="Threads"/> of 256.</summary>
        public static LaunchShape For(int work)
        {
            const int threads = 256;
            const int maxBlocks = 1024;
            if (work <= 0)
                return new LaunchShape(0, threads, 0);
            int blocks = (work + threads - 1) / threads;
            if (blocks > maxBlocks)
                blocks = maxBlocks;
            int stride = blocks * threads;
            int trips = (work + stride - 1) / stride;
            return new LaunchShape(blocks, threads, trips);
        }
    }

    internal static Session Open() => Session.Open();

    internal readonly ref struct Session
    {
        public static Session Open()
        {
            Monitor.Enter(Gate);
            try
            {
                _depth++;
                if (_depth == 1)
                    EnsureCore();
                return new Session();
            }
            catch
            {
                _depth--;
                Monitor.Exit(Gate);
                throw;
            }
        }

        public void Dispose()
        {
            try
            {
                if (_depth == 1 && _state == 1)
                    Sync();
            }
            finally
            {
                _depth--;
                Monitor.Exit(Gate);
            }
        }
    }

    internal static bool TryAvailable(out string? reason)
    {
        int state = Volatile.Read(ref _state);
        if (state > 0)
        {
            reason = null;
            return true;
        }

        if (state < 0)
        {
            reason = _reason;
            return false;
        }

        try
        {
            using var _ = Session.Open();
            reason = null;
            return true;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return false;
        }
    }

    internal static CudaDeviceInfo? Info => _info;

    internal static string? UnavailableReason => _reason;

    static void EnsureCore()
    {
        if (_state == 1)
        {
            SetCurrent();
            return;
        }

        if (_state < 0)
            throw new CudaException(_reason ?? "CUDA driver is unavailable.");

        try
        {
            Probe();
        }
        catch (Exception ex)
        {
            _reason = ex.Message;
            Volatile.Write(ref _state, -1);
            throw;
        }
    }

    internal static int ComputeMajor => _info?.ComputeMajor ?? 0;

    static void Probe()
    {
        if (Environment.GetEnvironmentVariable("VORCYC_CUDA_DISABLE") == "1")
            throw new CudaException("CUDA is disabled by VORCYC_CUDA_DISABLE.");

        if (!NativeLibrary.TryLoad("nvcuda", out _))
            throw new CudaException("nvcuda.dll was not found. The CUDA extension needs the NVIDIA driver, not the CUDA Toolkit.");

        Check(DriverNative.Init(0), "cuInit");
        Check(DriverNative.DriverGetVersion(out int driverVersion), "cuDriverGetVersion");
        Check(DriverNative.DeviceGetCount(out int count), "cuDeviceGetCount");
        if (count < 1)
            throw new CudaException("The NVIDIA driver is loaded and no CUDA device was found.", 100);

        Check(DriverNative.DeviceGet(out int device, 0), "cuDeviceGet");
        var nameBytes = new byte[256];
        unsafe
        {
            fixed (byte* name = nameBytes)
                Check(DriverNative.DeviceGetName((IntPtr)name, nameBytes.Length, device), "cuDeviceGetName");
        }

        int end = Array.IndexOf(nameBytes, (byte)0);
        string deviceName = System.Text.Encoding.UTF8.GetString(nameBytes, 0, end < 0 ? nameBytes.Length : end).Trim();
        Check(DriverNative.DeviceTotalMem(out ulong total, device), "cuDeviceTotalMem_v2");
        Check(DriverNative.DeviceGetAttribute(out int major, AttributeComputeMajor, device), "cuDeviceGetAttribute");
        Check(DriverNative.DeviceGetAttribute(out int minor, AttributeComputeMinor, device), "cuDeviceGetAttribute");
        Check(DriverNative.DeviceGetAttribute(out int sms, AttributeMultiprocessors, device), "cuDeviceGetAttribute");
        Check(DriverNative.PrimaryCtxRetain(out IntPtr context, device), "cuDevicePrimaryCtxRetain");
        _context = context;
        _info = new CudaDeviceInfo(deviceName, major, minor, sms, total, driverVersion);
        SetCurrent();
        Volatile.Write(ref _state, 1);
        _reason = null;
    }

    static void SetCurrent()
        => Check(DriverNative.CtxSetCurrent(_context), "cuCtxSetCurrent");

    internal static void Sync()
        => Check(DriverNative.CtxSynchronize(), "cuCtxSynchronize");

    internal static ulong Alloc(ulong bytes)
    {
        Check(DriverNative.MemAlloc(out ulong pointer, bytes), "cuMemAlloc_v2");
        if (pointer == 0)
            throw new CudaException("cuMemAlloc_v2 returned a null pointer.", 2);
        return pointer;
    }

    internal static void Free(ulong pointer)
    {
        if (pointer != 0)
            Check(DriverNative.MemFree(pointer), "cuMemFree_v2");
    }

    internal static void CopyHostToDevice(ulong destination, IntPtr source, ulong bytes)
    {
        if (bytes != 0)
            Check(DriverNative.MemcpyHtoD(destination, source, bytes), "cuMemcpyHtoD_v2");
    }

    internal static void CopyDeviceToHost(IntPtr destination, ulong source, ulong bytes)
    {
        if (bytes != 0)
            Check(DriverNative.MemcpyDtoH(destination, source, bytes), "cuMemcpyDtoH_v2");
    }

    internal static void CopyDevice(ulong destination, ulong source, ulong bytes)
    {
        if (bytes != 0 && destination != source)
            Check(DriverNative.MemcpyDtoD(destination, source, bytes), "cuMemcpyDtoD_v2");
    }

    internal static void Memset(ulong destination, ulong bytes, byte value)
    {
        if (bytes != 0)
            Check(DriverNative.MemsetD8(destination, value, bytes), "cuMemsetD8_v2");
    }

    internal static unsafe void Launch(string name, int blocks, int threads, params IntPtr[] arguments)
        => Launch(name, blocks, threads, 0u, arguments);

    internal static unsafe void Launch(string name, int blocks, int threads, uint sharedBytes, params IntPtr[] arguments)
    {
        if (blocks <= 0)
            return;
        IntPtr function = GetFunction(name);
        fixed (IntPtr* pointer = arguments)
        {
            Check(DriverNative.LaunchKernel(
                function,
                (uint)blocks, 1, 1,
                (uint)threads, 1, 1,
                sharedBytes,
                IntPtr.Zero,
                (IntPtr)pointer,
                IntPtr.Zero), name);
        }
    }

    static IntPtr GetFunction(string name)
    {
        EnsureModule();
        if (!Functions.TryGetValue(name, out IntPtr function) || function == IntPtr.Zero)
            throw new CudaException("PTX image has no kernel named " + name + ".");
        return function;
    }

    static void EnsureModule()
    {
        if (_module != IntPtr.Zero)
            return;

        _module = LoadImage(ReadPtx());
        foreach (string name in Ptx.KernelNames)
            Bind(_module, name);
    }

    static void Bind(IntPtr module, string name)
    {
        Check(DriverNative.ModuleGetFunction(out IntPtr function, module, name), "cuModuleGetFunction " + name);
        if (function == IntPtr.Zero)
            throw new CudaException("cuModuleGetFunction returned a null handle for " + name + ".");
        Functions.Add(name, function);
    }

    static unsafe IntPtr LoadImage(byte[] image)
    {
        var errorLog = new byte[262144];
        var infoLog = new byte[65536];
        fixed (byte* imagePointer = image)
        fixed (byte* errorPointer = errorLog)
        fixed (byte* infoPointer = infoLog)
        {
            uint errorSize = (uint)errorLog.Length;
            uint infoSize = (uint)infoLog.Length;
            int ignored = 0;
            int* options = stackalloc int[5];
            options[0] = 5;
            options[1] = 6;
            options[2] = 3;
            options[3] = 4;
            options[4] = 8;
            IntPtr* values = stackalloc IntPtr[5];
            values[0] = (IntPtr)errorPointer;
            values[1] = (IntPtr)(&errorSize);
            values[2] = (IntPtr)infoPointer;
            values[3] = (IntPtr)(&infoSize);
            values[4] = (IntPtr)(&ignored);
            int status = DriverNative.ModuleLoadDataEx(out IntPtr module, (IntPtr)imagePointer, 5, (IntPtr)options, (IntPtr)values);
            if (status != 0)
            {
                string errorText = LogText(errorPointer);
                string infoText = LogText(infoPointer);
                throw new CudaException(
                    "cuModuleLoadDataEx failed (" + Describe(status) + "). " + errorText + " " + infoText,
                    status);
            }

            return module;
        }
    }

    static byte[] ReadPtx()
    {
        byte[] main = ReadResource("Kernels.dsp.ptx");
        byte[] extra = ReadResource("Kernels.dsp_extra.ptx");
        var image = new byte[main.Length - 1 + extra.Length];
        Buffer.BlockCopy(main, 0, image, 0, main.Length - 1);
        Buffer.BlockCopy(extra, 0, image, main.Length - 1, extra.Length);
        return image;
    }

    static byte[] ReadResource(string suffix)
    {
        var assembly = typeof(DriverSession).Assembly;
        string? resource = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(suffix, StringComparison.Ordinal));
        if (resource is null)
        {
            string found = string.Join(", ", assembly.GetManifestResourceNames());
            throw new CudaException("Embedded " + suffix + " is missing. Resources: " + found);
        }

        using Stream? stream = assembly.GetManifestResourceStream(resource);
        if (stream is null)
            throw new CudaException("Embedded " + suffix + " could not be opened.");
        var bytes = new byte[stream.Length + 1];
        stream.ReadExactly(bytes, 0, (int)stream.Length);
        return bytes;
    }

    internal static void EnsureBf16()
    {
        EnsureModule();
        if (_bf16Module != IntPtr.Zero)
            return;
        if (_info is null || _info.ComputeMajor < 8)
            throw new CudaException("BFloat16 requires compute capability 8.0.");

        byte[] image = ReadResource("Kernels.dsp_bf16.ptx");
        _bf16Module = LoadImage(image);
        Bind(_bf16Module, "widen_bf16");
        Bind(_bf16Module, "narrow_bf16");
    }

    static unsafe string LogText(byte* text)
    {
        if (text == null || text[0] == 0)
            return "";
        return Marshal.PtrToStringUTF8((IntPtr)text) ?? "";
    }

    internal static void Workspace(int samples, out ulong swapReal, out ulong swapImag, out ulong dataReal, out ulong dataImag)
    {
        if (samples > _workspace)
        {
            ulong bytes = (ulong)samples * 4UL;
            ulong swapRealNew = 0, swapImagNew = 0, dataRealNew = 0, dataImagNew = 0;
            try
            {
                swapRealNew = Alloc(bytes);
                swapImagNew = Alloc(bytes);
                dataRealNew = Alloc(bytes);
                dataImagNew = Alloc(bytes);
            }
            catch
            {
                if (swapRealNew != 0) DriverNative.MemFree(swapRealNew);
                if (swapImagNew != 0) DriverNative.MemFree(swapImagNew);
                if (dataRealNew != 0) DriverNative.MemFree(dataRealNew);
                if (dataImagNew != 0) DriverNative.MemFree(dataImagNew);
                throw;
            }

            Free(_swapRe);
            Free(_swapIm);
            Free(_dataRe);
            Free(_dataIm);
            _swapRe = swapRealNew;
            _swapIm = swapImagNew;
            _dataRe = dataRealNew;
            _dataIm = dataImagNew;
            _workspace = samples;
        }

        swapReal = _swapRe;
        swapImag = _swapIm;
        dataReal = _dataRe;
        dataImag = _dataIm;
    }

    internal static void Scratch(int width, int samples, out ulong dataReal, out ulong dataImag, out ulong swapReal, out ulong swapImag)
    {
        if (width == 8)
            Grow(ref _workspaceWide, ref _wideSwapRe, ref _wideSwapIm, ref _wideDataRe, ref _wideDataIm, samples, 8);
        else
            Grow(ref _workspace, ref _swapRe, ref _swapIm, ref _dataRe, ref _dataIm, samples, 4);

        if (width == 8)
        {
            dataReal = _wideDataRe;
            dataImag = _wideDataIm;
            swapReal = _wideSwapRe;
            swapImag = _wideSwapIm;
        }
        else
        {
            dataReal = _dataRe;
            dataImag = _dataIm;
            swapReal = _swapRe;
            swapImag = _swapIm;
        }
    }

    static void Grow(ref int capacity, ref ulong swapReal, ref ulong swapImag, ref ulong dataReal, ref ulong dataImag, int samples, int width)
    {
        if (samples <= capacity)
            return;
        ulong bytes = (ulong)samples * (ulong)width;
        ulong swapRealNew = 0, swapImagNew = 0, dataRealNew = 0, dataImagNew = 0;
        try
        {
            swapRealNew = Alloc(bytes);
            swapImagNew = Alloc(bytes);
            dataRealNew = Alloc(bytes);
            dataImagNew = Alloc(bytes);
        }
        catch
        {
            if (swapRealNew != 0) DriverNative.MemFree(swapRealNew);
            if (swapImagNew != 0) DriverNative.MemFree(swapImagNew);
            if (dataRealNew != 0) DriverNative.MemFree(dataRealNew);
            if (dataImagNew != 0) DriverNative.MemFree(dataImagNew);
            throw;
        }

        Free(swapReal);
        Free(swapImag);
        Free(dataReal);
        Free(dataImag);
        swapReal = swapRealNew;
        swapImag = swapImagNew;
        dataReal = dataRealNew;
        dataImag = dataImagNew;
        capacity = samples;
    }

    internal static void Rotation(int width, int n, out ulong real, out ulong imag)
    {
        var key = (n, width);
        if (!Rotations.TryGetValue(key, out RotationTable? table))
        {
            table = UploadRotation(width, n);
            Rotations.Add(key, table);
        }

        real = table.Real;
        imag = table.Imag;
    }

    static RotationTable UploadRotation(int width, int n)
    {
        ulong bytes = (ulong)n * (ulong)width;
        ulong real = 0, imag = 0;
        try
        {
            real = Alloc(bytes);
            imag = Alloc(bytes);
            if (width == 8)
            {
                var realHost = new double[n];
                var imagHost = new double[n];
                for (int k = 0; k < n; k++)
                {
                    double angle = -2.0 * Math.PI * k / n;
                    realHost[k] = Math.Cos(angle);
                    imagHost[k] = Math.Sin(angle);
                }

                Upload(real, realHost);
                Upload(imag, imagHost);
            }
            else
            {
                var realHost = new float[n];
                var imagHost = new float[n];
                for (int k = 0; k < n; k++)
                {
                    double angle = -2.0 * Math.PI * k / n;
                    realHost[k] = (float)Math.Cos(angle);
                    imagHost[k] = (float)Math.Sin(angle);
                }

                Upload(real, realHost);
                Upload(imag, imagHost);
            }
        }
        catch
        {
            Free(real);
            Free(imag);
            throw;
        }

        return new RotationTable { Real = real, Imag = imag };
    }

    internal static ulong RealCoefficients(int width, int n)
    {
        var key = (n, width);
        if (RealTables.TryGetValue(key, out ulong pointer))
            return pointer;

        int half = n / 2;
        int count = half * 4;
        ulong bytes = (ulong)count * (ulong)width;
        pointer = Alloc(bytes);
        try
        {
            if (width == 8)
            {
                var host = new double[count];
                FillCoefficients(half, host);
                Upload(pointer, host);
            }
            else
            {
                var host = new float[count];
                FillCoefficients(half, host);
                Upload(pointer, host);
            }
        }
        catch
        {
            Free(pointer);
            throw;
        }

        RealTables.Add(key, pointer);
        return pointer;
    }

    static void FillCoefficients(int half, double[] host)
    {
        for (int i = 0; i < half; i++)
        {
            double s = Math.Sin(Math.PI * i / half);
            double c = Math.Cos(Math.PI * i / half);
            int o = i * 4;
            host[o] = 0.5 * (1.0 - s);
            host[o + 1] = -0.5 * c;
            host[o + 2] = 0.5 * (1.0 + s);
            host[o + 3] = 0.5 * c;
        }
    }

    static void FillCoefficients(int half, float[] host)
    {
        var wide = new double[half * 4];
        FillCoefficients(half, wide);
        for (int i = 0; i < wide.Length; i++)
            host[i] = (float)wide[i];
    }

    internal static void TwiddlePointers(int n, bool inverse, int step, out ulong real, out ulong imag)
    {
        if (!Twiddles.TryGetValue(n, out Twiddle? entry))
        {
            entry = UploadTwiddles(n);
            Twiddles.Add(n, entry);
        }

        ulong offset = (ulong)(step - 1) * 4UL;
        if (inverse)
        {
            real = entry.InverseReal + offset;
            imag = entry.InverseImag + offset;
        }
        else
        {
            real = entry.ForwardReal + offset;
            imag = entry.ForwardImag + offset;
        }
    }

    static Twiddle UploadTwiddles(int n)
    {
        int length = n - 1;
        var forwardReal = new float[length];
        var forwardImag = new float[length];
        var inverseReal = new float[length];
        var inverseImag = new float[length];
        FillTwiddles(n, inverse: false, forwardReal, forwardImag);
        FillTwiddles(n, inverse: true, inverseReal, inverseImag);
        ulong bytes = (ulong)length * 4UL;
        ulong forwardRealDevice = 0, forwardImagDevice = 0, inverseRealDevice = 0, inverseImagDevice = 0;
        try
        {
            forwardRealDevice = Alloc(bytes);
            forwardImagDevice = Alloc(bytes);
            inverseRealDevice = Alloc(bytes);
            inverseImagDevice = Alloc(bytes);
            Upload(forwardRealDevice, forwardReal);
            Upload(forwardImagDevice, forwardImag);
            Upload(inverseRealDevice, inverseReal);
            Upload(inverseImagDevice, inverseImag);
        }
        catch
        {
            Free(forwardRealDevice);
            Free(forwardImagDevice);
            Free(inverseRealDevice);
            Free(inverseImagDevice);
            throw;
        }

        return new Twiddle
        {
            ForwardReal = forwardRealDevice,
            ForwardImag = forwardImagDevice,
            InverseReal = inverseRealDevice,
            InverseImag = inverseImagDevice
        };
    }

    static void FillTwiddles(int n, bool inverse, float[] real, float[] imag)
    {
        double sign = inverse ? 1.0 : -1.0;
        for (int step = 1; step < n; step <<= 1)
        {
            int offset = step - 1;
            for (int k = 0; k < step; k++)
            {
                double angle = sign * Math.PI * k / step;
                real[offset + k] = (float)Math.Cos(angle);
                imag[offset + k] = (float)Math.Sin(angle);
            }
        }
    }

    static unsafe void Upload(ulong destination, float[] values)
    {
        fixed (float* pointer = values)
            CopyHostToDevice(destination, (IntPtr)pointer, (ulong)values.Length * 4UL);
    }

    static unsafe void Upload(ulong destination, double[] values)
    {
        fixed (double* pointer = values)
            CopyHostToDevice(destination, (IntPtr)pointer, (ulong)values.Length * 8UL);
    }

    internal static void EnsureDoublePartials()
    {
        if (_partialDouble != 0)
            return;
        _partialDouble = Alloc(PartialCapacity * 8UL);
        _resultDouble = Alloc(8);
    }

    internal static ulong PartialDouble => _partialDouble;
    internal static ulong ResultDouble => _resultDouble;

    internal static unsafe double ReadDouble(ulong source)
    {
        double value;
        CopyDeviceToHost((IntPtr)(&value), source, 8);
        return value;
    }

    internal static void EnsurePartials()
    {
        if (_partialFloat != 0)
            return;
        _partialFloat = Alloc(PartialCapacity * 4UL);
        _resultFloat = Alloc(4);
        _partialInt = Alloc(PartialCapacity * 4UL);
        _resultInt = Alloc(4);
    }

    internal static ulong PartialFloat => _partialFloat;
    internal static ulong ResultFloat => _resultFloat;
    internal static ulong PartialInt => _partialInt;
    internal static ulong ResultInt => _resultInt;

    internal static unsafe float ReadFloat(ulong source)
    {
        float value;
        CopyDeviceToHost((IntPtr)(&value), source, 4);
        return value;
    }

    internal static unsafe int ReadInt(ulong source)
    {
        int value;
        CopyDeviceToHost((IntPtr)(&value), source, 4);
        return value;
    }

    static void Check(int status, string call)
    {
        if (status != 0)
            throw new CudaException(call + " failed (" + Describe(status) + ").", status);
    }

    static string Describe(int status)
    {
        try
        {
            DriverNative.GetErrorName(status, out IntPtr name);
            DriverNative.GetErrorString(status, out IntPtr text);
            string? nameText = name == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(name);
            string? detail = text == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(text);
            if (string.IsNullOrEmpty(nameText))
                return status.ToString();
            return string.IsNullOrEmpty(detail) ? nameText : nameText + ": " + detail;
        }
        catch
        {
            return status.ToString();
        }
    }
}

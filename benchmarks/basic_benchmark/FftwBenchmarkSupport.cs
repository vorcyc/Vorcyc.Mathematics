using System.Runtime.InteropServices;
using Vorcyc.Mathematics.Extensions.FFTW.Interop;
using Vorcyc.Mathematics.Numerics;

namespace basic_benchmark;

internal static class FftwNative
{
    private static readonly object Gate = new();
    private static bool _loaded;

    public static void EnsureLoaded()
    {
        if (_loaded)
            return;

        lock (Gate)
        {
            if (_loaded)
                return;

            Load("libfftw3-3.dll");
            Load("libfftw3f-3.dll");
            _loaded = true;
        }
    }

    private static void Load(string fileName)
    {
        if (NativeLibrary.TryLoad(fileName, out _))
            return;

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, "bin", "fftw-native", fileName);
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out _))
                return;
            directory = directory.Parent;
        }

        throw new DllNotFoundException(
            $"Could not load {fileName}. Place it next to the benchmark executable, on PATH, or in bin/fftw-native.");
    }
}

internal sealed class FftwComplexPlanFp32 : IDisposable
{
    private GCHandle _input;
    private GCHandle _output;
    private IntPtr _plan;

    public FftwComplexPlanFp32(ComplexFp32[] input, ComplexFp32[] output, fftw_direction direction)
    {
        FftwNative.EnsureLoaded();
        _input = GCHandle.Alloc(input, GCHandleType.Pinned);
        _output = GCHandle.Alloc(output, GCHandleType.Pinned);
        _plan = fftwf.dft_1d(input.Length, _input.AddrOfPinnedObject(), _output.AddrOfPinnedObject(), direction, fftw_flags.Estimate);
        if (_plan == IntPtr.Zero)
            throw new InvalidOperationException("FFTW failed to create a single-precision complex plan.");
    }

    public void Execute() => fftwf.execute(_plan);

    public void Dispose()
    {
        if (_plan != IntPtr.Zero)
        {
            fftwf.destroy_plan(_plan);
            _plan = IntPtr.Zero;
        }

        if (_input.IsAllocated)
            _input.Free();
        if (_output.IsAllocated)
            _output.Free();
    }
}

internal sealed class FftwComplexPlanFp64 : IDisposable
{
    private GCHandle _input;
    private GCHandle _output;
    private IntPtr _plan;

    public FftwComplexPlanFp64(System.Numerics.Complex[] input, System.Numerics.Complex[] output, fftw_direction direction)
    {
        FftwNative.EnsureLoaded();
        _input = GCHandle.Alloc(input, GCHandleType.Pinned);
        _output = GCHandle.Alloc(output, GCHandleType.Pinned);
        _plan = fftw.dft_1d(input.Length, _input.AddrOfPinnedObject(), _output.AddrOfPinnedObject(), direction, fftw_flags.Estimate);
        if (_plan == IntPtr.Zero)
            throw new InvalidOperationException("FFTW failed to create a double-precision complex plan.");
    }

    public void Execute() => fftw.execute(_plan);

    public void Dispose()
    {
        if (_plan != IntPtr.Zero)
        {
            fftw.destroy_plan(_plan);
            _plan = IntPtr.Zero;
        }

        if (_input.IsAllocated)
            _input.Free();
        if (_output.IsAllocated)
            _output.Free();
    }
}

internal sealed class FftwRealPlanFp32 : IDisposable
{
    private GCHandle _input;
    private GCHandle _output;
    private IntPtr _plan;

    public FftwRealPlanFp32(float[] input, ComplexFp32[] output)
    {
        FftwNative.EnsureLoaded();
        _input = GCHandle.Alloc(input, GCHandleType.Pinned);
        _output = GCHandle.Alloc(output, GCHandleType.Pinned);
        _plan = fftwf.dft_r2c_1d(input.Length, _input.AddrOfPinnedObject(), _output.AddrOfPinnedObject(), fftw_flags.Estimate);
        if (_plan == IntPtr.Zero)
            throw new InvalidOperationException("FFTW failed to create a single-precision real-to-complex plan.");
    }

    public void Execute() => fftwf.execute(_plan);

    public void Dispose()
    {
        if (_plan != IntPtr.Zero)
        {
            fftwf.destroy_plan(_plan);
            _plan = IntPtr.Zero;
        }

        if (_input.IsAllocated)
            _input.Free();
        if (_output.IsAllocated)
            _output.Free();
    }
}

internal sealed class FftwRealPlanFp64 : IDisposable
{
    private GCHandle _input;
    private GCHandle _output;
    private IntPtr _plan;

    public FftwRealPlanFp64(double[] input, System.Numerics.Complex[] output)
    {
        FftwNative.EnsureLoaded();
        _input = GCHandle.Alloc(input, GCHandleType.Pinned);
        _output = GCHandle.Alloc(output, GCHandleType.Pinned);
        _plan = fftw.dft_r2c_1d(input.Length, _input.AddrOfPinnedObject(), _output.AddrOfPinnedObject(), fftw_flags.Estimate);
        if (_plan == IntPtr.Zero)
            throw new InvalidOperationException("FFTW failed to create a double-precision real-to-complex plan.");
    }

    public void Execute() => fftw.execute(_plan);

    public void Dispose()
    {
        if (_plan != IntPtr.Zero)
        {
            fftw.destroy_plan(_plan);
            _plan = IntPtr.Zero;
        }

        if (_input.IsAllocated)
            _input.Free();
        if (_output.IsAllocated)
            _output.Free();
    }
}

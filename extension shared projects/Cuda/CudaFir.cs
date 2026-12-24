using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>Direct and block FIR convolution kept in device memory.</summary>
/// <remarks>
/// <see cref="CudaFir.Direct{T}"/> writes <c>signal.Length + kernel.Length - 1</c> samples, the same sum as <c>FirFilter&lt;T&gt;.ApplyDifferenceEquation</c>.
/// Half and bfloat16 are widened to float and rounded back, ties to even. Bfloat16 requires compute capability 8.0.
/// </remarks>
public static class CudaFir
{
    /// <summary>
    /// Full linear convolution. Writes <c>signal.Length + kernel.Length - 1</c> samples.
    /// </summary>
    public static void Direct<T>(CudaBuffer<T> signal, CudaBuffer<T> kernel, CudaBuffer<T> output) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(output);
        if (signal.Length < 1 || kernel.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(signal), "SignalFp32 and kernel must be non-empty.");
        int full = checked(signal.Length + kernel.Length - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output) || ReferenceEquals(kernel, output) || ReferenceEquals(signal, kernel))
            throw new ArgumentException("SignalFp32, kernel, and output must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var signalWide = Narrow.Load(signal);
            using var kernelWide = Narrow.Load(kernel);
            using var wide = new CudaBuffer<float>(full);
            DspLaunch.DirectFir(4, signalWide.DevicePointer, kernelWide.DevicePointer, wide.DevicePointer, signal.Length, kernel.Length, full);
            Narrow.Store(wide, output, full);
            return;
        }

        DspLaunch.DirectFir(ElementKind.ComputeWidth<T>(), signal.DevicePointer, kernel.DevicePointer, output.DevicePointer, signal.Length, kernel.Length, full);
    }
}

/// <summary>
/// Overlap-add or overlap-save convolution. The kernel spectrum stays on the device.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Apply"/> matches <c>OlaBlockConvolver&lt;T&gt;.ApplyTo</c> or <c>OlsBlockConvolver&lt;T&gt;.ApplyTo</c>,
/// including the flushed tail. <see cref="Process"/> continues from the retained overlap and emits one sample per input sample.
/// <c>fftSize</c> rounds up to a power of two and must cover the kernel. The hop is <c>fftSize - kernel.Length + 1</c>.
/// </para>
/// <para>
/// Half and bfloat16 are widened to float for the transform and rounded back on write, ties to even. Bfloat16 requires compute capability 8.0.
/// </para>
/// </remarks>
public sealed class CudaBlockConvolver<T> : IDisposable where T : unmanaged
{
    readonly CudaBlockConvolver<float>? _inner;
    readonly bool _overlapAdd;
    readonly int _width;
    readonly int _bins;
    readonly int _tailLength;
    CudaBuffer<T>? _kernelReal;
    CudaBuffer<T>? _kernelImag;
    CudaBuffer<T>? _tail;
    CudaBuffer<T>? _time;
    CudaBuffer<T>? _spectrumReal;
    CudaBuffer<T>? _spectrumImag;
    int _disposed;

    CudaBlockConvolver(ReadOnlySpan<T> kernel, int fftSize, bool overlapSave)
    {
        ElementKind.Check<T>();
        if (kernel.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(kernel), "Kernel must be non-empty.");
        if (fftSize < 1)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be positive.");

        if (ElementKind.IsNarrow<T>())
        {
            var wide = new float[kernel.Length];
            for (int i = 0; i < kernel.Length; i++)
                wide[i] = (float)ElementKind.ToDouble(kernel[i]);
            _inner = overlapSave
                ? CudaBlockConvolver<float>.OverlapSave(wide, fftSize)
                : CudaBlockConvolver<float>.OverlapAdd(wide, fftSize);
            KernelLength = kernel.Length;
            FftSize = _inner.FftSize;
            HopSize = _inner.HopSize;
            return;
        }

        FftSize = fftSize.NextPowerOf2;
        if (kernel.Length > FftSize)
            throw new ArgumentOutOfRangeException(nameof(kernel), "Kernel is longer than the FFT.");
        _width = ElementKind.ComputeWidth<T>();
        FftEngine.RequireFactorable(_width, Math.Max(FftSize / 2, 1));
        KernelLength = kernel.Length;
        HopSize = FftSize - KernelLength + 1;
        _bins = FftSize / 2 + 1;
        _tailLength = Math.Max(0, KernelLength - 1);
        _overlapAdd = !overlapSave;

        using var session = DriverSession.Open();
        try
        {
            using var padded = new CudaBuffer<T>(FftSize);
            padded.Clear();
            if (typeof(T) == typeof(double))
                ((CudaBuffer<double>)(object)padded).Upload(ToDouble(kernel));
            else
                ((CudaBuffer<float>)(object)padded).Upload(ToFloat(kernel));
            _kernelReal = new CudaBuffer<T>(_bins);
            _kernelImag = new CudaBuffer<T>(_bins);
            _tail = new CudaBuffer<T>(Math.Max(_tailLength, 1));
            _tail.Clear();
            FftEngine.RealForward(_width, padded.DevicePointer, _kernelReal.DevicePointer, _kernelImag.DevicePointer, FftSize, 1);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>FFT length after rounding up to a power of two.</summary>
    public int FftSize { get; }

    /// <summary>Kernel length.</summary>
    public int KernelLength { get; }

    /// <summary>Samples consumed and produced by one block.</summary>
    public int HopSize { get; }

    /// <summary>Overlap-add convolver. <paramref name="fftSize"/> is rounded up to a power of two.</summary>
    public static CudaBlockConvolver<T> OverlapAdd(ReadOnlySpan<T> kernel, int fftSize)
        => new(kernel, fftSize, overlapSave: false);

    /// <summary>Overlap-save convolver. <paramref name="fftSize"/> is rounded up to a power of two.</summary>
    public static CudaBlockConvolver<T> OverlapSave(ReadOnlySpan<T> kernel, int fftSize)
        => new(kernel, fftSize, overlapSave: true);

    /// <summary>Clears the retained overlap.</summary>
    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_inner is not null)
        {
            _inner.Reset();
            return;
        }

        if (_tailLength == 0)
            return;
        using var session = DriverSession.Open();
        DriverSession.Memset(_tail!.DevicePointer, (ulong)_tailLength * (ulong)_width, 0);
    }

    /// <summary>
    /// One-shot convolution. Resets first and writes <c>signal.Length + kernel.Length - 1</c> samples.
    /// </summary>
    public void Apply(CudaBuffer<T> signal, CudaBuffer<T> output)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int full = checked(signal.Length + KernelLength - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        Reset();
        if (_inner is not null)
        {
            using var session = DriverSession.Open();
            using var signalWide = Narrow.Load(signal);
            using var wide = new CudaBuffer<float>(full);
            _inner.Apply(signalWide, wide);
            Narrow.Store(wide, output, full);
            return;
        }

        int pending = signal.Length >= HopSize - 1 ? 0 : HopSize - 1 - signal.Length;
        int leading = Math.Min(pending, full);
        using (var session = DriverSession.Open())
        {
            if (leading > 0)
                DriverSession.Memset(output.DevicePointer, (ulong)leading * (ulong)_width, 0);
            if (leading < full)
                Emit(signal.DevicePointer, signal.Length, output.DevicePointer, leading, full - leading);
        }
    }

    /// <summary>
    /// Continues a stream. <paramref name="signal"/> length must be a multiple of <see cref="HopSize"/>.
    /// Writes the same number of samples, matching the next slice of <see cref="Apply"/>.
    /// </summary>
    public void Process(CudaBuffer<T> signal, CudaBuffer<T> output)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (signal.Length < 1 || signal.Length % HopSize != 0)
            throw new ArgumentException("Input length must be a positive multiple of the hop.", nameof(signal));
        if (output.Length < signal.Length)
            throw new ArgumentException("Need " + signal.Length.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        if (_inner is not null)
        {
            using var session = DriverSession.Open();
            using var signalWide = Narrow.Load(signal);
            using var wide = new CudaBuffer<float>(signal.Length);
            _inner.Process(signalWide, wide);
            Narrow.Store(wide, output, signal.Length);
            return;
        }

        using var native = DriverSession.Open();
        Emit(signal.DevicePointer, signal.Length, output.DevicePointer, 0, signal.Length);
    }

    /// <summary>Releases the retained spectrum and overlap.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _inner?.Dispose();
        _kernelReal?.Dispose();
        _kernelImag?.Dispose();
        _tail?.Dispose();
        _time?.Dispose();
        _spectrumReal?.Dispose();
        _spectrumImag?.Dispose();
    }

    void Emit(ulong signal, int signalLength, ulong output, int outputOffset, int count)
    {
        int produced = 0;
        int fed = 0;
        while (produced < count)
        {
            int frames = Math.Min(16, (count - produced + HopSize - 1) / HopSize);
            Ensure(frames);
            int origin = checked(fed * HopSize);
            if (_overlapAdd)
                DspLaunch.PackOla(_width, signal, _time!.DevicePointer, origin, HopSize, FftSize, signalLength, frames);
            else
            {
                for (int row = 0; row < frames; row++)
                {
                    ulong rowPointer = DspLaunch.At(_time!.DevicePointer, row * FftSize, _width);
                    DspLaunch.PackOls(_width, signal, _tail!.DevicePointer, rowPointer, checked(origin + row * HopSize), _tailLength, FftSize, signalLength);
                    Copy(_tail.DevicePointer, DspLaunch.At(rowPointer, HopSize, _width), _tailLength);
                }
            }

            FftEngine.RealForward(_width, _time!.DevicePointer, _spectrumReal!.DevicePointer, _spectrumImag!.DevicePointer, FftSize, frames);
            DspLaunch.BroadcastMultiply(_width, _spectrumReal.DevicePointer, _spectrumImag.DevicePointer, _kernelReal!.DevicePointer, _kernelImag!.DevicePointer, _bins, frames);
            FftEngine.RealInverse(_width, _spectrumReal.DevicePointer, _spectrumImag.DevicePointer, _time.DevicePointer, FftSize, frames);

            for (int row = 0; row < frames && produced < count; row++)
            {
                ulong rowPointer = DspLaunch.At(_time.DevicePointer, row * FftSize, _width);
                int emitAt = 0;
                if (_overlapAdd)
                {
                    if (_tailLength > 0)
                    {
                        DspLaunch.AddRange(_width, rowPointer, _tail!.DevicePointer, _tailLength);
                        Copy(_tail.DevicePointer, DspLaunch.At(rowPointer, HopSize, _width), _tailLength);
                    }
                }
                else
                    emitAt = _tailLength;

                int take = Math.Min(HopSize, count - produced);
                Copy(DspLaunch.At(output, outputOffset + produced, _width), DspLaunch.At(rowPointer, emitAt, _width), take);
                produced += take;
            }

            fed += frames;
        }
    }

    void Ensure(int frames)
    {
        int timeCount = checked(frames * FftSize);
        int spectrumCount = checked(frames * _bins);
        if (_time is null || _time.Length < timeCount)
        {
            _time?.Dispose();
            _time = new CudaBuffer<T>(timeCount);
        }

        if (_spectrumReal is null || _spectrumReal.Length < spectrumCount)
        {
            _spectrumReal?.Dispose();
            _spectrumImag?.Dispose();
            _spectrumReal = new CudaBuffer<T>(spectrumCount);
            _spectrumImag = new CudaBuffer<T>(spectrumCount);
        }
    }

    void Copy(ulong destination, ulong source, int count)
    {
        if (count > 0)
            DriverSession.CopyDevice(destination, source, (ulong)count * (ulong)_width);
    }

    static float[] ToFloat(ReadOnlySpan<T> kernel)
    {
        var values = new float[kernel.Length];
        for (int i = 0; i < kernel.Length; i++)
            values[i] = (float)ElementKind.ToDouble(kernel[i]);
        return values;
    }

    static double[] ToDouble(ReadOnlySpan<T> kernel)
    {
        var values = new double[kernel.Length];
        for (int i = 0; i < kernel.Length; i++)
            values[i] = ElementKind.ToDouble(kernel[i]);
        return values;
    }
}

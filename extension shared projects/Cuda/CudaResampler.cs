using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda.Internal;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Integer interpolation, decimation, and windowed-sinc resampling kept in device memory.
/// </summary>
/// <remarks>
/// Default low-pass coefficients come from <c>DesignFilter.FirWinLp</c>.
/// A kernel shorter than 64 samples uses direct convolution. A longer kernel uses overlap-save.
/// Output length is the matching <c>Length</c> method. Half and bfloat16 are widened to float, resampled, and rounded back, ties to even.
/// Bfloat16 requires compute capability 8.0.
/// </remarks>
public static class CudaResampler
{
    const int MinimumOrder = 101;

    /// <summary>Output length of <see cref="Interpolate{T}"/>.</summary>
    public static int InterpolateLength(int length, int factor, int kernelLength = 0)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (factor < 1)
            throw new ArgumentOutOfRangeException(nameof(factor));
        if (kernelLength < 0)
            throw new ArgumentOutOfRangeException(nameof(kernelLength));
        if (factor == 1)
            return length;
        int taps = kernelLength > 0 ? kernelLength : DefaultTaps(factor);
        return checked(length * factor + taps - 1);
    }

    /// <summary>Output length of <see cref="Decimate{T}"/>.</summary>
    public static int DecimateLength(int length, int factor, int kernelLength = 0)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (factor < 1)
            throw new ArgumentOutOfRangeException(nameof(factor));
        if (kernelLength < 0)
            throw new ArgumentOutOfRangeException(nameof(kernelLength));
        if (factor == 1)
            return length;
        int taps = kernelLength > 0 ? kernelLength : DefaultTaps(factor);
        int filtered = checked(length + taps - 1);
        int count = filtered / factor;
        if (count < 1)
            throw new ArgumentException("The decimated length is zero.", nameof(length));
        return count;
    }

    /// <summary>Output length of <see cref="Resample{T}"/>.</summary>
    public static int ResampleLength(int length, float samplingRate, float newSamplingRate)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length));
        RequireRates(samplingRate, newSamplingRate);
        if (Math.Abs(samplingRate - newSamplingRate) < 1e-6f)
            return length;
        float ratio = newSamplingRate / samplingRate;
        int source = ratio < 1f ? checked(length + MinimumOrder - 1) : length;
        int count = (int)(source * ratio);
        if (count < 1)
            throw new ArgumentException("The resampled length is zero.", nameof(length));
        return count;
    }

    /// <summary>Output length of <see cref="ResampleUpDown{T}"/>.</summary>
    public static int ResampleUpDownLength(int length, int up, int down, float samplingRate, int kernelLength = 0)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (up < 1)
            throw new ArgumentOutOfRangeException(nameof(up));
        if (down < 1)
            throw new ArgumentOutOfRangeException(nameof(down));
        if (kernelLength < 0)
            throw new ArgumentOutOfRangeException(nameof(kernelLength));
        if (samplingRate <= 0f)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        if (up == down)
            return length;
        if (up > 20 && down > 20)
            return ResampleLength(length, samplingRate, samplingRate * up / down);
        int taps = kernelLength > 0 ? kernelLength : UpDownTaps(up, down);
        int filtered = checked(length * up + taps - 1);
        int count = filtered / down;
        if (count < 1)
            throw new ArgumentException("The resampled length is zero.", nameof(length));
        return count;
    }

    /// <summary>Inserts zeros, scales by <paramref name="factor"/>, and low-pass filters.</summary>
    public static void Interpolate<T>(CudaBuffer<T> signal, CudaBuffer<T> output, int factor, CudaBuffer<T>? kernel = null) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = InterpolateLength(signal.Length, factor, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("SignalFp32, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output) && factor != 1)
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        if (ElementKind.IsNarrow<T>())
        {
            NarrowResample(signal, kernel, output, needed, (wide, taps, destination) => Interpolate(wide, destination, factor, taps));
            return;
        }

        if (factor == 1)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        using var owned = kernel is null ? UploadKernel<T>(Lowpass(DefaultTaps(factor), 0.5f / factor)) : null;
        CudaBuffer<T> taps = kernel ?? owned!;
        using var up = new CudaBuffer<T>(checked(signal.Length * factor));
        FillUpsample(signal, up, factor);
        Filter(up, taps, output);
    }

    /// <summary>Low-pass filters, then keeps every <paramref name="factor"/>-th sample.</summary>
    public static void Decimate<T>(CudaBuffer<T> signal, CudaBuffer<T> output, int factor, CudaBuffer<T>? kernel = null) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = DecimateLength(signal.Length, factor, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("SignalFp32, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        if (ElementKind.IsNarrow<T>())
        {
            NarrowResample(signal, kernel, output, needed, (wide, taps, destination) => Decimate(wide, destination, factor, taps));
            return;
        }

        if (factor == 1)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        using var owned = kernel is null ? UploadKernel<T>(Lowpass(DefaultTaps(factor), 0.5f / factor)) : null;
        CudaBuffer<T> taps = kernel ?? owned!;
        using var filtered = new CudaBuffer<T>(checked(signal.Length + taps.Length - 1));
        Filter(signal, taps, filtered);
        using var session = DriverSession.Open();
        DspLaunch.Decimate(ElementKind.ComputeWidth<T>(), filtered.DevicePointer, output.DevicePointer, needed, factor);
    }

    /// <summary>Windowed-sinc resampling. A lower rate is low-pass filtered first.</summary>
    public static void Resample<T>(CudaBuffer<T> signal, CudaBuffer<T> output, float samplingRate, float newSamplingRate, int order = 15) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        int needed = ResampleLength(signal.Length, samplingRate, newSamplingRate);
        RequireOutput(output, needed);
        if (ReferenceEquals(signal, output) && Math.Abs(samplingRate - newSamplingRate) >= 1e-6f)
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        if (ElementKind.IsNarrow<T>())
        {
            NarrowResample(signal, null, output, needed, (wide, _, destination) => Resample(wide, destination, samplingRate, newSamplingRate, order));
            return;
        }

        if (Math.Abs(samplingRate - newSamplingRate) < 1e-6f)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        float ratio = newSamplingRate / samplingRate;
        CudaBuffer<T> source = signal;
        CudaBuffer<T>? filtered = null;
        try
        {
            if (ratio < 1f)
            {
                filtered = new CudaBuffer<T>(checked(signal.Length + MinimumOrder - 1));
                using var taps = UploadKernel<T>(Lowpass(MinimumOrder, ratio / 2f));
                Filter(signal, taps, filtered);
                source = filtered;
            }

            float step = 1f / ratio;
            double wideStep = 1.0 / ((double)newSamplingRate / samplingRate);
            using var session = DriverSession.Open();
            DspLaunch.SincResample(
                ElementKind.ComputeWidth<T>(),
                source.DevicePointer,
                output.DevicePointer,
                source.Length,
                needed,
                order,
                step,
                wideStep);
        }
        finally
        {
            filtered?.Dispose();
        }
    }

    /// <summary>Interpolates by <paramref name="up"/>, filters, and keeps every <paramref name="down"/>-th sample.</summary>
    public static void ResampleUpDown<T>(CudaBuffer<T> signal, CudaBuffer<T> output, int up, int down, float samplingRate, CudaBuffer<T>? kernel = null) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = ResampleUpDownLength(signal.Length, up, down, samplingRate, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("SignalFp32, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output) && up != down)
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        if (ElementKind.IsNarrow<T>())
        {
            NarrowResample(signal, kernel, output, needed, (wide, taps, destination) => ResampleUpDown(wide, destination, up, down, samplingRate, taps));
            return;
        }

        if (up == down)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        if (up > 20 && down > 20)
        {
            Resample(signal, output, samplingRate, samplingRate * up / down, 15);
            return;
        }

        using var owned = kernel is null ? UploadKernel<T>(Lowpass(UpDownTaps(up, down), 0.5f / Math.Max(up, down))) : null;
        CudaBuffer<T> taps = kernel ?? owned!;
        using var upsampled = new CudaBuffer<T>(checked(signal.Length * up));
        FillUpsample(signal, upsampled, up);
        using var filtered = new CudaBuffer<T>(checked(upsampled.Length + taps.Length - 1));
        Filter(upsampled, taps, filtered);
        using var session = DriverSession.Open();
        DspLaunch.Decimate(ElementKind.ComputeWidth<T>(), filtered.DevicePointer, output.DevicePointer, needed, down);
    }

    static int DefaultTaps(int factor) => factor > MinimumOrder / 2 ? 2 * factor + 1 : MinimumOrder;

    static int UpDownTaps(int up, int down)
    {
        int factor = Math.Max(up, down);
        return factor > MinimumOrder / 2 ? 8 * factor + 1 : MinimumOrder;
    }

    static float[] Lowpass(int order, float cutoff) => DesignFilter.FirWinLp(order, cutoff);

    static void RequireRates(float samplingRate, float newSamplingRate)
    {
        if (samplingRate <= 0f)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        if (newSamplingRate <= 0f)
            throw new ArgumentOutOfRangeException(nameof(newSamplingRate));
    }

    static void RequireOutput<T>(CudaBuffer<T> output, int needed) where T : unmanaged
    {
        if (output.Length < needed)
            throw new ArgumentException("Need " + needed.ToString() + " output samples.", nameof(output));
    }

    static void Copy<T>(CudaBuffer<T> source, CudaBuffer<T> destination, int count) where T : unmanaged
    {
        int width = typeof(T) == typeof(double) ? 8 : typeof(T) == typeof(float) ? 4 : 2;
        using var session = DriverSession.Open();
        DriverSession.CopyDevice(destination.DevicePointer, source.DevicePointer, (ulong)count * (ulong)width);
    }

    static void FillUpsample<T>(CudaBuffer<T> signal, CudaBuffer<T> destination, int factor) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        using var session = DriverSession.Open();
        DriverSession.Memset(destination.DevicePointer, (ulong)destination.Length * (ulong)width, 0);
        DspLaunch.Upsample(width, signal.DevicePointer, destination.DevicePointer, signal.Length, factor);
    }

    static void Filter<T>(CudaBuffer<T> input, CudaBuffer<T> kernel, CudaBuffer<T> output) where T : unmanaged
    {
        if (kernel.Length < 64)
        {
            CudaFir.Direct(input, kernel, output);
            return;
        }

        var host = new T[kernel.Length];
        kernel.Download(host);
        int fft = checked(4 * kernel.Length).NextPowerOf2;
        using var convolver = CudaBlockConvolver<T>.OverlapSave(host, fft);
        convolver.Apply(input, output);
    }

    static CudaBuffer<T> UploadKernel<T>(float[] coefficients) where T : unmanaged
    {
        var buffer = new CudaBuffer<T>(coefficients.Length);
        if (typeof(T) == typeof(double))
        {
            var converted = new double[coefficients.Length];
            for (int i = 0; i < coefficients.Length; i++)
                converted[i] = coefficients[i];
            ((CudaBuffer<double>)(object)buffer).Upload(converted);
            return buffer;
        }

        ((CudaBuffer<float>)(object)buffer).Upload(coefficients);
        return buffer;
    }

    static void NarrowResample<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T>? kernel,
        CudaBuffer<T> output,
        int count,
        Action<CudaBuffer<float>, CudaBuffer<float>?, CudaBuffer<float>> call) where T : unmanaged
    {
        using var session = DriverSession.Open();
        Narrow.Gate<T>();
        using var wide = Narrow.Load(signal);
        using var taps = kernel is null ? null : Narrow.Load(kernel);
        using var destination = new CudaBuffer<float>(count);
        call(wide, taps, destination);
        Narrow.Store(destination, output, count);
    }
}

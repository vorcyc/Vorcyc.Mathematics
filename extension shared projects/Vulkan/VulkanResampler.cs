using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>
/// Integer interpolation, decimation, and windowed-sinc resampling kept in device memory.
/// </summary>
/// <remarks>
/// Default low-pass coefficients come from <c>DesignFilter.FirWinLp</c>.
/// A kernel shorter than 64 samples uses direct convolution. A longer kernel uses overlap-save.
/// Output length is the matching length method. Double sinc uses the float sine and cosine.
/// Calls do not read <c>ComputingContext</c>.
/// </remarks>
public static class VulkanResampler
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
    public static void Interpolate<T>(VulkanBuffer<T> signal, VulkanBuffer<T> output, int factor, VulkanBuffer<T>? kernel = null) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = InterpolateLength(signal.Length, factor, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("Signal, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output) && factor != 1)
            throw new ArgumentException("Signal and output must be distinct.");
        if (factor == 1)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        using var owned = kernel is null ? UploadKernel<T>(Lowpass(DefaultTaps(factor), 0.5f / factor)) : null;
        VulkanBuffer<T> taps = kernel ?? owned!;
        using var up = new VulkanBuffer<T>(checked(signal.Length * factor));
        FillUpsample(signal, up, factor);
        Filter(up, taps, output);
    }

    /// <summary>Low-pass filters, then keeps every <paramref name="factor"/>-th sample.</summary>
    public static void Decimate<T>(VulkanBuffer<T> signal, VulkanBuffer<T> output, int factor, VulkanBuffer<T>? kernel = null) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = DecimateLength(signal.Length, factor, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("Signal, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("Signal and output must be distinct.");
        if (factor == 1)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        using var owned = kernel is null ? UploadKernel<T>(Lowpass(DefaultTaps(factor), 0.5f / factor)) : null;
        VulkanBuffer<T> taps = kernel ?? owned!;
        using var filtered = new VulkanBuffer<T>(checked(signal.Length + taps.Length - 1));
        Filter(signal, taps, filtered);
        using var lease = Session.Lease.Open();
        Run("decimate", needed, new PushConstants { A = (uint)needed, B = (uint)factor }, filtered, output);
    }

    /// <summary>Windowed-sinc resampling. A lower rate is low-pass filtered first.</summary>
    public static void Resample<T>(VulkanBuffer<T> signal, VulkanBuffer<T> output, float samplingRate, float newSamplingRate, int order = 15) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        int needed = ResampleLength(signal.Length, samplingRate, newSamplingRate);
        RequireOutput(output, needed);
        if (ReferenceEquals(signal, output) && Math.Abs(samplingRate - newSamplingRate) >= 1e-6f)
            throw new ArgumentException("Signal and output must be distinct.");
        if (Math.Abs(samplingRate - newSamplingRate) < 1e-6f)
        {
            Copy(signal, output, signal.Length);
            return;
        }

        float ratio = newSamplingRate / samplingRate;
        VulkanBuffer<T>? filtered = null;
        try
        {
            VulkanBuffer<T> source = signal;
            if (ratio < 1f)
            {
                filtered = new VulkanBuffer<T>(checked(signal.Length + MinimumOrder - 1));
                using var taps = UploadKernel<T>(Lowpass(MinimumOrder, ratio / 2f));
                Filter(signal, taps, filtered);
                source = filtered;
            }

            float step = 1f / ratio;
            double wideStep = 1.0 / ((double)newSamplingRate / samplingRate);
            using var lease = Session.Lease.Open();
            Run("sinc_resample", needed, StepPush(source, source.Length, needed, order, source.Handle.Width == 8 ? wideStep : step), source, output);
        }
        finally
        {
            filtered?.Dispose();
        }
    }

    /// <summary>Interpolates by <paramref name="up"/>, filters, and keeps every <paramref name="down"/>-th sample.</summary>
    public static void ResampleUpDown<T>(VulkanBuffer<T> signal, VulkanBuffer<T> output, int up, int down, float samplingRate, VulkanBuffer<T>? kernel = null) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int needed = ResampleUpDownLength(signal.Length, up, down, samplingRate, kernel?.Length ?? 0);
        RequireOutput(output, needed);
        if (kernel is not null && (ReferenceEquals(signal, kernel) || ReferenceEquals(kernel, output)))
            throw new ArgumentException("Signal, kernel, and output must be distinct.");
        if (ReferenceEquals(signal, output) && up != down)
            throw new ArgumentException("Signal and output must be distinct.");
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
        VulkanBuffer<T> taps = kernel ?? owned!;
        using var upsampled = new VulkanBuffer<T>(checked(signal.Length * up));
        FillUpsample(signal, upsampled, up);
        using var filtered = new VulkanBuffer<T>(checked(upsampled.Length + taps.Length - 1));
        Filter(upsampled, taps, filtered);
        using var lease = Session.Lease.Open();
        Run("decimate", needed, new PushConstants { A = (uint)needed, B = (uint)down }, filtered, output);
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

    static void RequireOutput<T>(VulkanBuffer<T> output, int needed) where T : unmanaged
    {
        if (output.Length < needed)
            throw new ArgumentException("Need " + needed.ToString() + " output samples.", nameof(output));
    }

    static void Copy<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination, int count) where T : unmanaged
    {
        using var lease = Session.Lease.Open();
        Session.Copy(source.Handle, 0, destination.Handle, 0, count);
    }

    static void FillUpsample<T>(VulkanBuffer<T> signal, VulkanBuffer<T> destination, int factor) where T : unmanaged
    {
        using var lease = Session.Lease.Open();
        destination.Clear();
        Run("upsample", signal.Length, new PushConstants { A = (uint)signal.Length, B = (uint)factor }, signal, destination);
    }

    static void Filter<T>(VulkanBuffer<T> input, VulkanBuffer<T> kernel, VulkanBuffer<T> output) where T : unmanaged
    {
        if (kernel.Length < 64)
        {
            VulkanFir.Direct(input, kernel, output);
            return;
        }

        var host = new T[kernel.Length];
        kernel.Download(host);
        int fft = checked(4 * kernel.Length).NextPowerOf2;
        using var convolver = VulkanFir.OverlapSave(host, fft);
        convolver.Apply(input, output);
    }

    static VulkanBuffer<T> UploadKernel<T>(float[] coefficients) where T : unmanaged
    {
        var buffer = new VulkanBuffer<T>(coefficients.Length);
        if (typeof(T) == typeof(double))
        {
            var converted = new double[coefficients.Length];
            for (int i = 0; i < coefficients.Length; i++)
                converted[i] = coefficients[i];
            ((VulkanBuffer<double>)(object)buffer).Upload(converted);
            return buffer;
        }

        ((VulkanBuffer<float>)(object)buffer).Upload(coefficients);
        return buffer;
    }

    static PushConstants StepPush<T>(VulkanBuffer<T> sized, int sourceLength, int destinationLength, int order, double step) where T : unmanaged
    {
        if (sized.Handle.Width == 8)
        {
            Session.Split(step, out uint lo, out uint hi);
            return new PushConstants { A = (uint)sourceLength, B = (uint)destinationLength, C = (uint)order, D = lo, E = hi };
        }

        return new PushConstants { A = (uint)sourceLength, B = (uint)destinationLength, C = (uint)order, D = BitConverter.SingleToUInt32Bits((float)step) };
    }

    static void Run<T>(string shader, int count, PushConstants push, params VulkanBuffer<T>[] buffers) where T : unmanaged
    {
        var handles = new GpuBuffer[buffers.Length];
        for (int i = 0; i < buffers.Length; i++)
            handles[i] = buffers[i].Handle;
        Session.Dispatch(Session.Named(handles[0].Width, shader), Session.Groups(Math.Max(count, 1)), push, handles);
    }
}

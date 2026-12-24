using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Spectrum used by <see cref="VulkanFeatures.FilterbankFeatures{T}"/>.</summary>
public enum FilterbankSpectrum
{
    /// <summary>Unnormalized power, <c>re² + im²</c>.</summary>
    Power,

    /// <summary>Unnormalized magnitude.</summary>
    Magnitude,

    /// <summary>Power divided by the FFT length.</summary>
    PowerNormalized,

    /// <summary>Magnitude divided by the FFT length.</summary>
    MagnitudeNormalized
}

/// <summary>Nonlinearity used by <see cref="VulkanFeatures.FilterbankFeatures{T}"/>.</summary>
public enum FilterbankNonlinearity
{
    /// <summary>Leave the band energies unchanged.</summary>
    None,

    /// <summary>Natural logarithm after the floor.</summary>
    Natural,

    /// <summary>Base-10 logarithm after the floor.</summary>
    Log10,

    /// <summary>Decibel conversion, <c>10 log10(energy + epsilon)</c>.</summary>
    Decibel,

    /// <summary>Cube root, <c>energy^0.33</c>.</summary>
    CubeRoot
}

/// <summary>Frame features kept in device memory.</summary>
/// <remarks>
/// Complete frames only. The frame count is <c>(length - frameSize) / hop + 1</c>.
/// A signal shorter than one frame throws. Output is frame-major.
/// Autocorrelation is the direct sum <c>r(k) = Σ x[n] x[n-k]</c> on the device. Double products stay float64.
/// Double logarithms and the lifter sine use the float builtin.
/// Calls do not read <c>ComputingContext</c>.
/// </remarks>
public static class VulkanFeatures
{
    const int Chunk = 32;

    /// <summary>Complete-frame count.</summary>
    public static int Frames(int length, int frameSize, int hop)
    {
        if (frameSize < 1)
            throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hop < 1)
            throw new ArgumentOutOfRangeException(nameof(hop));
        if (length < frameSize)
            throw new ArgumentException("Need at least one complete frame.", nameof(length));
        return (length - frameSize) / hop + 1;
    }

    /// <summary>LPC vectors. Each frame writes <c>[error, a1, ..., a_order]</c>.</summary>
    public static void Lpc<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int order,
        WindowType window = WindowType.Rectangular,
        float preEmphasis = 0) where T : unmanaged
    {
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        int frames = Prepare(signal, output, frameSize, hop, checked(order + 1));
        using var lease = Session.Lease.Open();
        int kept = Math.Min(Chunk, frames);
        using var coeff = new VulkanBuffer<T>(checked(kept * (order + 1)));
        using var error = new VulkanBuffer<T>(kept);
        using var features = new VulkanBuffer<T>(checked(kept * (order + 1)));
        for (int start = 0; start < frames; start += Chunk)
        {
            int local = Math.Min(Chunk, frames - start);
            RunLpcChunk(signal, frameSize, hop, order, window, preEmphasis, start, local, coeff, error);
            WriteLpc(coeff, error, features, order, local);
            Session.Copy(features.Handle, 0, output.Handle, start * (order + 1), local * (order + 1));
        }
    }

    /// <summary>
    /// LPCC vectors. Order 0 uses <paramref name="featureCount"/> minus one.
    /// A positive lifter size applies the cepstral lifter.
    /// </summary>
    public static void Lpcc<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int featureCount,
        int order = 0,
        int lifterSize = 22,
        WindowType window = WindowType.Rectangular,
        float preEmphasis = 0) where T : unmanaged
    {
        if (featureCount < 1)
            throw new ArgumentOutOfRangeException(nameof(featureCount));
        if (order <= 0)
            order = featureCount - 1;
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        int frames = Prepare(signal, output, frameSize, hop, featureCount);
        using var lease = Session.Lease.Open();
        int kept = Math.Min(Chunk, frames);
        using var coeff = new VulkanBuffer<T>(checked(kept * (order + 1)));
        using var error = new VulkanBuffer<T>(kept);
        using var features = new VulkanBuffer<T>(checked(kept * featureCount));
        for (int start = 0; start < frames; start += Chunk)
        {
            int local = Math.Min(Chunk, frames - start);
            RunLpcChunk(signal, frameSize, hop, order, window, preEmphasis, start, local, coeff, error);
            Run("lpcc", local, new PushConstants { A = (uint)order, B = (uint)featureCount, C = (uint)local }, coeff, error, features);
            if (lifterSize > 0)
                Run("lifter", local * featureCount, new PushConstants { A = (uint)featureCount, B = (uint)lifterSize, C = (uint)(local * featureCount) }, features);
            Session.Copy(features.Handle, 0, output.Handle, start * featureCount, local * featureCount);
        }
    }

    /// <summary>Chroma vectors from an unnormalized power spectrum.</summary>
    public static void Chroma<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        int samplingRate,
        int chromaCount = 12,
        WindowType window = WindowType.Hann,
        float preEmphasis = 0,
        float tuning = 0,
        float centerOctave = 5f,
        float octaveWidth = 2f,
        int norm = 2,
        bool baseC = true) where T : unmanaged
    {
        if (samplingRate < 1)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        if (chromaCount < 1)
            throw new ArgumentOutOfRangeException(nameof(chromaCount));
        fftSize = ResolveFeatureFft(frameSize, fftSize);
        int frames = Prepare(signal, output, frameSize, hop, chromaCount);
        int bins = fftSize / 2 + 1;
        float[][] bank = FilterBanks.Chroma(fftSize, samplingRate, chromaCount, tuning, centerOctave, octaveWidth, norm, baseC);
        var flat = new float[chromaCount * bins];
        for (int filter = 0; filter < chromaCount; filter++)
            bank[filter].CopyTo(flat.AsSpan(filter * bins));
        using var weights = new VulkanBuffer<T>(flat.Length);
        Upload(weights, flat);
        RunFilterbank(signal, output, frameSize, hop, fftSize, window, preEmphasis, null, false, weights, chromaCount, frames, FilterbankSpectrum.Power, FilterbankNonlinearity.None, 0);
    }

    /// <summary>
    /// Frame filterbank features. <paramref name="weights"/> is row-major <c>[filters, bins]</c>.
    /// A null window is treated as rectangular. A supplied window is multiplied unless <paramref name="rectangular"/> is true.
    /// </summary>
    public static void FilterbankFeatures<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        float[]? window,
        bool rectangular,
        VulkanBuffer<T> weights,
        int filters,
        FilterbankSpectrum spectrum,
        FilterbankNonlinearity nonlinearity,
        double floor = double.NaN,
        float preEmphasis = 0) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (filters < 1)
            throw new ArgumentOutOfRangeException(nameof(filters));
        fftSize = ResolveFeatureFft(frameSize, fftSize);
        int bins = fftSize / 2 + 1;
        if (weights.Length < filters * bins)
            throw new ArgumentException("Need " + (filters * bins).ToString() + " weights.", nameof(weights));
        if (!rectangular && window is not null && window.Length != frameSize)
            throw new ArgumentException("Window length must match the frame size.", nameof(window));
        int frames = Prepare(signal, output, frameSize, hop, filters);
        if (double.IsNaN(floor))
            floor = nonlinearity == FilterbankNonlinearity.Decibel ? 1e-10 : typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        RunFilterbank(signal, output, frameSize, hop, fftSize, WindowType.Rectangular, preEmphasis, window, rectangular || window is null, weights, filters, frames, spectrum, nonlinearity, floor);
    }

    static void RunLpcChunk<T>(
        VulkanBuffer<T> signal,
        int frameSize,
        int hop,
        int order,
        WindowType window,
        float preEmphasis,
        int start,
        int local,
        VulkanBuffer<T> coeff,
        VulkanBuffer<T> error) where T : unmanaged
    {
        using var packed = new VulkanBuffer<T>(checked(local * frameSize));
        using var correlation = new VulkanBuffer<T>(checked(local * (order + 1)));
        using var scratch = new VulkanBuffer<T>(checked(local * (order + 1)));
        bool rectangular = window == WindowType.Rectangular;
        float[] weights = rectangular ? Ones(frameSize) : WindowBuilder.OfType(window, frameSize);
        using var windowBuffer = new VulkanBuffer<T>(frameSize);
        Upload(windowBuffer, weights);
        if (preEmphasis > 1e-10f)
        {
            Run("pre_emphasis", local * frameSize, new PushConstants
            {
                A = (uint)frameSize,
                B = (uint)hop,
                C = (uint)start,
                D = (uint)signal.Length,
                E = (uint)local,
                F = BitConverter.SingleToUInt32Bits(preEmphasis)
            }, signal, packed);
            if (!rectangular)
                Run("apply_window", local * frameSize, new PushConstants { A = (uint)frameSize, B = (uint)(local * frameSize) }, packed, windowBuffer);
        }
        else
        {
            Run("frame_window", local * frameSize, new PushConstants
            {
                A = (uint)frameSize,
                B = (uint)frameSize,
                C = (uint)hop,
                D = (uint)start,
                E = (uint)signal.Length,
                F = (uint)(local * frameSize)
            }, signal, windowBuffer, packed);
        }

        Run("frame_autocorr", local * (order + 1), new PushConstants { A = (uint)frameSize, B = (uint)order, C = (uint)local }, packed, correlation);
        Run("lpc_levinson", local, new PushConstants { A = (uint)order, B = (uint)local }, correlation, coeff, error, scratch);
    }

    static void RunFilterbank<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        WindowType window,
        float preEmphasis,
        float[]? coefficients,
        bool rectangular,
        VulkanBuffer<T> weights,
        int filters,
        int frames,
        FilterbankSpectrum spectrum,
        FilterbankNonlinearity nonlinearity,
        double floor) where T : unmanaged
    {
        int bins = fftSize / 2 + 1;
        int kept = Math.Min(Chunk, frames);
        using var packed = new VulkanBuffer<T>(checked(kept * frameSize));
        using var blocks = new VulkanBuffer<T>(checked(kept * fftSize));
        using var real = new VulkanBuffer<T>(checked(kept * bins));
        using var imag = new VulkanBuffer<T>(checked(kept * bins));
        using var mapped = new VulkanBuffer<T>(checked(kept * bins));
        using var bands = new VulkanBuffer<T>(checked(kept * filters));
        using var lease = Session.Lease.Open();
        float[] hostWindow = rectangular ? Ones(frameSize) : coefficients ?? WindowBuilder.OfType(window, frameSize);
        using var windowBuffer = new VulkanBuffer<T>(frameSize);
        Upload(windowBuffer, hostWindow);
        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        int mode = nonlinearity switch
        {
            FilterbankNonlinearity.Natural => 1,
            FilterbankNonlinearity.Log10 => 2,
            FilterbankNonlinearity.Decibel => 3,
            FilterbankNonlinearity.CubeRoot => 4,
            _ => 0
        };

        for (int start = 0; start < frames; start += Chunk)
        {
            int local = Math.Min(Chunk, frames - start);
            if (preEmphasis > 1e-10f)
            {
                Run("pre_emphasis", local * frameSize, new PushConstants
                {
                    A = (uint)frameSize,
                    B = (uint)hop,
                    C = (uint)start,
                    D = (uint)signal.Length,
                    E = (uint)local,
                    F = BitConverter.SingleToUInt32Bits(preEmphasis)
                }, signal, packed);
                if (!rectangular)
                    Run("apply_window", local * frameSize, new PushConstants { A = (uint)frameSize, B = (uint)(local * frameSize) }, packed, windowBuffer);
                blocks.Clear();
                for (int frame = 0; frame < local; frame++)
                    Session.Copy(packed.Handle, frame * frameSize, blocks.Handle, frame * fftSize, frameSize);
            }
            else
            {
                Run("frame_window", local * fftSize, new PushConstants
                {
                    A = (uint)frameSize,
                    B = (uint)fftSize,
                    C = (uint)hop,
                    D = (uint)start,
                    E = (uint)signal.Length,
                    F = (uint)(local * fftSize)
                }, signal, windowBuffer, blocks);
            }

            FftPlan.RealForward(blocks.Handle, real.Handle, imag.Handle, fftSize, local);
            int cells = local * bins;
            if (spectrum is FilterbankSpectrum.Magnitude or FilterbankSpectrum.MagnitudeNormalized)
                VulkanOps.Magnitude(real, imag, mapped);
            else
                VulkanOps.Power(real, imag, mapped);
            if (spectrum is FilterbankSpectrum.PowerNormalized or FilterbankSpectrum.MagnitudeNormalized)
                Session.Scale(mapped.Handle, mapped.Handle, 1.0 / fftSize, cells);
            Run("filterbank", local * filters, new PushConstants { A = (uint)bins, B = (uint)filters, C = (uint)(local * filters) }, mapped, weights, bands);
            if (mode != 0)
                Nonlinear(bands, local * filters, mode, floor, epsilon);
            Session.Copy(bands.Handle, 0, output.Handle, start * filters, local * filters);
        }
    }

    static void Nonlinear<T>(VulkanBuffer<T> data, int count, int mode, double floor, double epsilon) where T : unmanaged
    {
        if (data.Handle.Width == 8)
        {
            Session.Split(floor, out uint floorLo, out uint floorHi);
            Session.Split(epsilon, out uint epsLo, out uint epsHi);
            Run("nonlinearity", count, new PushConstants
            {
                A = (uint)count,
                B = (uint)mode,
                C = floorLo,
                D = floorHi,
                E = epsLo,
                F = epsHi
            }, data);
            return;
        }

        Run("nonlinearity", count, new PushConstants
        {
            A = (uint)count,
            B = (uint)mode,
            C = BitConverter.SingleToUInt32Bits((float)floor),
            D = BitConverter.SingleToUInt32Bits((float)epsilon)
        }, data);
    }

    static void WriteLpc<T>(VulkanBuffer<T> coeff, VulkanBuffer<T> error, VulkanBuffer<T> features, int order, int frames) where T : unmanaged
    {
        int stride = order + 1;
        for (int frame = 0; frame < frames; frame++)
        {
            Session.Copy(error.Handle, frame, features.Handle, frame * stride, 1);
            if (order > 0)
                Session.Copy(coeff.Handle, frame * stride + 1, features.Handle, frame * stride + 1, order);
        }
    }

    static int Prepare<T>(VulkanBuffer<T> signal, VulkanBuffer<T> output, int frameSize, int hop, int featureCount) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int frames = Frames(signal.Length, frameSize, hop);
        int count = checked(frames * featureCount);
        if (output.Length < count)
            throw new ArgumentException("Need " + count.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("Signal and output must be distinct.");
        return frames;
    }

    static int ResolveFeatureFft(int frameSize, int fftSize)
    {
        if (frameSize < 1)
            throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (fftSize == 0)
            fftSize = FftSize.AtLeast(0, frameSize, minimum: 2);
        if (fftSize < frameSize)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must cover the frame.");
        return FftSize.Require(fftSize);
    }

    static float[] Ones(int length)
    {
        var values = new float[length];
        Array.Fill(values, 1f);
        return values;
    }

    static void Upload<T>(VulkanBuffer<T> destination, float[] samples) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var converted = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
                converted[i] = samples[i];
            ((VulkanBuffer<double>)(object)destination).Upload(converted);
            return;
        }

        ((VulkanBuffer<float>)(object)destination).Upload(samples);
    }

    static void Run<T>(string shader, int count, PushConstants push, params VulkanBuffer<T>[] buffers) where T : unmanaged
    {
        var handles = new GpuBuffer[buffers.Length];
        for (int i = 0; i < buffers.Length; i++)
            handles[i] = buffers[i].Handle;
        Session.Dispatch(Session.Named(handles[0].Width, shader), Session.Groups(Math.Max(count, 1)), push, handles);
    }
}

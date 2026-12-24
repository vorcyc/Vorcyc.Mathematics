using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda.Internal;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>Spectrum used by <see cref="CudaFeatures.FilterbankFeatures{T}"/>.</summary>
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

/// <summary>Nonlinearity used by <see cref="CudaFeatures.FilterbankFeatures{T}"/>.</summary>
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

/// <summary>
/// Frame features kept in device memory.
/// </summary>
/// <remarks>
/// Complete frames only. The frame count is <c>(length - frameSize) / hop + 1</c>.
/// A signal shorter than one frame throws. Output is frame-major.
/// LPC autocorrelation is the direct sum <c>r(k) = Σ x[n] x[n-k]</c> on the device.
/// Half and bfloat16 are widened to float and rounded back on write, ties to even. Bfloat16 requires compute capability 8.0.
/// </remarks>
public static class CudaFeatures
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

    /// <summary>
    /// LPC vectors. Each frame writes <c>[error, a1, ..., a_order]</c>.
    /// </summary>
    public static void Lpc<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
        int frameSize,
        int hop,
        int order,
        WindowType window = WindowType.Rectangular,
        float preEmphasis = 0) where T : unmanaged
    {
        if (order < 1)
            throw new ArgumentOutOfRangeException(nameof(order));
        int frames = Prepare<T>(signal, output, frameSize, hop, checked(order + 1));
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var restored = new CudaBuffer<float>(checked(frames * (order + 1)));
            Lpc(wide, restored, frameSize, hop, order, window, preEmphasis);
            Narrow.Store(restored, output, frames * (order + 1));
            return;
        }

        RunLpc<T>(signal, output, frameSize, hop, order, window, preEmphasis, frames, coefficients: null, errors: null);
    }

    /// <summary>
    /// LPCC vectors. Order 0 uses <paramref name="featureCount"/> minus one.
    /// A positive lifter size applies the cepstral lifter.
    /// </summary>
    public static void Lpcc<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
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
        int frames = Prepare<T>(signal, output, frameSize, hop, featureCount);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var restored = new CudaBuffer<float>(checked(frames * featureCount));
            Lpcc(wide, restored, frameSize, hop, featureCount, order, lifterSize, window, preEmphasis);
            Narrow.Store(restored, output, frames * featureCount);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        int kept = Math.Min(Chunk, frames);
        using var coeff = new CudaBuffer<T>(checked(kept * (order + 1)));
        using var error = new CudaBuffer<T>(kept);
        using var features = new CudaBuffer<T>(checked(kept * featureCount));
        for (int start = 0; start < frames; start += Chunk)
        {
            int local = Math.Min(Chunk, frames - start);
            RunLpcChunk<T>(signal, frameSize, hop, order, window, preEmphasis, start, local, coeff, error);
            DspLaunch.LpccCepstrum(width, coeff.DevicePointer, error.DevicePointer, features.DevicePointer, order, featureCount, local);
            if (lifterSize > 0)
                DspLaunch.Lifter(width, features.DevicePointer, featureCount, lifterSize, local * featureCount);
            CopyCount<T>(DspLaunch.At(output.DevicePointer, start * featureCount, width), features.DevicePointer, local * featureCount);
        }
    }

    /// <summary>Chroma vectors from an unnormalized power spectrum.</summary>
    public static void Chroma<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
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
        int frames = Prepare<T>(signal, output, frameSize, hop, chromaCount);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var restored = new CudaBuffer<float>(checked(frames * chromaCount));
            Chroma(wide, restored, frameSize, hop, fftSize, samplingRate, chromaCount, window, preEmphasis, tuning, centerOctave, octaveWidth, norm, baseC);
            Narrow.Store(restored, output, frames * chromaCount);
            return;
        }

        int bins = fftSize / 2 + 1;
        float[][] bank = FilterBanks.Chroma(fftSize, samplingRate, chromaCount, tuning, centerOctave, octaveWidth, norm, baseC);
        var flat = new float[chromaCount * bins];
        for (int filter = 0; filter < chromaCount; filter++)
            bank[filter].CopyTo(flat.AsSpan(filter * bins));
        using var weights = new CudaBuffer<T>(flat.Length);
        UploadFloat(weights, flat);
        RunFilterbank<T>(signal, output, frameSize, hop, fftSize, window, preEmphasis, weights, chromaCount, frames, FilterbankSpectrum.Power, FilterbankNonlinearity.None, 0, 0);
    }

    /// <summary>
    /// Frame filterbank features. <paramref name="weights"/> is row-major <c>[filters, bins]</c>.
    /// A null window is treated as rectangular. A supplied window is multiplied unless <paramref name="rectangular"/> is true.
    /// </summary>
    public static void FilterbankFeatures<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        float[]? window,
        bool rectangular,
        CudaBuffer<T> weights,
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
        int frames = Prepare<T>(signal, output, frameSize, hop, filters);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var wideWeights = Narrow.Load(weights);
            using var restored = new CudaBuffer<float>(checked(frames * filters));
            FilterbankFeatures(wide, restored, frameSize, hop, fftSize, window, rectangular, wideWeights, filters, spectrum, nonlinearity, floor, preEmphasis);
            Narrow.Store(restored, output, frames * filters);
            return;
        }

        if (double.IsNaN(floor))
        {
            if (nonlinearity == FilterbankNonlinearity.Decibel)
                floor = 1e-10;
            else
                floor = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        }

        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        RunFilterbankWindow<T>(signal, output, frameSize, hop, fftSize, window, rectangular || window is null, preEmphasis, weights, filters, frames, spectrum, nonlinearity, floor, epsilon);
    }

    static int Prepare<T>(CudaBuffer<T> signal, CudaBuffer<T> output, int frameSize, int hop, int featureCount) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        int frames = Frames(signal.Length, frameSize, hop);
        int count = checked(frames * featureCount);
        if (output.Length < count)
            throw new ArgumentException("Need " + count.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("SignalFp32 and output must be distinct.");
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

    static void RunLpc<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
        int frameSize,
        int hop,
        int order,
        WindowType window,
        float preEmphasis,
        int frames,
        CudaBuffer<T>? coefficients,
        CudaBuffer<T>? errors) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        int kept = Math.Min(Chunk, frames);
        using var coeff = new CudaBuffer<T>(checked(kept * (order + 1)));
        using var error = new CudaBuffer<T>(kept);
        using var features = new CudaBuffer<T>(checked(kept * (order + 1)));
        for (int start = 0; start < frames; start += Chunk)
        {
            int local = Math.Min(Chunk, frames - start);
            RunLpcChunk<T>(signal, frameSize, hop, order, window, preEmphasis, start, local, coeff, error);
            WriteLpcFeatures<T>(coeff, error, features, order, local);
            CopyCount<T>(DspLaunch.At(output.DevicePointer, start * (order + 1), width), features.DevicePointer, local * (order + 1));
        }

        _ = coefficients;
        _ = errors;
    }

    static void RunLpcChunk<T>(
        CudaBuffer<T> signal,
        int frameSize,
        int hop,
        int order,
        WindowType window,
        float preEmphasis,
        int start,
        int local,
        CudaBuffer<T> coeff,
        CudaBuffer<T> error) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        using var packed = new CudaBuffer<T>(checked(local * frameSize));
        PrepareFrames<T>(signal, packed, frameSize, hop, start, local, window, preEmphasis, null, window == WindowType.Rectangular);
        using var correlation = new CudaBuffer<T>(checked(local * (order + 1)));
        using var scratch = new CudaBuffer<T>(checked(local * (order + 1)));
        CorrelateFrames<T>(packed, correlation, frameSize, order, local, width);
        DspLaunch.LpcLevinson(width, correlation.DevicePointer, coeff.DevicePointer, error.DevicePointer, scratch.DevicePointer, order, local);
    }

    static void CorrelateFrames<T>(CudaBuffer<T> packed, CudaBuffer<T> correlation, int frameSize, int order, int local, int width) where T : unmanaged
        => DspLaunch.LpcCorrelation(width, packed.DevicePointer, correlation.DevicePointer, frameSize, order, local);

    static void WriteLpcFeatures<T>(CudaBuffer<T> coeff, CudaBuffer<T> error, CudaBuffer<T> features, int order, int frames) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        int stride = order + 1;
        for (int frame = 0; frame < frames; frame++)
        {
            CopyCount<T>(DspLaunch.At(features.DevicePointer, frame * stride, width), DspLaunch.At(error.DevicePointer, frame, width), 1);
            if (order > 0)
                CopyCount<T>(DspLaunch.At(features.DevicePointer, frame * stride + 1, width), DspLaunch.At(coeff.DevicePointer, frame * stride + 1, width), order);
        }
    }

    static void RunFilterbank<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        WindowType window,
        float preEmphasis,
        CudaBuffer<T> weights,
        int filters,
        int frames,
        FilterbankSpectrum spectrum,
        FilterbankNonlinearity nonlinearity,
        double floor,
        double epsilon) where T : unmanaged
    {
        float[]? coefficients = window == WindowType.Rectangular ? null : WindowBuilder.OfType(window, frameSize);
        RunFilterbankWindow<T>(signal, output, frameSize, hop, fftSize, coefficients, window == WindowType.Rectangular, preEmphasis, weights, filters, frames, spectrum, nonlinearity, floor, epsilon);
    }

    static void RunFilterbankWindow<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        float[]? window,
        bool rectangular,
        float preEmphasis,
        CudaBuffer<T> weights,
        int filters,
        int frames,
        FilterbankSpectrum spectrum,
        FilterbankNonlinearity nonlinearity,
        double floor,
        double epsilon) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        int bins = fftSize / 2 + 1;
        int kept = Math.Min(Chunk, frames);
        using var packed = new CudaBuffer<T>(checked(kept * frameSize));
        using var blocks = new CudaBuffer<T>(checked(kept * fftSize));
        using var real = new CudaBuffer<T>(checked(kept * bins));
        using var imag = new CudaBuffer<T>(checked(kept * bins));
        using var mapped = new CudaBuffer<T>(checked(kept * bins));
        using var bands = new CudaBuffer<T>(checked(kept * filters));
        int kind = spectrum switch
        {
            FilterbankSpectrum.Magnitude => 1,
            FilterbankSpectrum.PowerNormalized => 2,
            FilterbankSpectrum.MagnitudeNormalized => 3,
            _ => 0
        };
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
            PrepareFrames<T>(signal, packed, frameSize, hop, start, local, WindowType.Rectangular, preEmphasis, window, rectangular);
            DspLaunch.FramePack(width, packed.DevicePointer, blocks.DevicePointer, frameSize, fftSize, local);
            FftEngine.RealForward(width, blocks.DevicePointer, real.DevicePointer, imag.DevicePointer, fftSize, local);
            DspLaunch.SpectrumMap(width, real.DevicePointer, imag.DevicePointer, mapped.DevicePointer, local * bins, fftSize, kind);
            DspLaunch.Filterbank(width, mapped.DevicePointer, weights.DevicePointer, bands.DevicePointer, bins, filters, local);
            if (mode != 0)
                DspLaunch.Nonlinearity(width, bands.DevicePointer, local * filters, mode, floor, epsilon);
            CopyCount<T>(DspLaunch.At(output.DevicePointer, start * filters, width), bands.DevicePointer, local * filters);
        }
    }

    static void PrepareFrames<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> packed,
        int frameSize,
        int hop,
        int start,
        int local,
        WindowType window,
        float preEmphasis,
        float[]? coefficients,
        bool rectangular) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        if (preEmphasis > 1e-10f)
            DspLaunch.Preemphasis(width, signal.DevicePointer, packed.DevicePointer, frameSize, hop, start, signal.Length, local, preEmphasis);
        else
            DspLaunch.FrameGather(width, signal.DevicePointer, packed.DevicePointer, frameSize, hop, start, signal.Length, local);

        if (rectangular)
            return;
        float[] samples = coefficients ?? WindowBuilder.OfType(window, frameSize);
        using var weights = new CudaBuffer<T>(frameSize);
        UploadFloat(weights, samples);
        Kernels.ApplyWindow<T>(packed.DevicePointer, weights.DevicePointer, frameSize, local * frameSize);
    }

    static void UploadFloat<T>(CudaBuffer<T> destination, float[] samples) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var converted = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
                converted[i] = samples[i];
            ((CudaBuffer<double>)(object)destination).Upload(converted);
            return;
        }

        ((CudaBuffer<float>)(object)destination).Upload(samples);
    }

    static void CopyCount<T>(ulong destination, ulong source, int elements) where T : unmanaged
    {
        int width = typeof(T) == typeof(double) ? 8 : 4;
        if (elements > 0)
            DriverSession.CopyDevice(destination, source, (ulong)elements * (ulong)width);
    }
}

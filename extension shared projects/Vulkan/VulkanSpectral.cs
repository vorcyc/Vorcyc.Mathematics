using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;
using Vorcyc.Mathematics.SignalProcessing;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Spectral helpers kept in device memory.</summary>
/// <remarks>
/// <para>
/// The element type is <see cref="float"/> or <see cref="double"/>. Short-time transforms follow <c>StftFp32</c>, including the extra trailing frame.
/// Welch follows <c>Operation.Welch</c> and keeps complete windows only. The analytic signal follows <c>HilbertTransformFp32.AnalyticSignal</c>.
/// Real cepstrum uses a natural logarithm. Complex, power, and phase cepstra, Hartley, and Goertzel follow the same steps as the CUDA kernels.
/// Multitaper spectra build DPSS tapers on the host. Yule-Walker, Burg, covariance, and Lomb-Scargle run on the device after the mean is removed.
/// Convolution is the linear sum. Cross-correlation reverses the second input and does not modify either input.
/// <see cref="Mfcc{T}"/> keeps complete frames, a Hamming window, an unnormalized power spectrum, an HTK mel filterbank, log10, and a normalized DCT-II.
/// The DCT matrix is private. More than 512 filters throws <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// <para>
/// Windows and mel weights are built in float and converted on upload. Reconstruction scales the normalized real inverse by the FFT length so it matches unnormalized <c>RealFft.Inverse</c>.
/// Linear convolution keeps the normalized inverse, which is the direct sum. Double arithmetic requires <c>shaderFloat64</c>.
/// Calls do not read <c>ComputingContext</c>.
/// </para>
/// </remarks>
public static partial class VulkanSpectral
{
    /// <summary>How <see cref="ApplyFilterbank{T}"/> compresses each filter energy.</summary>
    public enum FilterbankLog
    {
        /// <summary>Leave the weighted energy unchanged.</summary>
        None = 0,

        /// <summary>Natural logarithm after the floor.</summary>
        Natural = 1,

        /// <summary>Base-10 logarithm after the floor.</summary>
        Log10 = 2
    }

    /// <summary>Frame count used by <see cref="MagnitudePhase{T}"/>, including the trailing partial frame.</summary>
    public static int SpectrogramFrames(int length, int windowSize, int hop)
    {
        RequireFrame(length, windowSize, hop);
        int complete = length >= windowSize ? (length - windowSize) / hop + 1 : 0;
        return complete + 1;
    }

    /// <summary>Complete-window count used by <see cref="Welch{T}"/>.</summary>
    public static int WelchFrames(int length, int windowSize, int hop)
    {
        RequireFrame(length, windowSize, hop);
        return length >= windowSize ? (length - windowSize) / hop + 1 : 0;
    }

    /// <summary>Sample count written by <see cref="InverseMagnitudePhase{T}"/>.</summary>
    public static int InverseLength(int frames, int hop, int windowSize)
    {
        if (frames < 1)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (hop < 1)
            throw new ArgumentOutOfRangeException(nameof(hop));
        if (windowSize < 1)
            throw new ArgumentOutOfRangeException(nameof(windowSize));
        return checked(frames * hop + windowSize);
    }

    /// <summary>Complete-frame count used by <see cref="Mfcc{T}"/>.</summary>
    public static int MfccFrames(int length, int frameSize, int hop)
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
    /// Magnitude and phase of a real short-time transform, including the trailing partial frame.
    /// Each frame occupies <c>fftSize / 2 + 1</c> bins, row-major.
    /// </summary>
    public static void MagnitudePhase<T>(
        VulkanBuffer<T> input,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        VulkanBuffer<T> magnitude,
        VulkanBuffer<T> phase) where T : unmanaged
    {
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(magnitude);
        ArgumentNullException.ThrowIfNull(phase);
        int frames = SpectrogramFrames(input.Length, windowSize, hop);
        int cells = checked(frames * (fftSize / 2 + 1));
        if (magnitude.Length < cells || phase.Length < cells)
            throw new ArgumentException("Magnitude and phase need " + cells.ToString() + " elements.");
        using var lease = Session.Lease.Open();
        Analyze(input, input.Length, windowSize, hop, window, fftSize, frames, magnitude, phase);
    }

    /// <summary>
    /// Inverse short-time transform. <paramref name="perfectReconstruction"/> matches <c>StftFp32.ReconstructMagnitudePhase</c>.
    /// The normalized real inverse is scaled by the FFT length.
    /// </summary>
    public static void InverseMagnitudePhase<T>(
        VulkanBuffer<T> magnitude,
        VulkanBuffer<T> phase,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        VulkanBuffer<T> output,
        bool perfectReconstruction = true) where T : unmanaged
    {
        if (frames < 1)
            throw new ArgumentOutOfRangeException(nameof(frames));
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(magnitude);
        ArgumentNullException.ThrowIfNull(phase);
        ArgumentNullException.ThrowIfNull(output);
        if (perfectReconstruction && hop > windowSize)
            throw new ArgumentOutOfRangeException(nameof(hop), "Hop cannot exceed the window in perfect reconstruction.");
        int cells = checked(frames * (fftSize / 2 + 1));
        if (magnitude.Length < cells || phase.Length < cells)
            throw new ArgumentException("Magnitude and phase need " + cells.ToString() + " elements.");
        int length = InverseLength(frames, hop, windowSize);
        if (output.Length < length)
            throw new ArgumentException("Need " + length.ToString() + " output samples.", nameof(output));
        using var lease = Session.Lease.Open();
        Reconstruct(magnitude, phase, frames, windowSize, hop, window, fftSize, output, length, perfectReconstruction);
    }

    /// <summary>
    /// Griffin–Lim reconstruction. Magnitudes are linear unless <paramref name="squared"/> is set.
    /// The first iteration uses <paramref name="initial"/> when it is supplied, otherwise <paramref name="seed"/>.
    /// </summary>
    public static void GriffinLim<T>(
        VulkanBuffer<T> magnitude,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int iterations,
        VulkanBuffer<T> output,
        int seed = 1,
        T gain = default,
        bool squared = false,
        VulkanBuffer<T>? initial = null) where T : unmanaged
    {
        if (frames < 1)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        double gainValue = Element.ToDouble(gain);
        if (!double.IsFinite(gainValue))
            throw new ArgumentOutOfRangeException(nameof(gain));
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(magnitude);
        ArgumentNullException.ThrowIfNull(output);
        if (hop > windowSize)
            throw new ArgumentOutOfRangeException(nameof(hop), "Hop cannot exceed the window in perfect reconstruction.");
        int bins = fftSize / 2 + 1;
        int cells = checked(frames * bins);
        if (magnitude.Length < cells)
            throw new ArgumentException("Magnitude needs " + cells.ToString() + " elements.", nameof(magnitude));
        int length = InverseLength(frames, hop, windowSize);
        if (output.Length < length)
            throw new ArgumentException("Need " + length.ToString() + " output samples.", nameof(output));
        if (initial != null && SpectrogramFrames(initial.Length, windowSize, hop) < frames)
            throw new ArgumentException("The initial signal does not cover the spectrogram.", nameof(initial));

        int phaseFrames = SpectrogramFrames(length, windowSize, hop);
        using var lease = Session.Lease.Open();
        using var scaled = new VulkanBuffer<T>(cells);
        using var phase = new VulkanBuffer<T>(checked(phaseFrames * bins));
        using var discarded = new VulkanBuffer<T>(phase.Length);
        Session.Copy(magnitude.Handle, 0, scaled.Handle, 0, cells);
        if (squared)
            VulkanOps.SquareRoot(scaled, scaled);
        Session.Scale(scaled.Handle, scaled.Handle, gainValue, cells);

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            if (iteration == 0 && initial == null)
                VulkanOps.RandomPhase(phase, seed);
            else
            {
                VulkanBuffer<T> source = iteration == 0 ? initial! : output;
                int signalLength = iteration == 0 ? initial!.Length : length;
                Analyze(source, signalLength, windowSize, hop, window, fftSize, phaseFrames, discarded, phase);
            }

            Reconstruct(scaled, phase, frames, windowSize, hop, window, fftSize, output, length, perfect: true);
        }
    }

    /// <summary>Welch periodogram of complete windows. A zero <paramref name="samplingRate"/> selects the power spectrum.</summary>
    public static void Welch<T>(
        VulkanBuffer<T> input,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        VulkanBuffer<T> destination,
        int samplingRate = 0) where T : unmanaged
    {
        if (samplingRate < 0)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(destination);
        int frames = WelchFrames(input.Length, windowSize, hop);
        int bins = fftSize / 2 + 1;
        if (destination.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " bins.", nameof(destination));
        using var lease = Session.Lease.Open();
        if (frames == 0)
        {
            Session.Clear(destination.Handle, 0, bins);
            return;
        }

        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        using var weights = new VulkanBuffer<T>(fftSize);
        UploadWindow(weights, FitWindow(coefficients, fftSize));
        int padded = checked((frames - 1) * hop + fftSize);
        using var signal = Pad(input, input.Length, padded);
        using var framed = new VulkanBuffer<T>(checked(frames * fftSize));
        VulkanOps.Unfold(signal, framed, weights, fftSize, hop, frames);
        int cells = frames * bins;
        using var real = new VulkanBuffer<T>(cells);
        using var imag = new VulkanBuffer<T>(cells);
        using var power = new VulkanBuffer<T>(cells);
        VulkanFft.RealForward(framed, real, imag, fftSize, frames);
        VulkanOps.Power(real, imag, power);
        using var sum = new VulkanBuffer<T>(bins);
        VulkanOps.SumColumns(power, sum, frames, bins);
        double factor = WelchFactor(window, windowSize, samplingRate, typeof(T) == typeof(double)) / frames;
        WelchScale(sum, destination, bins, factor);
    }

    /// <summary>Welch cross spectrum <c>conj(X) Y</c>. Complete windows only, with the same scaling as <see cref="Welch{T}"/>.</summary>
    public static void Cpsd<T>(
        VulkanBuffer<T> x,
        VulkanBuffer<T> y,
        VulkanBuffer<T> crossReal,
        VulkanBuffer<T> crossImag,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(x, y, crossReal, crossImag, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        using var lease = Session.Lease.Open();
        if (frames == 0)
        {
            Session.Clear(crossReal.Handle, 0, bins);
            Session.Clear(crossImag.Handle, 0, bins);
            return;
        }

        using var powerX = new VulkanBuffer<T>(bins);
        using var powerY = new VulkanBuffer<T>(bins);
        using var real = new VulkanBuffer<T>(bins);
        using var imag = new VulkanBuffer<T>(bins);
        AccumulateCross(x, y, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        double factor = WelchFactor(window, windowSize, samplingRate, typeof(T) == typeof(double)) / frames;
        WelchScale(real, crossReal, bins, factor);
        WelchScale(imag, crossImag, bins, factor);
    }

    /// <summary>Magnitude-squared coherence from the averaged cross spectrum, before Welch scaling. A non-positive auto-power bin is zero.</summary>
    public static void Mscohere<T>(
        VulkanBuffer<T> x,
        VulkanBuffer<T> y,
        VulkanBuffer<T> coherence,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(x, y, coherence, null, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        using var lease = Session.Lease.Open();
        if (frames == 0)
        {
            Session.Clear(coherence.Handle, 0, bins);
            return;
        }

        using var powerX = new VulkanBuffer<T>(bins);
        using var powerY = new VulkanBuffer<T>(bins);
        using var real = new VulkanBuffer<T>(bins);
        using var imag = new VulkanBuffer<T>(bins);
        AccumulateCross(x, y, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        Run("coherence", bins, new PushConstants { A = (uint)bins }, powerX, powerY, real, imag, coherence);
    }

    /// <summary>Frequency response <c>Pxy / Pxx</c> from the averaged cross spectrum, before Welch scaling. A non-positive input auto-power bin is zero.</summary>
    public static void TfEstimate<T>(
        VulkanBuffer<T> input,
        VulkanBuffer<T> output,
        VulkanBuffer<T> responseReal,
        VulkanBuffer<T> responseImag,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(input, output, responseReal, responseImag, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        using var lease = Session.Lease.Open();
        if (frames == 0)
        {
            Session.Clear(responseReal.Handle, 0, bins);
            Session.Clear(responseImag.Handle, 0, bins);
            return;
        }

        using var powerX = new VulkanBuffer<T>(bins);
        using var powerY = new VulkanBuffer<T>(bins);
        using var real = new VulkanBuffer<T>(bins);
        using var imag = new VulkanBuffer<T>(bins);
        AccumulateCross(input, output, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        Run("transfer", bins, new PushConstants { A = (uint)bins }, powerX, real, imag, responseReal, responseImag);
    }

    /// <summary>Complex analytic signal. The three buffers have the same power-of-two length and are distinct.</summary>
    public static void Analytic<T>(VulkanBuffer<T> input, VulkanBuffer<T> real, VulkanBuffer<T> imag) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        int n = input.Length;
        VulkanFft.RequirePowerOfTwo(n, nameof(input));
        if (real.Length < n || imag.Length < n)
            throw new ArgumentException("Analytic buffers must cover the input.");
        if (ReferenceEquals(input, real) || ReferenceEquals(input, imag) || ReferenceEquals(real, imag))
            throw new ArgumentException("Input, real, and imaginary buffers must be distinct.");
        using var lease = Session.Lease.Open();
        Session.Copy(input.Handle, 0, real.Handle, 0, n);
        Session.Clear(imag.Handle, 0, n);
        VulkanFft.ComplexForward(real, imag, n);
        Run("hilbert_mask", n, new PushConstants { A = (uint)n }, real, imag);
        VulkanFft.ComplexInverse(real, imag, n);
    }

    /// <summary>Magnitude of <see cref="Analytic{T}"/>.</summary>
    public static void AnalyticMagnitude<T>(VulkanBuffer<T> input, VulkanBuffer<T> magnitude) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(magnitude);
        if (magnitude.Length < input.Length)
            throw new ArgumentException("Magnitude is shorter than the input.", nameof(magnitude));
        using var lease = Session.Lease.Open();
        using var real = new VulkanBuffer<T>(input.Length);
        using var imag = new VulkanBuffer<T>(input.Length);
        Analytic(input, real, imag);
        VulkanOps.Magnitude(real, imag, magnitude);
    }

    /// <summary>Real cepstrum. <paramref name="input"/> length is the FFT size. The natural logarithm matches base <c>e</c>.</summary>
    public static void RealCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(cepstrum);
        int n = input.Length;
        VulkanFft.RequirePowerOfTwo(n, nameof(input));
        if (cepstrum.Length < 1 || cepstrum.Length > n)
            throw new ArgumentException("Cepstrum length must be between 1 and the FFT size.", nameof(cepstrum));
        using var lease = Session.Lease.Open();
        using var real = new VulkanBuffer<T>(n);
        using var imag = new VulkanBuffer<T>(n);
        using var magnitude = new VulkanBuffer<T>(n);
        Session.Copy(input.Handle, 0, real.Handle, 0, n);
        Session.Clear(imag.Handle, 0, n);
        VulkanFft.ComplexForward(real, imag, n);
        VulkanOps.Magnitude(real, imag, magnitude);
        T floor = typeof(T) == typeof(double) ? (T)(object)double.Epsilon : (T)(object)float.Epsilon;
        VulkanOps.Log(magnitude, real, floor);
        Session.Clear(imag.Handle, 0, n);
        VulkanFft.ComplexInverse(real, imag, n);
        if (!normalize)
            Session.Scale(real.Handle, real.Handle, n, n);
        Session.Copy(real.Handle, 0, cepstrum.Handle, 0, cepstrum.Length);
    }

    /// <summary>Linear convolution. Writes <c>a.Length + b.Length - 1</c> samples.</summary>
    public static void Convolve<T>(VulkanBuffer<T> a, VulkanBuffer<T> b, VulkanBuffer<T> output) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(output);
        if (a.Length < 1 || b.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(a), "Signals must be non-empty.");
        int full = checked(a.Length + b.Length - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        int fftSize = full.NextPowerOf2;
        VulkanFft.RequirePowerOfTwo(fftSize, nameof(output));
        using var lease = Session.Lease.Open();
        using var left = Pad(a, a.Length, fftSize);
        using var right = Pad(b, b.Length, fftSize);
        int bins = fftSize / 2 + 1;
        using var leftReal = new VulkanBuffer<T>(bins);
        using var leftImag = new VulkanBuffer<T>(bins);
        using var rightReal = new VulkanBuffer<T>(bins);
        using var rightImag = new VulkanBuffer<T>(bins);
        VulkanFft.RealForward(left, leftReal, leftImag, fftSize, 1);
        VulkanFft.RealForward(right, rightReal, rightImag, fftSize, 1);
        VulkanOps.ComplexMultiply(leftReal, leftImag, rightReal, rightImag, leftReal, leftImag);
        using var time = new VulkanBuffer<T>(fftSize);
        VulkanFft.RealInverse(leftReal, leftImag, time, fftSize, 1);
        Session.Copy(time.Handle, 0, output.Handle, 0, full);
    }

    /// <summary>Cross-correlation. Writes <c>a.Length + b.Length - 1</c> samples and does not modify the inputs.</summary>
    public static void CrossCorrelate<T>(VulkanBuffer<T> a, VulkanBuffer<T> b, VulkanBuffer<T> output) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(output);
        if (a.Length < 1 || b.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(a), "Signals must be non-empty.");
        int full = checked(a.Length + b.Length - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        using var reversed = new VulkanBuffer<T>(b.Length);
        using var lease = Session.Lease.Open();
        Run("reverse", b.Length, new PushConstants { A = (uint)b.Length }, b, reversed);
        Convolve(a, reversed, output);
    }

    /// <summary>Applies a row-major filterbank of shape <c>[filters, bins]</c>. One output per filter per frame.</summary>
    public static void ApplyFilterbank<T>(
        VulkanBuffer<T> spectrum,
        VulkanBuffer<T> weights,
        VulkanBuffer<T> bands,
        int bins,
        int filters,
        FilterbankLog log = FilterbankLog.None,
        double floor = 0) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(spectrum);
        ArgumentNullException.ThrowIfNull(weights);
        ArgumentNullException.ThrowIfNull(bands);
        if (bins < 1 || filters < 1)
            throw new ArgumentOutOfRangeException(nameof(bins), "Bins and filters must be positive.");
        if (spectrum.Length < bins || spectrum.Length % bins != 0)
            throw new ArgumentException("Spectrum length must be a whole number of frames.", nameof(spectrum));
        int frames = spectrum.Length / bins;
        int weightCount = checked(filters * bins);
        int bandCount = checked(frames * filters);
        if (weights.Length < weightCount)
            throw new ArgumentException("Need " + weightCount.ToString() + " weights.", nameof(weights));
        if (bands.Length < bandCount)
            throw new ArgumentException("Need " + bandCount.ToString() + " bands.", nameof(bands));
        if (ReferenceEquals(spectrum, bands) || ReferenceEquals(weights, bands))
            throw new ArgumentException("Bands must be distinct from the spectrum and the weights.");
        if (log != FilterbankLog.None && (!double.IsFinite(floor) || floor <= 0))
            throw new ArgumentOutOfRangeException(nameof(floor), "Floor must be a finite positive number.");

        using var lease = Session.Lease.Open();
        Run("filterbank", bandCount, new PushConstants { A = (uint)bins, B = (uint)filters, C = (uint)bandCount }, spectrum, weights, bands);
        if (log == FilterbankLog.None)
            return;
        VulkanOps.Log(bands, bands, Element.FromDouble<T>(floor));
        if (log == FilterbankLog.Log10)
            Session.Scale(bands.Handle, bands.Handle, 1.0 / Math.Log(10.0), bandCount);
    }

    /// <summary>
    /// Default MFCC. Writes <see cref="MfccFrames"/> frames of <paramref name="coefficients"/> values.
    /// There is no pre-emphasis, lifter, energy coefficient, decibel curve, or cube root.
    /// </summary>
    public static void Mfcc<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> output,
        int frameSize,
        int hop,
        int fftSize,
        int samplingRate,
        int filters = 24,
        int coefficients = 13) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (samplingRate < 1)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        if (filters < 1 || filters > 512)
            throw new ArgumentOutOfRangeException(nameof(filters), "Filter count must be from 1 through 512.");
        if (coefficients < 1 || coefficients > filters)
            throw new ArgumentOutOfRangeException(nameof(coefficients), "Coefficient count must fit in the filterbank.");
        if (fftSize < frameSize || fftSize < 2 || (fftSize & (fftSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be a power of two that covers the frame.");
        int frames = MfccFrames(signal.Length, frameSize, hop);
        int count = checked(frames * coefficients);
        if (output.Length < count)
            throw new ArgumentException("Need " + count.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("Signal and output must be distinct.");

        int bins = fftSize / 2 + 1;
        float[] window = WindowBuilder.OfType(WindowType.Hamming, frameSize);
        float[] bank = MelWeights(fftSize, samplingRate, filters, bins);
        float[] matrix = DctMatrix(filters);
        using var lease = Session.Lease.Open();
        using var windowBuffer = new VulkanBuffer<T>(frameSize);
        using var weightBuffer = new VulkanBuffer<T>(bank.Length);
        using var matrixBuffer = new VulkanBuffer<T>(matrix.Length);
        UploadWindow(windowBuffer, window);
        UploadWindow(weightBuffer, bank);
        UploadWindow(matrixBuffer, matrix);

        const int chunk = 32;
        int kept = Math.Min(chunk, frames);
        using var framed = new VulkanBuffer<T>(checked(kept * fftSize));
        using var real = new VulkanBuffer<T>(checked(kept * bins));
        using var imag = new VulkanBuffer<T>(checked(kept * bins));
        using var power = new VulkanBuffer<T>(checked(kept * bins));
        using var mel = new VulkanBuffer<T>(checked(kept * filters));
        using var cepstrum = new VulkanBuffer<T>(checked(kept * filters));
        using var prefix = new VulkanBuffer<T>(checked(kept * coefficients));
        T floor = Element.FromDouble<T>(float.Epsilon);
        for (int start = 0; start < frames; start += chunk)
        {
            int local = Math.Min(chunk, frames - start);
            int samples = local * fftSize;
            Run("frame_window", samples, new PushConstants
            {
                A = (uint)frameSize,
                B = (uint)fftSize,
                C = (uint)hop,
                D = (uint)start,
                E = (uint)signal.Length,
                F = (uint)samples
            }, signal, windowBuffer, framed);
            VulkanFft.RealForward(framed, real, imag, fftSize, local);
            VulkanOps.Power(real, imag, power);
            int bandCount = local * filters;
            Run("filterbank", bandCount, new PushConstants { A = (uint)bins, B = (uint)filters, C = (uint)bandCount }, power, weightBuffer, mel);
            VulkanOps.Log(mel, mel, floor);
            Session.Scale(mel.Handle, mel.Handle, 1.0 / Math.Log(10.0), bandCount);
            int cepstral = local * filters;
            Run("dct_rows", cepstral, new PushConstants { A = (uint)filters, B = (uint)cepstral }, matrixBuffer, mel, cepstrum);
            int keptCount = local * coefficients;
            Run("take_prefix", keptCount, new PushConstants { A = (uint)filters, B = (uint)coefficients, C = (uint)keptCount }, cepstrum, prefix);
            Session.Copy(prefix.Handle, 0, output.Handle, start * coefficients, keptCount);
        }
    }

    static void Analyze<T>(
        VulkanBuffer<T> input,
        int length,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int frames,
        VulkanBuffer<T> magnitude,
        VulkanBuffer<T> phase) where T : unmanaged
    {
        using var weights = new VulkanBuffer<T>(fftSize);
        UploadWindow(weights, FitWindow(WindowBuilder.OfType(window, windowSize), fftSize));
        int padded = checked((frames - 1) * hop + fftSize);
        using var signal = Pad(input, length, padded);
        using var framed = new VulkanBuffer<T>(checked(frames * fftSize));
        VulkanOps.Unfold(signal, framed, weights, fftSize, hop, frames);
        int bins = fftSize / 2 + 1;
        int cells = frames * bins;
        using var real = new VulkanBuffer<T>(cells);
        using var imag = new VulkanBuffer<T>(cells);
        VulkanFft.RealForward(framed, real, imag, fftSize, frames);
        Map("magnitude", cells, real, imag, magnitude);
        Map("atan2", cells, imag, real, phase);
    }

    static void Reconstruct<T>(
        VulkanBuffer<T> magnitude,
        VulkanBuffer<T> phase,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        VulkanBuffer<T> output,
        int length,
        bool perfect) where T : unmanaged
    {
        int bins = fftSize / 2 + 1;
        int cells = frames * bins;
        using var real = new VulkanBuffer<T>(cells);
        using var imag = new VulkanBuffer<T>(cells);
        Map("polar", cells, magnitude, phase, real, imag);
        using var framed = new VulkanBuffer<T>(checked(frames * fftSize));
        VulkanFft.RealInverse(real, imag, framed, fftSize, frames);
        Session.Scale(framed.Handle, framed.Handle, fftSize, framed.Length);

        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        using var weights = new VulkanBuffer<T>(fftSize);
        UploadWindow(weights, FitWindow(coefficients, fftSize));
        Run("apply_window", framed.Length, new PushConstants { A = (uint)fftSize, B = (uint)framed.Length }, framed, weights);

        int span = checked((frames - 1) * hop + fftSize);
        using var mixed = new VulkanBuffer<T>(span);
        mixed.Clear();
        VulkanOps.OverlapAdd(framed, mixed, fftSize, hop, frames);
        Session.Clear(output.Handle, 0, length);
        Session.Copy(mixed.Handle, 0, output.Handle, 0, Math.Min(span, length));

        double gain = typeof(T) == typeof(double)
            ? perfect ? 1.0 / windowSize : hop / (fftSize * EnergyDouble(coefficients))
            : perfect ? 1f / windowSize : hop / (fftSize * Energy(coefficients));
        using var windowSum = new VulkanBuffer<T>(windowSize);
        UploadWindow(windowSum, WindowSum(coefficients, hop));
        PushConstants push = output.Handle.Width == 8
            ? WideGain(length, windowSize, hop, gain, perfect)
            : new PushConstants
            {
                A = (uint)length,
                B = (uint)windowSize,
                C = (uint)hop,
                D = BitConverter.SingleToUInt32Bits((float)gain),
                E = perfect ? 1u : 0u
            };
        Session.Dispatch(Session.Named(output.Handle.Width, "istft_normalize"), Session.Groups(length), push, output.Handle, windowSum.Handle);
    }

    static PushConstants WideGain(int length, int windowSize, int hop, double gain, bool perfect)
    {
        Session.Split(gain, out uint lo, out uint hi);
        return new PushConstants
        {
            A = (uint)length,
            B = (uint)windowSize,
            C = (uint)hop,
            D = lo,
            E = hi,
            F = perfect ? 1u : 0u
        };
    }

    static void AccumulateCross<T>(
        VulkanBuffer<T> x,
        VulkanBuffer<T> y,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int frames,
        VulkanBuffer<T> powerX,
        VulkanBuffer<T> powerY,
        VulkanBuffer<T> crossReal,
        VulkanBuffer<T> crossImag) where T : unmanaged
    {
        int bins = fftSize / 2 + 1;
        Session.Clear(powerX.Handle, 0, bins);
        Session.Clear(powerY.Handle, 0, bins);
        Session.Clear(crossReal.Handle, 0, bins);
        Session.Clear(crossImag.Handle, 0, bins);
        using var weights = new VulkanBuffer<T>(windowSize);
        UploadWindow(weights, WindowBuilder.OfType(window, windowSize));
        const int chunk = 32;
        int kept = Math.Min(chunk, frames);
        using var framedX = new VulkanBuffer<T>(checked(kept * fftSize));
        using var framedY = new VulkanBuffer<T>(checked(kept * fftSize));
        using var realX = new VulkanBuffer<T>(checked(kept * bins));
        using var imagX = new VulkanBuffer<T>(checked(kept * bins));
        using var realY = new VulkanBuffer<T>(checked(kept * bins));
        using var imagY = new VulkanBuffer<T>(checked(kept * bins));
        using var partX = new VulkanBuffer<T>(checked(kept * bins));
        using var partY = new VulkanBuffer<T>(checked(kept * bins));
        using var partReal = new VulkanBuffer<T>(checked(kept * bins));
        using var partImag = new VulkanBuffer<T>(checked(kept * bins));
        using var scratchX = new VulkanBuffer<T>(bins);
        using var scratchY = new VulkanBuffer<T>(bins);
        using var scratchReal = new VulkanBuffer<T>(bins);
        using var scratchImag = new VulkanBuffer<T>(bins);
        for (int start = 0; start < frames; start += chunk)
        {
            int local = Math.Min(chunk, frames - start);
            int samples = local * fftSize;
            var pack = new PushConstants
            {
                A = (uint)windowSize,
                B = (uint)fftSize,
                C = (uint)hop,
                D = (uint)start,
                E = (uint)x.Length,
                F = (uint)samples
            };
            Run("frame_window", samples, pack, x, weights, framedX);
            Run("frame_window", samples, pack, y, weights, framedY);
            VulkanFft.RealForward(framedX, realX, imagX, fftSize, local);
            VulkanFft.RealForward(framedY, realY, imagY, fftSize, local);
            int cells = local * bins;
            Run("cross_bins", cells, new PushConstants { A = (uint)cells }, realX, imagX, realY, imagY, partX, partY, partReal, partImag);
            VulkanOps.SumColumns(partX, scratchX, local, bins);
            VulkanOps.SumColumns(partY, scratchY, local, bins);
            VulkanOps.SumColumns(partReal, scratchReal, local, bins);
            VulkanOps.SumColumns(partImag, scratchImag, local, bins);
            Run("add_range", bins, new PushConstants { A = (uint)bins }, powerX, scratchX);
            Run("add_range", bins, new PushConstants { A = (uint)bins }, powerY, scratchY);
            Run("add_range", bins, new PushConstants { A = (uint)bins }, crossReal, scratchReal);
            Run("add_range", bins, new PushConstants { A = (uint)bins }, crossImag, scratchImag);
        }
    }

    static void WelchScale<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination, int count, double factor) where T : unmanaged
    {
        PushConstants push;
        if (source.Handle.Width == 8)
        {
            Session.Split(factor, out uint lo, out uint hi);
            push = new PushConstants { A = (uint)count, B = lo, C = hi };
        }
        else
            push = new PushConstants { A = (uint)count, B = BitConverter.SingleToUInt32Bits((float)factor) };
        Session.Dispatch(Session.Named(source.Handle.Width, "welch_scale"), Session.Groups(count), push, source.Handle, destination.Handle);
    }

    static void Map<T>(string shader, int count, params VulkanBuffer<T>[] buffers) where T : unmanaged
        => Run(shader, count, new PushConstants { A = (uint)count }, buffers);

    static void Run<T>(string shader, int count, PushConstants push, params VulkanBuffer<T>[] buffers) where T : unmanaged
    {
        var handles = new GpuBuffer[buffers.Length];
        for (int i = 0; i < buffers.Length; i++)
            handles[i] = buffers[i].Handle;
        Session.Dispatch(Session.Named(handles[0].Width, shader), Session.Groups(count), push, handles);
    }

    static int PrepareCross<T>(
        VulkanBuffer<T> x,
        VulkanBuffer<T> y,
        VulkanBuffer<T> first,
        VulkanBuffer<T>? second,
        int windowSize,
        int hop,
        int fftSize,
        int samplingRate,
        out int resolved,
        out int frames) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        ArgumentNullException.ThrowIfNull(first);
        if (x.Length != y.Length)
            throw new ArgumentException("The two signals must have the same length.", nameof(y));
        if (samplingRate < 0)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        resolved = ResolveRealFft(windowSize, fftSize);
        frames = WelchFrames(x.Length, windowSize, hop);
        int bins = resolved / 2 + 1;
        if (first.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " bins.", nameof(first));
        if (second is not null)
        {
            if (second.Length < bins)
                throw new ArgumentException("Need " + bins.ToString() + " bins.", nameof(second));
            if (ReferenceEquals(first, second))
                throw new ArgumentException("Real and imaginary outputs must be distinct.");
        }

        return bins;
    }

    static VulkanBuffer<T> Pad<T>(VulkanBuffer<T> source, int length, int padded) where T : unmanaged
    {
        var buffer = new VulkanBuffer<T>(padded);
        buffer.Clear();
        if (length > 0)
            Session.Copy(source.Handle, 0, buffer.Handle, 0, Math.Min(length, padded));
        return buffer;
    }

    static void UploadWindow<T>(VulkanBuffer<T> destination, float[] samples) where T : unmanaged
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

    static float[] FitWindow(float[] coefficients, int fftSize)
    {
        if (coefficients.Length == fftSize)
            return coefficients;
        var wide = new float[fftSize];
        coefficients.AsSpan(0, Math.Min(coefficients.Length, fftSize)).CopyTo(wide);
        return wide;
    }

    static float[] WindowSum(float[] window, int hop)
    {
        var summed = new float[window.Length];
        for (int pos = 0; pos < window.Length; pos += hop)
        {
            for (int j = 0; pos + j < window.Length; j++)
                summed[pos + j] += window[j] * window[j];
        }

        return summed;
    }

    static float Energy(float[] window)
    {
        float energy = 0f;
        for (int i = 0; i < window.Length; i++)
            energy += window[i] * window[i];
        return energy;
    }

    static double EnergyDouble(float[] window)
    {
        double energy = 0;
        for (int i = 0; i < window.Length; i++)
        {
            double weight = window[i];
            energy += weight * weight;
        }

        return energy;
    }

    static double WelchFactor(WindowType window, int windowSize, int samplingRate, bool wide)
    {
        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        if (!wide)
        {
            float energy = Energy(coefficients);
            float sum = 0f;
            for (int i = 0; i < coefficients.Length; i++)
                sum += coefficients[i];
            return samplingRate > 0 ? 2f / (energy * samplingRate) : 2f / (sum * sum);
        }

        double energyD = EnergyDouble(coefficients);
        double sumD = 0;
        for (int i = 0; i < coefficients.Length; i++)
            sumD += coefficients[i];
        return samplingRate > 0 ? 2.0 / (energyD * samplingRate) : 2.0 / (sumD * sumD);
    }

    static float[] MelWeights(int fftSize, int samplingRate, int filters, int bins)
    {
        (float, float, float)[] bands = FilterBanks.MelBands(filters, samplingRate);
        float[][] bank = FilterBanks.Triangular(fftSize, samplingRate, bands, mapper: Scale.HerzToMel);
        var flat = new float[filters * bins];
        for (int filter = 0; filter < filters; filter++)
            bank[filter].CopyTo(flat.AsSpan(filter * bins));
        return flat;
    }

    static float[] DctMatrix(int n)
    {
        float m = MathF.PI / (n << 1);
        float norm = MathF.Sqrt(0.5f / n);
        float norm0 = MathF.Sqrt(0.5f);
        var matrix = new float[n * n];
        for (int k = 0; k < n; k++)
        {
            float scale = k == 0 ? norm * norm0 : norm;
            for (int j = 0; j < n; j++)
                matrix[k * n + j] = 2f * MathF.Cos(((j << 1) + 1) * k * m) * scale;
        }

        return matrix;
    }

    static int ResolveRealFft(int windowSize, int fftSize)
    {
        if (windowSize < 1)
            throw new ArgumentOutOfRangeException(nameof(windowSize));
        if (fftSize == 0)
            fftSize = windowSize.NextPowerOf2;
        if (fftSize < windowSize)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must cover the window.");
        return FftSize.Require(fftSize);
    }

    static void RequireFrame(int length, int windowSize, int hop)
    {
        if (length < 1)
            throw new ArgumentOutOfRangeException(nameof(length));
        if (windowSize < 1)
            throw new ArgumentOutOfRangeException(nameof(windowSize));
        if (hop < 1)
            throw new ArgumentOutOfRangeException(nameof(hop));
    }
}

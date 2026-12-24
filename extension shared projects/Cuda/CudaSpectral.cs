using Vorcyc.Mathematics.Extensions.Cuda.Internal;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Spectral helpers kept in device memory.
/// </summary>
/// <remarks>
/// <para>
/// Short-time transforms follow <c>Stft</c>, including the extra trailing frame.
/// Welch follows <c>Operation.Welch&lt;float&gt;</c> and keeps complete windows only.
/// The analytic signal follows <c>HilbertTransformFp32.AnalyticSignal</c>.
/// Real cepstrum follows <c>CepstralTransformFp32.RealCepstrum</c> with a natural logarithm.
/// Convolution is the linear sum. Cross-correlation reverses the second input and convolves.
/// <see cref="Mfcc{T}"/> keeps complete frames, a Hamming window, an unnormalized power spectrum, an HTK mel filterbank, log10, and a normalized DCT-II.
/// </para>
/// <para>
/// The element type is <see cref="float"/>, <see cref="double"/>, <see cref="Half"/>, or <see cref="BFloat16"/>.
/// Half and bfloat16 are stored at 16 bits and computed in float. Windows still come from <c>WindowBuilder</c> and are converted on upload.
/// Real inverses inside reconstruction and convolution are scaled to match the unnormalized
/// <c>RealFftFp32.Inverse</c>. <see cref="CudaFft.RealInverse{T}"/> itself stays normalized.
/// Calls do not read <c>ComputingContext</c>.
/// </para>
/// </remarks>
public static partial class CudaSpectral
{
    /// <summary>
    /// Frame count used by <see cref="MagnitudePhase"/>, including the trailing partial frame.
    /// </summary>
    public static int SpectrogramFrames(int length, int windowSize, int hop)
    {
        RequireFrame(length, windowSize, hop);
        int complete = length >= windowSize ? (length - windowSize) / hop + 1 : 0;
        return complete + 1;
    }

    /// <summary>Complete-window count used by <see cref="Welch"/>.</summary>
    public static int WelchFrames(int length, int windowSize, int hop)
    {
        RequireFrame(length, windowSize, hop);
        return length >= windowSize ? (length - windowSize) / hop + 1 : 0;
    }

    /// <summary>Sample count written by <see cref="InverseMagnitudePhase"/>.</summary>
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

    /// <summary>
    /// Magnitude and phase of a real short-time transform, including the trailing partial frame.
    /// Each frame occupies <c>fftSize / 2 + 1</c> bins, row-major.
    /// </summary>
    public static void MagnitudePhase<T>(
        CudaBuffer<T> input,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        CudaBuffer<T> magnitude,
        CudaBuffer<T> phase) where T : unmanaged
    {
        ElementKind.Check<T>();
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(magnitude);
        ArgumentNullException.ThrowIfNull(phase);
        int frames = SpectrogramFrames(input.Length, windowSize, hop);
        int bins = fftSize / 2 + 1;
        int cells = checked(frames * bins);
        if (magnitude.Length < cells || phase.Length < cells)
            throw new ArgumentException("Magnitude and phase need " + cells.ToString() + " elements.");
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var signal = Narrow.Load(input);
            using var mag = new CudaBuffer<float>(cells);
            using var ang = new CudaBuffer<float>(cells);
            MagnitudePhase(signal, windowSize, hop, window, fftSize, mag, ang);
            Narrow.Store(mag, magnitude, cells);
            Narrow.Store(ang, phase, cells);
            return;
        }

        using var native = DriverSession.Open();
        Analyze(input, input.Length, windowSize, hop, window, fftSize, frames, magnitude, phase);
    }

    /// <summary>
    /// Inverse short-time transform of a magnitude-phase spectrogram.
    /// <paramref name="perfectReconstruction"/> matches <c>StftFp32.ReconstructMagnitudePhase</c>.
    /// The internal real inverse is scaled again so the result matches unnormalized <c>RealFftFp32.Inverse</c>. <see cref="CudaFft.RealInverse{T}"/> itself still divides by <c>n</c>.
    /// </summary>
    public static void InverseMagnitudePhase<T>(
        CudaBuffer<T> magnitude,
        CudaBuffer<T> phase,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        CudaBuffer<T> output,
        bool perfectReconstruction = true) where T : unmanaged
    {
        ElementKind.Check<T>();
        if (frames < 1)
            throw new ArgumentOutOfRangeException(nameof(frames));
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(magnitude);
        ArgumentNullException.ThrowIfNull(phase);
        ArgumentNullException.ThrowIfNull(output);
        if (perfectReconstruction && hop > windowSize)
            throw new ArgumentOutOfRangeException(nameof(hop), "Hop cannot exceed the window in perfect reconstruction.");
        int bins = fftSize / 2 + 1;
        int cells = checked(frames * bins);
        if (magnitude.Length < cells || phase.Length < cells)
            throw new ArgumentException("Magnitude and phase need " + cells.ToString() + " elements.");
        int length = InverseLength(frames, hop, windowSize);
        if (output.Length < length)
            throw new ArgumentException("Need " + length.ToString() + " output samples.", nameof(output));
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var mag = Narrow.Load(magnitude);
            using var ang = Narrow.Load(phase);
            using var time = new CudaBuffer<float>(length);
            InverseMagnitudePhase(mag, ang, frames, windowSize, hop, window, fftSize, time, perfectReconstruction);
            Narrow.Store(time, output, length);
            return;
        }

        using var native = DriverSession.Open();
        Reconstruct(magnitude, phase, frames, windowSize, hop, window, fftSize, output, length, perfectReconstruction);
    }

    /// <summary>
    /// Griffin–Lim reconstruction. Magnitudes are linear unless <paramref name="squared"/> is set.
    /// The first iteration uses <paramref name="initial"/> when it is supplied, otherwise <paramref name="seed"/>.
    /// </summary>
    public static void GriffinLim<T>(
        CudaBuffer<T> magnitude,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int iterations,
        CudaBuffer<T> output,
        int seed = 1,
        T gain = default,
        bool squared = false,
        CudaBuffer<T>? initial = null) where T : unmanaged
    {
        ElementKind.Check<T>();
        if (frames < 1)
            throw new ArgumentOutOfRangeException(nameof(frames));
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        double gainValue = ElementKind.ToDouble(gain);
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
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var mag = Narrow.Load(magnitude);
            using var time = new CudaBuffer<float>(length);
            CudaBuffer<float>? seedSignal = initial == null ? null : Narrow.Load(initial);
            try
            {
                GriffinLim(mag, frames, windowSize, hop, window, fftSize, iterations, time, seed, (float)gainValue, squared, seedSignal);
            }
            finally
            {
                seedSignal?.Dispose();
            }

            Narrow.Store(time, output, length);
            return;
        }

        using var native = DriverSession.Open();
        using var scaled = new CudaBuffer<T>(cells);
        using var phase = new CudaBuffer<T>(checked(phaseFrames * bins));
        using var discarded = new CudaBuffer<T>(phase.Length);
        CopyElements<T>(scaled.DevicePointer, magnitude.DevicePointer, cells);
        if (squared)
            Kernels.SquareRoot<T>(scaled.DevicePointer, scaled.DevicePointer, cells);
        CudaOps.Scale(scaled, scaled, gain);

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            if (iteration == 0 && initial == null)
                Kernels.RandomPhase<T>(phase.DevicePointer, cells, seed);
            else
            {
                CudaBuffer<T> source = iteration == 0 ? initial! : output;
                int signalLength = iteration == 0 ? initial!.Length : length;
                Analyze(source, signalLength, windowSize, hop, window, fftSize, phaseFrames, discarded, phase);
            }

            Reconstruct(scaled, phase, frames, windowSize, hop, window, fftSize, output, length, perfect: true);
        }
    }

    /// <summary>
    /// Welch periodogram of complete windows. A zero <paramref name="samplingRate"/> selects the power spectrum.
    /// </summary>
    public static void Welch<T>(
        CudaBuffer<T> input,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        CudaBuffer<T> destination,
        int samplingRate = 0) where T : unmanaged
    {
        ElementKind.Check<T>();
        if (samplingRate < 0)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        fftSize = ResolveRealFft(windowSize, fftSize);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(destination);
        int frames = WelchFrames(input.Length, windowSize, hop);
        int bins = fftSize / 2 + 1;
        if (destination.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " bins.", nameof(destination));
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var sampled = Narrow.Load(input);
            using var spectrum = new CudaBuffer<float>(bins);
            Welch(sampled, windowSize, hop, window, fftSize, spectrum, samplingRate);
            Narrow.Store(spectrum, destination, bins);
            return;
        }

        using var native = DriverSession.Open();
        if (frames == 0)
        {
            DriverSession.Memset(destination.DevicePointer, (ulong)bins * (ulong)(typeof(T) == typeof(double) ? 8 : 4), 0);
            return;
        }

        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        float[] wide = FitWindow(coefficients, fftSize);
        using var weights = new CudaBuffer<T>(fftSize);
        UploadWindow(weights, wide);
        int padded = checked((frames - 1) * hop + fftSize);
        using var signal = Pad(input, input.Length, padded);
        using var framed = new CudaBuffer<T>(checked(frames * fftSize));
        CudaOps.Unfold(signal, framed, weights, fftSize, hop, frames);
        int cells = frames * bins;
        using var real = new CudaBuffer<T>(cells);
        using var imag = new CudaBuffer<T>(cells);
        using var power = new CudaBuffer<T>(cells);
        CudaFft.RealForward(framed, real, imag, fftSize, frames);
        Kernels.Power<T>(real.DevicePointer, imag.DevicePointer, power.DevicePointer, cells);
        using var sum = new CudaBuffer<T>(bins);
        Kernels.SumColumns<T>(power.DevicePointer, sum.DevicePointer, bins, frames);

        float windowSum = 0f;
        float energy = 0f;
        for (int i = 0; i < coefficients.Length; i++)
        {
            windowSum += coefficients[i];
            energy += coefficients[i] * coefficients[i];
        }

        float scale = samplingRate > 0
            ? 2f / (energy * samplingRate)
            : 2f / (windowSum * windowSum);
        Kernels.WelchScale<T>(sum.DevicePointer, destination.DevicePointer, bins, scale / frames);
    }

    /// <summary>
    /// Welch cross spectrum <c>conj(X) Y</c>. Complete windows only, with the same scaling as <see cref="Welch{T}"/>.
    /// </summary>
    public static void Cpsd<T>(
        CudaBuffer<T> x,
        CudaBuffer<T> y,
        CudaBuffer<T> crossReal,
        CudaBuffer<T> crossImag,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(x, y, crossReal, crossImag, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        if (ElementKind.IsNarrow<T>())
        {
            RunNarrowCross(x, y, bins, (wideX, wideY, real, imag) => Cpsd(wideX, wideY, real, imag, windowSize, hop, window, resolved, samplingRate), crossReal, crossImag);
            return;
        }

        using var session = DriverSession.Open();
        if (frames == 0)
        {
            ClearPair<T>(crossReal.DevicePointer, crossImag.DevicePointer, bins);
            return;
        }

        using var powerX = new CudaBuffer<T>(bins);
        using var powerY = new CudaBuffer<T>(bins);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        AccumulateCross(x, y, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        double factor = WelchFactor(window, windowSize, samplingRate, typeof(T) == typeof(double)) / frames;
        Kernels.WelchScale<T>(real.DevicePointer, crossReal.DevicePointer, bins, factor);
        Kernels.WelchScale<T>(imag.DevicePointer, crossImag.DevicePointer, bins, factor);
    }

    /// <summary>
    /// Magnitude-squared coherence from the averaged cross spectrum, before Welch scaling.
    /// A bin whose auto-power is not positive is zero.
    /// </summary>
    public static void Mscohere<T>(
        CudaBuffer<T> x,
        CudaBuffer<T> y,
        CudaBuffer<T> coherence,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(x, y, coherence, null, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var wideX = Narrow.Load(x);
            using var wideY = Narrow.Load(y);
            using var wide = new CudaBuffer<float>(bins);
            Mscohere(wideX, wideY, wide, windowSize, hop, window, resolved, samplingRate);
            Narrow.Store(wide, coherence, bins);
            return;
        }

        using var native = DriverSession.Open();
        if (frames == 0)
        {
            DriverSession.Memset(coherence.DevicePointer, (ulong)bins * (ulong)ElementWidth<T>(), 0);
            return;
        }

        using var powerX = new CudaBuffer<T>(bins);
        using var powerY = new CudaBuffer<T>(bins);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        AccumulateCross(x, y, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        DspLaunch.Coherence(ElementKind.ComputeWidth<T>(), powerX.DevicePointer, powerY.DevicePointer, real.DevicePointer, imag.DevicePointer, coherence.DevicePointer, bins);
    }

    /// <summary>
    /// Frequency response <c>Pxy / Pxx</c> from the averaged cross spectrum, before Welch scaling.
    /// A bin whose input auto-power is not positive is zero.
    /// </summary>
    public static void TfEstimate<T>(
        CudaBuffer<T> input,
        CudaBuffer<T> output,
        CudaBuffer<T> responseReal,
        CudaBuffer<T> responseImag,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int samplingRate = 0) where T : unmanaged
    {
        int bins = PrepareCross(input, output, responseReal, responseImag, windowSize, hop, fftSize, samplingRate, out int resolved, out int frames);
        if (ElementKind.IsNarrow<T>())
        {
            RunNarrowCross(input, output, bins, (wideX, wideY, real, imag) => TfEstimate(wideX, wideY, real, imag, windowSize, hop, window, resolved, samplingRate), responseReal, responseImag);
            return;
        }

        using var session = DriverSession.Open();
        if (frames == 0)
        {
            ClearPair<T>(responseReal.DevicePointer, responseImag.DevicePointer, bins);
            return;
        }

        using var powerX = new CudaBuffer<T>(bins);
        using var powerY = new CudaBuffer<T>(bins);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        AccumulateCross(input, output, windowSize, hop, window, resolved, frames, powerX, powerY, real, imag);
        DspLaunch.Transfer(ElementKind.ComputeWidth<T>(), powerX.DevicePointer, real.DevicePointer, imag.DevicePointer, responseReal.DevicePointer, responseImag.DevicePointer, bins);
    }

    /// <summary>
    /// Complex analytic signal. <paramref name="input"/>, <paramref name="real"/>, and <paramref name="imag"/> have the same power-of-two length.
    /// </summary>
    public static void Analytic<T>(CudaBuffer<T> input, CudaBuffer<T> real, CudaBuffer<T> imag) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        int n = input.Length;
        PowerOfTwo.Require(n, nameof(n));
        if (real.Length < n || imag.Length < n)
            throw new ArgumentException("Analytic buffers must cover the input.");
        if (ReferenceEquals(input, real) || ReferenceEquals(input, imag) || ReferenceEquals(real, imag))
            throw new ArgumentException("Input, real, and imaginary buffers must be distinct.");
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var signal = Narrow.Load(input);
            using var re = new CudaBuffer<float>(n);
            using var im = new CudaBuffer<float>(n);
            Analytic(signal, re, im);
            Narrow.Store(re, real, n);
            Narrow.Store(im, imag, n);
            return;
        }

        using var native = DriverSession.Open();
        CopyElements<T>(real.DevicePointer, input.DevicePointer, n);
        imag.Clear();
        CudaFft.ComplexForward(real, imag, n);
        Kernels.HilbertMask<T>(real.DevicePointer, imag.DevicePointer, n);
        CudaFft.ComplexInverse(real, imag, n);
    }

    /// <summary>Magnitude of <see cref="Analytic"/>.</summary>
    public static void AnalyticMagnitude<T>(CudaBuffer<T> input, CudaBuffer<T> magnitude) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(magnitude);
        if (magnitude.Length < input.Length)
            throw new ArgumentException("Magnitude is shorter than the input.", nameof(magnitude));
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var signal = Narrow.Load(input);
            using var wide = new CudaBuffer<float>(input.Length);
            AnalyticMagnitude(signal, wide);
            Narrow.Store(wide, magnitude, input.Length);
            return;
        }

        using var held = DriverSession.Open();
        using var real = new CudaBuffer<T>(input.Length);
        using var imag = new CudaBuffer<T>(input.Length);
        Analytic(input, real, imag);
        Kernels.Magnitude<T>(real.DevicePointer, imag.DevicePointer, magnitude.DevicePointer, input.Length);
    }

    /// <summary>
    /// Real cepstrum. <paramref name="input"/> length is the FFT size.
    /// The natural logarithm matches <c>CepstralTransform</c> with base <c>e</c>.
    /// </summary>
    public static void RealCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(cepstrum);
        int n = input.Length;
        PowerOfTwo.Require(n, nameof(n));
        if (cepstrum.Length < 1 || cepstrum.Length > n)
            throw new ArgumentException("Cepstrum length must be between 1 and the FFT size.", nameof(cepstrum));
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var signal = Narrow.Load(input);
            using var wide = new CudaBuffer<float>(cepstrum.Length);
            RealCepstrum(signal, wide, normalize);
            Narrow.Store(wide, cepstrum, cepstrum.Length);
            return;
        }

        using var native = DriverSession.Open();
        using var real = new CudaBuffer<T>(n);
        using var imag = new CudaBuffer<T>(n);
        using var magnitude = new CudaBuffer<T>(n);
        CopyElements<T>(real.DevicePointer, input.DevicePointer, n);
        imag.Clear();
        CudaFft.ComplexForward(real, imag, n);
        CudaOps.Magnitude(real, imag, magnitude);
        if (typeof(T) == typeof(double))
            CudaOps.Log(magnitude, real, (T)(object)double.Epsilon);
        else
            CudaOps.Log(magnitude, real, (T)(object)float.Epsilon);
        imag.Clear();
        CudaFft.ComplexInverse(real, imag, n);
        if (!normalize)
            CudaOps.Scale(real, real, ElementKind.FromDouble<T>(n));
        CopyElements<T>(cepstrum.DevicePointer, real.DevicePointer, cepstrum.Length);
    }

    /// <summary>
    /// Linear convolution. Writes <c>a.Length + b.Length - 1</c> samples.
    /// The internal real inverse is scaled again so the result matches unnormalized <c>RealFftFp32.Inverse</c>.
    /// </summary>
    public static void Convolve<T>(CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> output) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(output);
        if (a.Length < 1 || b.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(a), "Signals must be non-empty.");
        int full = checked(a.Length + b.Length - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        int fftSize = PowerOfTwo.Next(full);
        PowerOfTwo.Require(fftSize, nameof(fftSize));
        if (ElementKind.IsNarrow<T>())
        {
            using var session = DriverSession.Open();
            Narrow.Gate<T>();
            using var leftFloat = Narrow.Load(a);
            using var rightFloat = Narrow.Load(b);
            using var wide = new CudaBuffer<float>(full);
            Convolve(leftFloat, rightFloat, wide);
            Narrow.Store(wide, output, full);
            return;
        }

        using var native = DriverSession.Open();
        using var left = Pad(a, a.Length, fftSize);
        using var right = Pad(b, b.Length, fftSize);
        int bins = fftSize / 2 + 1;
        using var leftReal = new CudaBuffer<T>(bins);
        using var leftImag = new CudaBuffer<T>(bins);
        using var rightReal = new CudaBuffer<T>(bins);
        using var rightImag = new CudaBuffer<T>(bins);
        CudaFft.RealForward(left, leftReal, leftImag, fftSize, 1);
        CudaFft.RealForward(right, rightReal, rightImag, fftSize, 1);
        CudaOps.ComplexMultiply(leftReal, leftImag, rightReal, rightImag, leftReal, leftImag);
        using var time = new CudaBuffer<T>(fftSize);
        CudaFft.RealInverse(leftReal, leftImag, time, fftSize, 1);
        CopyElements<T>(output.DevicePointer, time.DevicePointer, full);
    }

    /// <summary>Cross-correlation. Writes <c>a.Length + b.Length - 1</c> samples and does not modify the inputs.</summary>
    public static void CrossCorrelate<T>(CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> output) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(output);
        if (ElementKind.IsNarrow<T>())
        {
            using var held = DriverSession.Open();
            Narrow.Gate<T>();
            using var leftFloat = Narrow.Load(a);
            using var rightFloat = Narrow.Load(b);
            int full = a.Length + b.Length - 1;
            using var wide = new CudaBuffer<float>(Math.Max(full, 1));
            CrossCorrelate(leftFloat, rightFloat, wide);
            Narrow.Store(wide, output, full);
            return;
        }

        using var reversed = new CudaBuffer<T>(b.Length);
        using var session = DriverSession.Open();
        Kernels.Reverse<T>(b.DevicePointer, reversed.DevicePointer, b.Length);
        Convolve(a, reversed, output);
    }

    static void Analyze<T>(
        CudaBuffer<T> input,
        int length,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int frames,
        CudaBuffer<T> magnitude,
        CudaBuffer<T> phase) where T : unmanaged
    {
        float[] wide = FitWindow(WindowBuilder.OfType(window, windowSize), fftSize);
        using var weights = new CudaBuffer<T>(fftSize);
        UploadWindow(weights, wide);
        int padded = checked((frames - 1) * hop + fftSize);
        using var signal = Pad(input, length, padded);
        using var framed = new CudaBuffer<T>(checked(frames * fftSize));
        CudaOps.Unfold(signal, framed, weights, fftSize, hop, frames);
        int bins = fftSize / 2 + 1;
        int cells = frames * bins;
        using var real = new CudaBuffer<T>(cells);
        using var imag = new CudaBuffer<T>(cells);
        CudaFft.RealForward(framed, real, imag, fftSize, frames);
        Kernels.Magnitude<T>(real.DevicePointer, imag.DevicePointer, magnitude.DevicePointer, cells);
        Kernels.Atan2<T>(imag.DevicePointer, real.DevicePointer, phase.DevicePointer, cells);
    }

    static void Reconstruct<T>(
        CudaBuffer<T> magnitude,
        CudaBuffer<T> phase,
        int frames,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        CudaBuffer<T> output,
        int length,
        bool perfect) where T : unmanaged
    {
        int bins = fftSize / 2 + 1;
        int cells = frames * bins;
        using var real = new CudaBuffer<T>(cells);
        using var imag = new CudaBuffer<T>(cells);
        Kernels.Polar<T>(magnitude.DevicePointer, phase.DevicePointer, real.DevicePointer, imag.DevicePointer, cells);
        using var framed = new CudaBuffer<T>(checked(frames * fftSize));
        CudaFft.RealInverse(real, imag, framed, fftSize, frames);
        CudaOps.Scale(framed, framed, ElementKind.FromDouble<T>(fftSize));

        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        using var weights = new CudaBuffer<T>(fftSize);
        UploadWindow(weights, FitWindow(coefficients, fftSize));
        Kernels.ApplyWindow<T>(framed.DevicePointer, weights.DevicePointer, fftSize, framed.Length);

        int span = checked((frames - 1) * hop + fftSize);
        using var mixed = new CudaBuffer<T>(span);
        CudaOps.OverlapAdd(framed, mixed, fftSize, hop, frames);
        DriverSession.Memset(output.DevicePointer, (ulong)length * (ulong)(typeof(T) == typeof(double) ? 8 : 4), 0);
        CopyElements<T>(output.DevicePointer, mixed.DevicePointer, Math.Min(span, length));

        float gain = perfect
            ? 1f / windowSize
            : hop / (fftSize * Energy(coefficients));
        float[] summed = WindowSum(coefficients, hop);
        using var windowSum = new CudaBuffer<T>(windowSize);
        UploadWindow(windowSum, summed);
        Kernels.IstftNormalize<T>(output.DevicePointer, windowSum.DevicePointer, length, windowSize, hop, gain, perfect);
    }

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

    /// <summary>
    /// Applies a row-major filterbank of shape <c>[filters, bins]</c>. One output per filter per frame.
    /// </summary>
    public static void ApplyFilterbank<T>(CudaBuffer<T> spectrum, CudaBuffer<T> weights, CudaBuffer<T> bands, int bins, int filters, FilterbankLog log = FilterbankLog.None, double floor = 0) where T : unmanaged
    {
        ElementKind.Check<T>();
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

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var spectrumWide = Narrow.Load(spectrum);
            using var weightWide = Narrow.Load(weights);
            using var bandWide = new CudaBuffer<float>(bandCount);
            ApplyFilterbank(spectrumWide, weightWide, bandWide, bins, filters, log, floor);
            Narrow.Store(bandWide, bands, bandCount);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        DspLaunch.Filterbank(width, spectrum.DevicePointer, weights.DevicePointer, bands.DevicePointer, bins, filters, frames);
        Compress<T>(bands.DevicePointer, bandCount, log, floor);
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
    /// Default MFCC: Hamming window, unnormalized power spectrum, HTK triangular mel filters, log10, and normalized DCT-II.
    /// Writes <see cref="MfccFrames"/> frames of <paramref name="coefficients"/> values.
    /// </summary>
    public static void Mfcc<T>(CudaBuffer<T> signal, CudaBuffer<T> output, int frameSize, int hop, int fftSize, int samplingRate, int filters = 24, int coefficients = 13) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (samplingRate < 1)
            throw new ArgumentOutOfRangeException(nameof(samplingRate));
        if (filters < 1 || coefficients < 1 || coefficients > filters)
            throw new ArgumentOutOfRangeException(nameof(coefficients), "Coefficient count must fit in the filterbank.");
        if (fftSize < frameSize || fftSize < 2 || (fftSize & (fftSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be a power of two that covers the frame.");
        int frames = MfccFrames(signal.Length, frameSize, hop);
        int count = checked(frames * coefficients);
        if (output.Length < count)
            throw new ArgumentException("Need " + count.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("SignalFp32 and output must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var signalWide = Narrow.Load(signal);
            using var wide = new CudaBuffer<float>(count);
            Mfcc(signalWide, wide, frameSize, hop, fftSize, samplingRate, filters, coefficients);
            Narrow.Store(wide, output, count);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        int bins = fftSize / 2 + 1;
        float[] window = WindowBuilder.OfType(WindowType.Hamming, frameSize);
        float[] bank = MelWeights(fftSize, samplingRate, filters, bins);
        using var windowBuffer = new CudaBuffer<T>(frameSize);
        using var weightBuffer = new CudaBuffer<T>(bank.Length);
        UploadWindow(windowBuffer, window);
        UploadWindow(weightBuffer, bank);

        const int chunk = 32;
        int kept = Math.Min(chunk, frames);
        using var framed = new CudaBuffer<T>(checked(kept * fftSize));
        using var real = new CudaBuffer<T>(checked(kept * bins));
        using var imag = new CudaBuffer<T>(checked(kept * bins));
        using var power = new CudaBuffer<T>(checked(kept * bins));
        using var mel = new CudaBuffer<T>(checked(kept * filters));
        using var cepstrum = new CudaBuffer<T>(checked(kept * filters));
        for (int start = 0; start < frames; start += chunk)
        {
            int local = Math.Min(chunk, frames - start);
            DspLaunch.FrameWindow(width, signal.DevicePointer, windowBuffer.DevicePointer, framed.DevicePointer, frameSize, fftSize, hop, start, signal.Length, local);
            FftEngine.RealForward(width, framed.DevicePointer, real.DevicePointer, imag.DevicePointer, fftSize, local);
            Kernels.Power<T>(real.DevicePointer, imag.DevicePointer, power.DevicePointer, local * bins);
            DspLaunch.Filterbank(width, power.DevicePointer, weightBuffer.DevicePointer, mel.DevicePointer, bins, filters, local);
            Compress<T>(mel.DevicePointer, local * filters, FilterbankLog.Log10, float.Epsilon);
            CudaDct.Dct2Norm(mel, cepstrum, filters);
            DspLaunch.TakePrefix(width, cepstrum.DevicePointer, DspLaunch.At(output.DevicePointer, start * coefficients, width), filters, coefficients, local);
        }
    }

    static int PrepareCross<T>(
        CudaBuffer<T> x,
        CudaBuffer<T> y,
        CudaBuffer<T> first,
        CudaBuffer<T>? second,
        int windowSize,
        int hop,
        int fftSize,
        int samplingRate,
        out int resolved,
        out int frames) where T : unmanaged
    {
        ElementKind.Check<T>();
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

    static void RunNarrowCross<T>(
        CudaBuffer<T> x,
        CudaBuffer<T> y,
        int bins,
        Action<CudaBuffer<float>, CudaBuffer<float>, CudaBuffer<float>, CudaBuffer<float>> call,
        CudaBuffer<T> real,
        CudaBuffer<T> imag) where T : unmanaged
    {
        using var session = DriverSession.Open();
        Narrow.Gate<T>();
        using var wideX = Narrow.Load(x);
        using var wideY = Narrow.Load(y);
        using var wideReal = new CudaBuffer<float>(bins);
        using var wideImag = new CudaBuffer<float>(bins);
        call(wideX, wideY, wideReal, wideImag);
        Narrow.Store(wideReal, real, bins);
        Narrow.Store(wideImag, imag, bins);
    }

    static void AccumulateCross<T>(
        CudaBuffer<T> x,
        CudaBuffer<T> y,
        int windowSize,
        int hop,
        WindowType window,
        int fftSize,
        int frames,
        CudaBuffer<T> powerX,
        CudaBuffer<T> powerY,
        CudaBuffer<T> crossReal,
        CudaBuffer<T> crossImag) where T : unmanaged
    {
        int width = ElementKind.ComputeWidth<T>();
        int bins = fftSize / 2 + 1;
        ulong bytes = (ulong)bins * (ulong)width;
        DriverSession.Memset(powerX.DevicePointer, bytes, 0);
        DriverSession.Memset(powerY.DevicePointer, bytes, 0);
        DriverSession.Memset(crossReal.DevicePointer, bytes, 0);
        DriverSession.Memset(crossImag.DevicePointer, bytes, 0);
        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        using var weights = new CudaBuffer<T>(windowSize);
        UploadWindow(weights, coefficients);
        const int chunk = 32;
        int kept = Math.Min(chunk, frames);
        using var framedX = new CudaBuffer<T>(checked(kept * fftSize));
        using var framedY = new CudaBuffer<T>(checked(kept * fftSize));
        using var realX = new CudaBuffer<T>(checked(kept * bins));
        using var imagX = new CudaBuffer<T>(checked(kept * bins));
        using var realY = new CudaBuffer<T>(checked(kept * bins));
        using var imagY = new CudaBuffer<T>(checked(kept * bins));
        using var partX = new CudaBuffer<T>(checked(kept * bins));
        using var partY = new CudaBuffer<T>(checked(kept * bins));
        using var partReal = new CudaBuffer<T>(checked(kept * bins));
        using var partImag = new CudaBuffer<T>(checked(kept * bins));
        using var scratchX = new CudaBuffer<T>(bins);
        using var scratchY = new CudaBuffer<T>(bins);
        using var scratchReal = new CudaBuffer<T>(bins);
        using var scratchImag = new CudaBuffer<T>(bins);
        for (int start = 0; start < frames; start += chunk)
        {
            int local = Math.Min(chunk, frames - start);
            DspLaunch.FrameWindow(width, x.DevicePointer, weights.DevicePointer, framedX.DevicePointer, windowSize, fftSize, hop, start, x.Length, local);
            DspLaunch.FrameWindow(width, y.DevicePointer, weights.DevicePointer, framedY.DevicePointer, windowSize, fftSize, hop, start, y.Length, local);
            FftEngine.RealForward(width, framedX.DevicePointer, realX.DevicePointer, imagX.DevicePointer, fftSize, local);
            FftEngine.RealForward(width, framedY.DevicePointer, realY.DevicePointer, imagY.DevicePointer, fftSize, local);
            DspLaunch.CrossBins(width, realX.DevicePointer, imagX.DevicePointer, realY.DevicePointer, imagY.DevicePointer, partX.DevicePointer, partY.DevicePointer, partReal.DevicePointer, partImag.DevicePointer, local * bins);
            Kernels.SumColumns<T>(partX.DevicePointer, scratchX.DevicePointer, bins, local);
            Kernels.SumColumns<T>(partY.DevicePointer, scratchY.DevicePointer, bins, local);
            Kernels.SumColumns<T>(partReal.DevicePointer, scratchReal.DevicePointer, bins, local);
            Kernels.SumColumns<T>(partImag.DevicePointer, scratchImag.DevicePointer, bins, local);
            DspLaunch.AddRange(width, powerX.DevicePointer, scratchX.DevicePointer, bins);
            DspLaunch.AddRange(width, powerY.DevicePointer, scratchY.DevicePointer, bins);
            DspLaunch.AddRange(width, crossReal.DevicePointer, scratchReal.DevicePointer, bins);
            DspLaunch.AddRange(width, crossImag.DevicePointer, scratchImag.DevicePointer, bins);
        }
    }

    static double WelchFactor(WindowType window, int windowSize, int samplingRate, bool wide)
    {
        float[] coefficients = WindowBuilder.OfType(window, windowSize);
        if (!wide)
        {
            float energy = 0f;
            float sum = 0f;
            for (int i = 0; i < coefficients.Length; i++)
            {
                energy += coefficients[i] * coefficients[i];
                sum += coefficients[i];
            }

            return samplingRate > 0 ? 2f / (energy * samplingRate) : 2f / (sum * sum);
        }

        double energyD = 0;
        double sumD = 0;
        for (int i = 0; i < coefficients.Length; i++)
        {
            double weight = coefficients[i];
            energyD += weight * weight;
            sumD += weight;
        }

        return samplingRate > 0 ? 2.0 / (energyD * samplingRate) : 2.0 / (sumD * sumD);
    }

    static void ClearPair<T>(ulong real, ulong imag, int bins) where T : unmanaged
    {
        ulong bytes = (ulong)bins * (ulong)ElementWidth<T>();
        DriverSession.Memset(real, bytes, 0);
        DriverSession.Memset(imag, bytes, 0);
    }

    static int ElementWidth<T>() where T : unmanaged => typeof(T) == typeof(double) ? 8 : 4;

    static float[] MelWeights(int fftSize, int samplingRate, int filters, int bins)
    {
        (float, float, float)[] bands = FilterBanks.MelBands(filters, samplingRate);
        float[][] bank = FilterBanks.Triangular(fftSize, samplingRate, bands, mapper: Scale.HerzToMel);
        var flat = new float[filters * bins];
        for (int filter = 0; filter < filters; filter++)
            bank[filter].CopyTo(flat.AsSpan(filter * bins));
        return flat;
    }

    static void Compress<T>(ulong bands, int count, FilterbankLog log, double floor) where T : unmanaged
    {
        if (log == FilterbankLog.None || count <= 0)
            return;
        Kernels.Log<T>(bands, bands, floor, count);
        if (log == FilterbankLog.Log10)
            Ptx.Scale(ElementKind.ComputeWidth<T>(), bands, bands, 1.0 / Math.Log(10.0), count);
    }

    static CudaBuffer<T> Pad<T>(CudaBuffer<T> source, int length, int padded) where T : unmanaged
    {
        var buffer = new CudaBuffer<T>(padded);
        buffer.Clear();
        if (length > 0)
            CopyElements<T>(buffer.DevicePointer, source.DevicePointer, Math.Min(length, padded));
        return buffer;
    }

    static void CopyElements<T>(ulong destination, ulong source, int elements) where T : unmanaged
    {
        int width = typeof(T) == typeof(double) ? 8 : 4;
        if (elements > 0)
            DriverSession.CopyDevice(destination, source, (ulong)elements * (ulong)width);
    }

    static void UploadWindow<T>(CudaBuffer<T> destination, float[] samples) where T : unmanaged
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

    static int ResolveRealFft(int windowSize, int fftSize)
    {
        if (windowSize < 1)
            throw new ArgumentOutOfRangeException(nameof(windowSize));
        if (fftSize == 0)
            fftSize = PowerOfTwo.Next(windowSize);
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

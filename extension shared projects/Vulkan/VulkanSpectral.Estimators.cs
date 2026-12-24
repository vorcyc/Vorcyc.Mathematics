using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

public static partial class VulkanSpectral
{
    /// <summary>Complex cepstrum with a natural logarithm. Returns the circular delay.</summary>
    public static float ComplexCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        int n = RequireCepstrum(input, cepstrum);
        using var lease = Session.Lease.Open();
        using var real = new VulkanBuffer<T>(n);
        using var imag = new VulkanBuffer<T>(n);
        using var scratch = new VulkanBuffer<T>(n);
        using var delay = new VulkanBuffer<T>(1);
        Copy(input, real, n);
        imag.Clear();
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: false);
        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        Once("phase_unwrap", Scalar(real, n, epsilon), real, imag, scratch, delay);
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: true);
        if (!normalize)
            Session.Scale(real.Handle, real.Handle, n, n);
        Copy(real, cepstrum, cepstrum.Length);
        return (float)ReadOne(delay);
    }

    /// <summary>Inverse complex cepstrum. Writes at most the FFT length.</summary>
    public static void InverseComplexCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, bool normalize = true, float delay = 0) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (input.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(input), "Length must be at least 1.");
        int n = NextPow(Math.Max(input.Length, Math.Max(output.Length, 2)));
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");

        using var lease = Session.Lease.Open();
        using var real = new VulkanBuffer<T>(n);
        using var imag = new VulkanBuffer<T>(n);
        real.Clear();
        imag.Clear();
        Copy(input, real, Math.Min(input.Length, n));
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: false);
        Once("complex_exp", Scalar(real, n, delay), real, imag);
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: true);
        if (!normalize)
            Session.Scale(real.Handle, real.Handle, n, n);
        Copy(real, output, Math.Min(output.Length, n));
    }

    /// <summary>Power cepstrum, four times the squared real cepstrum.</summary>
    public static void PowerCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        int n = RequireCepstrum(input, cepstrum);
        using var lease = Session.Lease.Open();
        using var real = new VulkanBuffer<T>(n);
        using var imag = new VulkanBuffer<T>(n);
        using var magnitude = new VulkanBuffer<T>(n);
        Copy(input, real, n);
        imag.Clear();
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: false);
        VulkanOps.Magnitude(real, imag, magnitude);
        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        Run("add_epsilon", n, Scalar(magnitude, n, epsilon), magnitude);
        VulkanOps.Log(magnitude, magnitude, Element.FromDouble<T>(epsilon));
        Copy(magnitude, real, n);
        imag.Clear();
        FftPlan.Complex(real.Handle, imag.Handle, n, 1, inverse: true);
        if (!normalize)
            Session.Scale(real.Handle, real.Handle, n, n);
        Copy(real, cepstrum, cepstrum.Length);
        Run("square_scale", cepstrum.Length, new PushConstants { A = (uint)cepstrum.Length }, cepstrum);
    }

    /// <summary>Phase cepstrum of the complex cepstrum.</summary>
    public static void PhaseCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        RequireCepstrum(input, cepstrum);
        using var lease = Session.Lease.Open();
        ComplexCepstrum(input, cepstrum, normalize);
        using var copy = new VulkanBuffer<T>(cepstrum.Length);
        Copy(cepstrum, copy, cepstrum.Length);
        Run("phase_diff", cepstrum.Length, new PushConstants { A = (uint)cepstrum.Length }, copy, cepstrum);
    }

    /// <summary>Hartley transform. A length that is a multiple of <paramref name="n"/> is processed by rows.</summary>
    public static void Hartley<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => RunHartley(input, output, n, normalize: false);

    /// <summary>Inverse Hartley transform. The inverse equals the forward transform.</summary>
    public static void HartleyInverse<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => RunHartley(input, output, n, normalize: false);

    /// <summary>Normalized Hartley transform. Identical to the forward transform.</summary>
    public static void HartleyNorm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => RunHartley(input, output, n, normalize: false);

    /// <summary>Normalized inverse Hartley transform.</summary>
    public static void HartleyInverseNorm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => RunHartley(input, output, n, normalize: true);

    /// <summary>
    /// Goertzel bins. Output index <c>k</c> is bin <c>k</c>.
    /// A short input is zero-padded. A long input uses its leading samples.
    /// </summary>
    public static void Goertzel<T>(VulkanBuffer<T> input, VulkanBuffer<T> real, VulkanBuffer<T> imag, int fftSize) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (fftSize < 1)
            throw new ArgumentOutOfRangeException(nameof(fftSize));
        if (real.Length != imag.Length)
            throw new ArgumentException("Real and imaginary outputs must have the same length.", nameof(imag));
        if (ReferenceEquals(real, imag))
            throw new ArgumentException("Real and imaginary outputs must be distinct.");

        using var lease = Session.Lease.Open();
        using var cosine = new VulkanBuffer<T>(real.Length);
        using var sine = new VulkanBuffer<T>(real.Length);
        UploadGoertzel(cosine, sine, real.Length, fftSize);
        Run("goertzel", real.Length, new PushConstants { A = (uint)input.Length, B = (uint)fftSize, C = (uint)real.Length }, input, real, imag, cosine, sine);
    }

    /// <summary>
    /// Thomson multitaper spectrum. Output length is the resolved FFT size divided by two, plus one.
    /// </summary>
    public static void Pmtm<T>(
        VulkanBuffer<T> signal,
        VulkanBuffer<T> spectrum,
        double timeBandwidth = 4.0,
        int taperCount = 0,
        int windowSize = 0,
        int hopSize = 0,
        int fftSize = 0,
        int samplingRate = 0) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(spectrum);
        if (timeBandwidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeBandwidth));
        if (windowSize <= 0)
            windowSize = signal.Length <= 512 ? signal.Length : 512;
        if (windowSize < 8 || windowSize > signal.Length)
            throw new ArgumentException("The multitaper window must fit inside the signal and contain at least 8 samples.");
        if (hopSize <= 0)
            hopSize = Math.Max(1, windowSize / 2);

        int resolved = FftSize.RoundUp(fftSize, windowSize);
        int tapers = taperCount > 0 ? taperCount : Math.Max(1, 2 * (int)Math.Floor(timeBandwidth) - 1);
        tapers = Math.Min(tapers, windowSize - 1);
        int bins = resolved / 2 + 1;
        if (spectrum.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " spectrum bins.", nameof(spectrum));
        if (ReferenceEquals(signal, spectrum))
            throw new ArgumentException("Signal and spectrum must be distinct.");

        using var lease = Session.Lease.Open();
        int frames = (signal.Length - windowSize) / hopSize + 1;
        using var taperBuffer = new VulkanBuffer<T>(checked(tapers * windowSize));
        using var lambdaBuffer = new VulkanBuffer<T>(tapers);
        if (typeof(T) == typeof(double))
        {
            var (windows, lambdas) = Dpss.DpssDouble(windowSize, timeBandwidth, tapers);
            ((VulkanBuffer<double>)(object)taperBuffer).Upload(windows);
            ((VulkanBuffer<double>)(object)lambdaBuffer).Upload(lambdas);
        }
        else
        {
            var (windows, lambdas) = Dpss.DpssFloat(windowSize, timeBandwidth, tapers);
            ((VulkanBuffer<float>)(object)taperBuffer).Upload(windows);
            ((VulkanBuffer<float>)(object)lambdaBuffer).Upload(lambdas);
        }

        using var framed = new VulkanBuffer<T>(resolved);
        using var real = new VulkanBuffer<T>(bins);
        using var imag = new VulkanBuffer<T>(bins);
        using var power = new VulkanBuffer<T>(bins);
        using var tapered = new VulkanBuffer<T>(checked(tapers * bins));
        using var combined = new VulkanBuffer<T>(bins);
        using var variance = new VulkanBuffer<T>(1);
        using var window = new VulkanBuffer<T>(windowSize);
        spectrum.Clear();
        for (int frame = 0; frame < frames; frame++)
        {
            Once("frame_variance", new PushConstants { A = (uint)windowSize, B = (uint)hopSize, C = (uint)frame }, signal, variance);
            for (int taper = 0; taper < tapers; taper++)
            {
                Session.Copy(taperBuffer.Handle, taper * windowSize, window.Handle, 0, windowSize);
                Run("frame_window", resolved, new PushConstants
                {
                    A = (uint)windowSize,
                    B = (uint)resolved,
                    C = (uint)hopSize,
                    D = (uint)frame,
                    E = (uint)signal.Length,
                    F = (uint)resolved
                }, signal, window, framed);
                FftPlan.RealForward(framed.Handle, real.Handle, imag.Handle, resolved, 1);
                VulkanOps.Power(real, imag, power);
                Session.Scale(power.Handle, power.Handle, 1.0 / resolved, bins);
                Session.Copy(power.Handle, 0, tapered.Handle, taper * bins, bins);
            }

            Run("multitaper_combine", bins, new PushConstants { A = (uint)bins, B = (uint)tapers }, tapered, lambdaBuffer, variance, combined);
            Run("add_range", bins, new PushConstants { A = (uint)bins, B = 0 }, spectrum, combined);
        }

        Run("finish_spectrum", bins, new PushConstants { A = (uint)bins, B = (uint)frames, C = (uint)samplingRate }, spectrum);
    }

    /// <summary>Yule-Walker autoregressive spectrum.</summary>
    public static void Pyulear<T>(VulkanBuffer<T> signal, VulkanBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive(signal, spectrum, order, fftSize, samplingRate, 0);

    /// <summary>Burg autoregressive spectrum.</summary>
    public static void Pburg<T>(VulkanBuffer<T> signal, VulkanBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive(signal, spectrum, order, fftSize, samplingRate, 1);

    /// <summary>Covariance-method autoregressive spectrum.</summary>
    public static void Pcov<T>(VulkanBuffer<T> signal, VulkanBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive(signal, spectrum, order, fftSize, samplingRate, 2);

    /// <summary>Lomb-Scargle periodogram. Times and samples must have the same length.</summary>
    public static void LombScargle<T>(
        VulkanBuffer<T> times,
        VulkanBuffer<T> samples,
        VulkanBuffer<T> frequencies,
        VulkanBuffer<T> periodogram,
        bool subtractMean = false,
        bool normalize = false) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(frequencies);
        ArgumentNullException.ThrowIfNull(periodogram);
        if (times.Length != samples.Length)
            throw new ArgumentException("Times and samples must have the same length.", nameof(samples));
        if (periodogram.Length < frequencies.Length)
            throw new ArgumentException("Need " + frequencies.Length.ToString() + " periodogram values.", nameof(periodogram));
        if (samples.Length < 1)
            throw new ArgumentException("The signal is empty.", nameof(samples));

        using var lease = Session.Lease.Open();
        using var values = new VulkanBuffer<T>(samples.Length);
        if (subtractMean)
            Once("demean", new PushConstants { A = (uint)samples.Length }, samples, values);
        else
            Copy(samples, values, samples.Length);

        double energy = 0;
        if (normalize)
        {
            using var squares = new VulkanBuffer<T>(values.Length);
            VulkanOps.Multiply(values, values, squares);
            energy = Session.Reduce(squares.Handle, squares.Length, maximum: false);
        }

        Run("lomb_scargle", frequencies.Length, LombPush(values, samples.Length, frequencies.Length, normalize, energy), times, values, frequencies, periodogram);
    }

    static void Autoregressive<T>(VulkanBuffer<T> signal, VulkanBuffer<T> spectrum, int order, int fftSize, int samplingRate, int method) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(spectrum);
        if (signal.Length == 0)
            throw new ArgumentException("The signal is empty.");
        if (order < 1 || order >= signal.Length / 2)
            throw new ArgumentOutOfRangeException(nameof(order), "The autoregressive order must be at least 1 and shorter than half the record.");
        if (fftSize < 2)
            throw new ArgumentOutOfRangeException(nameof(fftSize));
        int bins = fftSize / 2 + 1;
        if (spectrum.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " spectrum bins.", nameof(spectrum));

        using var lease = Session.Lease.Open();
        using var centered = new VulkanBuffer<T>(signal.Length);
        using var coeff = new VulkanBuffer<T>(order + 1);
        using var sigma = new VulkanBuffer<T>(1);
        using var scratch = new VulkanBuffer<T>(order + 1);
        Once("demean", new PushConstants { A = (uint)signal.Length }, signal, centered);
        if (method == 0)
        {
            using var correlation = new VulkanBuffer<T>(order + 1);
            Run("lag_correlation", order + 1, new PushConstants { A = (uint)signal.Length, B = (uint)order }, centered, correlation);
            Once("yule_levinson", new PushConstants { A = (uint)order }, correlation, coeff, scratch, sigma);
        }
        else if (method == 1 && typeof(T) == typeof(float))
            HostBurg((VulkanBuffer<float>)(object)centered, (VulkanBuffer<float>)(object)coeff, (VulkanBuffer<float>)(object)sigma, order); // host loop matches the main-package spectrum
        else if (method == 1)
        {
            using var forward = new VulkanBuffer<T>(signal.Length);
            using var backward = new VulkanBuffer<T>(signal.Length);
            Once("burg", new PushConstants { A = (uint)signal.Length, B = (uint)order }, centered, forward, backward, coeff, scratch, sigma);
        }
        else if (typeof(T) == typeof(float))
            HostCovariance((VulkanBuffer<float>)(object)centered, (VulkanBuffer<float>)(object)coeff, (VulkanBuffer<float>)(object)sigma, order);
        else
        {
            using var matrix = new VulkanBuffer<T>(checked(order * order));
            using var rhs = new VulkanBuffer<T>(order);
            using var status = new VulkanBuffer<T>(1);
            Once("covariance_solve", new PushConstants { A = (uint)signal.Length, B = (uint)order }, centered, matrix, rhs, coeff, status, sigma);
            if (ReadOne(status) != 0)
                throw new InvalidOperationException("The linear system is singular.");
        }

        int terms = order + 1;
        using (var cosine = new VulkanBuffer<T>(bins * terms))
        using (var sine = new VulkanBuffer<T>(bins * terms))
        {
            UploadTrig(cosine, sine, bins, fftSize, terms);
            Run("ar_spectrum", bins, new PushConstants { A = (uint)terms, B = (uint)fftSize, C = (uint)bins, D = (uint)samplingRate }, coeff, sigma, spectrum, cosine, sine);
        }
    }

    static void RunHartley<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (n < 1 || !n.IsPowerOf2)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be a power of two.");
        if (input.Length % n != 0)
            throw new ArgumentException("Length must be a whole number of rows.", nameof(input));
        if (output.Length < input.Length)
            throw new ArgumentException("Need " + input.Length.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");

        using var lease = Session.Lease.Open();
        int rows = input.Length / n;
        using var real = new VulkanBuffer<T>(input.Length);
        using var imag = new VulkanBuffer<T>(input.Length);
        Copy(input, real, input.Length);
        imag.Clear();
        FftPlan.Complex(real.Handle, imag.Handle, n, rows, inverse: false);
        Run("hartley_diff", input.Length, new PushConstants { A = (uint)input.Length }, real, imag, output);
        if (normalize)
            Session.Scale(output.Handle, output.Handle, 1.0 / n, input.Length);
    }

    static int RequireCepstrum<T>(VulkanBuffer<T> input, VulkanBuffer<T> cepstrum) where T : unmanaged
    {
        Element.Width<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(cepstrum);
        int n = input.Length;
        if (n < 2 || !n.IsPowerOf2)
            throw new ArgumentOutOfRangeException(nameof(input), "Length must be a power of two and at least 2.");
        if (cepstrum.Length < 1 || cepstrum.Length > n)
            throw new ArgumentException("Cepstrum length must be between 1 and the FFT size.", nameof(cepstrum));
        if (ReferenceEquals(input, cepstrum))
            throw new ArgumentException("Input and cepstrum must be distinct.");
        return n;
    }

    static int NextPow(int value)
    {
        if (value > 1 << 30)
            throw new ArgumentOutOfRangeException(nameof(value), "Length is too large.");
        int n = value.NextPowerOf2;
        return n < 2 ? 2 : n;
    }

    static void Copy<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination, int count) where T : unmanaged
        => Session.Copy(source.Handle, 0, destination.Handle, 0, count);

    static double ReadOne<T>(VulkanBuffer<T> buffer) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var wide = new double[1];
            ((VulkanBuffer<double>)(object)buffer).Download(wide);
            return wide[0];
        }

        var value = new float[1];
        ((VulkanBuffer<float>)(object)buffer).Download(value);
        return value[0];
    }

    static PushConstants Scalar<T>(VulkanBuffer<T> sized, int count, double value) where T : unmanaged
    {
        if (sized.Handle.Width == 8)
        {
            Session.Split(value, out uint lo, out uint hi);
            return new PushConstants { A = (uint)count, B = lo, C = hi };
        }

        return new PushConstants { A = (uint)count, B = BitConverter.SingleToUInt32Bits((float)value) };
    }

    static PushConstants LombPush<T>(VulkanBuffer<T> sized, int count, int frequencies, bool normalize, double energy) where T : unmanaged
    {
        var push = Scalar(sized, count, energy);
        push.B = sized.Handle.Width == 8 ? push.B : push.B;
        if (sized.Handle.Width == 8)
            return new PushConstants { A = (uint)count, B = (uint)frequencies, C = normalize ? 1u : 0u, D = push.B, E = push.C };
        return new PushConstants { A = (uint)count, B = (uint)frequencies, C = normalize ? 1u : 0u, D = push.B };
    }

    static void HostBurg(VulkanBuffer<float> centered, VulkanBuffer<float> coeff, VulkanBuffer<float> sigma, int order)
    {
        var samples = new float[centered.Length];
        centered.Download(samples);
        var forward = (float[])samples.Clone();
        var backward = (float[])samples.Clone();
        var coefficients = new float[order + 1];
        coefficients[0] = 1f;
        float power = 0f;
        for (int i = 0; i < samples.Length; i++)
            power += samples[i] * samples[i];
        power /= samples.Length;
        for (int stage = 1; stage <= order; stage++)
        {
            int count = samples.Length - stage;
            float num = 0f, den = 0f, denb = 0f;
            for (int j = 0; j < count; j++)
            {
                float f = forward[stage + j];
                float b = backward[stage + j - 1];
                num += f * b;
                den += f * f;
                denb += b * b;
            }

            den += denb;
            float reflection = den == 0f ? 0f : -2f * num / den;
            if (reflection > 0.999f)
                reflection = 0.999f;
            if (reflection < -0.999f)
                reflection = -0.999f;
            var updated = new float[order + 1];
            updated[0] = 1f;
            for (int j = 1; j < stage; j++)
                updated[j] = coefficients[j] + reflection * coefficients[stage - j];
            updated[stage] = reflection;
            for (int t = samples.Length - 1; t >= stage; t--)
            {
                float nextForward = forward[t] + reflection * backward[t - 1];
                float nextBackward = backward[t - 1] + reflection * forward[t];
                forward[t] = nextForward;
                backward[t] = nextBackward;
            }

            power *= 1f - reflection * reflection;
            Array.Copy(updated, coefficients, stage + 1);
        }

        coeff.Upload(coefficients);
        sigma.Upload(new[] { power > 0f ? power : 0f });
    }

    static void HostCovariance(VulkanBuffer<float> centered, VulkanBuffer<float> coeff, VulkanBuffer<float> sigma, int order)
    {
        var samples = new float[centered.Length];
        centered.Download(samples);
        int n = samples.Length;
        int count = n - order;
        var matrix = new float[order * order];
        var rhs = new float[order];
        for (int row = 1; row <= order; row++)
        {
            for (int col = 1; col <= order; col++)
            {
                float sum = 0f;
                int startA = order - row;
                int startB = order - col;
                for (int j = 0; j < count; j++)
                    sum += samples[startA + j] * samples[startB + j];
                matrix[(row - 1) * order + (col - 1)] = sum;
            }

            float rhsSum = 0f;
            int start = order - row;
            for (int j = 0; j < count; j++)
                rhsSum += samples[start + j] * samples[order + j];
            rhs[row - 1] = -rhsSum;
        }

        float tiny = BitConverter.UInt32BitsToSingle(0x00000040);
        var coefficients = new float[order + 1];
        coefficients[0] = 1f;
        for (int k = 0; k < order; k++)
        {
            int pivot = k;
            float max = MathF.Abs(matrix[k * order + k]);
            for (int i = k + 1; i < order; i++)
            {
                float value = MathF.Abs(matrix[i * order + k]);
                if (value > max)
                {
                    max = value;
                    pivot = i;
                }
            }

            if (max < tiny)
                throw new InvalidOperationException("The linear system is singular.");
            if (pivot != k)
            {
                for (int j = k; j < order; j++)
                    (matrix[k * order + j], matrix[pivot * order + j]) = (matrix[pivot * order + j], matrix[k * order + j]);
                (rhs[k], rhs[pivot]) = (rhs[pivot], rhs[k]);
            }

            float diagonal = matrix[k * order + k];
            for (int i = k + 1; i < order; i++)
            {
                float factor = matrix[i * order + k] / diagonal;
                matrix[i * order + k] = 0f;
                for (int j = k + 1; j < order; j++)
                    matrix[i * order + j] -= factor * matrix[k * order + j];
                rhs[i] -= factor * rhs[k];
            }
        }

        for (int i = order - 1; i >= 0; i--)
        {
            float sum = rhs[i];
            for (int j = i + 1; j < order; j++)
                sum -= matrix[i * order + j] * coefficients[j + 1];
            coefficients[i + 1] = sum / matrix[i * order + i];
        }

        float sse = 0f;
        for (int t = order; t < n; t++)
        {
            float error = samples[t];
            for (int lag = 1; lag <= order; lag++)
                error += coefficients[lag] * samples[t - lag];
            sse += error * error;
        }

        coeff.Upload(coefficients);
        sigma.Upload(new[] { count > 0 ? sse / count : 0f });
    }

    static void UploadGoertzel<T>(VulkanBuffer<T> cosine, VulkanBuffer<T> sine, int bins, int fftSize) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var c = new double[bins];
            var s = new double[bins];
            for (int bin = 0; bin < bins; bin++)
            {
                double angle = 2.0 * Math.PI * bin / fftSize;
                c[bin] = Math.Cos(angle);
                s[bin] = Math.Sin(angle);
            }

            ((VulkanBuffer<double>)(object)cosine).Upload(c);
            ((VulkanBuffer<double>)(object)sine).Upload(s);
            return;
        }

        var cosineHost = new float[bins];
        var sineHost = new float[bins];
        for (int bin = 0; bin < bins; bin++)
        {
            float angle = 2f * ConstantsFp32.Pi * bin / fftSize;
            cosineHost[bin] = MathF.Cos(angle);
            sineHost[bin] = MathF.Sin(angle);
        }

        ((VulkanBuffer<float>)(object)cosine).Upload(cosineHost);
        ((VulkanBuffer<float>)(object)sine).Upload(sineHost);
    }

    static void UploadTrig<T>(VulkanBuffer<T> cosine, VulkanBuffer<T> sine, int bins, int fftSize, int terms) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var c = new double[bins * terms];
            var s = new double[bins * terms];
            for (int bin = 0; bin < bins; bin++)
            {
                double omega = 2.0 * Math.PI * bin / fftSize;
                for (int lag = 0; lag < terms; lag++)
                {
                    double angle = omega * lag;
                    c[bin * terms + lag] = Math.Cos(angle);
                    s[bin * terms + lag] = Math.Sin(angle);
                }
            }

            ((VulkanBuffer<double>)(object)cosine).Upload(c);
            ((VulkanBuffer<double>)(object)sine).Upload(s);
            return;
        }

        var cosineHost = new float[bins * terms];
        var sineHost = new float[bins * terms];
        for (int bin = 0; bin < bins; bin++)
        {
            float omega = 2f * MathF.PI * bin / fftSize;
            for (int lag = 0; lag < terms; lag++)
            {
                float angle = omega * lag;
                cosineHost[bin * terms + lag] = MathF.Cos(angle);
                sineHost[bin * terms + lag] = MathF.Sin(angle);
            }
        }

        ((VulkanBuffer<float>)(object)cosine).Upload(cosineHost);
        ((VulkanBuffer<float>)(object)sine).Upload(sineHost);
    }

    static void Once<T>(string shader, PushConstants push, params VulkanBuffer<T>[] buffers) where T : unmanaged
    {
        var handles = new GpuBuffer[buffers.Length];
        for (int i = 0; i < buffers.Length; i++)
            handles[i] = buffers[i].Handle;
        Session.Dispatch(Session.Named(handles[0].Width, shader), 1, push, handles);
    }
}

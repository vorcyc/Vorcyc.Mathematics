using Vorcyc.Mathematics.Extensions.Cuda.Internal;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.Extensions.Cuda;

public static partial class CudaSpectral
{
    /// <summary>
    /// Thomson multitaper spectrum. Output length is the resolved FFT size divided by two, plus one.
    /// </summary>
    public static void Pmtm<T>(
        CudaBuffer<T> signal,
        CudaBuffer<T> spectrum,
        double timeBandwidth = 4.0,
        int taperCount = 0,
        int windowSize = 0,
        int hopSize = 0,
        int fftSize = 0,
        int samplingRate = 0) where T : unmanaged
    {
        ElementKind.Check<T>();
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

        int resolved = ResolveSpectrumFft(windowSize, fftSize);
        int tapers = taperCount > 0 ? taperCount : Math.Max(1, 2 * (int)Math.Floor(timeBandwidth) - 1);
        tapers = Math.Min(tapers, windowSize - 1);
        int bins = resolved / 2 + 1;
        if (spectrum.Length < bins)
            throw new ArgumentException("Need " + bins.ToString() + " spectrum bins.", nameof(spectrum));
        if (ReferenceEquals(signal, spectrum))
            throw new ArgumentException("SignalFp32 and spectrum must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var output = new CudaBuffer<float>(bins);
            Pmtm(wide, output, timeBandwidth, taperCount, windowSize, hopSize, fftSize, samplingRate);
            Narrow.Store(output, spectrum, bins);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        int frames = (signal.Length - windowSize) / hopSize + 1;
        using var taperBuffer = new CudaBuffer<T>(checked(tapers * windowSize));
        using var lambdaBuffer = new CudaBuffer<T>(tapers);
        if (typeof(T) == typeof(double))
        {
            var (windows, lambdas) = DpssDouble(windowSize, timeBandwidth, tapers);
            ((CudaBuffer<double>)(object)taperBuffer).Upload(windows);
            ((CudaBuffer<double>)(object)lambdaBuffer).Upload(lambdas);
        }
        else
        {
            var (windows, lambdas) = DpssFloat(windowSize, timeBandwidth, tapers);
            ((CudaBuffer<float>)(object)taperBuffer).Upload(windows);
            ((CudaBuffer<float>)(object)lambdaBuffer).Upload(lambdas);
        }

        using var framed = new CudaBuffer<T>(resolved);
        using var real = new CudaBuffer<T>(bins);
        using var imag = new CudaBuffer<T>(bins);
        using var power = new CudaBuffer<T>(bins);
        using var tapered = new CudaBuffer<T>(checked(tapers * bins));
        using var combined = new CudaBuffer<T>(bins);
        using var variance = new CudaBuffer<T>(1);
        using var window = new CudaBuffer<T>(windowSize);
        spectrum.Clear();
        for (int frame = 0; frame < frames; frame++)
        {
            DspLaunch.FrameVariance(width, signal.DevicePointer, variance.DevicePointer, windowSize, hopSize, frame);
            for (int taper = 0; taper < tapers; taper++)
            {
                CopyElements<T>(window.DevicePointer, DspLaunch.At(taperBuffer.DevicePointer, taper * windowSize, width), windowSize);
                DspLaunch.FrameWindow(width, signal.DevicePointer, window.DevicePointer, framed.DevicePointer, windowSize, resolved, hopSize, frame, signal.Length, 1);
                FftEngine.RealForward(width, framed.DevicePointer, real.DevicePointer, imag.DevicePointer, resolved, 1);
                Kernels.Power<T>(real.DevicePointer, imag.DevicePointer, power.DevicePointer, bins);
                DspLaunch.ScalePower(width, power.DevicePointer, bins, resolved);
                CopyElements<T>(DspLaunch.At(tapered.DevicePointer, taper * bins, width), power.DevicePointer, bins);
            }

            DspLaunch.MultitaperCombine(width, tapered.DevicePointer, lambdaBuffer.DevicePointer, variance.DevicePointer, combined.DevicePointer, tapers, bins);
            DspLaunch.AddInto(width, spectrum.DevicePointer, combined.DevicePointer, bins);
        }

        DspLaunch.FinishSpectrum(width, spectrum.DevicePointer, bins, frames, samplingRate);
    }

    /// <summary>Yule-Walker autoregressive spectrum.</summary>
    public static void Pyulear<T>(CudaBuffer<T> signal, CudaBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive<T>(signal, spectrum, order, fftSize, samplingRate, 0);

    /// <summary>Burg autoregressive spectrum.</summary>
    public static void Pburg<T>(CudaBuffer<T> signal, CudaBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive<T>(signal, spectrum, order, fftSize, samplingRate, 1);

    /// <summary>Covariance-method autoregressive spectrum.</summary>
    public static void Pcov<T>(CudaBuffer<T> signal, CudaBuffer<T> spectrum, int order, int fftSize = 256, int samplingRate = 0) where T : unmanaged
        => Autoregressive<T>(signal, spectrum, order, fftSize, samplingRate, 2);

    /// <summary>Lomb-Scargle periodogram. Times and samples must have the same length.</summary>
    public static void LombScargle<T>(
        CudaBuffer<T> times,
        CudaBuffer<T> samples,
        CudaBuffer<T> frequencies,
        CudaBuffer<T> periodogram,
        bool subtractMean = false,
        bool normalize = false) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(times);
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentNullException.ThrowIfNull(frequencies);
        ArgumentNullException.ThrowIfNull(periodogram);
        if (times.Length != samples.Length)
            throw new ArgumentException("Times and samples must have the same length.", nameof(samples));
        if (periodogram.Length < frequencies.Length)
            throw new ArgumentException("Need " + frequencies.Length.ToString() + " periodogram values.", nameof(periodogram));

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wideTimes = Narrow.Load(times);
            using var wideSamples = Narrow.Load(samples);
            using var wideFreq = Narrow.Load(frequencies);
            using var wideOut = new CudaBuffer<float>(frequencies.Length);
            LombScargle(wideTimes, wideSamples, wideFreq, wideOut, subtractMean, normalize);
            Narrow.Store(wideOut, periodogram, frequencies.Length);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        using var values = new CudaBuffer<T>(samples.Length);
        if (subtractMean)
            DspLaunch.Demean(width, samples.DevicePointer, values.DevicePointer, samples.Length);
        else
            CopyElements<T>(values.DevicePointer, samples.DevicePointer, samples.Length);

        double energy = 0;
        if (normalize)
        {
            using var squares = new CudaBuffer<T>(1);
            DspLaunch.SumSquares(width, values.DevicePointer, squares.DevicePointer, values.Length);
            energy = ReadScalar<T>(squares);
        }

        DspLaunch.LombScargle(width, times.DevicePointer, values.DevicePointer, frequencies.DevicePointer, periodogram.DevicePointer, samples.Length, frequencies.Length, normalize, energy);
    }

    static void Autoregressive<T>(CudaBuffer<T> signal, CudaBuffer<T> spectrum, int order, int fftSize, int samplingRate, int method) where T : unmanaged
    {
        ElementKind.Check<T>();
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

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(signal);
            using var output = new CudaBuffer<float>(bins);
            Autoregressive(wide, output, order, fftSize, samplingRate, method);
            Narrow.Store(output, spectrum, bins);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        using var centered = new CudaBuffer<T>(signal.Length);
        using var coeff = new CudaBuffer<T>(order + 1);
        using var sigma = new CudaBuffer<T>(1);
        using var scratch = new CudaBuffer<T>(order + 1);
        DspLaunch.Demean(width, signal.DevicePointer, centered.DevicePointer, signal.Length);
        if (method == 0)
        {
            using var correlation = new CudaBuffer<T>(order + 1);
            DspLaunch.LagCorrelation(width, centered.DevicePointer, correlation.DevicePointer, signal.Length, order);
            DspLaunch.YuleLevinson(width, correlation.DevicePointer, coeff.DevicePointer, scratch.DevicePointer, sigma.DevicePointer, order);
        }
        else if (method == 1)
        {
            using var forward = new CudaBuffer<T>(signal.Length);
            using var backward = new CudaBuffer<T>(signal.Length);
            DspLaunch.Burg(width, centered.DevicePointer, forward.DevicePointer, backward.DevicePointer, coeff.DevicePointer, scratch.DevicePointer, sigma.DevicePointer, signal.Length, order);
        }
        else
        {
            using var matrix = new CudaBuffer<T>(checked(order * order));
            using var rhs = new CudaBuffer<T>(order);
            using var status = new CudaBuffer<T>(1);
            DspLaunch.CovarianceSolve(width, centered.DevicePointer, matrix.DevicePointer, rhs.DevicePointer, coeff.DevicePointer, status.DevicePointer, sigma.DevicePointer, signal.Length, order);
            if (ReadScalar<T>(status) != 0)
                throw new InvalidOperationException("The linear system is singular.");
        }

        DspLaunch.ArSpectrum(width, coeff.DevicePointer, sigma.DevicePointer, spectrum.DevicePointer, order + 1, fftSize, bins, samplingRate);
    }

    static double ReadScalar<T>(CudaBuffer<T> buffer) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
        {
            var value = new double[1];
            ((CudaBuffer<double>)(object)buffer).Download(value);
            return value[0];
        }

        var single = new float[1];
        ((CudaBuffer<float>)(object)buffer).Download(single);
        return single[0];
    }

    internal static int ResolveSpectrumFft(int windowSize, int fftSize)
        => FftSize.RoundUp(fftSize, windowSize);

    static (float[] Windows, float[] Lambdas) DpssFloat(int length, double timeBandwidth, int tapers)
    {
        float bandwidth = (float)timeBandwidth / length;
        var kernel = new float[length];
        kernel[0] = 2f * bandwidth;
        for (int lag = 1; lag < length; lag++)
            kernel[lag] = MathF.Sin(2f * MathF.PI * bandwidth * lag) / (MathF.PI * lag);

        var basis = new float[length, tapers];
        float scale = MathF.Sqrt(2f / (length + 1f));
        for (int taper = 0; taper < tapers; taper++)
        {
            for (int n = 0; n < length; n++)
                basis[n, taper] = scale * MathF.Sin(MathF.PI * (taper + 1) * (n + 1) / (length + 1f));
        }

        Orthonormalize(basis);
        var image = new float[length, tapers];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            for (int taper = 0; taper < tapers; taper++)
            {
                float[] column = Column(basis, taper);
                float[] product = Prolate(kernel, column);
                for (int n = 0; n < length; n++)
                    image[n, taper] = product[n];
            }

            var gram = new float[tapers, tapers];
            for (int i = 0; i < tapers; i++)
            {
                for (int j = 0; j < tapers; j++)
                {
                    float sum = 0f;
                    for (int n = 0; n < length; n++)
                        sum += basis[n, i] * image[n, j];
                    gram[i, j] = sum;
                }
            }

            var rotation = new float[tapers, tapers];
            Jacobi(gram, rotation);
            float[,] rotated = Multiply(image, rotation);
            for (int n = 0; n < length; n++)
                for (int taper = 0; taper < tapers; taper++)
                    basis[n, taper] = rotated[n, taper];
            Orthonormalize(basis);
        }

        var lambdas = new float[tapers];
        var windows = new float[tapers * length];
        for (int taper = 0; taper < tapers; taper++)
        {
            float[] column = Column(basis, taper);
            float sum = 0f;
            for (int n = 0; n < length; n++)
                sum += column[n];
            if (sum < 0f)
            {
                for (int n = 0; n < length; n++)
                    column[n] = -column[n];
            }

            float[] concentrated = Prolate(kernel, column);
            float lambda = 0f;
            for (int n = 0; n < length; n++)
                lambda += column[n] * concentrated[n];
            if (lambda < 0f)
                lambda = 0f;
            if (lambda > 1f)
                lambda = 1f;
            lambdas[taper] = lambda;
            column.CopyTo(windows.AsSpan(taper * length));
        }

        return (windows, lambdas);
    }

    static (double[] Windows, double[] Lambdas) DpssDouble(int length, double timeBandwidth, int tapers)
    {
        double bandwidth = timeBandwidth / length;
        var kernel = new double[length];
        kernel[0] = 2.0 * bandwidth;
        for (int lag = 1; lag < length; lag++)
            kernel[lag] = Math.Sin(2.0 * Math.PI * bandwidth * lag) / (Math.PI * lag);

        var basis = new double[length, tapers];
        double scale = Math.Sqrt(2.0 / (length + 1.0));
        for (int taper = 0; taper < tapers; taper++)
        {
            for (int n = 0; n < length; n++)
                basis[n, taper] = scale * Math.Sin(Math.PI * (taper + 1) * (n + 1) / (length + 1.0));
        }

        Orthonormalize(basis);
        var image = new double[length, tapers];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            for (int taper = 0; taper < tapers; taper++)
            {
                double[] column = Column(basis, taper);
                double[] product = Prolate(kernel, column);
                for (int n = 0; n < length; n++)
                    image[n, taper] = product[n];
            }

            var gram = new double[tapers, tapers];
            for (int i = 0; i < tapers; i++)
            {
                for (int j = 0; j < tapers; j++)
                {
                    double sum = 0.0;
                    for (int n = 0; n < length; n++)
                        sum += basis[n, i] * image[n, j];
                    gram[i, j] = sum;
                }
            }

            var rotation = new double[tapers, tapers];
            Jacobi(gram, rotation);
            double[,] rotated = Multiply(image, rotation);
            for (int n = 0; n < length; n++)
                for (int taper = 0; taper < tapers; taper++)
                    basis[n, taper] = rotated[n, taper];
            Orthonormalize(basis);
        }

        var lambdas = new double[tapers];
        var windows = new double[tapers * length];
        for (int taper = 0; taper < tapers; taper++)
        {
            double[] column = Column(basis, taper);
            double sum = 0.0;
            for (int n = 0; n < length; n++)
                sum += column[n];
            if (sum < 0.0)
            {
                for (int n = 0; n < length; n++)
                    column[n] = -column[n];
            }

            double[] concentrated = Prolate(kernel, column);
            double lambda = 0.0;
            for (int n = 0; n < length; n++)
                lambda += column[n] * concentrated[n];
            if (lambda < 0.0)
                lambda = 0.0;
            if (lambda > 1.0)
                lambda = 1.0;
            lambdas[taper] = lambda;
            column.CopyTo(windows.AsSpan(taper * length));
        }

        return (windows, lambdas);
    }

    static float[] Prolate(float[] kernel, float[] vector)
    {
        int n = vector.Length;
        var result = new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = kernel[0] * vector[i];
            for (int j = 0; j < n; j++)
            {
                if (i != j)
                    sum += kernel[Math.Abs(i - j)] * vector[j];
            }

            result[i] = sum;
        }

        return result;
    }

    static double[] Prolate(double[] kernel, double[] vector)
    {
        int n = vector.Length;
        var result = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = kernel[0] * vector[i];
            for (int j = 0; j < n; j++)
            {
                if (i != j)
                    sum += kernel[Math.Abs(i - j)] * vector[j];
            }

            result[i] = sum;
        }

        return result;
    }

    static float[] Column(float[,] matrix, int column)
    {
        int rows = matrix.GetLength(0);
        var values = new float[rows];
        for (int row = 0; row < rows; row++)
            values[row] = matrix[row, column];
        return values;
    }

    static double[] Column(double[,] matrix, int column)
    {
        int rows = matrix.GetLength(0);
        var values = new double[rows];
        for (int row = 0; row < rows; row++)
            values[row] = matrix[row, column];
        return values;
    }

    static void Orthonormalize(float[,] matrix)
    {
        int rows = matrix.GetLength(0);
        int cols = matrix.GetLength(1);
        float floor = float.Epsilon * 64f;
        for (int col = 0; col < cols; col++)
        {
            for (int previous = 0; previous < col; previous++)
            {
                float dot = 0f;
                for (int row = 0; row < rows; row++)
                    dot += matrix[row, col] * matrix[row, previous];
                for (int row = 0; row < rows; row++)
                    matrix[row, col] -= dot * matrix[row, previous];
            }

            float norm = 0f;
            for (int row = 0; row < rows; row++)
                norm += matrix[row, col] * matrix[row, col];
            norm = MathF.Sqrt(norm);
            if (norm < floor)
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] = 0f;
                matrix[col % rows, col] = 1f;
            }
            else
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] /= norm;
            }
        }
    }

    static void Orthonormalize(double[,] matrix)
    {
        int rows = matrix.GetLength(0);
        int cols = matrix.GetLength(1);
        double floor = double.Epsilon * 64.0;
        for (int col = 0; col < cols; col++)
        {
            for (int previous = 0; previous < col; previous++)
            {
                double dot = 0.0;
                for (int row = 0; row < rows; row++)
                    dot += matrix[row, col] * matrix[row, previous];
                for (int row = 0; row < rows; row++)
                    matrix[row, col] -= dot * matrix[row, previous];
            }

            double norm = 0.0;
            for (int row = 0; row < rows; row++)
                norm += matrix[row, col] * matrix[row, col];
            norm = Math.Sqrt(norm);
            if (norm < floor)
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] = 0.0;
                matrix[col % rows, col] = 1.0;
            }
            else
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] /= norm;
            }
        }
    }

    static void Jacobi(float[,] symmetric, float[,] eigenvectors)
    {
        int n = symmetric.GetLength(0);
        var a = (float[,])symmetric.Clone();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                eigenvectors[i, j] = i == j ? 1f : 0f;

        float tiny = float.Epsilon * 64f;
        float offFloor = tiny * tiny;
        for (int sweep = 0; sweep < 60; sweep++)
        {
            float off = 0f;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                    off += a[p, q] * a[p, q];
            if (off < offFloor)
                break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    float apq = a[p, q];
                    if (MathF.Abs(apq) <= tiny * (MathF.Abs(a[p, p]) + MathF.Abs(a[q, q]) + 1f))
                        continue;

                    float tau = (a[q, q] - a[p, p]) / (2f * apq);
                    float t = tau == 0f
                        ? 1f
                        : MathF.CopySign(1f, tau) / (MathF.Abs(tau) + MathF.Sqrt(1f + tau * tau));
                    float c = 1f / MathF.Sqrt(1f + t * t);
                    float s = t * c;
                    float app = a[p, p];
                    float aqq = a[q, q];
                    a[p, p] = app - t * apq;
                    a[q, q] = aqq + t * apq;
                    a[p, q] = 0f;
                    a[q, p] = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == p || k == q)
                            continue;
                        float aik = a[k, p];
                        float akq = a[k, q];
                        float newKp = c * aik - s * akq;
                        float newKq = s * aik + c * akq;
                        a[k, p] = newKp;
                        a[p, k] = newKp;
                        a[k, q] = newKq;
                        a[q, k] = newKq;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        float vip = eigenvectors[k, p];
                        float viq = eigenvectors[k, q];
                        eigenvectors[k, p] = c * vip - s * viq;
                        eigenvectors[k, q] = s * vip + c * viq;
                    }
                }
            }
        }

        var eigenvalues = new float[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[i, i];
            order[i] = i;
        }

        Array.Sort(eigenvalues, order, Comparer<float>.Create((x, y) => y.CompareTo(x)));
        var sorted = new float[n, n];
        for (int col = 0; col < n; col++)
        {
            int source = order[col];
            for (int row = 0; row < n; row++)
                sorted[row, col] = eigenvectors[row, source];
        }

        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                eigenvectors[row, col] = sorted[row, col];
    }

    static void Jacobi(double[,] symmetric, double[,] eigenvectors)
    {
        int n = symmetric.GetLength(0);
        var a = (double[,])symmetric.Clone();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                eigenvectors[i, j] = i == j ? 1.0 : 0.0;

        double tiny = double.Epsilon * 64.0;
        double offFloor = tiny * tiny;
        for (int sweep = 0; sweep < 60; sweep++)
        {
            double off = 0.0;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                    off += a[p, q] * a[p, q];
            if (off < offFloor)
                break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    double apq = a[p, q];
                    if (Math.Abs(apq) <= tiny * (Math.Abs(a[p, p]) + Math.Abs(a[q, q]) + 1.0))
                        continue;

                    double tau = (a[q, q] - a[p, p]) / (2.0 * apq);
                    double t = tau == 0.0
                        ? 1.0
                        : Math.CopySign(1.0, tau) / (Math.Abs(tau) + Math.Sqrt(1.0 + tau * tau));
                    double c = 1.0 / Math.Sqrt(1.0 + t * t);
                    double s = t * c;
                    double app = a[p, p];
                    double aqq = a[q, q];
                    a[p, p] = app - t * apq;
                    a[q, q] = aqq + t * apq;
                    a[p, q] = 0.0;
                    a[q, p] = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == p || k == q)
                            continue;
                        double aik = a[k, p];
                        double akq = a[k, q];
                        double newKp = c * aik - s * akq;
                        double newKq = s * aik + c * akq;
                        a[k, p] = newKp;
                        a[p, k] = newKp;
                        a[k, q] = newKq;
                        a[q, k] = newKq;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        double vip = eigenvectors[k, p];
                        double viq = eigenvectors[k, q];
                        eigenvectors[k, p] = c * vip - s * viq;
                        eigenvectors[k, q] = s * vip + c * viq;
                    }
                }
            }
        }

        var eigenvalues = new double[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[i, i];
            order[i] = i;
        }

        Array.Sort(eigenvalues, order, Comparer<double>.Create((x, y) => y.CompareTo(x)));
        var sorted = new double[n, n];
        for (int col = 0; col < n; col++)
        {
            int source = order[col];
            for (int row = 0; row < n; row++)
                sorted[row, col] = eigenvectors[row, source];
        }

        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                eigenvectors[row, col] = sorted[row, col];
    }

    static float[,] Multiply(float[,] left, float[,] right)
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new float[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                float sum = 0f;
                for (int k = 0; k < inner; k++)
                    sum += left[i, k] * right[k, j];
                result[i, j] = sum;
            }
        }

        return result;
    }

    static double[,] Multiply(double[,] left, double[,] right)
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new double[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                double sum = 0.0;
                for (int k = 0; k < inner; k++)
                    sum += left[i, k] * right[k, j];
                result[i, j] = sum;
            }
        }

        return result;
    }

    /// <summary>
    /// Complex cepstrum with a natural logarithm. Returns the circular delay.
    /// </summary>
    public static float ComplexCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        int n = RequireCepstrum<T>(input, cepstrum);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var output = new CudaBuffer<float>(cepstrum.Length);
            float delay = ComplexCepstrum(wide, output, normalize);
            Narrow.Store(output, cepstrum, cepstrum.Length);
            return delay;
        }

        int width = ElementKind.ComputeWidth<T>();
        using var real = new CudaBuffer<T>(n);
        using var imag = new CudaBuffer<T>(n);
        using var scratch = new CudaBuffer<T>(n);
        using var delayBuffer = new CudaBuffer<T>(1);
        CopyElements<T>(real.DevicePointer, input.DevicePointer, n);
        imag.Clear();
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: false);
        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        DspLaunch.PhaseUnwrap(width, real.DevicePointer, imag.DevicePointer, scratch.DevicePointer, delayBuffer.DevicePointer, n, epsilon);
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: true);
        if (!normalize)
            DspLaunch.ScaleNorm(width, real.DevicePointer, n, n);
        CopyElements<T>(cepstrum.DevicePointer, real.DevicePointer, cepstrum.Length);
        return (float)ReadScalar<T>(delayBuffer);
    }

    /// <summary>Inverse complex cepstrum. Writes at most the FFT length.</summary>
    public static void InverseComplexCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> output, bool normalize = true, float delay = 0) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (input.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(input), "Length must be at least 1.");
        int n = PowerOfTwo.Next(Math.Max(input.Length, Math.Max(output.Length, 2)));
        if (n < 2)
            n = 2;
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var restored = new CudaBuffer<float>(Math.Max(output.Length, 1));
            InverseComplexCepstrum(wide, restored, normalize, delay);
            Narrow.Store(restored, output, Math.Min(output.Length, n));
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        using var real = new CudaBuffer<T>(n);
        using var imag = new CudaBuffer<T>(n);
        real.Clear();
        imag.Clear();
        CopyElements<T>(real.DevicePointer, input.DevicePointer, Math.Min(input.Length, n));
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: false);
        DspLaunch.ComplexExp(width, real.DevicePointer, imag.DevicePointer, n, delay);
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: true);
        if (!normalize)
            DspLaunch.ScaleNorm(width, real.DevicePointer, n, n);
        CopyElements<T>(output.DevicePointer, real.DevicePointer, Math.Min(output.Length, n));
    }

    /// <summary>Power cepstrum, four times the squared real cepstrum.</summary>
    public static void PowerCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        int n = RequireCepstrum<T>(input, cepstrum);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var output = new CudaBuffer<float>(cepstrum.Length);
            PowerCepstrum(wide, output, normalize);
            Narrow.Store(output, cepstrum, cepstrum.Length);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        using var real = new CudaBuffer<T>(n);
        using var imag = new CudaBuffer<T>(n);
        using var magnitude = new CudaBuffer<T>(n);
        CopyElements<T>(real.DevicePointer, input.DevicePointer, n);
        imag.Clear();
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: false);
        Kernels.Magnitude<T>(real.DevicePointer, imag.DevicePointer, magnitude.DevicePointer, n);
        double epsilon = typeof(T) == typeof(double) ? double.Epsilon : float.Epsilon;
        DspLaunch.AddEpsilon(width, magnitude.DevicePointer, n, epsilon);
        DspLaunch.Nonlinearity(width, magnitude.DevicePointer, n, 1, epsilon, epsilon);
        CopyElements<T>(real.DevicePointer, magnitude.DevicePointer, n);
        imag.Clear();
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, 1, inverse: true);
        if (!normalize)
            DspLaunch.ScaleNorm(width, real.DevicePointer, n, n);
        CopyElements<T>(cepstrum.DevicePointer, real.DevicePointer, cepstrum.Length);
        DspLaunch.SquareScale(width, cepstrum.DevicePointer, cepstrum.Length);
    }

    /// <summary>Phase cepstrum of the complex cepstrum.</summary>
    public static void PhaseCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> cepstrum, bool normalize = true) where T : unmanaged
    {
        RequireCepstrum<T>(input, cepstrum);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var output = new CudaBuffer<float>(cepstrum.Length);
            PhaseCepstrum(wide, output, normalize);
            Narrow.Store(output, cepstrum, cepstrum.Length);
            return;
        }

        ComplexCepstrum(input, cepstrum, normalize);
        using var copy = new CudaBuffer<T>(cepstrum.Length);
        CopyElements<T>(copy.DevicePointer, cepstrum.DevicePointer, cepstrum.Length);
        DspLaunch.PhaseDiff(ElementKind.ComputeWidth<T>(), copy.DevicePointer, cepstrum.DevicePointer, cepstrum.Length);
    }

    /// <summary>Hartley transform. A length that is a multiple of <paramref name="n"/> is processed by rows.</summary>
    public static void Hartley<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => RunHartley<T>(input, output, n, normalize: false);

    /// <summary>Inverse Hartley transform. The inverse equals the forward transform.</summary>
    public static void HartleyInverse<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => RunHartley<T>(input, output, n, normalize: false);

    /// <summary>Normalized Hartley transform. Identical to the forward transform.</summary>
    public static void HartleyNorm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => RunHartley<T>(input, output, n, normalize: false);

    /// <summary>Normalized inverse Hartley transform.</summary>
    public static void HartleyInverseNorm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => RunHartley<T>(input, output, n, normalize: true);

    /// <summary>
    /// GoertzelFp32 bins. Output index <c>k</c> is bin <c>k</c>.
    /// A short input is zero-padded. A long input uses its leading samples.
    /// </summary>
    public static void Goertzel<T>(CudaBuffer<T> input, CudaBuffer<T> real, CudaBuffer<T> imag, int fftSize) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (fftSize < 1)
            throw new ArgumentOutOfRangeException(nameof(fftSize));
        if (real.Length != imag.Length)
            throw new ArgumentException("Real and imaginary outputs must have the same length.", nameof(imag));
        if (ReferenceEquals(real, imag))
            throw new ArgumentException("Real and imaginary outputs must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var wideReal = new CudaBuffer<float>(real.Length);
            using var wideImag = new CudaBuffer<float>(imag.Length);
            Goertzel(wide, wideReal, wideImag, fftSize);
            Narrow.Store(wideReal, real, real.Length);
            Narrow.Store(wideImag, imag, imag.Length);
            return;
        }

        DspLaunch.Goertzel(ElementKind.ComputeWidth<T>(), input.DevicePointer, real.DevicePointer, imag.DevicePointer, input.Length, fftSize, real.Length);
    }

    static void RunHartley<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        PowerOfTwo.Require(n, nameof(n));
        if (input.Length % n != 0)
            throw new ArgumentException("Length must be a whole number of rows.", nameof(input));
        if (output.Length < input.Length)
            throw new ArgumentException("Need " + input.Length.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wide = Narrow.Load(input);
            using var restored = new CudaBuffer<float>(input.Length);
            RunHartley(wide, restored, n, normalize);
            Narrow.Store(restored, output, input.Length);
            return;
        }

        int width = ElementKind.ComputeWidth<T>();
        int rows = input.Length / n;
        using var real = new CudaBuffer<T>(input.Length);
        using var imag = new CudaBuffer<T>(input.Length);
        CopyElements<T>(real.DevicePointer, input.DevicePointer, input.Length);
        imag.Clear();
        FftEngine.Complex(width, real.DevicePointer, imag.DevicePointer, n, rows, inverse: false);
        DspLaunch.HartleyDiff(width, real.DevicePointer, imag.DevicePointer, output.DevicePointer, input.Length);
        if (normalize)
            DspLaunch.ScaleNorm(width, output.DevicePointer, input.Length, 1.0 / n);
    }

    static int RequireCepstrum<T>(CudaBuffer<T> input, CudaBuffer<T> cepstrum) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(cepstrum);
        int n = input.Length;
        PowerOfTwo.Require(n, nameof(n));
        if (n < 2)
            throw new ArgumentOutOfRangeException(nameof(input), "Length must be at least 2.");
        if (cepstrum.Length < 1 || cepstrum.Length > n)
            throw new ArgumentException("Cepstrum length must be between 1 and the FFT size.", nameof(cepstrum));
        if (ReferenceEquals(input, cepstrum))
            throw new ArgumentException("Input and cepstrum must be distinct.");
        return n;
    }
}

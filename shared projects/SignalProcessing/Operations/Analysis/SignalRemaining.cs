using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

public static partial class SignalGap
{
    /// <summary>
    /// Computes the chirp Z transform on a spiral contour.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples. The type must be float or double.</typeparam>
    /// <param name="real">Real samples.</param>
    /// <param name="imag">Imaginary samples. Null treats the input as real.</param>
    /// <param name="length">Number of output points. The value must be positive.</param>
    /// <param name="start">Starting angle in radians.</param>
    /// <param name="step">Angular step in radians.</param>
    /// <param name="context">Execution policy for the inner transform and independent chirp multiplies. Null uses the ambient context.</param>
    /// <returns>Real and imaginary parts of the transform.</returns>
    public static (T[] Real, T[] Imag) ChirpZ<T>(T[] real, T[]? imag, int length, T start, T step, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        int n = real.Length;
        var outputReal = new T[length];
        var outputImag = new T[length];
        ComputingContextExecution.ForEach(context, 0, length, k =>
        {
            T sumReal = T.Zero, sumImag = T.Zero;
            for (int t = 0; t < n; t++)
            {
                T angle = -(start + step * T.CreateTruncating(k)) * T.CreateTruncating(t);
                T c = T.Cos(angle), s = T.Sin(angle);
                T xr = real[t];
                T xi = imag is null ? T.Zero : imag[t];
                sumReal += xr * c - xi * s;
                sumImag += xr * s + xi * c;
            }

            outputReal[k] = sumReal;
            outputImag[k] = sumImag;
        }, workPerItem: n);

        if (length == n && start == T.Zero && T.Abs(step + T.CreateTruncating(2) * T.Pi / T.CreateTruncating(n)) <= T.CreateTruncating(1e-12))
        {
            var copyReal = (T[])real.Clone();
            var copyImag = imag is null ? new T[n] : (T[])imag.Clone();
            ArbitraryFft<T>.Direct(copyReal, copyImag, context);
            return (copyReal, copyImag);
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Inverts a chirp Z transform that was taken on the unit circle with the DFT step.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples. The type must be float or double.</typeparam>
    /// <param name="real">Real parts of the transform.</param>
    /// <param name="imag">Imaginary parts of the transform.</param>
    /// <param name="context">Execution policy for the inverse transform. Null uses the ambient context.</param>
    /// <returns>Real and imaginary parts of the inverse.</returns>
    public static (T[] Real, T[] Imag) InverseChirpZ<T>(T[] real, T[] imag, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var copyReal = (T[])real.Clone();
        var copyImag = (T[])imag.Clone();
        ArbitraryFft<T>.Inverse(copyReal, copyImag, context);
        return (copyReal, copyImag);
    }

    /// <summary>
    /// Computes the Walsh-Hadamard transform in sequency order.
    /// The length must be a power of two. The inverse divides by the length.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples. The length must be a power of two.</param>
    /// <param name="context">Execution policy for independent output samples. Null uses the ambient context.</param>
    /// <returns>Transform coefficients.</returns>
    public static T[] WalshHadamard<T>(T[] samples, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = samples.Length;
        if (n == 0 || (n & (n - 1)) != 0)
            throw new ArgumentException("Walsh-Hadamard length must be a power of two.");
        var natural = (T[])samples.Clone();
        for (int width = 1; width < n; width *= 2)
        {
            var next = new T[n];
            var current = natural;
            int span = width;
            int blocks = n / (2 * span);
            ComputingContextExecution.ForEach(context, 0, blocks, block =>
            {
                int start = block * 2 * span;
                for (int i = 0; i < span; i++)
                {
                    next[start + i] = current[start + i] + current[start + span + i];
                    next[start + span + i] = current[start + i] - current[start + span + i];
                }
            }, workPerItem: span);
            natural = next;
        }

        var sequency = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            int gray = i ^ (i >> 1);
            int reversed = 0;
            int bits = 0;
            for (int value = n; value > 1; value >>= 1)
                bits++;
            for (int bit = 0; bit < bits; bit++)
                if ((gray & (1 << bit)) != 0)
                    reversed |= 1 << (bits - 1 - bit);
            sequency[i] = natural[reversed];
        }, workPerItem: 1);
        return sequency;
    }

    /// <summary>Inverts the sequency-ordered Walsh-Hadamard transform.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="coefficients">Transform coefficients. The length must be a power of two.</param>
    /// <param name="context">Execution policy forwarded to the forward transform. Null uses the ambient context.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] InverseWalshHadamard<T>(T[] coefficients, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var restored = WalshHadamard(coefficients, context);
        T scale = T.CreateTruncating(coefficients.Length);
        ComputingContextExecution.ForEach(context, 0, restored.Length, i => restored[i] /= scale, workPerItem: 1);
        // Sequency permutation is its own inverse only after the bit reversal is undone by applying the forward map again.
        return restored;
    }

    /// <summary>
    /// Computes the cross-covariance of two sequences.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">First sequence.</param>
    /// <param name="y">Second sequence, with the same length as <paramref name="x"/>.</param>
    /// <param name="unbiased">True to divide lag k by N-|k|. False divides by N.</param>
    /// <param name="context">Execution policy for independent lags. Null uses the ambient context.</param>
    /// <returns>Cross-covariance for lags -(N-1) through N-1.</returns>
    public static T[] CrossCovariance<T>(T[] x, T[] y, bool unbiased = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length == 0)
            throw new ArgumentException("Cross-covariance needs two sequences of equal positive length.");
        int n = x.Length;
        var meanPartsX = new T[n];
        var meanPartsY = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            meanPartsX[i] = x[i];
            meanPartsY[i] = y[i];
        }, workPerItem: 1);
        T meanX = T.Zero, meanY = T.Zero;
        for (int i = 0; i < n; i++)
        {
            meanX += meanPartsX[i];
            meanY += meanPartsY[i];
        }

        meanX /= T.CreateTruncating(n);
        meanY /= T.CreateTruncating(n);
        var result = new T[2 * n - 1];
        ComputingContextExecution.ForEach(context, 0, result.Length, index =>
        {
            int lag = index - (n - 1);
            T sum = T.Zero;
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                int j = i + lag;
                if ((uint)j >= (uint)n)
                    continue;
                sum += (x[j] - meanX) * (y[i] - meanY);
                count++;
            }

            T divisor = unbiased ? T.CreateTruncating(Math.Max(count, 1)) : T.CreateTruncating(n);
            result[index] = sum / divisor;
        }, workPerItem: n);
        return result;
    }

    /// <summary>Computes the full N-dimensional convolution of two arrays stored in row-major order.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="left">First array.</param>
    /// <param name="leftShape">Shape of the first array.</param>
    /// <param name="right">Second array.</param>
    /// <param name="rightShape">Shape of the second array. The rank must match <paramref name="leftShape"/>.</param>
    /// <param name="context">Execution policy for independent output samples. Null uses the ambient context.</param>
    /// <returns>Convolution values and the output shape.</returns>
    public static (T[] Values, int[] Shape) ConvolveN<T>(T[] left, int[] leftShape, T[] right, int[] rightShape, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (leftShape.Length != rightShape.Length || leftShape.Length == 0)
            throw new ArgumentException("N-dimensional convolution needs matching ranks.");
        int rank = leftShape.Length;
        var shape = new int[rank];
        int outputLength = 1;
        for (int axis = 0; axis < rank; axis++)
        {
            shape[axis] = leftShape[axis] + rightShape[axis] - 1;
            outputLength *= shape[axis];
        }

        var values = new T[outputLength];
        ComputingContextExecution.ForEach(context, 0, outputLength, index =>
        {
            var coordinate = Decode(index, shape);
            T sum = T.Zero;
            int leftCount = left.Length;
            for (int source = 0; source < leftCount; source++)
            {
                var leftIndex = Decode(source, leftShape);
                var rightIndex = new int[rank];
                bool inside = true;
                for (int axis = 0; axis < rank; axis++)
                {
                    rightIndex[axis] = coordinate[axis] - leftIndex[axis];
                    if ((uint)rightIndex[axis] >= (uint)rightShape[axis])
                        inside = false;
                }

                if (inside)
                    sum += left[source] * right[Encode(rightIndex, rightShape)];
            }

            values[index] = sum;
        }, workPerItem: left.Length);
        return (values, shape);
    }

    /// <summary>Computes the maximal overlap discrete wavelet transform with Haar filters.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="levels">Number of levels. The value must be positive.</param>
    /// <param name="context">Execution policy for independent samples of each level. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Detail coefficients per level and the final approximation.</returns>
    public static (T[][] Details, T[] Approximation) Modwt<T>(T[] signal, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (levels <= 0)
            throw new ArgumentOutOfRangeException(nameof(levels));
        var details = new T[levels][];
        var approximation = (T[])signal.Clone();
        T half = T.One / T.CreateTruncating(2);
        for (int level = 0; level < levels; level++)
        {
            int step = 1 << level;
            var next = new T[signal.Length];
            var detail = new T[signal.Length];
            var current = approximation;
            ComputingContextExecution.ForEach(context, 0, signal.Length, i =>
            {
                int previous = (i - step + signal.Length * 4) % signal.Length;
                next[i] = half * (current[i] + current[previous]);
                detail[i] = half * (current[i] - current[previous]);
            }, workPerItem: 2);
            details[level] = detail;
            approximation = next;
        }

        return (details, approximation);
    }

    /// <summary>Computes the multiresolution decomposition of the maximal overlap wavelet transform.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="levels">Number of levels. The value must be positive.</param>
    /// <param name="context">Execution policy forwarded to the transform. Null uses the ambient context.</param>
    /// <returns>One reconstruction per detail level, followed by the smooth reconstruction.</returns>
    public static T[][] ModwtMra<T>(T[] signal, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (details, approximation) = Modwt(signal, levels, context);
        var parts = new T[levels + 1][];
        for (int level = 0; level < levels; level++)
        {
            var isolated = new T[levels][];
            for (int other = 0; other < levels; other++)
                isolated[other] = other == level ? details[other] : new T[signal.Length];
            parts[level] = InverseModwt(isolated, new T[signal.Length], context);
        }

        var zeroDetails = new T[levels][];
        for (int level = 0; level < levels; level++)
            zeroDetails[level] = new T[signal.Length];
        parts[levels] = InverseModwt(zeroDetails, approximation, context);
        return parts;
    }

    /// <summary>
    /// Computes a dual-tree complex wavelet transform.
    /// The second tree is shifted by one sample so that its coefficients approximate the imaginary part.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="levels">Number of levels. The value must be positive.</param>
    /// <param name="context">Execution policy forwarded to the maximal overlap transform. Null uses the ambient context.</param>
    /// <returns>Real coefficients from the first tree and imaginary coefficients from the shifted tree.</returns>
    public static (T[][] Real, T[][] Imag) DualTreeCwt<T>(T[] signal, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var first = Modwt(signal, levels, context).Details;
        var shifted = new T[signal.Length];
        ComputingContextExecution.ForEach(context, 0, signal.Length, i =>
            shifted[i] = signal[(i + 1) % signal.Length], workPerItem: 1);
        var second = Modwt(shifted, levels, context).Details;
        return (first, second);
    }

    /// <summary>Computes first-order and second-order one-dimensional wavelet scattering coefficients.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="context">Execution policy forwarded to the wavelet transform. Null uses the ambient context.</param>
    /// <returns>First-order coefficients and second-order coefficients.</returns>
    public static (T[] First, T[] Second) WaveletScattering<T>(T[] signal, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var (details, _) = Modwt(signal, Math.Min(3, Math.Max(1, signal.Length)), context);
        var first = new T[details.Length];
        var second = new List<T>();
        for (int level = 0; level < details.Length; level++)
        {
            var modulus = new T[details[level].Length];
            int capturedLevel = level;
            ComputingContextExecution.ForEach(context, 0, modulus.Length, i =>
                modulus[i] = T.Abs(details[capturedLevel][i]), workPerItem: 1);
            T sum = T.Zero;
            for (int i = 0; i < modulus.Length; i++)
                sum += modulus[i];

            first[level] = sum / T.CreateTruncating(modulus.Length);
            var nested = Modwt(modulus, Math.Min(2, details.Length), context).Details;
            foreach (var band in nested)
            {
                var absolute = new T[band.Length];
                ComputingContextExecution.ForEach(context, 0, band.Length, i => absolute[i] = T.Abs(band[i]), workPerItem: 1);
                T inner = T.Zero;
                for (int i = 0; i < absolute.Length; i++)
                    inner += absolute[i];
                second.Add(inner / T.CreateTruncating(band.Length));
            }
        }

        return (first, second.ToArray());
    }

    /// <summary>
    /// Computes continuous wavelet coefficients on a frequency grid.
    /// Each frequency is converted to the scale centerFrequency / frequency.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="frequencies">Frequencies in hertz.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="wavelet">Wavelet name: morlet, mexicanhat, paul, or dog.</param>
    /// <param name="context">Execution policy forwarded to the scale transform. Null uses the ambient context.</param>
    /// <returns>Real and imaginary coefficients indexed as [frequency, time].</returns>
    public static (T[,] Real, T[,] Imag) AnalyticCwtFrequencies<T>(T[] samples, T[] frequencies, T sampleRate, string wavelet = "morlet", ComputingContext? context = null, double? parameter = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var scales = FrequencyScales(frequencies, sampleRate, wavelet, parameter);
        return AnalyticCwtComplex(samples, scales, wavelet, context, parameter);
    }

    /// <summary>
    /// Reconstructs a signal from continuous wavelet coefficients stored on a frequency grid.
    /// Frequencies use the same scale map as <see cref="AnalyticCwtFrequencies{T}"/>.
    /// </summary>
    public static T[] InverseCwtFrequencies<T>(T[,] real, T[,] imag, T[] frequencies, T sampleRate, string wavelet = "morlet", ComputingContext? context = null, double? parameter = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var scales = FrequencyScales(frequencies, sampleRate, wavelet, parameter);
        return InverseCwtWavelet(real, imag, scales, wavelet, context, parameter);
    }

    static T[] FrequencyScales<T>(T[] frequencies, T sampleRate, string wavelet, double? parameter)
        where T : struct, IFloatingPointIeee754<T>
    {
        var spec = ContinuousWavelet.Parse(wavelet, parameter);
        T center = T.CreateTruncating(ContinuousWavelet.CenterFrequency(spec));
        var scales = new T[frequencies.Length];
        for (int i = 0; i < frequencies.Length; i++)
            scales[i] = center * sampleRate / frequencies[i];
        return scales;
    }

    /// <summary>
    /// Reconstructs a signal from continuous wavelet coefficients with the reconstruction coefficient of the named wavelet.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="real">Real coefficients indexed as [scale, time].</param>
    /// <param name="imag">Imaginary coefficients indexed as [scale, time].</param>
    /// <param name="scales">Scales corresponding to the rows.</param>
    /// <param name="wavelet">Wavelet name whose admissibility constant is used.</param>
    /// <param name="context">Execution policy for independent time samples. Null uses the ambient context.</param>
    /// <param name="parameter">Morlet center frequency, Paul order, or DOG derivative order. Null uses 6, 4, or 2.</param>
    /// <returns>Reconstructed samples. Analytic wavelets use the real part of the coefficients.</returns>
    public static T[] InverseCwtWavelet<T>(T[,] real, T[,] imag, T[] scales, string wavelet = "morlet", ComputingContext? context = null, double? parameter = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var spec = ContinuousWavelet.Parse(wavelet, parameter);
        T coefficient = T.CreateTruncating(ContinuousWavelet.Admissibility(spec));
        int times = real.GetLength(1);
        var signal = new T[times];
        var weights = new T[scales.Length];
        for (int s = 0; s < scales.Length; s++)
        {
            T scale = T.Abs(scales[s]) + T.CreateTruncating(1e-12);
            T delta = scales.Length == 1
                ? scale
                : s == 0
                    ? T.Abs(scales[1] - scales[0])
                    : s == scales.Length - 1
                        ? T.Abs(scales[s] - scales[s - 1])
                        : T.Abs(scales[s + 1] - scales[s - 1]) / T.CreateTruncating(2);
            weights[s] = delta / (scale * scale * coefficient);
        }

        ComputingContextExecution.ForEach(context, 0, times, t =>
        {
            T sum = T.Zero;
            for (int s = 0; s < scales.Length; s++)
                sum += real[s, t] * weights[s];
            signal[t] = sum;
        }, workPerItem: scales.Length);
        _ = imag;
        return signal;
    }

    static T[] InverseModwt<T>(T[][] details, T[] approximation, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var current = (T[])approximation.Clone();
        T half = T.One / T.CreateTruncating(2);
        for (int level = details.Length - 1; level >= 0; level--)
        {
            int step = 1 << level;
            var next = new T[current.Length];
            var smooth = current;
            var detail = details[level];
            ComputingContextExecution.ForEach(context, 0, current.Length, i =>
            {
                int ahead = (i + step) % current.Length;
                next[i] = half * (smooth[i] + detail[i] + smooth[ahead] - detail[ahead]);
            }, workPerItem: 2);
            current = next;
        }

        return current;
    }

    static int[] Decode(int index, int[] shape)
    {
        var coordinate = new int[shape.Length];
        for (int axis = shape.Length - 1; axis >= 0; axis--)
        {
            coordinate[axis] = index % shape[axis];
            index /= shape[axis];
        }

        return coordinate;
    }

    static int Encode(int[] coordinate, int[] shape)
    {
        int index = 0;
        for (int axis = 0; axis < shape.Length; axis++)
            index = index * shape[axis] + coordinate[axis];
        return index;
    }
}

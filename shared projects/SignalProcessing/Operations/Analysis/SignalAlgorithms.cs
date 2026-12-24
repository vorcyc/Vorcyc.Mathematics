using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

public static partial class SignalGap
{
    /// <summary>Returns local maxima that clear a height and stay at least <paramref name="minSeparation"/> samples apart.</summary>
    public static (int[] Indices, T[] Values) FindPeaks<T>(T[] values, T minHeight, int minSeparation = 1)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (minSeparation < 1)
            throw new ArgumentOutOfRangeException(nameof(minSeparation));
        var candidates = new List<(int Index, T Value)>();
        for (int index = 1; index < values.Length - 1; index++)
        {
            if (values[index] >= minHeight && values[index] > values[index - 1] && values[index] >= values[index + 1])
                candidates.Add((index, values[index]));
        }

        candidates.Sort((left, right) => right.Value.CompareTo(left.Value));
        var accepted = new List<(int Index, T Value)>();
        foreach (var candidate in candidates)
        {
            bool blocked = false;
            foreach (var kept in accepted)
            {
                if (Math.Abs(kept.Index - candidate.Index) < minSeparation)
                {
                    blocked = true;
                    break;
                }
            }

            if (!blocked)
                accepted.Add(candidate);
        }

        accepted.Sort((left, right) => left.Index.CompareTo(right.Index));
        return (accepted.Select(item => item.Index).ToArray(), accepted.Select(item => item.Value).ToArray());
    }

    /// <summary>
    /// Magnitude-squared coherence of two real series by Welch averaging. Frequencies run from 0 to 0.5 cycles per sample.
    /// </summary>
    public static (T[] Frequencies, T[] Coherence) MagnitudeSquaredCoherence<T>(
        T[] left, T[] right, int segmentLength, int overlap = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (segmentLength < 2 || left.Length < segmentLength || right.Length < segmentLength)
            throw new ArgumentException("The segment length does not fit the series.");
        if (overlap < 0 || overlap >= segmentLength)
            throw new ArgumentOutOfRangeException(nameof(overlap));
        int hop = segmentLength - overlap;
        int bins = segmentLength / 2 + 1;
        var autoLeft = new T[bins];
        var autoRight = new T[bins];
        var crossReal = new T[bins];
        var crossImag = new T[bins];
        int segments = 0;
        var fft = new RealFft<T>(segmentLength);
        for (int start = 0; start + segmentLength <= left.Length && start + segmentLength <= right.Length; start += hop)
        {
            var windowLeft = new T[segmentLength];
            var windowRight = new T[segmentLength];
            Array.Copy(left, start, windowLeft, 0, segmentLength);
            Array.Copy(right, start, windowRight, 0, segmentLength);
            var leftReal = new T[bins];
            var leftImag = new T[bins];
            var rightReal = new T[bins];
            var rightImag = new T[bins];
            fft.Direct(windowLeft, leftReal, leftImag, context);
            fft.Direct(windowRight, rightReal, rightImag, context);
            for (int bin = 0; bin < bins; bin++)
            {
                autoLeft[bin] += leftReal[bin] * leftReal[bin] + leftImag[bin] * leftImag[bin];
                autoRight[bin] += rightReal[bin] * rightReal[bin] + rightImag[bin] * rightImag[bin];
                crossReal[bin] += leftReal[bin] * rightReal[bin] + leftImag[bin] * rightImag[bin];
                crossImag[bin] += leftImag[bin] * rightReal[bin] - leftReal[bin] * rightImag[bin];
            }

            segments++;
        }

        if (segments == 0)
            throw new ArgumentException("No complete segment fits both series.");
        var frequencies = new T[bins];
        var coherence = new T[bins];
        for (int bin = 0; bin < bins; bin++)
        {
            frequencies[bin] = N<T>(bin) / N<T>(segmentLength);
            T denominator = autoLeft[bin] * autoRight[bin];
            T numerator = crossReal[bin] * crossReal[bin] + crossImag[bin] * crossImag[bin];
            coherence[bin] = denominator == T.Zero ? T.Zero : numerator / denominator;
        }

        return (frequencies, coherence);
    }

    /// <summary>Fits a real sequence by linear prediction and returns complex amplitudes and poles.</summary>
    public static (Complex<T>[] Amplitudes, Complex<T>[] Poles) Prony<T>(T[] samples, int order, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (order < 1 || samples.Length < order * 2)
            throw new ArgumentException("Prony needs an order and at least twice as many samples.");
        int rows = samples.Length - order;
        var design = new Matrix<T>(rows, order);
        var target = new T[rows];
        for (int row = 0; row < rows; row++)
        {
            target[row] = samples[row + order];
            for (int column = 0; column < order; column++)
                design[row, column] = samples[row + order - 1 - column];
        }

        T[] coefficients = design.SolveLeastSquaresSvd(target, context: context);
        var polynomial = new T[order + 1];
        polynomial[0] = T.One;
        for (int index = 0; index < order; index++)
            polynomial[index + 1] = -coefficients[index];
        Complex<T>[] poles = MatrixAdvanced.PolynomialEigenvalues(polynomial, context);
        var vandermonde = new Matrix<T>(samples.Length * 2, order * 2);
        var observation = new T[samples.Length * 2];
        for (int time = 0; time < samples.Length; time++)
        {
            observation[time] = samples[time];
            for (int pole = 0; pole < order; pole++)
            {
                Complex<T> power = Complex<T>.Pow(poles[pole], new Complex<T>(N<T>(time), T.Zero));
                vandermonde[time, pole] = power.Real;
                vandermonde[time, order + pole] = -power.Imaginary;
                vandermonde[samples.Length + time, pole] = power.Imaginary;
                vandermonde[samples.Length + time, order + pole] = power.Real;
            }
        }

        T[] solved = vandermonde.SolveLeastSquaresSvd(observation, context: context);
        var amplitudes = new Complex<T>[order];
        for (int pole = 0; pole < order; pole++)
            amplitudes[pole] = new Complex<T>(solved[pole], solved[order + pole]);
        return (amplitudes, poles);
    }

    /// <summary>
    /// Fits a rational transfer function to a frequency response by the Levy equation error.
    /// The returned denominator starts with 1.
    /// </summary>
    public static (T[] Numerator, T[] Denominator) InvFreqz<T>(
        T[] frequencies, T[] responseReal, T[] responseImag, int numeratorOrder, int denominatorOrder, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (numeratorOrder < 0 || denominatorOrder < 0)
            throw new ArgumentOutOfRangeException(nameof(numeratorOrder));
        if (frequencies.Length != responseReal.Length || frequencies.Length != responseImag.Length || frequencies.Length == 0)
            throw new ArgumentException("Frequencies and the response must have the same positive length.");
        int unknowns = numeratorOrder + 1 + denominatorOrder;
        var design = new Matrix<T>(frequencies.Length * 2, unknowns);
        var target = new T[frequencies.Length * 2];
        for (int row = 0; row < frequencies.Length; row++)
        {
            T omega = frequencies[row] * N<T>(2 * Math.PI);
            T cosine = T.One;
            T sine = T.Zero;
            T stepCos = T.Cos(omega);
            T stepSin = -T.Sin(omega);
            target[row] = responseReal[row];
            target[frequencies.Length + row] = responseImag[row];
            for (int power = 0; power <= numeratorOrder; power++)
            {
                design[row, power] = cosine;
                design[frequencies.Length + row, power] = sine;
                (cosine, sine) = (cosine * stepCos - sine * stepSin, sine * stepCos + cosine * stepSin);
            }

            cosine = stepCos;
            sine = stepSin;
            for (int power = 1; power <= denominatorOrder; power++)
            {
                int column = numeratorOrder + power;
                design[row, column] = -(responseReal[row] * cosine - responseImag[row] * sine);
                design[frequencies.Length + row, column] = -(responseReal[row] * sine + responseImag[row] * cosine);
                (cosine, sine) = (cosine * stepCos - sine * stepSin, sine * stepCos + cosine * stepSin);
            }
        }

        T[] solved = design.SolveLeastSquaresSvd(target, context: context);
        var numerator = new T[numeratorOrder + 1];
        var denominator = new T[denominatorOrder + 1];
        denominator[0] = T.One;
        for (int index = 0; index <= numeratorOrder; index++)
            numerator[index] = solved[index];
        for (int index = 1; index <= denominatorOrder; index++)
            denominator[index] = solved[numeratorOrder + index];
        return (numerator, denominator);
    }

    /// <summary>
    /// Estimates real-sinusoid frequencies with the MUSIC pseudospectrum.
    /// Each sinusoid occupies two dimensions of the covariance subspace. Frequencies are in cycles per sample.
    /// </summary>
    public static T[] Music<T>(T[] signal, int sources, int window, int grid = 512)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (sources < 1 || window <= sources * 2 || grid < 8)
            throw new ArgumentOutOfRangeException(nameof(sources));
        var decomposition = Subspace(signal, window);
        int noise = window - sources * 2;
        if (noise < 1)
            throw new ArgumentException("The window must be longer than the signal subspace.", nameof(window));
        var spectrum = new double[grid];
        for (int bin = 0; bin < grid; bin++)
        {
            double frequency = (bin + 0.5) / grid * 0.5;
            double power = 0;
            for (int vector = sources * 2; vector < window; vector++)
            {
                double real = 0;
                double imag = 0;
                for (int lag = 0; lag < window; lag++)
                {
                    double angle = 2 * Math.PI * frequency * lag;
                    double entry = double.CreateTruncating(decomposition.Eigenvectors[lag, vector]);
                    real += entry * Math.Cos(angle);
                    imag += entry * Math.Sin(angle);
                }

                power += real * real + imag * imag;
            }

            spectrum[bin] = 1 / Math.Max(power, 1e-30);
        }

        var peaks = new List<(double Frequency, double Height)>();
        for (int bin = 1; bin < grid - 1; bin++)
        {
            if (spectrum[bin] >= spectrum[bin - 1] && spectrum[bin] > spectrum[bin + 1])
                peaks.Add(((bin + 0.5) / grid * 0.5, spectrum[bin]));
        }

        peaks.Sort((left, right) => right.Height.CompareTo(left.Height));
        int count = Math.Min(sources, peaks.Count);
        var frequencies = new double[count];
        for (int index = 0; index < count; index++)
            frequencies[index] = peaks[index].Frequency;
        Array.Sort(frequencies);
        var result = new T[count];
        for (int index = 0; index < count; index++)
            result[index] = T.CreateTruncating(frequencies[index]);
        return result;
    }

    /// <summary>
    /// Estimates the complex poles of real sinusoids with ESPRIT.
    /// The signal subspace uses the largest 2·<paramref name="sources"/> eigenvalues. Pole angles are the frequencies in radians per sample.
    /// </summary>
    public static Complex<T>[] Esprit<T>(T[] signal, int sources, int window)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (sources < 1 || window <= sources * 2 + 1)
            throw new ArgumentOutOfRangeException(nameof(sources));
        int poles = sources * 2;
        var decomposition = Subspace(signal, window);
        var upper = new Matrix<T>(window - 1, poles);
        var lower = new Matrix<T>(window - 1, poles);
        for (int column = 0; column < poles; column++)
        {
            for (int row = 0; row < window - 1; row++)
            {
                upper[row, column] = decomposition.Eigenvectors[row, column];
                lower[row, column] = decomposition.Eigenvectors[row + 1, column];
            }
        }

        var rotation = new Matrix<T>(poles, poles);
        var gram = Matrix<T>.Multiply(upper.Transpose(), upper);
        var projected = Matrix<T>.Multiply(upper.Transpose(), lower);
        for (int column = 0; column < poles; column++)
        {
            var target = new T[poles];
            for (int row = 0; row < poles; row++)
                target[row] = projected[row, column];
            var solved = gram.Solve(target);
            for (int row = 0; row < poles; row++)
                rotation[row, column] = solved[row];
        }

        return MatrixAdvanced.Eigen(rotation).Values;
    }

    static SymmetricEigendecompositionResult<T> Subspace<T>(T[] signal, int window)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (signal.Length <= window)
            throw new ArgumentException("The signal must be longer than the covariance window.", nameof(signal));
        int snapshots = signal.Length - window + 1;
        var covariance = new Matrix<T>(window, window);
        T scale = T.One / T.CreateTruncating(snapshots);
        for (int row = 0; row < window; row++)
        {
            for (int column = row; column < window; column++)
            {
                T sum = T.Zero;
                for (int snapshot = 0; snapshot < snapshots; snapshot++)
                    sum += signal[snapshot + row] * signal[snapshot + column];
                covariance[row, column] = sum * scale;
                covariance[column, row] = covariance[row, column];
            }
        }

        return MatrixDecomposition.SymmetricEigendecomposition(covariance);
    }

    static TValue N<TValue>(double value) where TValue : INumberBase<TValue> => TValue.CreateTruncating(value);
}

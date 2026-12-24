using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

public static partial class Operation
{
    /// <summary>
    /// Cross power spectral density of <paramref name="x"/> and <paramref name="y"/> by Welch's method.
    /// Complete windows only. Onesided scaling matches <see cref="Welch"/>.
    /// <c>Pxy = conj(X) Y</c>, so a transfer function from <paramref name="x"/> to <paramref name="y"/> is <c>Pxy / Pxx</c>.
    /// </summary>
    /// <remarks>
    /// Calls <see cref="Cpsd{T}"/> with <c>T = float</c>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static ComplexFp32[] Cpsd(
        SignalFp32 x,
        SignalFp32 y,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        Complex<float>[] cross = Cpsd<float>(x.Samples, y.Samples, windowSize, hopSize, window, fftSize, samplingRate, context);
        var result = new ComplexFp32[cross.Length];
        for (int i = 0; i < cross.Length; i++)
            result[i] = new ComplexFp32(cross[i].Real, cross[i].Imaginary);
        return result;
    }

    /// <summary>
    /// Magnitude-squared coherence of <paramref name="x"/> and <paramref name="y"/>.
    /// </summary>
    /// Precision is the type argument written by the caller.
    public static float[] Mscohere(
        SignalFp32 x,
        SignalFp32 y,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        return Mscohere<float>(x.Samples, y.Samples, windowSize, hopSize, window, fftSize, samplingRate, context);
    }

    /// <summary>
    /// Non-parametric frequency-response estimate from <paramref name="input"/> to <paramref name="output"/>.
    /// This is <c>Pxy / Pxx</c>, not a parametric transfer-function fit.
    /// </summary>
    /// Precision is the type argument written by the caller.
    public static ComplexFp32[] TfEstimate(
        SignalFp32 input,
        SignalFp32 output,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        Complex<float>[] response = TfEstimate<float>(input.Samples, output.Samples, windowSize, hopSize, window, fftSize, samplingRate, context);
        var result = new ComplexFp32[response.Length];
        for (int i = 0; i < response.Length; i++)
            result[i] = new ComplexFp32(response[i].Real, response[i].Imaginary);
        return result;
    }

    /// <summary>
    /// Thomson multitaper spectrum. Segments longer than 512 samples are averaged.
    /// <paramref name="taperCount"/> &lt;= 0 selects <c>2 * floor(timeBandwidth) - 1</c> Slepian tapers.
    /// </summary>
    /// <remarks>
    /// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
    /// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static float[] Pmtm(
        SignalFp32 signal,
        double timeBandwidth = 4.0,
        int taperCount = 0,
        int windowSize = 0,
        int hopSize = 0,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return Pmtm<float>(signal.Samples, timeBandwidth, taperCount, windowSize, hopSize, fftSize, samplingRate, context);
    }

    /// <summary>
    /// Yule–Walker autoregressive power spectrum. The record is demeaned.
    /// Polynomial coefficients follow <c>1 + a1 z^{-1} + …</c>, and the spectrum is <c>σ² / |A|²</c>.
    /// </summary>
    /// <remarks>
    /// Calls <see cref="Pyulear{T}"/> with <c>T = float</c>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static float[] Pyulear(SignalFp32 signal, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return Pyulear<float>(signal.Samples, order, fftSize, samplingRate, context);
    }

    /// <summary>Burg autoregressive power spectrum. The record is demeaned.</summary>
    /// Precision is the type argument written by the caller.
    public static float[] Pburg(SignalFp32 signal, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return Pburg<float>(signal.Samples, order, fftSize, samplingRate, context);
    }

    /// <summary>Covariance-method autoregressive power spectrum. The record is demeaned.</summary>
    /// <remarks>
    /// Calls <see cref="Pcov{T}"/> with <c>T = float</c>.
    /// Precision is the type argument written by the caller.
    /// </remarks>
    public static float[] Pcov(SignalFp32 signal, int order, int fftSize = 256, int samplingRate = 0, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(signal);
        return Pcov<float>(signal.Samples, order, fftSize, samplingRate, context);
    }
}

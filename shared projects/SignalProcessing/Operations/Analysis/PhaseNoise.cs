using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Single-sideband phase noise estimate.</summary>
/// <typeparam name="T">Floating-point type of the frequencies and the noise levels.</typeparam>
public sealed class PhaseNoiseResult<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Offset frequencies in hertz.</summary>
    public T[] Frequencies { get; init; } = [];

    /// <summary>Single-sideband phase noise L(f) in dBc/Hz, one value per offset frequency.</summary>
    public T[] Decibels { get; init; } = [];

    /// <summary>Estimated carrier frequency in hertz, from the slope of the unwrapped phase.</summary>
    public T CarrierHz { get; init; }
}

/// <summary>Phase-noise spectrum from the Hilbert phase residual.</summary>
public static class PhaseNoise
{
    /// <summary>
    /// Estimates single-sideband phase noise L(f) of a real carrier.
    /// The Hilbert phase is unwrapped, a linear trend is removed, and the residual is analyzed with Welch's method.
    /// </summary>
    /// <param name="samples">Real carrier samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="windowSize">Welch window length. The value is limited to at least 16 and at most the sample count.</param>
    /// <param name="hopSize">Welch hop length. Values below 1 are raised to 1.</param>
    /// <param name="context">Execution policy for the analytic signal and the spectrum. Null uses the ambient context.</param>
    /// <returns>Offset frequencies, phase noise in dBc/Hz, and the estimated carrier frequency.</returns>
    public static PhaseNoiseResult<float> Estimate(
        ReadOnlySpan<float> samples,
        float sampleRate,
        int windowSize = 1024,
        int hopSize = 256,
        ComputingContext? context = null)
        => Estimate<float>(samples, sampleRate, windowSize, hopSize, context);

    /// <summary>
    /// Estimates single-sideband phase noise L(f) of a real carrier.
    /// The Hilbert phase is unwrapped, a linear trend is removed, and the residual is analyzed with Welch's method.
    /// The reported level is half the residual power spectrum, converted to decibels.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the result.</typeparam>
    /// <param name="samples">Real carrier samples. Fewer than 16 samples returns an empty result.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns an empty result.</param>
    /// <param name="windowSize">Welch window length. The value is limited to at least 16 and at most the sample count.</param>
    /// <param name="hopSize">Welch hop length. Values below 1 are raised to 1.</param>
    /// <param name="context">Execution policy for the analytic signal and the spectrum. Null uses the ambient context.</param>
    /// <returns>Offset frequencies, phase noise in dBc/Hz, and the estimated carrier frequency.</returns>
    public static PhaseNoiseResult<T> Estimate<T>(
        ReadOnlySpan<T> samples,
        T sampleRate,
        int windowSize = 1024,
        int hopSize = 256,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (samples.Length < 16 || sampleRate <= T.Zero)
            return new PhaseNoiseResult<T>();

        int fft = AnalysisSupport.HilbertFftSize(samples.Length);
        var padded = new T[fft];
        samples.CopyTo(padded);
        var re = new T[fft];
        var im = new T[fft];
        AnalysisSupport.AnalyticSignal(padded, re, im, context);
        T[] phase = AnalysisSupport.UnwrapPhase(re, im, samples.Length);

        int n = phase.Length;
        T sumX = T.Zero, sumY = T.Zero, sumXX = T.Zero, sumXY = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T x = AnalysisSupport.Num<T>(i);
            sumX += x;
            sumY += phase[i];
            sumXX += x * x;
            sumXY += x * phase[i];
        }

        T count = AnalysisSupport.Num<T>(n);
        T denom = count * sumXX - sumX * sumX;
        T slope = T.Abs(denom) < T.Epsilon ? T.Zero : (count * sumXY - sumX * sumY) / denom;
        T intercept = (sumY - slope * sumX) / count;
        var residual = new T[n];
        for (int i = 0; i < n; i++)
            residual[i] = phase[i] - (intercept + slope * AnalysisSupport.Num<T>(i));

        int window = Math.Clamp(windowSize, 16, Math.Max(16, n));
        int hop = Math.Max(1, hopSize);
        T[] psd = Operation.Welch(residual, window, hop, WindowType.Hann, 0, AnalysisSupport.ToInt(sampleRate), context);
        T carrier = slope * sampleRate / (T.Pi + T.Pi);
        var frequencies = new T[psd.Length];
        var db = new T[psd.Length];
        T binHz = psd.Length > 1 ? (sampleRate / AnalysisSupport.Num<T>(2)) / AnalysisSupport.Num<T>(psd.Length - 1) : T.Zero;
        for (int i = 0; i < psd.Length; i++)
        {
            frequencies[i] = binHz * AnalysisSupport.Num<T>(i);
            T lf = psd[i] * AnalysisSupport.Num<T>(0.5);
            if (lf < T.Zero)
                lf = T.Zero;
            db[i] = Scale.ToDecibelPower(lf);
        }

        return new PhaseNoiseResult<T> { Frequencies = frequencies, Decibels = db, CarrierHz = carrier };
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Instantaneous frequency from the analytic-signal phase.</summary>
public static class InstantaneousFrequency
{
    /// <summary>
    /// Estimates instantaneous frequency in hertz from the phase of the analytic signal.
    /// </summary>
    /// <param name="samples">Input samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="context">Execution policy for the analytic signal. Null uses the ambient context.</param>
    /// <returns>Instantaneous frequency at each sample, limited to the range from zero to Nyquist.</returns>
    public static float[] Estimate(ReadOnlySpan<float> samples, float sampleRate, ComputingContext? context = null)
        => Estimate<float>(samples, sampleRate, context);

    /// <summary>
    /// Estimates instantaneous frequency in hertz from the phase of the analytic signal.
    /// The phase is unwrapped, and the sample-to-sample difference is scaled by the sample rate.
    /// Values are limited to the range from zero to Nyquist. The first sample copies the second.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the frequencies.</typeparam>
    /// <param name="samples">Input samples. Fewer than two samples returns zeros.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns zeros.</param>
    /// <param name="context">Execution policy for the analytic signal. Null uses the ambient context.</param>
    /// <returns>Instantaneous frequency at each sample, with the same length as <paramref name="samples"/>.</returns>
    public static T[] Estimate<T>(ReadOnlySpan<T> samples, T sampleRate, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = samples.Length;
        var frequency = new T[n];
        if (n < 2 || sampleRate <= T.Zero)
            return frequency;

        int fft = AnalysisSupport.HilbertFftSize(n);
        var padded = new T[fft];
        samples.CopyTo(padded);
        var re = new T[fft];
        var im = new T[fft];
        AnalysisSupport.AnalyticSignal(padded, re, im, context);
        T[] phase = AnalysisSupport.UnwrapPhase(re, im, n);
        T scale = sampleRate / (T.Pi + T.Pi);
        T nyquist = sampleRate / AnalysisSupport.Num<T>(2);
        frequency[0] = T.Zero;
        ComputingContextExecution.ForEach(context, 1, n, i =>
        {
            T value = (phase[i] - phase[i - 1]) * scale;
            if (value < T.Zero)
                value = T.Zero;
            if (value > nyquist)
                value = nyquist;
            frequency[i] = value;
        }, workPerItem: 1);

        frequency[0] = frequency[1];
        return frequency;
    }
}

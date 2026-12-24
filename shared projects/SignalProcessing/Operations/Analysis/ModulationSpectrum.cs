using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Magnitude spectrum of the Hilbert envelope.</summary>
public static class ModulationSpectrum
{
    /// <summary>
    /// Computes the magnitude spectrum of the Hilbert envelope.
    /// </summary>
    /// <param name="samples">Input samples. Fewer than four samples returns an empty result.</param>
    /// <param name="window">Window applied to the envelope before the spectrum.</param>
    /// <param name="context">Execution policy for the analytic signal and the spectrum. Null uses the ambient context.</param>
    /// <returns>One-sided magnitude spectrum of the windowed envelope.</returns>
    public static float[] Compute(ReadOnlySpan<float> samples, WindowType window = WindowType.Hann, ComputingContext? context = null)
        => Compute<float>(samples, window, context);

    /// <summary>
    /// Computes the magnitude spectrum of the Hilbert envelope.
    /// The analytic magnitude is windowed and transformed, and the one-sided magnitudes are returned.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the spectrum.</typeparam>
    /// <param name="samples">Input samples. Fewer than four samples returns an empty result.</param>
    /// <param name="window">Window applied to the envelope before the spectrum.</param>
    /// <param name="context">Execution policy for the analytic signal and the spectrum. Null uses the ambient context.</param>
    /// <returns>One-sided magnitude spectrum of the windowed envelope.</returns>
    public static T[] Compute<T>(ReadOnlySpan<T> samples, WindowType window = WindowType.Hann, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (samples.Length < 4)
            return [];
        AnalysisSupport.RequireFft<T>();
        int fft = AnalysisSupport.HilbertFftSize(samples.Length);
        var padded = new T[fft];
        samples.CopyTo(padded);
        var envelope = new T[fft];
        AnalysisSupport.AnalyticMagnitude(padded, envelope, context);
        var frame = new T[fft];
        envelope.AsSpan(0, samples.Length).CopyTo(frame);
        AnalysisSupport.ApplyWindow(frame.AsSpan(0, samples.Length), window);
        int bins = fft / 2 + 1;
        var re = new T[bins];
        var im = new T[bins];
        AnalysisSupport.RealDirect(frame, re, im, context);
        var magnitude = new T[bins];
        for (int i = 0; i < bins; i++)
            magnitude[i] = T.Sqrt(re[i] * re[i] + im[i] * im[i]);
        return magnitude;
    }
}

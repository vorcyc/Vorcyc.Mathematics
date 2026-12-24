using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Band energy as a fraction of one-sided spectrum energy.</summary>
public static class SpectrumBandEnergy
{
    /// <summary>
    /// Returns the fraction of one-sided spectrum energy that lies in the half-open band [<paramref name="lowHz"/>, <paramref name="highHz"/>).
    /// Interior bins are counted twice so the ratio matches a two-sided energy.
    /// </summary>
    /// <param name="magnitudes">One-sided magnitude spectrum, from DC to Nyquist.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns zero.</param>
    /// <param name="lowHz">Lower band edge in hertz, inclusive.</param>
    /// <param name="highHz">Upper band edge in hertz, exclusive.</param>
    /// <param name="context">Execution policy for the bin energies. Null uses the ambient context.</param>
    /// <returns>Band energy divided by the total energy, or zero when the total is zero.</returns>
    public static float Ratio(ReadOnlySpan<float> magnitudes, float sampleRate, float lowHz, float highHz, ComputingContext? context = null)
        => Ratio<float>(magnitudes, sampleRate, lowHz, highHz, context);

    /// <summary>
    /// Returns the fraction of one-sided spectrum energy that lies in the half-open band [<paramref name="lowHz"/>, <paramref name="highHz"/>).
    /// Interior bins are counted twice so the ratio matches a two-sided energy.
    /// Bin energies follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the magnitudes and the ratio.</typeparam>
    /// <param name="magnitudes">One-sided magnitude spectrum, from DC to Nyquist.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns zero.</param>
    /// <param name="lowHz">Lower band edge in hertz, inclusive.</param>
    /// <param name="highHz">Upper band edge in hertz, exclusive.</param>
    /// <param name="context">Execution policy for the bin energies. Null uses the ambient context.</param>
    /// <returns>Band energy divided by the total energy, or zero when the total is zero.</returns>
    public static T Ratio<T>(ReadOnlySpan<T> magnitudes, T sampleRate, T lowHz, T highHz, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int bins = magnitudes.Length;
        if (bins == 0 || sampleRate <= T.Zero)
            return T.Zero;

        T[] energy = new T[bins];
        var source = magnitudes.ToArray();
        ComputingContextExecution.ForEach(context, 0, bins, i =>
        {
            T power = source[i] * source[i];
            energy[i] = i == 0 || i == bins - 1 ? power : power + power;
        }, workPerItem: 1);

        T total = T.Zero;
        T band = T.Zero;
        T nyquist = sampleRate / AnalysisSupport.Num<T>(2);
        T denom = AnalysisSupport.Num<T>(Math.Max(bins - 1, 1));
        for (int i = 0; i < bins; i++)
        {
            total += energy[i];
            T frequency = nyquist * AnalysisSupport.Num<T>(i) / denom;
            if (frequency >= lowHz && frequency < highHz)
                band += energy[i];
        }

        return total > T.Zero ? band / total : T.Zero;
    }
}

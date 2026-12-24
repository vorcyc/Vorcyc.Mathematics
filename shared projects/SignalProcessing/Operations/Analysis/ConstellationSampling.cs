using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>One constellation sample.</summary>
/// <typeparam name="T">Floating-point type of the in-phase and quadrature values.</typeparam>
/// <param name="I">In-phase value at the symbol center.</param>
/// <param name="Q">Quadrature value at the symbol center.</param>
public readonly record struct ConstellationPoint<T>(T I, T Q)
    where T : unmanaged, IFloatingPointIeee754<T>;

/// <summary>Samples I/Q waveforms at symbol centers.</summary>
public static class ConstellationSampling
{
    /// <summary>
    /// Samples in-phase and quadrature waveforms at symbol centers.
    /// The first sample is taken at half a symbol period.
    /// </summary>
    /// <param name="i">In-phase samples.</param>
    /// <param name="q">Quadrature samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="symbolRate">Symbol rate in hertz.</param>
    /// <param name="maxPoints">Maximum number of constellation points.</param>
    /// <param name="context">Execution policy. Sampling is sequential; the value is accepted for API consistency.</param>
    /// <returns>Constellation points. Invalid rates or lengths return an empty result.</returns>
    public static ConstellationPoint<float>[] Sample(
        ReadOnlySpan<float> i,
        ReadOnlySpan<float> q,
        float sampleRate,
        float symbolRate,
        int maxPoints = 512,
        ComputingContext? context = null)
        => Sample<float>(i, q, sampleRate, symbolRate, maxPoints, context);

    /// <summary>
    /// Samples in-phase and quadrature waveforms at symbol centers.
    /// The first sample is taken at half a symbol period, and later samples advance by one symbol period.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="i">In-phase samples.</param>
    /// <param name="q">Quadrature samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="symbolRate">Symbol rate in hertz.</param>
    /// <param name="maxPoints">Maximum number of constellation points.</param>
    /// <param name="context">Execution policy. Sampling is sequential; the value is accepted for API consistency.</param>
    /// <returns>Constellation points. Invalid rates or lengths return an empty result.</returns>
    public static ConstellationPoint<T>[] Sample<T>(
        ReadOnlySpan<T> i,
        ReadOnlySpan<T> q,
        T sampleRate,
        T symbolRate,
        int maxPoints = 512,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = Math.Min(i.Length, q.Length);
        if (n < 2 || sampleRate <= T.Zero || symbolRate <= T.Zero || maxPoints < 1)
            return [];

        T samplesPerSymbol = sampleRate / symbolRate;
        if (samplesPerSymbol < T.One)
            return [];

        T position = samplesPerSymbol / AnalysisSupport.Num<T>(2);
        int count = 0;
        T scan = position;
        while (count < maxPoints)
        {
            int index = AnalysisSupport.ToInt(scan);
            if (index < 0 || index >= n)
                break;
            count++;
            scan += samplesPerSymbol;
        }

        var points = new ConstellationPoint<T>[count];
        var inPhase = i.ToArray();
        var quadrature = q.ToArray();
        ComputingContextExecution.ForEach(context, 0, count, k =>
        {
            int index = AnalysisSupport.ToInt(position + samplesPerSymbol * AnalysisSupport.Num<T>(k));
            points[k] = new ConstellationPoint<T>(inPhase[index], quadrature[index]);
        }, workPerItem: 1);
        return points;
    }
}

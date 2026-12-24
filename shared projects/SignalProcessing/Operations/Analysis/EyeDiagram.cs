using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Folded eye-diagram traces. Each row is one trace.</summary>
/// <typeparam name="T">Floating-point type of the trace samples.</typeparam>
public sealed class EyeDiagramResult<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Trace samples, indexed as [trace, point].</summary>
    public T[,] Traces { get; init; } = new T[0, 0];

    /// <summary>Number of traces.</summary>
    public int TraceCount => Traces.GetLength(0);

    /// <summary>Samples per trace.</summary>
    public int PointsPerTrace => Traces.GetLength(1);
}

/// <summary>Folds a waveform into eye-diagram traces.</summary>
public static class EyeDiagram
{
    /// <summary>
    /// Folds a waveform into eye-diagram traces covering two symbol periods.
    /// Trace interpolation follows <paramref name="context"/>.
    /// </summary>
    /// <param name="samples">Waveform samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="symbolRate">Symbol rate in hertz.</param>
    /// <param name="pointsPerTrace">Number of interpolated samples in each trace. The value must be at least 2.</param>
    /// <param name="maxTraces">Maximum number of traces.</param>
    /// <param name="alignToRisingZero">True to start traces at rising zero crossings when any are found.</param>
    /// <param name="context">Execution policy for independent traces. Null uses the ambient context.</param>
    /// <returns>Folded traces. Invalid rates or lengths return an empty result.</returns>
    public static EyeDiagramResult<float> Fold(
        ReadOnlySpan<float> samples,
        float sampleRate,
        float symbolRate,
        int pointsPerTrace = 64,
        int maxTraces = 128,
        bool alignToRisingZero = false,
        ComputingContext? context = null)
        => Fold<float>(samples, sampleRate, symbolRate, pointsPerTrace, maxTraces, alignToRisingZero, context);

    /// <summary>
    /// Folds a waveform into eye-diagram traces covering two symbol periods.
    /// Each trace is resampled by linear interpolation. Independent traces follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Waveform samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="symbolRate">Symbol rate in hertz.</param>
    /// <param name="pointsPerTrace">Number of interpolated samples in each trace. The value must be at least 2.</param>
    /// <param name="maxTraces">Maximum number of traces.</param>
    /// <param name="alignToRisingZero">True to start traces at rising zero crossings when any are found. Otherwise traces start at uniform symbol steps.</param>
    /// <param name="context">Execution policy for independent traces. Null uses the ambient context.</param>
    /// <returns>Folded traces. Invalid rates or lengths return an empty result.</returns>
    public static EyeDiagramResult<T> Fold<T>(
        ReadOnlySpan<T> samples,
        T sampleRate,
        T symbolRate,
        int pointsPerTrace = 64,
        int maxTraces = 128,
        bool alignToRisingZero = false,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (samples.Length < 4 || sampleRate <= T.Zero || symbolRate <= T.Zero || pointsPerTrace < 2 || maxTraces < 1)
            return new EyeDiagramResult<T>();

        T samplesPerSymbol = sampleRate / symbolRate;
        if (samplesPerSymbol < AnalysisSupport.Num<T>(2))
            return new EyeDiagramResult<T>();

        int span = Math.Max(2, AnalysisSupport.ToInt(samplesPerSymbol * AnalysisSupport.Num<T>(2)));
        var starts = new List<int>();
        if (alignToRisingZero)
        {
            for (int i = 1; i < samples.Length && starts.Count < maxTraces; i++)
            {
                if (samples[i - 1] < T.Zero && samples[i] >= T.Zero)
                {
                    int start = i - span / 4;
                    if (start >= 0 && start + span < samples.Length)
                        starts.Add(start);
                }
            }
        }

        if (starts.Count == 0)
        {
            T step = samplesPerSymbol;
            for (T position = T.Zero; starts.Count < maxTraces; position += step)
            {
                int start = AnalysisSupport.ToInt(position);
                if (start + span >= samples.Length)
                    break;
                if (start >= 0)
                    starts.Add(start);
            }
        }

        var traces = new T[starts.Count, pointsPerTrace];
        var data = samples.ToArray();
        ComputingContextExecution.ForEach(context, 0, starts.Count, t =>
        {
            int start = starts[t];
            for (int p = 0; p < pointsPerTrace; p++)
            {
                T position = AnalysisSupport.Num<T>(start) + AnalysisSupport.Num<T>(p) * AnalysisSupport.Num<T>(span - 1) / AnalysisSupport.Num<T>(pointsPerTrace - 1);
                int left = AnalysisSupport.ToInt(T.Floor(position));
                int right = Math.Min(left + 1, data.Length - 1);
                left = Math.Clamp(left, 0, data.Length - 1);
                T frac = position - AnalysisSupport.Num<T>(left);
                traces[t, p] = data[left] + (data[right] - data[left]) * frac;
            }
        }, workPerItem: pointsPerTrace);

        return new EyeDiagramResult<T> { Traces = traces };
    }
}

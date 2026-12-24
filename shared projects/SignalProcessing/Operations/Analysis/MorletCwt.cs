using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Morlet continuous wavelet magnitudes, indexed as [time, scale].</summary>
/// <typeparam name="T">Floating-point type of the magnitudes, scales, and frequencies.</typeparam>
public sealed class MorletCwtResult<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Magnitude matrix, indexed as [time, scale].</summary>
    public T[,] Magnitudes { get; init; } = new T[0, 0];

    /// <summary>Scales used for each column.</summary>
    public T[] Scales { get; init; } = [];

    /// <summary>Approximate frequencies corresponding to <see cref="Scales"/>, in hertz.</summary>
    public T[] Frequencies { get; init; } = [];
}

/// <summary>Continuous wavelet transform with a Morlet wavelet.</summary>
public static class MorletCwt
{
    /// <summary>
    /// Computes continuous wavelet magnitudes with a Morlet wavelet.
    /// Independent scales follow <paramref name="context"/>.
    /// </summary>
    /// <param name="samples">Input samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="scaleCount">Number of logarithmically spaced scales.</param>
    /// <param name="minFrequency">Lowest analysis frequency in hertz. Zero or a negative value uses the sample rate divided by the sample count.</param>
    /// <param name="maxFrequency">Highest analysis frequency in hertz. Zero, a negative value, or a value above Nyquist uses half of Nyquist.</param>
    /// <param name="omega0">Morlet center frequency. The default is 6.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context.</param>
    /// <returns>Magnitudes, scales, and frequencies. Invalid input returns an empty result.</returns>
    public static MorletCwtResult<float> Transform(
        ReadOnlySpan<float> samples,
        float sampleRate,
        int scaleCount = 32,
        float minFrequency = 0f,
        float maxFrequency = 0f,
        float omega0 = 6f,
        ComputingContext? context = null)
        => Transform<float>(samples, sampleRate, scaleCount, minFrequency, maxFrequency, omega0, context);

    /// <summary>
    /// Computes continuous wavelet magnitudes with a Morlet wavelet.
    /// Scales are spaced logarithmically between the frequency limits. Each scale is correlated with a truncated complex Morlet wavelet, and the magnitude is stored.
    /// Independent scales follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the result.</typeparam>
    /// <param name="samples">Input samples. Fewer than four samples returns an empty result.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns an empty result.</param>
    /// <param name="scaleCount">Number of logarithmically spaced scales. A value below 1 returns an empty result.</param>
    /// <param name="minFrequency">Lowest analysis frequency in hertz. The default value 0 uses the sample rate divided by the sample count.</param>
    /// <param name="maxFrequency">Highest analysis frequency in hertz. The default value 0, or a value above Nyquist, uses half of Nyquist.</param>
    /// <param name="omega0">Morlet center frequency. The default value 0 is treated as 6.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context.</param>
    /// <returns>Magnitudes, scales, and frequencies.</returns>
    public static MorletCwtResult<T> Transform<T>(
        ReadOnlySpan<T> samples,
        T sampleRate,
        int scaleCount = 32,
        T minFrequency = default,
        T maxFrequency = default,
        T omega0 = default,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = samples.Length;
        if (n < 4 || sampleRate <= T.Zero || scaleCount < 1)
            return new MorletCwtResult<T>();

        if (omega0 == default)
            omega0 = AnalysisSupport.Num<T>(6);
        T nyquist = sampleRate / AnalysisSupport.Num<T>(2);
        if (maxFrequency <= T.Zero || maxFrequency > nyquist)
            maxFrequency = nyquist * AnalysisSupport.Num<T>(0.5);
        if (minFrequency <= T.Zero)
            minFrequency = sampleRate / AnalysisSupport.Num<T>(n);
        if (minFrequency >= maxFrequency)
            minFrequency = maxFrequency / AnalysisSupport.Num<T>(2);

        var scales = new T[scaleCount];
        var frequencies = new T[scaleCount];
        T logMin = T.Log(minFrequency);
        T logMax = T.Log(maxFrequency);
        for (int s = 0; s < scaleCount; s++)
        {
            T fraction = scaleCount == 1 ? T.Zero : AnalysisSupport.Num<T>(s) / AnalysisSupport.Num<T>(scaleCount - 1);
            T frequency = T.Exp(logMax + (logMin - logMax) * fraction);
            frequencies[s] = frequency;
            scales[s] = omega0 * sampleRate / ((T.Pi + T.Pi) * frequency);
        }

        var data = samples.ToArray();
        var magnitudes = new T[n, scaleCount];
        var columns = new T[scaleCount][];
        ComputingContextExecution.ForEach(context, 0, scaleCount, s =>
        {
            T scale = scales[s];
            int half = Math.Max(1, AnalysisSupport.ToInt(T.Ceiling(scale * AnalysisSupport.Num<T>(4))));
            int width = half * 2 + 1;
            var wr = new T[width];
            var wi = new T[width];
            T norm = T.One / T.Sqrt(scale);
            for (int k = 0; k < width; k++)
            {
                T t = AnalysisSupport.Num<T>(k - half) / scale;
                T gauss = T.Exp(AnalysisSupport.Num<T>(-0.5) * t * t);
                T angle = omega0 * t;
                wr[k] = norm * gauss * T.Cos(angle);
                wi[k] = norm * gauss * T.Sin(angle);
            }

            var column = new T[n];
            for (int t = 0; t < n; t++)
            {
                T sr = T.Zero;
                T si = T.Zero;
                for (int k = 0; k < width; k++)
                {
                    int index = t + k - half;
                    if ((uint)index >= (uint)n)
                        continue;
                    sr += data[index] * wr[k];
                    si += data[index] * wi[k];
                }

                column[t] = T.Sqrt(sr * sr + si * si);
            }

            columns[s] = column;
        }, workPerItem: (long)n * 16, minParallelCount: 2, parallelThreshold: 1024);

        for (int s = 0; s < scaleCount; s++)
        {
            T[] column = columns[s];
            for (int t = 0; t < n; t++)
                magnitudes[t, s] = column[t];
        }

        return new MorletCwtResult<T> { Magnitudes = magnitudes, Scales = scales, Frequencies = frequencies };
    }
}

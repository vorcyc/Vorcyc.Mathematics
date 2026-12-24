using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Per-bin spectrum occupancy.</summary>
/// <typeparam name="T">Floating-point type of the occupancy percentages and the frequencies.</typeparam>
public sealed class SpectrumOccupancyResult<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Occupancy percent for each one-sided bin.</summary>
    public T[] Percent { get; init; } = [];

    /// <summary>Bin frequencies in hertz, one per occupancy value.</summary>
    public T[] Frequencies { get; init; } = [];
}

/// <summary>Fraction of STFT frames whose power exceeds the noise floor plus a threshold.</summary>
public static class SpectrumOccupancy
{
    /// <summary>
    /// Estimates the percentage of short-time frames whose power exceeds the noise floor plus a threshold.
    /// </summary>
    /// <param name="samples">Input samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="windowSize">Frame length. Values below 16 are raised to 16.</param>
    /// <param name="hopSize">Hop between frames. Values below 1 are raised to 1.</param>
    /// <param name="thresholdDb">Threshold above the estimated noise floor, in decibels.</param>
    /// <param name="context">Execution policy for independent frames. Null uses the ambient context.</param>
    /// <returns>Occupancy percent and frequency for each one-sided bin.</returns>
    public static SpectrumOccupancyResult<float> Estimate(
        ReadOnlySpan<float> samples,
        float sampleRate,
        int windowSize = 256,
        int hopSize = 128,
        float thresholdDb = 6f,
        ComputingContext? context = null)
        => Estimate<float>(samples, sampleRate, windowSize, hopSize, thresholdDb, context);

    /// <summary>
    /// Estimates the percentage of short-time frames whose power exceeds the noise floor plus a threshold.
    /// Frames use a Hann window. The noise floor is the 20th percentile of sampled frame powers.
    /// Independent frames follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the result.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="windowSize">Frame length. Values below 16 are raised to 16.</param>
    /// <param name="hopSize">Hop between frames. Values below 1 are raised to 1.</param>
    /// <param name="thresholdDb">Threshold above the estimated noise floor, in decibels. The default value 0 is treated as 6.</param>
    /// <param name="context">Execution policy for independent frames. Null uses the ambient context.</param>
    /// <returns>Occupancy percent and frequency for each one-sided bin.</returns>
    public static SpectrumOccupancyResult<T> Estimate<T>(
        ReadOnlySpan<T> samples,
        T sampleRate,
        int windowSize = 256,
        int hopSize = 128,
        T thresholdDb = default,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (thresholdDb == default)
            thresholdDb = AnalysisSupport.Num<T>(6);

        int window = Math.Max(16, windowSize);
        int hop = Math.Max(1, hopSize);
        int frames = samples.Length >= window ? (samples.Length - window) / hop + 1 : 0;
        int fftSize = Math.Max(2, window).NextPowerOf2;
        int bins = fftSize / 2 + 1;
        var percent = new T[bins];
        var frequencies = new T[bins];
        T binHz = sampleRate / AnalysisSupport.Num<T>(fftSize);
        for (int b = 0; b < bins; b++)
            frequencies[b] = binHz * AnalysisSupport.Num<T>(b);
        if (frames < 1)
            return new SpectrumOccupancyResult<T> { Percent = percent, Frequencies = frequencies };

        AnalysisSupport.RequireFft<T>();
        var data = samples.ToArray();
        var powers = new T[frames][];
        bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, frames, fftSize);
        var fftContext = frameParallel ? SampleKernels.Nested(context, true) : context;

        void ComputeFrame(int frame)
        {
            var buffer = new T[fftSize];
            int pos = frame * hop;
            for (int k = 0; k < window; k++)
                buffer[k] = data[pos + k];
            AnalysisSupport.ApplyWindow(buffer.AsSpan(0, window), WindowType.Hann);
            var re = new T[bins];
            var im = new T[bins];
            AnalysisSupport.RealDirect(buffer, re, im, fftContext);
            var power = new T[bins];
            T inv = T.One / AnalysisSupport.Num<T>(fftSize);
            for (int b = 0; b < bins; b++)
                power[b] = (re[b] * re[b] + im[b] * im[b]) * inv;
            powers[frame] = power;
        }

        if (frameParallel)
            ComputingContextExecution.ForEach(context, 0, frames, ComputeFrame, workPerItem: fftSize);
        else
        {
            for (int frame = 0; frame < frames; frame++)
                ComputeFrame(frame);
        }

        int sampleCount = Math.Min(frames, 256);
        var sampled = new List<T>(sampleCount * bins);
        int stride = Math.Max(1, frames / sampleCount);
        for (int frame = 0; frame < frames && sampled.Count < sampleCount * bins; frame += stride)
            sampled.AddRange(powers[frame]);
        sampled.Sort();
        T floor = sampled.Count == 0 ? T.Zero : sampled[Math.Clamp(sampled.Count / 5, 0, sampled.Count - 1)];
        T relative = AnalysisSupport.Num<T>(1e-10);
        if (floor < relative)
            floor = relative;
        T threshold = floor * T.Pow(AnalysisSupport.Num<T>(10), thresholdDb / AnalysisSupport.Num<T>(10));

        for (int b = 0; b < bins; b++)
        {
            int hits = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                if (powers[frame][b] > threshold)
                    hits++;
            }

            percent[b] = AnalysisSupport.Num<T>(100) * AnalysisSupport.Num<T>(hits) / AnalysisSupport.Num<T>(frames);
        }

        return new SpectrumOccupancyResult<T> { Percent = percent, Frequencies = frequencies };
    }
}

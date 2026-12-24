namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;


/// <summary>Result of <see cref="KalmanTrend{T}.Filter"/> and <see cref="KalmanTrend{T}.Smooth"/>. Arrays are in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class KalmanTrendResult<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    internal KalmanTrendResult(T[] level, T[]? slope, T[]? stdDev, T[]? standardizedInnovation, T measurementVariance, T processVariance, int missingCount, int rejectedCount, int breakCount, bool isSmoothed)
    {
        Level = level;
        Slope = slope;
        StdDev = stdDev;
        StandardizedInnovation = standardizedInnovation;
        MeasurementVariance = measurementVariance;
        ProcessVariance = processVariance;
        MissingCount = missingCount;
        RejectedCount = rejectedCount;
        BreakCount = breakCount;
        IsSmoothed = isSmoothed;
    }

    /// <summary>Gets the level estimate.</summary>
    public T[] Level { get; }

    /// <summary>Gets the slope estimate, or null when it was not requested.</summary>
    public T[]? Slope { get; }

    /// <summary>Gets the standard deviation of the level, or null when it was not requested.</summary>
    public T[]? StdDev { get; }

    /// <summary>Gets the standardized innovations, or null when they were not requested.</summary>
    public T[]? StandardizedInnovation { get; }

    /// <summary>Gets the measurement variance used by the recursion, in <typeparamref name="T"/>.</summary>
    public T MeasurementVariance { get; }

    /// <summary>Gets the process variance, the ratio times <see cref="MeasurementVariance"/>.</summary>
    public T ProcessVariance { get; }

    /// <summary>Gets the number of samples that were not finite.</summary>
    public int MissingCount { get; }

    /// <summary>Gets the number of samples the gate rejected.</summary>
    public int RejectedCount { get; }

    /// <summary>Gets the number of breaks.</summary>
    public int BreakCount { get; }

    /// <summary>Gets whether <see cref="Level"/> is the smoothed estimate.</summary>
    public bool IsSmoothed { get; }
}


/// <summary>Kalman trend filter and smoother whose covariance stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public static class KalmanTrend<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Runs the causal filter. The covariance stays in <typeparamref name="T"/>. A variance of zero estimates a scale from the signal power.</summary>
    public static KalmanTrendResult<T> Filter(ReadOnlySpan<T> samples, KalmanTrendModel model, T processToMeasurementRatio, T measurementVariance = default, T gateSigma = default, KalmanTrendOutputs outputs = KalmanTrendOutputs.None)
    {
        Check(model, processToMeasurementRatio, measurementVariance, gateSigma);
        var variance = Resolve(samples, measurementVariance);
        var core = new KalmanTrendCore<T>(model, processToMeasurementRatio, variance, gateSigma);
        var level = new T[samples.Length];
        var slope = core.IsTrend && (outputs & KalmanTrendOutputs.Slope) != 0 ? new T[samples.Length] : null;
        var stdDev = (outputs & KalmanTrendOutputs.StdDev) != 0 ? new T[samples.Length] : null;
        var innovation = (outputs & KalmanTrendOutputs.StandardizedInnovation) != 0 ? new T[samples.Length] : null;
        var first = FirstFinite(samples);
        if (first < 0)
        {
            for (var t = 0; t < level.Length; t++)
                Write(T.NaN, T.NaN, T.NaN, T.NaN, level, slope, stdDev, innovation, t);
            return new KalmanTrendResult<T>(level, slope, stdDev, innovation, variance, processToMeasurementRatio * variance, level.Length, 0, 0, false);
        }

        for (var t = 0; t < first; t++)
            Write(T.NaN, T.NaN, T.NaN, T.NaN, level, slope, stdDev, innovation, t);

        var state = default(KalmanTrendState<T>);
        core.Init(ref state, samples[first]);
        int missing = first, rejected = 0, breaks = 0;
        for (var t = first; t < samples.Length; t++)
        {
            var x = samples[t];
            var finite = T.IsFinite(x);
            core.Step(ref state, x, finite, out var step);
            Count(step.Flags, ref missing, ref rejected, ref breaks);
            Write(state.X.Level, state.X.Slope, Deviation(state.X.P00), finite ? step.Innovation / T.Sqrt(step.Variance) : T.NaN, level, slope, stdDev, innovation, t);
        }

        return new KalmanTrendResult<T>(level, slope, stdDev, innovation, variance, processToMeasurementRatio * variance, missing, rejected, breaks, false);
    }

    /// <summary>Runs the filter forwards and the smoother backwards. The blocks stay in time order.</summary>
    public static KalmanTrendResult<T> Smooth(ReadOnlySpan<T> samples, KalmanTrendModel model, T processToMeasurementRatio, T measurementVariance = default, T gateSigma = default, KalmanTrendOutputs outputs = KalmanTrendOutputs.None)
    {
        Check(model, processToMeasurementRatio, measurementVariance, gateSigma);
        var n = samples.Length;
        var variance = Resolve(samples, measurementVariance);
        var core = new KalmanTrendCore<T>(model, processToMeasurementRatio, variance, gateSigma);
        var level = new T[n];
        var slope = core.IsTrend && (outputs & KalmanTrendOutputs.Slope) != 0 ? new T[n] : null;
        var stdDev = (outputs & KalmanTrendOutputs.StdDev) != 0 ? new T[n] : null;
        var innovation = (outputs & KalmanTrendOutputs.StandardizedInnovation) != 0 ? new T[n] : null;
        var first = FirstFinite(samples);
        if (first < 0)
        {
            for (var t = 0; t < n; t++)
                Write(T.NaN, T.NaN, T.NaN, T.NaN, level, slope, stdDev, innovation, t);
            return new KalmanTrendResult<T>(level, slope, stdDev, innovation, variance, processToMeasurementRatio * variance, n, 0, 0, true);
        }

        var blocks = (n + KalmanTrendFp32.BlockSize - 1) / KalmanTrendFp32.BlockSize;
        var checkpoints = new KalmanTrendState<T>[blocks];
        var state = default(KalmanTrendState<T>);
        core.Init(ref state, samples[first]);
        int missing = 0, rejected = 0, breaks = 0;
        for (var t = 0; t < n; t++)
        {
            if (t % KalmanTrendFp32.BlockSize == 0)
                checkpoints[t / KalmanTrendFp32.BlockSize] = state;
            var x = samples[t];
            var finite = T.IsFinite(x);
            core.Step(ref state, x, finite, out var step);
            Count(step.Flags, ref missing, ref rejected, ref breaks);
            if (innovation is not null)
                innovation[t] = finite ? step.Innovation / T.Sqrt(step.Variance) : T.NaN;
        }

        var wantStd = stdDev is not null;
        var filtered = new KalmanTrendMoments<T>[KalmanTrendFp32.BlockSize];
        var predicted = new KalmanTrendMoments<T>[KalmanTrendFp32.BlockSize];
        KalmanTrendMoments<T> smoothedNext = default, predictedAfterBlock = default;
        for (var b = blocks - 1; b >= 0; b--)
        {
            var start = b * KalmanTrendFp32.BlockSize;
            var end = start + KalmanTrendFp32.BlockSize;
            if (end > n)
                end = n;
            var replay = checkpoints[b];
            for (var t = start; t < end; t++)
            {
                core.Step(ref replay, samples[t], T.IsFinite(samples[t]), out var step);
                filtered[t - start] = replay.X;
                predicted[t - start] = step.Predicted;
            }

            for (var t = end - 1; t >= start; t--)
            {
                KalmanTrendMoments<T> smoothed;
                if (t == n - 1)
                    smoothed = filtered[t - start];
                else
                {
                    var predictedNext = t + 1 < end ? predicted[t + 1 - start] : predictedAfterBlock;
                    core.Smooth(in filtered[t - start], in predictedNext, in smoothedNext, wantStd, out smoothed);
                }

                level[t] = smoothed.Level;
                if (slope is not null)
                    slope[t] = smoothed.Slope;
                if (stdDev is not null)
                    stdDev[t] = Deviation(smoothed.P00);
                smoothedNext = smoothed;
            }

            predictedAfterBlock = predicted[0];
        }

        return new KalmanTrendResult<T>(level, slope, stdDev, innovation, variance, processToMeasurementRatio * variance, missing, rejected, breaks, true);
    }

    private static void Check(KalmanTrendModel model, T ratio, T measurementVariance, T gateSigma)
    {
        KalmanTrendFp32.CheckModel(model);
        if (!(T.IsFinite(ratio) && ratio > T.Zero))
            throw new ArgumentOutOfRangeException(nameof(ratio), ratio, "The ratio must be a positive finite number.");
        if (!(T.IsNaN(measurementVariance) || (T.IsFinite(measurementVariance) && measurementVariance >= T.Zero)))
            throw new ArgumentOutOfRangeException(nameof(measurementVariance), measurementVariance, "The measurement variance must be NaN or 0 (estimate it) or a positive finite number.");
        if (!(gateSigma == T.Zero || (T.IsFinite(gateSigma) && gateSigma >= T.One)))
            throw new ArgumentOutOfRangeException(nameof(gateSigma), gateSigma, "The gate must be 0 (no gate) or at least 1 standard deviation.");
    }

    /// <summary>Robust measurement-noise variance. Zero when fewer than three finite differences exist.</summary>
    public static T EstimateMeasurementVariance(ReadOnlySpan<T> samples)
    {
        var n = samples.Length;
        if (n < 4)
            return T.Zero;

        var stride = (n - 1) / 100_000;
        if (stride < 1)
            stride = 1;
        var differences = new T[(n - 1 + stride - 1) / stride];
        var count = 0;
        for (var i = 0; i + 1 < n; i += stride)
        {
            var a = samples[i];
            var b = samples[i + 1];
            if (T.IsFinite(a) && T.IsFinite(b))
                differences[count++] = b - a;
        }

        if (count < 3)
            return T.Zero;

        var d = differences.AsSpan(0, count);
        var mean = T.Zero;
        var m2 = T.Zero;
        for (var i = 0; i < count; i++)
        {
            var delta = d[i] - mean;
            mean += delta / T.CreateTruncating(i + 1);
            m2 += delta * (d[i] - mean);
        }

        d.Sort();
        var median = Median(d);
        for (var i = 0; i < count; i++)
            d[i] = T.Abs(d[i] - median);
        d.Sort();
        var half = T.CreateTruncating(2);
        var sigma = T.CreateTruncating(1.4826) * Median(d);
        var variance = sigma * sigma / half;
        return variance > T.Zero ? variance : m2 / T.CreateTruncating(count - 1) / half;
    }

    private static T Median(ReadOnlySpan<T> sorted)
    {
        var n = sorted.Length;
        return (n & 1) == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / T.CreateTruncating(2);
    }

    private static T Resolve(ReadOnlySpan<T> samples, T measurementVariance)
    {
        if (measurementVariance > T.Zero)
            return measurementVariance;
        var estimate = EstimateMeasurementVariance(samples);
        if (estimate > T.Zero && T.IsFinite(estimate))
            return estimate;
        var sum = T.Zero;
        var count = 0;
        foreach (var value in samples)
        {
            if (T.IsFinite(value))
            {
                sum += value * value;
                count++;
            }
        }
        var power = count > 0 ? sum / T.CreateTruncating(count) : T.Zero;
        var floor = AdaptiveArgument.Representable<T>(1e-12);
        return power > T.Zero && T.IsFinite(power) ? floor * power : T.One;
    }

    private static T Deviation(T variance) => T.Sqrt(T.Max(T.Zero, variance));

    private static int FirstFinite(ReadOnlySpan<T> samples)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            if (T.IsFinite(samples[i]))
                return i;
        }
        return -1;
    }

    private static void Write(T levelValue, T slopeValue, T stdDevValue, T innovationValue, T[] level, T[]? slope, T[]? stdDev, T[]? innovation, int t)
    {
        level[t] = levelValue;
        if (slope is not null)
            slope[t] = slopeValue;
        if (stdDev is not null)
            stdDev[t] = stdDevValue;
        if (innovation is not null)
            innovation[t] = innovationValue;
    }

    private static void Count(KalmanTrendStepFlags flags, ref int missing, ref int rejected, ref int breaks)
    {
        if ((flags & KalmanTrendStepFlags.Missing) != 0)
            missing++;
        if ((flags & KalmanTrendStepFlags.Rejected) != 0)
            rejected++;
        if ((flags & KalmanTrendStepFlags.Break) != 0)
            breaks++;
    }
}

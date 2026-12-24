using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>Bootstrap and jackknife estimates, and missing-value handling.</summary>
public static class Resampling
{
    /// <summary>Computes a percentile bootstrap confidence interval.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="statistic">Statistic evaluated on each resample.</param>
    /// <param name="replicates">Number of bootstrap replicates.</param>
    /// <param name="confidenceLevel">Confidence level in (0, 1).</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <returns>The lower and upper confidence bounds.</returns>
    public static (T Lower, T Upper) BootstrapConfidenceInterval<T>(
        T[] sample,
        Func<T[], T> statistic,
        int replicates = 200,
        double confidenceLevel = 0.95,
        int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(statistic);
        if (sample.Length == 0)
            throw new ArgumentException("The sample must not be empty.", nameof(sample));
        if (replicates < 2)
            throw new ArgumentOutOfRangeException(nameof(replicates));

        var random = new System.Random(seed);
        var estimates = new T[replicates];
        var resample = new T[sample.Length];
        for (int r = 0; r < replicates; r++)
        {
            int[] indices = EnsembleHelpers.CreateBootstrapIndices(sample.Length, random);
            for (int i = 0; i < indices.Length; i++)
                resample[i] = sample[indices[i]];
            estimates[r] = statistic(resample);
        }

        Array.Sort(estimates);
        double alpha = (1 - confidenceLevel) / 2;
        int lower = Math.Clamp((int)Math.Floor(alpha * (replicates - 1)), 0, replicates - 1);
        int upper = Math.Clamp((int)Math.Ceiling((1 - alpha) * (replicates - 1)), 0, replicates - 1);
        return (estimates[lower], estimates[upper]);
    }

    /// <summary>Computes the jackknife estimate, bias, and variance of a statistic.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="statistic">Statistic evaluated on the full sample and on each leave-one-out sample.</param>
    /// <returns>The bias-corrected estimate, the jackknife bias, and the jackknife variance.</returns>
    public static (T Estimate, T Bias, T Variance) Jackknife<T>(T[] sample, Func<T[], T> statistic)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(sample);
        ArgumentNullException.ThrowIfNull(statistic);
        if (sample.Length < 2)
            throw new ArgumentException("Jackknife needs at least two values.", nameof(sample));

        int n = sample.Length;
        T full = statistic(sample);
        var leave = new T[n];
        var reduced = new T[n - 1];
        T sum = T.Zero;
        for (int omitted = 0; omitted < n; omitted++)
        {
            int cursor = 0;
            for (int i = 0; i < n; i++)
            {
                if (i == omitted)
                    continue;
                reduced[cursor++] = sample[i];
            }

            leave[omitted] = statistic(reduced);
            sum += leave[omitted];
        }

        T mean = sum / T.CreateChecked(n);
        T bias = T.CreateChecked(n - 1) * (mean - full);
        T variance = T.Zero;
        for (int i = 0; i < n; i++)
            variance += (leave[i] - mean) * (leave[i] - mean);
        variance *= T.CreateChecked(n - 1) / T.CreateChecked(n);
        return (full - bias, bias, variance);
    }

    /// <summary>Returns the indices of NaN values.</summary>
    /// <typeparam name="T">Floating-point type of the values.</typeparam>
    /// <param name="values">Values to inspect.</param>
    /// <returns>Indices whose values are NaN.</returns>
    public static int[] FindMissing<T>(ReadOnlySpan<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        var indices = new List<int>();
        for (int i = 0; i < values.Length; i++)
        {
            if (T.IsNaN(values[i]))
                indices.Add(i);
        }

        return indices.ToArray();
    }

    /// <summary>Returns the values that are not NaN.</summary>
    /// <typeparam name="T">Floating-point type of the values.</typeparam>
    /// <param name="values">Values to filter.</param>
    /// <returns>Values other than NaN, in the original order.</returns>
    public static T[] RemoveMissing<T>(ReadOnlySpan<T> values)
        where T : struct, IFloatingPointIeee754<T>
    {
        var kept = new List<T>();
        for (int i = 0; i < values.Length; i++)
        {
            if (!T.IsNaN(values[i]))
                kept.Add(values[i]);
        }

        return kept.ToArray();
    }

    /// <summary>Replaces NaN values with a fill value.</summary>
    /// <typeparam name="T">Floating-point type of the values.</typeparam>
    /// <param name="values">Values to fill.</param>
    /// <param name="fill">Replacement for each NaN. When omitted, the mean of the observed values is used.</param>
    /// <returns>A copy with missing values replaced.</returns>
    public static T[] FillMissing<T>(ReadOnlySpan<T> values, T? fill = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T replacement;
        if (fill.HasValue)
        {
            replacement = fill.Value;
        }
        else
        {
            T sum = T.Zero;
            int count = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (T.IsNaN(values[i]))
                    continue;
                sum += values[i];
                count++;
            }

            replacement = count == 0 ? T.Zero : sum / T.CreateChecked(count);
        }

        var result = new T[values.Length];
        for (int i = 0; i < values.Length; i++)
            result[i] = T.IsNaN(values[i]) ? replacement : values[i];
        return result;
    }
}

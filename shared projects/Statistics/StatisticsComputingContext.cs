using System.Numerics;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>
/// <see cref="ComputingContext"/>-aware statistics entry points.
/// </summary>
public static partial class Basic
{
    /// <summary>
    /// Sum with optional execution policy.
    /// </summary>
    public static float Sum(this Span<float> values, ComputingContext? context)
    {
        if (values.IsEmpty)
            throw new ArgumentException("Data span cannot be empty.");

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsSum) switch
        {
            CpuExecutionMode.Normal => Sum_Normal(values),
            CpuExecutionMode.Parallel => Sum_Parallel(values, context),
            _ => Sum_Simd(values)
        };
    }

    /// <summary>
    /// Sum with optional execution policy.
    /// </summary>
    public static double Sum(this Span<double> values, ComputingContext? context)
    {
        if (values.IsEmpty)
            throw new ArgumentException("Data span cannot be empty.");

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsSum) switch
        {
            CpuExecutionMode.Normal => Sum_Normal(values),
            CpuExecutionMode.Parallel => Sum_Parallel(values, context),
            _ => Sum_Simd(values)
        };
    }

    /// <summary>
    /// Sum with optional execution policy.
    /// </summary>
    public static T Sum<T>(this Span<T> values, ComputingContext? context)
        where T : INumber<T>
    {
        if (values.IsEmpty)
            throw new ArgumentException("Span cannot be empty.", nameof(values));

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsSum) switch
        {
            CpuExecutionMode.Normal => Sum_Normal(values),
            CpuExecutionMode.Parallel => Sum_Parallel(values, context),
            _ => Sum_Simd(values)
        };
    }

    /// <summary>
    /// Average with optional execution policy.
    /// </summary>
    public static float Average(this Span<float> values, ComputingContext? context)
        => values.Sum(context) / values.Length;

    /// <summary>
    /// Average with optional execution policy.
    /// </summary>
    public static double Average(this Span<double> values, ComputingContext? context)
        => values.Sum(context) / values.Length;

    /// <summary>
    /// Sample variance with optional execution policy.
    /// </summary>
    public static (float average, float variance) Variance(this Span<float> values, ComputingContext? context)
    {
        if (values.IsEmpty)
        {
            throw new ArgumentException("Data span cannot be empty.");
        }

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsVariance) switch
        {
            CpuExecutionMode.Normal => Variance_Normal(values),
            CpuExecutionMode.Parallel => Variance_Parallel(values, context),
            _ => Variance_Simd(values)
        };
    }

    /// <summary>
    /// Sample variance with optional execution policy.
    /// </summary>
    public static (double average, double variance) Variance(this Span<double> values, ComputingContext? context)
    {
        if (values.IsEmpty)
        {
            throw new ArgumentException("Data span cannot be empty.");
        }

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsVariance) switch
        {
            CpuExecutionMode.Normal => Variance_Normal(values),
            CpuExecutionMode.Parallel => Variance_Parallel(values, context),
            _ => Variance_Simd(values)
        };
    }

    /// <summary>
    /// Standard deviation with optional execution policy.
    /// </summary>
    public static float StandardDeviation(this Span<float> values, ComputingContext? context)
    {
        var (_, variance) = values.Variance(context);
        return MathF.Sqrt(variance);
    }

    /// <summary>
    /// Standard deviation with optional execution policy.
    /// </summary>
    public static double StandardDeviation(this Span<double> values, ComputingContext? context)
    {
        var (_, variance) = values.Variance(context);
        return Math.Sqrt(variance);
    }

    private static float Sum_Normal(ReadOnlySpan<float> values)
    {
        float sum = 0f;
        for (var i = 0; i < values.Length; i++)
        {
            sum += values[i];
        }

        return sum;
    }

    private static double Sum_Normal(ReadOnlySpan<double> values)
    {
        double sum = 0d;
        for (var i = 0; i < values.Length; i++)
        {
            sum += values[i];
        }

        return sum;
    }

    private static float Sum_Parallel(ReadOnlySpan<float> values, ComputingContext? context)
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new float[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = Sum_Simd(data.AsSpan(start, end - start));
        });

        float sum = 0f;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    private static double Sum_Parallel(ReadOnlySpan<double> values, ComputingContext? context)
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new double[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = Sum_Simd(data.AsSpan(start, end - start));
        });

        double sum = 0d;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    private static float SumSquaredDeviations_Normal(ReadOnlySpan<float> values, float mean)
    {
        float sum = 0f;
        for (var i = 0; i < values.Length; i++)
        {
            float diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static double SumSquaredDeviations_Normal(ReadOnlySpan<double> values, double mean)
    {
        double sum = 0d;
        for (var i = 0; i < values.Length; i++)
        {
            double diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static float SumSquaredDeviations_Parallel(ReadOnlySpan<float> values, float mean, ComputingContext? context)
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new float[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = SumSquaredDeviations_Simd(data.AsSpan(start, end - start), mean);
        });

        float sum = 0f;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    private static double SumSquaredDeviations_Parallel(ReadOnlySpan<double> values, double mean, ComputingContext? context)
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new double[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = SumSquaredDeviations_Simd(data.AsSpan(start, end - start), mean);
        });

        double sum = 0d;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    /// <summary>
    /// Average with optional execution policy (floating-point types).
    /// </summary>
    public static T Average<T>(this Span<T> values, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        if (values.IsEmpty)
        {
            throw new ArgumentException("Data span cannot be empty.");
        }

        return Sum(values, context) / T.CreateChecked(values.Length);
    }

    /// <summary>
    /// Sample variance with optional execution policy (floating-point types).
    /// </summary>
    public static (T average, T variance) Variance<T>(this Span<T> values, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        if (values.IsEmpty)
        {
            throw new ArgumentException("Data span cannot be empty.");
        }

        return ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsVariance) switch
        {
            CpuExecutionMode.Normal => Variance_Normal(values),
            CpuExecutionMode.Parallel => Variance_Parallel(values, context),
            _ => Variance_Simd(values)
        };
    }

    /// <summary>
    /// Standard deviation with optional execution policy (floating-point types).
    /// </summary>
    public static T StandardDeviation<T>(this Span<T> values, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        var (_, variance) = values.Variance(context);
        return T.Sqrt(variance);
    }

    private static T Sum_Normal<T>(ReadOnlySpan<T> values)
        where T : INumber<T>
    {
        T sum = T.Zero;
        for (var i = 0; i < values.Length; i++)
        {
            sum += values[i];
        }

        return sum;
    }

    private static T Sum_Parallel<T>(ReadOnlySpan<T> values, ComputingContext? context)
        where T : INumber<T>
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = Sum_Simd(data.AsSpan(start, end - start));
        });

        T sum = T.Zero;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    private static T SumSquaredDeviations_Normal<T>(ReadOnlySpan<T> values, T mean)
        where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (var i = 0; i < values.Length; i++)
        {
            T diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static T SumSquaredDeviations_Parallel<T>(ReadOnlySpan<T> values, T mean, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        var data = Materialize(values);
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = SumSquaredDeviations_Simd(data.AsSpan(start, end - start), mean);
        });

        T sum = T.Zero;
        for (var i = 0; i < partials.Length; i++)
        {
            sum += partials[i];
        }

        return sum;
    }

    /// <summary>
    /// Weighted average with optional execution policy (floating-point types).
    /// </summary>
    public static T WeightedAverage<T>(ReadOnlySpan<T> values, ReadOnlySpan<T> weights, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        if (values.Length != weights.Length || values.IsEmpty)
        {
            throw new ArgumentException("Values and weights must have the same non-zero length.");
        }

        T weightedSum = T.Zero;
        T weightTotal = T.Zero;

        switch (ComputingContextExecution.ResolveKernelMode(context, values.Length, simdAvailable: true, key: DispatchKeys.StatsAverage))
        {
            case CpuExecutionMode.Parallel:
                (weightedSum, weightTotal) = WeightedAverage_Parallel(values, weights, context);
                break;
            case CpuExecutionMode.Simd:
                (weightedSum, weightTotal) = WeightedAverage_Simd(values, weights);
                break;
            default:
                (weightedSum, weightTotal) = WeightedAverage_Normal(values, weights);
                break;
        }

        if (weightTotal == T.Zero)
        {
            throw new ArgumentException("Sum of weights must be non-zero.");
        }

        return weightedSum / weightTotal;
    }

    internal static float Sum_Simd(ReadOnlySpan<float> values)
    {
        int length = values.Length;
        int simdLength = Vector<float>.Count;
        int remainder = length % simdLength;
        var sumVector = Vector<float>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
            sumVector += new Vector<float>(values.Slice(i, simdLength));
        float sum = 0f;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
            sum += values[i];
        return sum;
    }

    internal static double Sum_Simd(ReadOnlySpan<double> values)
    {
        int length = values.Length;
        int simdLength = Vector<double>.Count;
        int remainder = length % simdLength;
        var sumVector = Vector<double>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
            sumVector += new Vector<double>(values.Slice(i, simdLength));
        double sum = 0d;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
            sum += values[i];
        return sum;
    }

    internal static T Sum_Simd<T>(ReadOnlySpan<T> values)
        where T : INumber<T>
    {
        int length = values.Length;
        int simdLength = Vector<T>.Count;
        int remainder = length % simdLength;
        var sumVector = Vector<T>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
            sumVector += new Vector<T>(values.Slice(i, simdLength));
        T sum = T.Zero;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
            sum += values[i];
        return sum;
    }

    private static float SumSquaredDeviations_Simd(ReadOnlySpan<float> values, float mean)
    {
        int length = values.Length;
        int simdLength = Vector<float>.Count;
        int remainder = length % simdLength;
        var meanVector = new Vector<float>(mean);
        var sumVector = Vector<float>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
        {
            var diff = new Vector<float>(values.Slice(i, simdLength)) - meanVector;
            sumVector += diff * diff;
        }

        float sum = 0f;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
        {
            float diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static double SumSquaredDeviations_Simd(ReadOnlySpan<double> values, double mean)
    {
        int length = values.Length;
        int simdLength = Vector<double>.Count;
        int remainder = length % simdLength;
        var meanVector = new Vector<double>(mean);
        var sumVector = Vector<double>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
        {
            var diff = new Vector<double>(values.Slice(i, simdLength)) - meanVector;
            sumVector += diff * diff;
        }

        double sum = 0d;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
        {
            double diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static T SumSquaredDeviations_Simd<T>(ReadOnlySpan<T> values, T mean)
        where T : INumber<T>
    {
        int length = values.Length;
        int simdLength = Vector<T>.Count;
        int remainder = length % simdLength;
        var meanVector = new Vector<T>(mean);
        var sumVector = Vector<T>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
        {
            var diff = new Vector<T>(values.Slice(i, simdLength)) - meanVector;
            sumVector += diff * diff;
        }

        T sum = T.Zero;
        for (int j = 0; j < simdLength; j++)
            sum += sumVector[j];
        for (; i < length; i++)
        {
            T diff = values[i] - mean;
            sum += diff * diff;
        }

        return sum;
    }

    private static (float average, float variance) Variance_Normal(ReadOnlySpan<float> values)
    {
        float mean = Sum_Normal(values) / values.Length;
        return (mean, SumSquaredDeviations_Normal(values, mean) / (values.Length - 1));
    }

    private static (double average, double variance) Variance_Normal(ReadOnlySpan<double> values)
    {
        double mean = Sum_Normal(values) / values.Length;
        return (mean, SumSquaredDeviations_Normal(values, mean) / (values.Length - 1));
    }

    private static (T average, T variance) Variance_Normal<T>(ReadOnlySpan<T> values)
        where T : IFloatingPointIeee754<T>
    {
        T mean = Sum_Normal(values) / T.CreateChecked(values.Length);
        return (mean, SumSquaredDeviations_Normal(values, mean) / T.CreateChecked(values.Length - 1));
    }

    private static (float average, float variance) Variance_Simd(ReadOnlySpan<float> values)
    {
        float mean = Sum_Simd(values) / values.Length;
        return (mean, SumSquaredDeviations_Simd(values, mean) / (values.Length - 1));
    }

    private static (double average, double variance) Variance_Simd(ReadOnlySpan<double> values)
    {
        double mean = Sum_Simd(values) / values.Length;
        return (mean, SumSquaredDeviations_Simd(values, mean) / (values.Length - 1));
    }

    private static (T average, T variance) Variance_Simd<T>(ReadOnlySpan<T> values)
        where T : IFloatingPointIeee754<T>
    {
        T mean = Sum_Simd(values) / T.CreateChecked(values.Length);
        return (mean, SumSquaredDeviations_Simd(values, mean) / T.CreateChecked(values.Length - 1));
    }

    private static (float average, float variance) Variance_Parallel(ReadOnlySpan<float> values, ComputingContext? context)
    {
        float mean = Sum_Parallel(values, context) / values.Length;
        return (mean, SumSquaredDeviations_Parallel(values, mean, context) / (values.Length - 1));
    }

    private static (double average, double variance) Variance_Parallel(ReadOnlySpan<double> values, ComputingContext? context)
    {
        double mean = Sum_Parallel(values, context) / values.Length;
        return (mean, SumSquaredDeviations_Parallel(values, mean, context) / (values.Length - 1));
    }

    private static (T average, T variance) Variance_Parallel<T>(ReadOnlySpan<T> values, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        T mean = Sum_Parallel(values, context) / T.CreateChecked(values.Length);
        return (mean, SumSquaredDeviations_Parallel(values, mean, context) / T.CreateChecked(values.Length - 1));
    }

    private static (T weightedSum, T weightTotal) WeightedAverage_Normal<T>(ReadOnlySpan<T> values, ReadOnlySpan<T> weights)
        where T : IFloatingPointIeee754<T>
    {
        T weightedSum = T.Zero;
        T weightTotal = T.Zero;
        for (var i = 0; i < values.Length; i++)
        {
            weightedSum += values[i] * weights[i];
            weightTotal += weights[i];
        }

        return (weightedSum, weightTotal);
    }

    private static (T weightedSum, T weightTotal) WeightedAverage_Simd<T>(ReadOnlySpan<T> values, ReadOnlySpan<T> weights)
        where T : IFloatingPointIeee754<T>
    {
        int length = values.Length;
        int simdLength = Vector<T>.Count;
        int remainder = length % simdLength;
        var weighted = Vector<T>.Zero;
        var total = Vector<T>.Zero;
        int i = 0;
        for (; i < length - remainder; i += simdLength)
        {
            var value = new Vector<T>(values.Slice(i, simdLength));
            var weight = new Vector<T>(weights.Slice(i, simdLength));
            weighted += value * weight;
            total += weight;
        }

        T weightedSum = T.Zero;
        T weightTotal = T.Zero;
        for (int j = 0; j < simdLength; j++)
        {
            weightedSum += weighted[j];
            weightTotal += total[j];
        }

        for (; i < length; i++)
        {
            weightedSum += values[i] * weights[i];
            weightTotal += weights[i];
        }

        return (weightedSum, weightTotal);
    }

    private static (T weightedSum, T weightTotal) WeightedAverage_Parallel<T>(ReadOnlySpan<T> values, ReadOnlySpan<T> weights, ComputingContext? context)
        where T : IFloatingPointIeee754<T>
    {
        var valueData = values.ToArray();
        var weightData = weights.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partialWeighted = new T[workers];
        var partialWeights = new T[workers];
        int length = valueData.Length;
        int chunk = (length + workers - 1) / workers;
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
                return;
            int end = Math.Min(start + chunk, length);
            (partialWeighted[worker], partialWeights[worker]) = WeightedAverage_Simd(
                valueData.AsSpan(start, end - start),
                weightData.AsSpan(start, end - start));
        });

        T weightedSum = T.Zero;
        T weightTotal = T.Zero;
        for (var i = 0; i < workers; i++)
        {
            weightedSum += partialWeighted[i];
            weightTotal += partialWeights[i];
        }

        return (weightedSum, weightTotal);
    }

    private static T[] Materialize<T>(ReadOnlySpan<T> span) => span.ToArray();
}

public static partial class IComparableExtension
{
    /// <summary>
    /// Returns the maximum value using an optional execution policy.
    /// </summary>
    public static T CompareMax<T>(this Span<T> span, ComputingContext? context)
        where T : IComparable, IComparable<T>
    {
        if (span.IsEmpty)
        {
            throw new ArgumentException("Span cannot be empty.");
        }

        return ComputingContextExecution.ResolveKernelMode(context, span.Length, simdAvailable: false) switch
        {
            CpuExecutionMode.Parallel => CompareMax_Parallel(span, context),
            _ => CompareMax_Normal(span)
        };
    }

    /// <summary>
    /// Returns the minimum value using an optional execution policy.
    /// </summary>
    public static T CompareMin<T>(this Span<T> span, ComputingContext? context)
        where T : IComparable, IComparable<T>
    {
        if (span.IsEmpty)
        {
            throw new ArgumentException("Span cannot be empty.");
        }

        return ComputingContextExecution.ResolveKernelMode(context, span.Length, simdAvailable: false) switch
        {
            CpuExecutionMode.Parallel => CompareMin_Parallel(span, context),
            _ => CompareMin_Normal(span)
        };
    }

    private static T CompareMax_Normal<T>(ReadOnlySpan<T> span)
        where T : IComparable, IComparable<T>
    {
        T result = span[0];
        for (int i = 1; i < span.Length; i++)
        {
            if (span[i].GreaterThan(result))
                result = span[i];
        }

        return result;
    }

    private static T CompareMin_Normal<T>(ReadOnlySpan<T> span)
        where T : IComparable, IComparable<T>
    {
        T result = span[0];
        for (int i = 1; i < span.Length; i++)
        {
            if (span[i].LessThan(result))
                result = span[i];
        }

        return result;
    }

    private static T CompareMax_Parallel<T>(ReadOnlySpan<T> span, ComputingContext? context)
        where T : IComparable, IComparable<T>
    {
        var data = span.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = CompareMax_Normal(data.AsSpan(start, end - start));
        });

        T result = partials[0];
        for (var i = 1; i < partials.Length; i++)
        {
            if (partials[i].GreaterThan(result))
            {
                result = partials[i];
            }
        }

        return result;
    }

    private static T CompareMin_Parallel<T>(ReadOnlySpan<T> span, ComputingContext? context)
        where T : IComparable, IComparable<T>
    {
        var data = span.ToArray();
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        var partials = new T[workers];
        int length = data.Length;
        int chunk = (length + workers - 1) / workers;

        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= length)
            {
                return;
            }

            int end = Math.Min(start + chunk, length);
            partials[worker] = CompareMin_Normal(data.AsSpan(start, end - start));
        });

        T result = partials[0];
        for (var i = 1; i < partials.Length; i++)
        {
            if (partials[i].LessThan(result))
            {
                result = partials[i];
            }
        }

        return result;
    }
}

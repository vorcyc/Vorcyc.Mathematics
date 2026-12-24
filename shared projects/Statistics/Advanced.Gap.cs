using System.Numerics;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>Result of a two-way analysis of variance.</summary>
/// <typeparam name="T">Floating-point type of the statistics.</typeparam>
/// <param name="FactorA">F statistic of the first factor.</param>
/// <param name="FactorB">F statistic of the second factor.</param>
/// <param name="Interaction">F statistic of the interaction.</param>
/// <param name="FactorAPValue">P-value of the first factor.</param>
/// <param name="FactorBPValue">P-value of the second factor.</param>
/// <param name="InteractionPValue">P-value of the interaction.</param>
public readonly record struct TwoWayAnovaResult<T>(
    T FactorA,
    T FactorB,
    T Interaction,
    T FactorAPValue,
    T FactorBPValue,
    T InteractionPValue)
    where T : IFloatingPointIeee754<T>;

public static partial class Advanced
{
    /// <summary>Performs a one-sample z-test with a known population standard deviation.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="populationMean">Mean under the null hypothesis.</param>
    /// <param name="populationStdDev">Known population standard deviation.</param>
    /// <param name="context">Execution policy. The mean stays a sequential reduction so the summation order is unchanged. Null uses the ambient context.</param>
    /// <returns>The z statistic, the two-sided p-value, and degrees of freedom equal to the sample size minus one.</returns>
    public static HypothesisTestResult<T> ZTest<T>(ReadOnlySpan<T> sample, T populationMean, T populationStdDev, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        if (sample.Length < 1)
            throw new ArgumentException("The sample must contain at least one value.", nameof(sample));
        if (populationStdDev <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(populationStdDev));

        var parts = new T[sample.Length];
        var source = sample.ToArray();
        ComputingContextExecution.ForEach(context, 0, source.Length, i => parts[i] = source[i], workPerItem: 1);
        T mean = T.Zero;
        for (int i = 0; i < parts.Length; i++)
            mean += parts[i];
        mean /= T.CreateChecked(parts.Length);
        T statistic = (mean - populationMean) / (populationStdDev / T.Sqrt(T.CreateChecked(sample.Length)));
        T pValue = T.CreateChecked(StatisticalMath.NormalTwoTailP(double.CreateChecked(statistic)));
        return new HypothesisTestResult<T>(statistic, pValue, sample.Length - 1);
    }

    /// <summary>Performs a two-way analysis of variance with interaction.</summary>
    /// <typeparam name="T">Floating-point type of the observations.</typeparam>
    /// <param name="values">Observations.</param>
    /// <param name="factorA">Level index of the first factor for each observation.</param>
    /// <param name="factorB">Level index of the second factor for each observation.</param>
    /// <param name="context">Execution policy for independent residual contributions. Null uses the ambient context. Cell accumulation stays sequential.</param>
    /// <returns>F statistics and p-values for both factors and their interaction.</returns>
    public static TwoWayAnovaResult<T> TwoWayAnova<T>(ReadOnlySpan<T> values, ReadOnlySpan<int> factorA, ReadOnlySpan<int> factorB, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        if (values.Length != factorA.Length || values.Length != factorB.Length || values.Length == 0)
            throw new ArgumentException("Values and factor labels must have the same positive length.");

        int levelsA = 0, levelsB = 0;
        for (int i = 0; i < values.Length; i++)
        {
            levelsA = Math.Max(levelsA, factorA[i] + 1);
            levelsB = Math.Max(levelsB, factorB[i] + 1);
        }

        var cellSum = new T[levelsA, levelsB];
        var cellCount = new int[levelsA, levelsB];
        var sumA = new T[levelsA];
        var sumB = new T[levelsB];
        var countA = new int[levelsA];
        var countB = new int[levelsB];
        T grand = T.Zero;
        for (int i = 0; i < values.Length; i++)
        {
            int a = factorA[i], b = factorB[i];
            cellSum[a, b] += values[i];
            cellCount[a, b]++;
            sumA[a] += values[i];
            sumB[b] += values[i];
            countA[a]++;
            countB[b]++;
            grand += values[i];
        }

        T grandMean = grand / T.CreateChecked(values.Length);
        T ssA = T.Zero, ssB = T.Zero, ssCells = T.Zero, ssError = T.Zero;
        for (int a = 0; a < levelsA; a++)
        {
            if (countA[a] == 0)
                continue;
            T mean = sumA[a] / T.CreateChecked(countA[a]);
            ssA += T.CreateChecked(countA[a]) * (mean - grandMean) * (mean - grandMean);
        }

        for (int b = 0; b < levelsB; b++)
        {
            if (countB[b] == 0)
                continue;
            T mean = sumB[b] / T.CreateChecked(countB[b]);
            ssB += T.CreateChecked(countB[b]) * (mean - grandMean) * (mean - grandMean);
        }

        for (int a = 0; a < levelsA; a++)
        {
            for (int b = 0; b < levelsB; b++)
            {
                if (cellCount[a, b] == 0)
                    continue;
                T mean = cellSum[a, b] / T.CreateChecked(cellCount[a, b]);
                ssCells += T.CreateChecked(cellCount[a, b]) * (mean - grandMean) * (mean - grandMean);
            }
        }

        var residuals = new T[values.Length];
        var sample = values.ToArray();
        var labelsA = factorA.ToArray();
        var labelsB = factorB.ToArray();
        ComputingContextExecution.ForEach(context, 0, sample.Length, i =>
        {
            int a = labelsA[i], b = labelsB[i];
            T mean = cellSum[a, b] / T.CreateChecked(cellCount[a, b]);
            residuals[i] = (sample[i] - mean) * (sample[i] - mean);
        }, workPerItem: 1);
        for (int i = 0; i < residuals.Length; i++)
            ssError += residuals[i];

        T ssAB = ssCells - ssA - ssB;
        int dfA = Math.Max(levelsA - 1, 1);
        int dfB = Math.Max(levelsB - 1, 1);
        int dfAB = Math.Max(dfA * dfB, 1);
        int dfError = Math.Max(values.Length - levelsA * levelsB, 1);
        T msError = ssError / T.CreateChecked(dfError);
        T fA = msError == T.Zero ? T.Zero : (ssA / T.CreateChecked(dfA)) / msError;
        T fB = msError == T.Zero ? T.Zero : (ssB / T.CreateChecked(dfB)) / msError;
        T fAB = msError == T.Zero ? T.Zero : (ssAB / T.CreateChecked(dfAB)) / msError;
        return new TwoWayAnovaResult<T>(
            fA,
            fB,
            fAB,
            T.CreateChecked(StatisticalMath.FSurvival(double.CreateChecked(fA), dfA, dfError)),
            T.CreateChecked(StatisticalMath.FSurvival(double.CreateChecked(fB), dfB, dfError)),
            T.CreateChecked(StatisticalMath.FSurvival(double.CreateChecked(fAB), dfAB, dfError)));
    }

    /// <summary>Performs a one-sample Kolmogorov-Smirnov test against a cumulative distribution.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="cdf">Cumulative distribution under the null hypothesis.</param>
    /// <param name="context">Execution policy for independent distribution evaluations. Null uses the ambient context. Sorting stays sequential.</param>
    /// <returns>The Kolmogorov-Smirnov statistic, an approximate p-value, and the sample size.</returns>
    public static HypothesisTestResult<T> KolmogorovSmirnovTest<T>(ReadOnlySpan<T> sample, Func<T, T> cdf, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        if (sample.Length == 0)
            throw new ArgumentException("The sample must not be empty.", nameof(sample));
        ArgumentNullException.ThrowIfNull(cdf);

        var sorted = sample.ToArray();
        Array.Sort(sorted);
        T statistic = T.Zero;
        int n = sorted.Length;
        var deviations = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            T theoretical = cdf(sorted[i]);
            T upper = T.CreateChecked(i + 1) / T.CreateChecked(n);
            T lower = T.CreateChecked(i) / T.CreateChecked(n);
            deviations[i] = T.Max(T.Abs(upper - theoretical), T.Abs(theoretical - lower));
        }, workPerItem: 1);
        for (int i = 0; i < n; i++)
            statistic = T.Max(statistic, deviations[i]);

        double p = KolmogorovSmirnovP(double.CreateChecked(statistic), n);
        return new HypothesisTestResult<T>(statistic, T.CreateChecked(p), n);
    }

    /// <summary>Performs a two-sample Kolmogorov-Smirnov test.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="sample1">First sample.</param>
    /// <param name="sample2">Second sample.</param>
    /// <returns>The Kolmogorov-Smirnov statistic, an approximate p-value, and the combined sample size.</returns>
    public static HypothesisTestResult<T> KolmogorovSmirnovTest<T>(ReadOnlySpan<T> sample1, ReadOnlySpan<T> sample2)
        where T : IFloatingPointIeee754<T>
    {
        if (sample1.Length == 0 || sample2.Length == 0)
            throw new ArgumentException("Both samples must not be empty.");

        var left = sample1.ToArray();
        var right = sample2.ToArray();
        Array.Sort(left);
        Array.Sort(right);
        int i = 0, j = 0;
        T statistic = T.Zero;
        while (i < left.Length && j < right.Length)
        {
            T value = left[i] <= right[j] ? left[i] : right[j];
            while (i < left.Length && left[i] <= value)
                i++;
            while (j < right.Length && right[j] <= value)
                j++;
            T difference = T.Abs(T.CreateChecked(i) / T.CreateChecked(left.Length) - T.CreateChecked(j) / T.CreateChecked(right.Length));
            statistic = T.Max(statistic, difference);
        }

        double effective = Math.Sqrt(left.Length * (double)right.Length / (left.Length + right.Length));
        double p = KolmogorovSmirnovP(double.CreateChecked(statistic), effective);
        return new HypothesisTestResult<T>(statistic, T.CreateChecked(p), left.Length + right.Length);
    }

    /// <summary>Performs the Lilliefors test of normality.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="context">Execution policy for the distribution evaluations. Null uses the ambient context.</param>
    /// <returns>The Kolmogorov-Smirnov statistic against the fitted normal distribution, an approximate p-value, and the sample size.</returns>
    public static HypothesisTestResult<T> LillieforsTest<T>(ReadOnlySpan<T> sample, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        if (sample.Length < 4)
            throw new ArgumentException("The Lilliefors test needs at least four values.", nameof(sample));
        T mean = Mean(sample);
        T variance = SampleVariance(sample, mean);
        T stdDev = T.Sqrt(T.Max(variance, T.CreateChecked(1e-30)));
        var result = KolmogorovSmirnovTest(sample, x => Distribution.NormalCDF(x, mean, stdDev), context);
        double statistic = double.CreateChecked(result.Statistic);
        double adjusted = statistic * (Math.Sqrt(sample.Length) - 0.01 + 0.85 / Math.Sqrt(sample.Length));
        double p = Math.Clamp(Math.Exp(-7.01256 * adjusted * adjusted) * (adjusted > 0.3 ? 1 : 2.5), 0, 1);
        return new HypothesisTestResult<T>(result.Statistic, T.CreateChecked(p), sample.Length);
    }

    /// <summary>Performs the Anderson-Darling test of normality.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="context">Execution policy for independent distribution evaluations. Null uses the ambient context. Sorting stays sequential.</param>
    /// <returns>The Anderson-Darling statistic, an approximate p-value, and the sample size.</returns>
    public static HypothesisTestResult<T> AndersonDarlingTest<T>(ReadOnlySpan<T> sample, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        if (sample.Length < 3)
            throw new ArgumentException("The Anderson-Darling test needs at least three values.", nameof(sample));
        var sorted = sample.ToArray();
        Array.Sort(sorted);
        T mean = Mean(sample);
        T stdDev = T.Sqrt(T.Max(SampleVariance(sample, mean), T.CreateChecked(1e-30)));
        int n = sorted.Length;
        var terms = new double[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            double lower = Math.Clamp(double.CreateChecked(Distribution.NormalCDF(sorted[i], mean, stdDev)), 1e-12, 1 - 1e-12);
            double upper = Math.Clamp(double.CreateChecked(Distribution.NormalCDF(sorted[n - 1 - i], mean, stdDev)), 1e-12, 1 - 1e-12);
            terms[i] = (2 * (i + 1) - 1) * (Math.Log(lower) + Math.Log(1 - upper));
        }, workPerItem: 1);
        double sum = 0;
        for (int i = 0; i < n; i++)
            sum += terms[i];

        double statistic = -n - sum / n;
        double adjusted = statistic * (1 + 0.75 / n + 2.25 / (n * (double)n));
        double p = adjusted < 0.2
            ? 1 - Math.Exp(-13.436 + 101.14 * adjusted - 223.73 * adjusted * adjusted)
            : adjusted < 0.34
                ? 1 - Math.Exp(-8.318 + 42.796 * adjusted - 59.938 * adjusted * adjusted)
                : adjusted < 0.6
                    ? Math.Exp(0.9177 - 4.279 * adjusted - 1.38 * adjusted * adjusted)
                    : Math.Exp(1.2937 - 5.709 * adjusted + 0.0186 * adjusted * adjusted);
        return new HypothesisTestResult<T>(T.CreateChecked(statistic), T.CreateChecked(Math.Clamp(p, 0, 1)), n);
    }

    /// <summary>Performs a two-sided sign test of the median.</summary>
    /// <typeparam name="T">Floating-point type of the sample.</typeparam>
    /// <param name="sample">Sample values.</param>
    /// <param name="median">Median under the null hypothesis.</param>
    /// <param name="context">Execution policy for independent sign tests. Null uses the ambient context.</param>
    /// <returns>The number of positive signs, the two-sided binomial p-value, and the number of nonzero differences.</returns>
    public static HypothesisTestResult<T> SignTest<T>(ReadOnlySpan<T> sample, T median, ComputingContext? context = null)
        where T : IFloatingPointIeee754<T>
    {
        var signs = new int[sample.Length];
        var values = sample.ToArray();
        ComputingContextExecution.ForEach(context, 0, values.Length, i =>
        {
            T difference = values[i] - median;
            signs[i] = difference == T.Zero ? 0 : difference > T.Zero ? 1 : -1;
        }, workPerItem: 1);
        int positive = 0, trials = 0;
        for (int i = 0; i < signs.Length; i++)
        {
            if (signs[i] == 0)
                continue;
            trials++;
            if (signs[i] > 0)
                positive++;
        }

        if (trials == 0)
            return new HypothesisTestResult<T>(T.Zero, T.One, 0);

        int tail = Math.Min(positive, trials - positive);
        double p = 0;
        for (int k = 0; k <= tail; k++)
            p += double.CreateChecked(Distribution.BinomialPMF(k, trials, T.CreateChecked(0.5)));
        p = Math.Min(1, 2 * p);
        return new HypothesisTestResult<T>(T.CreateChecked(positive), T.CreateChecked(p), trials);
    }

    static double KolmogorovSmirnovP(double statistic, double sampleSize)
    {
        double lambda = (Math.Sqrt(sampleSize) + 0.12 + 0.11 / Math.Sqrt(sampleSize)) * statistic;
        double sum = 0;
        for (int k = 1; k <= 100; k++)
            sum += (k % 2 == 1 ? 1 : -1) * Math.Exp(-2 * k * k * lambda * lambda);
        return Math.Clamp(2 * sum, 0, 1);
    }
}

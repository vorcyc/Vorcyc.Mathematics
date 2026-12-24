using System.Numerics;
using Vorcyc.Mathematics.Calculus;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Statistics;

/// <summary>Additional hypothesis tests, density estimates, survival models, and missing-value fills.</summary>
public static class StatisticsRemaining
{
    /// <summary>Tests observed counts against expected counts.</summary>
    /// <typeparam name="T">Floating-point type of the counts.</typeparam>
    /// <param name="observed">Observed counts.</param>
    /// <param name="expected">Expected counts, one per observation.</param>
    /// <param name="context">Execution policy for independent count terms. Null uses the ambient context. The terms are added in index order.</param>
    /// <returns>Chi-square statistic, p-value, and degrees of freedom.</returns>
    public static HypothesisTestResult<T> ChiSquareGoodnessOfFit<T>(T[] observed, T[] expected, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (observed.Length != expected.Length || observed.Length < 2)
            throw new ArgumentException("Goodness of fit needs matching counts.");
        var terms = new T[observed.Length];
        ComputingContextExecution.ForEach(context, 0, observed.Length, i =>
        {
            if (expected[i] == T.Zero)
                return;
            T diff = observed[i] - expected[i];
            terms[i] = diff * diff / expected[i];
        }, workPerItem: 1);
        T statistic = T.Zero;
        for (int i = 0; i < terms.Length; i++)
            statistic += terms[i];

        int df = observed.Length - 1;
        T p = T.CreateChecked(StatisticalMath.ChiSquaredSurvival(double.CreateChecked(statistic), df));
        return new HypothesisTestResult<T>(statistic, p, df);
    }

    /// <summary>Friedman test for repeated measurements stored as [block, treatment].</summary>
    /// <typeparam name="T">Floating-point type of the measurements.</typeparam>
    /// <param name="values">Measurements indexed by block and treatment.</param>
    /// <param name="context">Execution policy for independent blocks. Null uses the ambient context. Rank sums are added in block order.</param>
    /// <returns>Friedman statistic, p-value, and treatment degrees of freedom.</returns>
    public static HypothesisTestResult<T> Friedman<T>(T[,] values, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int blocks = values.GetLength(0);
        int treatments = values.GetLength(1);
        var rankSum = new T[treatments];
        var blockRanks = new T[blocks][];
        ComputingContextExecution.ForEach(context, 0, blocks, block =>
        {
            var local = new T[treatments];
            var order = Enumerable.Range(0, treatments).OrderBy(j => values[block, j]).ToArray();
            for (int rank = 0; rank < treatments; rank++)
                local[order[rank]] += T.CreateChecked(rank + 1);
            blockRanks[block] = local;
        }, workPerItem: treatments);
        for (int block = 0; block < blocks; block++)
            for (int j = 0; j < treatments; j++)
                rankSum[j] += blockRanks[block][j];

        T sum = T.Zero;
        for (int j = 0; j < treatments; j++)
            sum += rankSum[j] * rankSum[j];
        T statistic = T.CreateChecked(12) / (T.CreateChecked(blocks) * T.CreateChecked(treatments) * T.CreateChecked(treatments + 1)) * sum
            - T.CreateChecked(3) * T.CreateChecked(blocks) * T.CreateChecked(treatments + 1);
        int df = treatments - 1;
        T p = T.CreateChecked(StatisticalMath.ChiSquaredSurvival(double.CreateChecked(statistic), df));
        return new HypothesisTestResult<T>(statistic, p, df);
    }

    /// <summary>Bartlett test of equal variances.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="groups">Samples of each group.</param>
    /// <param name="context">Execution policy for independent groups. Null uses the ambient context. Group sums are combined in group order.</param>
    /// <returns>Bartlett statistic, p-value, and group degrees of freedom.</returns>
    public static HypothesisTestResult<T> Bartlett<T>(T[][] groups, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int k = groups.Length;
        var variances = new T[k];
        var sizes = new int[k];
        var sums = new T[k];
        ComputingContextExecution.ForEach(context, 0, k, g =>
        {
            sizes[g] = groups[g].Length;
            T mean = T.Zero;
            foreach (T value in groups[g])
                mean += value;
            mean /= T.CreateChecked(sizes[g]);
            T sum = T.Zero;
            foreach (T value in groups[g])
                sum += (value - mean) * (value - mean);
            variances[g] = sum / T.CreateChecked(Math.Max(sizes[g] - 1, 1));
            sums[g] = sum;
        }, workPerItem: 8);
        int total = 0;
        T pooled = T.Zero;
        for (int g = 0; g < k; g++)
        {
            total += sizes[g];
            pooled += sums[g];
        }

        pooled /= T.CreateChecked(Math.Max(total - k, 1));
        T numerator = T.CreateChecked(total - k) * T.Log(pooled);
        T correction = T.Zero;
        for (int g = 0; g < k; g++)
        {
            numerator -= T.CreateChecked(sizes[g] - 1) * T.Log(T.Max(variances[g], T.CreateChecked(1e-300)));
            correction += T.One / T.CreateChecked(Math.Max(sizes[g] - 1, 1));
        }

        correction = T.One + (correction - T.One / T.CreateChecked(total - k)) / T.CreateChecked(3 * (k - 1));
        T statistic = numerator / correction;
        int df = k - 1;
        T p = T.CreateChecked(StatisticalMath.ChiSquaredSurvival(double.CreateChecked(statistic), df));
        return new HypothesisTestResult<T>(statistic, p, df);
    }

    /// <summary>Two-sided Fisher exact test of a 2-by-2 table.</summary>
    /// <param name="a">Count in row 1, column 1.</param>
    /// <param name="b">Count in row 1, column 2.</param>
    /// <param name="c">Count in row 2, column 1.</param>
    /// <param name="d">Count in row 2, column 2.</param>
    /// <returns>Odds ratio, two-sided p-value, and one degree of freedom.</returns>
    public static HypothesisTestResult<double> FisherExact(int a, int b, int c, int d)
    {
        int row1 = a + b, row2 = c + d, col1 = a + c, n = row1 + row2;
        double observed = Hypergeometric(a, row1, col1, n);
        double p = 0;
        int min = Math.Max(0, col1 - row2);
        int max = Math.Min(row1, col1);
        for (int x = min; x <= max; x++)
        {
            double probability = Hypergeometric(x, row1, col1, n);
            if (probability <= observed + 1e-12)
                p += probability;
        }

        double odds = b == 0 || c == 0 ? double.PositiveInfinity : (double)a * d / (b * c);
        return new HypothesisTestResult<double>(odds, Math.Min(1, p), 1);
    }

    /// <summary>Partial correlation of two variables after removing the linear effect of the controls.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">First variable.</param>
    /// <param name="y">Second variable.</param>
    /// <param name="controls">Control variables, one column per control.</param>
    /// <param name="context">Execution policy forwarded to the linear fits. Null uses the ambient context.</param>
    /// <returns>Partial correlation.</returns>
    public static T PartialCorrelation<T>(T[] x, T[] y, T[,] controls, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var fitX = Vorcyc.Mathematics.MachineLearning.Regression.LinearModel.Fit(controls, x, context);
        var fitY = Vorcyc.Mathematics.MachineLearning.Regression.LinearModel.Fit(controls, y, context);
        return Pearson(fitX.Residuals, fitY.Residuals, context);
    }

    /// <summary>Canonical correlations between two sets of variables.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">First set, one row per observation.</param>
    /// <param name="y">Second set, one row per observation.</param>
    /// <param name="context">Execution policy forwarded to the singular value decomposition. Null uses the ambient context.</param>
    /// <returns>Canonical correlations in decreasing order.</returns>
    public static T[] CanonicalCorrelation<T>(T[,] x, T[,] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var xx = CorrelationMatrix(x, context);
        var yy = CorrelationMatrix(y, context);
        var xy = CrossCorrelation(x, y, context);
        var left = InverseSqrt(xx, context);
        var right = InverseSqrt(yy, context);
        var product = Matrix<T>.Multiply(left, Matrix<T>.Multiply(xy, right, context), context);
        var svd = MatrixDecomposition.SingularValueDecomposition(product, tolerance: null, context, cancellationToken: default);
        return svd.SingularValues;
    }

    /// <summary>One-way multivariate analysis of variance using Wilks' lambda.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="values">Responses, one row per observation.</param>
    /// <param name="groups">Group index of each observation.</param>
    /// <param name="context">Execution policy for independent scatter entries. Null uses the ambient context.</param>
    /// <returns>Wilks' lambda, an approximate chi-square p-value, and the group degrees of freedom.</returns>
    public static HypothesisTestResult<T> Manova<T>(T[,] values, int[] groups, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = values.GetLength(0);
        int p = values.GetLength(1);
        int g = groups.Max() + 1;
        var total = Scatter(values, null, groups, context);
        var within = Scatter(values, groups, groups, context);
        T detTotal = Determinant(total, context);
        T detWithin = Determinant(within, context);
        T lambda = detTotal == T.Zero ? T.Zero : detWithin / detTotal;
        T statistic = -T.CreateChecked(n - 1 - (p + g) / 2.0) * T.Log(T.Max(lambda, T.CreateChecked(1e-300)));
        int df = p * (g - 1);
        T pValue = T.CreateChecked(StatisticalMath.ChiSquaredSurvival(double.CreateChecked(statistic), Math.Max(df, 1)));
        return new HypothesisTestResult<T>(lambda, pValue, df);
    }

    /// <summary>Kaplan-Meier survival curve.</summary>
    /// <typeparam name="T">Floating-point type of the times.</typeparam>
    /// <param name="time">Event or censoring times.</param>
    /// <param name="observed">True when the event was observed.</param>
    /// <returns>Distinct event times and the survival probability after each time.</returns>
    public static (T[] Time, T[] Survival) KaplanMeier<T>(T[] time, bool[] observed)
        where T : struct, IFloatingPointIeee754<T>
    {
        var order = Enumerable.Range(0, time.Length).OrderBy(i => time[i]).ToArray();
        var times = new List<T>();
        var survival = new List<T>();
        T current = T.One;
        int atRisk = time.Length;
        for (int i = 0; i < order.Length;)
        {
            T now = time[order[i]];
            int deaths = 0, removed = 0;
            while (i < order.Length && time[order[i]] == now)
            {
                if (observed[order[i]])
                    deaths++;
                removed++;
                i++;
            }

            if (deaths > 0 && atRisk > 0)
            {
                current *= T.One - T.CreateChecked(deaths) / T.CreateChecked(atRisk);
                times.Add(now);
                survival.Add(current);
            }

            atRisk -= removed;
        }

        return (times.ToArray(), survival.ToArray());
    }

    /// <summary>Fits a Cox proportional hazards model by Newton iteration on the partial likelihood.</summary>
    /// <typeparam name="T">Floating-point type of the covariates.</typeparam>
    /// <param name="x">Covariates, one row per subject.</param>
    /// <param name="time">Event or censoring times.</param>
    /// <param name="observed">True when the event was observed.</param>
    /// <param name="context">Execution policy for independent risk sums. Null uses the ambient context. The Newton iteration stays sequential.</param>
    /// <returns>Coefficient estimates.</returns>
    public static T[] CoxProportionalHazards<T>(T[,] x, T[] time, bool[] observed, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = time.Length;
        int p = x.GetLength(1);
        var beta = new T[p];
        for (int iteration = 0; iteration < 25; iteration++)
        {
            var gradient = new T[p];
            var hessian = new Matrix<T>(p, p);
            for (int i = 0; i < n; i++)
            {
                if (!observed[i])
                    continue;
                var risk = new T[n];
                T total = T.Zero;
                ComputingContextExecution.ForEach(context, 0, n, j =>
                {
                    if (time[j] < time[i])
                    {
                        risk[j] = T.Zero;
                        return;
                    }

                    T eta = T.Zero;
                    for (int c = 0; c < p; c++)
                        eta += x[j, c] * beta[c];
                    risk[j] = T.Exp(T.Clamp(eta, T.CreateChecked(-20), T.CreateChecked(20)));
                }, workPerItem: p);
                for (int j = 0; j < n; j++)
                    total += risk[j];
                if (total <= T.Zero)
                    continue;
                var mean = new T[p];
                ComputingContextExecution.ForEach(context, 0, p, c =>
                {
                    T sum = T.Zero;
                    for (int j = 0; j < n; j++)
                        sum += risk[j] * x[j, c] / total;
                    mean[c] = sum;
                }, workPerItem: n);
                for (int c = 0; c < p; c++)
                    gradient[c] += x[i, c] - mean[c];
                ComputingContextExecution.ForEach(context, 0, p, a =>
                {
                    for (int b = 0; b < p; b++)
                    {
                        T second = T.Zero;
                        for (int j = 0; j < n; j++)
                            second += risk[j] * x[j, a] * x[j, b] / total;
                        hessian[a, b] -= second - mean[a] * mean[b];
                    }
                }, workPerItem: (long)p * n);
            }

            T[] step;
            try
            {
                step = hessian.Solve(gradient);
            }
            catch (Exception)
            {
                break;
            }

            T change = T.Zero;
            for (int c = 0; c < p; c++)
            {
                beta[c] -= step[c];
                change = T.Max(change, T.Abs(step[c]));
            }

            if (change <= T.CreateChecked(1e-8))
                break;
        }

        return beta;
    }

    /// <summary>Estimates a Gaussian copula correlation from two samples.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">First sample.</param>
    /// <param name="y">Second sample, one value per observation.</param>
    /// <param name="context">Execution policy for independent score assignments and correlation terms. Null uses the ambient context.</param>
    /// <returns>Correlation of the normal scores.</returns>
    public static T GaussianCopulaCorrelation<T>(T[] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        return Pearson(NormalScores(x, context), NormalScores(y, context), context);
    }

    /// <summary>Estimates a Gaussian kernel density.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="sample">Observed values.</param>
    /// <param name="query">Points at which the density is evaluated.</param>
    /// <param name="bandwidth">Bandwidth. Null uses Silverman's rule.</param>
    /// <param name="context">Execution policy for independent query points. Null uses the ambient context.</param>
    /// <returns>Density at each query point, and the bandwidth that was used.</returns>
    public static (T[] Density, T Bandwidth) KernelDensity<T>(T[] sample, T[] query, T? bandwidth = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T h = bandwidth ?? Silverman(sample);
        var density = new T[query.Length];
        T scale = h * T.Sqrt(T.CreateChecked(2) * T.Pi) * T.CreateChecked(sample.Length);
        ComputingContextExecution.ForEach(context, 0, query.Length, i =>
        {
            T sum = T.Zero;
            for (int j = 0; j < sample.Length; j++)
            {
                T z = (query[i] - sample[j]) / h;
                sum += T.Exp(-z * z / T.CreateChecked(2));
            }

            density[i] = sum / scale;
        }, workPerItem: sample.Length);
        return (density, h);
    }

    /// <summary>
    /// Fills missing values by the named method.
    /// Methods are previous, next, linear, spline, and nearest.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="values">Samples. Missing values are NaN.</param>
    /// <param name="method">Fill method.</param>
    /// <param name="context">Execution policy for independent filled positions. Null uses the ambient context.</param>
    /// <returns>Filled samples.</returns>
    public static T[] FillMissingMethod<T>(ReadOnlySpan<T> values, string method, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = values.ToArray();
        method = method.ToLowerInvariant();
        var known = new List<int>();
        for (int i = 0; i < result.Length; i++)
            if (!T.IsNaN(result[i]))
                known.Add(i);
        if (known.Count == 0)
            return result;
        var source = result;
        ComputingContextExecution.ForEach(context, 0, source.Length, i =>
        {
            if (!T.IsNaN(source[i]))
                return;
            result[i] = method switch
            {
                "previous" => Previous(source, i),
                "next" => Next(source, i),
                "nearest" => Nearest(source, i, known),
                "spline" => SplineFill(source, i, known),
                _ => LinearFill(source, i, known),
            };
        }, workPerItem: known.Count);
        return result;
    }

    static T Previous<T>(T[] values, int index) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = index - 1; i >= 0; i--)
            if (!T.IsNaN(values[i]))
                return values[i];
        return Next(values, index);
    }

    static T Next<T>(T[] values, int index) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = index + 1; i < values.Length; i++)
            if (!T.IsNaN(values[i]))
                return values[i];
        return Previous(values, index);
    }

    static T Nearest<T>(T[] values, int index, List<int> known) where T : struct, IFloatingPointIeee754<T>
    {
        int best = known[0];
        foreach (int candidate in known)
            if (Math.Abs(candidate - index) < Math.Abs(best - index))
                best = candidate;
        return values[best];
    }

    static T LinearFill<T>(T[] values, int index, List<int> known) where T : struct, IFloatingPointIeee754<T>
    {
        int left = -1, right = -1;
        foreach (int candidate in known)
        {
            if (candidate < index)
                left = candidate;
            if (candidate > index && right < 0)
                right = candidate;
        }

        if (left < 0)
            return values[right];
        if (right < 0)
            return values[left];
        T weight = T.CreateChecked(index - left) / T.CreateChecked(right - left);
        return values[left] + weight * (values[right] - values[left]);
    }

    static T SplineFill<T>(T[] values, int index, List<int> known) where T : struct, IFloatingPointIeee754<T>
    {
        if (known.Count < 3)
            return LinearFill(values, index, known);
        var x = known.Select(i => T.CreateChecked(i)).ToArray();
        var y = known.Select(i => values[i]).ToArray();
        return EvaluateNaturalFill(x, y, T.CreateChecked(index));
    }

    static T EvaluateNaturalFill<T>(T[] x, T[] y, T query) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        var second = new T[n];
        var lower = new T[n];
        var diag = new T[n];
        var upper = new T[n];
        var rhs = new T[n];
        diag[0] = T.One;
        diag[n - 1] = T.One;
        for (int i = 1; i < n - 1; i++)
        {
            T h0 = x[i] - x[i - 1];
            T h1 = x[i + 1] - x[i];
            lower[i] = h0;
            diag[i] = T.CreateChecked(2) * (h0 + h1);
            upper[i] = h1;
            rhs[i] = T.CreateChecked(6) * ((y[i + 1] - y[i]) / h1 - (y[i] - y[i - 1]) / h0);
        }

        for (int i = 1; i < n; i++)
        {
            T factor = lower[i] / diag[i - 1];
            diag[i] -= factor * upper[i - 1];
            rhs[i] -= factor * rhs[i - 1];
        }

        second[n - 1] = rhs[n - 1] / diag[n - 1];
        for (int i = n - 2; i >= 0; i--)
            second[i] = (rhs[i] - upper[i] * second[i + 1]) / diag[i];
        int interval = 0;
        if (query >= x[n - 1])
            interval = n - 2;
        else if (query > x[0])
        {
            while (interval < n - 2 && query > x[interval + 1])
                interval++;
        }

        T h = x[interval + 1] - x[interval];
        T a = (x[interval + 1] - query) / h;
        T b = (query - x[interval]) / h;
        return a * y[interval] + b * y[interval + 1]
            + ((a * a * a - a) * second[interval] + (b * b * b - b) * second[interval + 1]) * h * h / T.CreateChecked(6);
    }

    static T Silverman<T>(T[] sample) where T : struct, IFloatingPointIeee754<T>
    {
        T mean = T.Zero;
        foreach (T value in sample)
            mean += value;
        mean /= T.CreateChecked(sample.Length);
        T variance = T.Zero;
        foreach (T value in sample)
            variance += (value - mean) * (value - mean);
        T std = T.Sqrt(variance / T.CreateChecked(Math.Max(sample.Length - 1, 1)));
        var sorted = (T[])sample.Clone();
        Array.Sort(sorted);
        T iqr = sorted[(int)(0.75 * (sorted.Length - 1))] - sorted[(int)(0.25 * (sorted.Length - 1))];
        T spread = T.Min(std, iqr / T.CreateChecked(1.34));
        if (spread <= T.Zero)
            spread = std <= T.Zero ? T.One : std;
        return T.CreateChecked(0.9) * spread * T.Pow(T.CreateChecked(sample.Length), T.CreateChecked(-0.2));
    }

    static T[] NormalScores<T>(T[] sample, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var order = Enumerable.Range(0, sample.Length).OrderBy(i => sample[i]).ToArray();
        var scores = new T[sample.Length];
        ComputingContextExecution.ForEach(context, 0, order.Length, rank =>
        {
            double probability = (rank + 0.5) / order.Length;
            scores[order[rank]] = T.CreateChecked(NormalInverse(probability));
        }, workPerItem: 1);
        return scores;
    }

    static double NormalInverse(double probability)
    {
        // Acklam approximation of the standard normal quantile.
        double[] a = [-3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02, -3.066479806614716e+01, 2.506628277459239e+00];
        double[] b = [-5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01, -1.328068155288572e+01];
        double q = probability - 0.5;
        double r = q * q;
        return (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q /
            (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
    }

    static T Pearson<T>(T[] x, T[] y, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        var partsX = new T[x.Length];
        var partsY = new T[x.Length];
        ComputingContextExecution.ForEach(context, 0, x.Length, i =>
        {
            partsX[i] = x[i];
            partsY[i] = y[i];
        }, workPerItem: 1);
        T meanX = T.Zero, meanY = T.Zero;
        for (int i = 0; i < x.Length; i++)
        {
            meanX += partsX[i];
            meanY += partsY[i];
        }

        meanX /= T.CreateChecked(x.Length);
        meanY /= T.CreateChecked(y.Length);
        var products = new T[x.Length];
        var squaresX = new T[x.Length];
        var squaresY = new T[x.Length];
        ComputingContextExecution.ForEach(context, 0, x.Length, i =>
        {
            products[i] = (x[i] - meanX) * (y[i] - meanY);
            squaresX[i] = (x[i] - meanX) * (x[i] - meanX);
            squaresY[i] = (y[i] - meanY) * (y[i] - meanY);
        }, workPerItem: 1);
        T num = T.Zero, dx = T.Zero, dy = T.Zero;
        for (int i = 0; i < x.Length; i++)
        {
            num += products[i];
            dx += squaresX[i];
            dy += squaresY[i];
        }

        T denom = T.Sqrt(dx * dy);
        return denom == T.Zero ? T.Zero : num / denom;
    }

    static double Hypergeometric(int x, int row1, int col1, int n)
        => Math.Exp(LogChoose(col1, x) + LogChoose(n - col1, row1 - x) - LogChoose(n, row1));

    static double LogChoose(int n, int k)
    {
        if (k < 0 || k > n)
            return double.NegativeInfinity;
        double sum = 0;
        for (int i = 1; i <= k; i++)
            sum += Math.Log(n - k + i) - Math.Log(i);
        return sum;
    }

    static Matrix<T> CorrelationMatrix<T>(T[,] values, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = values.GetLength(0), p = values.GetLength(1);
        var matrix = new Matrix<T>(p, p);
        ComputingContextExecution.ForEach(context, 0, p, a =>
        {
            for (int b = 0; b < p; b++)
            {
                var left = new T[n];
                var right = new T[n];
                for (int i = 0; i < n; i++)
                {
                    left[i] = values[i, a];
                    right[i] = values[i, b];
                }

                matrix[a, b] = Pearson(left, right, context);
            }
        }, workPerItem: (long)p * n);

        return matrix;
    }

    static Matrix<T> CrossCorrelation<T>(T[,] x, T[,] y, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.GetLength(0), p = x.GetLength(1), q = y.GetLength(1);
        var matrix = new Matrix<T>(p, q);
        ComputingContextExecution.ForEach(context, 0, p, a =>
        {
            for (int b = 0; b < q; b++)
            {
                var left = new T[n];
                var right = new T[n];
                for (int i = 0; i < n; i++)
                {
                    left[i] = x[i, a];
                    right[i] = y[i, b];
                }

                matrix[a, b] = Pearson(left, right, context);
            }
        }, workPerItem: (long)q * n);

        return matrix;
    }

    static Matrix<T> InverseSqrt<T>(Matrix<T> matrix, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(matrix, context: context);
        int n = matrix.Rows;
        var result = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
            {
                T sum = T.Zero;
                for (int k = 0; k < n; k++)
                {
                    T value = eigen.Eigenvalues[k] <= T.CreateChecked(1e-12) ? T.Zero : T.One / T.Sqrt(eigen.Eigenvalues[k]);
                    sum += eigen.Eigenvectors[i, k] * value * eigen.Eigenvectors[j, k];
                }

                result[i, j] = sum;
            }
        }, workPerItem: (long)n * n);

        return result;
    }

    static Matrix<T> Scatter<T>(T[,] values, int[]? groups, int[] labels, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = values.GetLength(0), p = values.GetLength(1);
        var scatter = new Matrix<T>(p, p);
        var mean = new T[p];
        ComputingContextExecution.ForEach(context, 0, p, c =>
        {
            T sum = T.Zero;
            for (int i = 0; i < n; i++)
                sum += values[i, c];
            mean[c] = sum / T.CreateChecked(n);
        }, workPerItem: n);
        if (groups is null)
        {
            ComputingContextExecution.ForEach(context, 0, p, a =>
            {
                for (int b = 0; b < p; b++)
                {
                    T sum = T.Zero;
                    for (int i = 0; i < n; i++)
                        sum += (values[i, a] - mean[a]) * (values[i, b] - mean[b]);
                    scatter[a, b] = sum;
                }
            }, workPerItem: (long)p * n);
            return scatter;
        }

        int g = labels.Max() + 1;
        for (int group = 0; group < g; group++)
        {
            var center = new T[p];
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if (groups[i] != group)
                    continue;
                count++;
                for (int c = 0; c < p; c++)
                    center[c] += values[i, c];
            }

            if (count == 0)
                continue;
            for (int c = 0; c < p; c++)
                center[c] /= T.CreateChecked(count);
            int capturedGroup = group;
            int capturedCount = count;
            var additions = new T[p, p];
            ComputingContextExecution.ForEach(context, 0, p, a =>
            {
                for (int b = 0; b < p; b++)
                {
                    T sum = T.Zero;
                    for (int i = 0; i < n; i++)
                    {
                        if (groups[i] != capturedGroup)
                            continue;
                        sum += (values[i, a] - center[a]) * (values[i, b] - center[b]);
                    }

                    additions[a, b] = sum;
                }
            }, workPerItem: (long)p * n);
            _ = capturedCount;
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    scatter[a, b] += additions[a, b];
        }

        return scatter;
    }

    static T Determinant<T>(Matrix<T> matrix, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var a = new T[n, n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                a[i, j] = matrix[i, j];
        }, workPerItem: n);
        T det = T.One;
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            for (int i = k + 1; i < n; i++)
                if (T.Abs(a[i, k]) > T.Abs(a[pivot, k]))
                    pivot = i;
            if (pivot != k)
            {
                for (int j = 0; j < n; j++)
                    (a[k, j], a[pivot, j]) = (a[pivot, j], a[k, j]);
                det = -det;
            }

            if (a[k, k] == T.Zero)
                return T.Zero;
            det *= a[k, k];
            T diagonal = a[k, k];
            int column = k;
            ComputingContextExecution.ForEach(context, k + 1, n, i =>
            {
                T factor = a[i, column] / diagonal;
                for (int j = column; j < n; j++)
                    a[i, j] -= factor * a[column, j];
            }, workPerItem: n - k);
        }

        return det;
    }

    /// <summary>
    /// Samples a density with a symmetric Gaussian random walk. The acceptance probability compares log densities only.
    /// Samples before <paramref name="burn"/> are discarded.
    /// </summary>
    public static T[][] MetropolisHastings<T>(Func<T[], T> logDensity, T[] start, T step, int samples, int burn = 0, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(logDensity);
        if (samples < 1 || burn < 0 || step <= T.Zero || start.Length < 1)
            throw new ArgumentException("The sampler needs a positive step, a nonempty start, and a positive sample count.");
        var random = new System.Random(seed);
        var current = (T[])start.Clone();
        T currentLog = logDensity(current);
        var kept = new T[samples][];
        int stored = 0;
        for (int draw = 0; draw < burn + samples; draw++)
        {
            var proposal = new T[current.Length];
            for (int index = 0; index < current.Length; index++)
                proposal[index] = current[index] + step * NormalDraw<T>(random);
            T proposedLog = logDensity(proposal);
            if (Math.Log(Math.Max(random.NextDouble(), 1e-16)) < double.CreateTruncating(proposedLog - currentLog))
            {
                current = proposal;
                currentLog = proposedLog;
            }

            if (draw >= burn)
                kept[stored++] = (T[])current.Clone();
        }

        return kept;
    }

    /// <summary>
    /// Samples a density by Hamiltonian Monte Carlo. <paramref name="gradient"/> is the gradient of the log density.
    /// The potential is the negative log density. Samples before <paramref name="burn"/> are discarded.
    /// </summary>
    public static T[][] HamiltonianMonteCarlo<T>(
        Func<T[], T> logDensity, Func<T[], T[]> gradient, T[] start, T step, int leapfrog, int samples, int burn = 0, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(logDensity);
        ArgumentNullException.ThrowIfNull(gradient);
        if (samples < 1 || burn < 0 || leapfrog < 1 || step <= T.Zero || start.Length < 1)
            throw new ArgumentException("Hamiltonian Monte Carlo needs a positive step, at least one leapfrog step, and a nonempty start.");
        var random = new System.Random(seed);
        var current = (T[])start.Clone();
        var kept = new T[samples][];
        int stored = 0;
        T half = step * T.CreateTruncating(0.5);
        for (int draw = 0; draw < burn + samples; draw++)
        {
            var position = (T[])current.Clone();
            var momentum = new T[current.Length];
            T kinetic = T.Zero;
            for (int index = 0; index < momentum.Length; index++)
            {
                momentum[index] = NormalDraw<T>(random);
                kinetic += momentum[index] * momentum[index];
            }

            T currentEnergy = -logDensity(current) + T.CreateTruncating(0.5) * kinetic;
            T[] force = Negative(gradient(position));
            for (int frog = 0; frog < leapfrog; frog++)
            {
                for (int index = 0; index < position.Length; index++)
                    momentum[index] -= half * force[index];
                for (int index = 0; index < position.Length; index++)
                    position[index] += step * momentum[index];
                force = Negative(gradient(position));
                for (int index = 0; index < position.Length; index++)
                    momentum[index] -= half * force[index];
            }

            T proposedKinetic = T.Zero;
            for (int index = 0; index < momentum.Length; index++)
                proposedKinetic += momentum[index] * momentum[index];
            T proposedEnergy = -logDensity(position) + T.CreateTruncating(0.5) * proposedKinetic;
            if (Math.Log(Math.Max(random.NextDouble(), 1e-16)) < double.CreateTruncating(currentEnergy - proposedEnergy))
                current = position;
            if (draw >= burn)
                kept[stored++] = (T[])current.Clone();
        }

        return kept;
    }

    static T[] Negative<T>(T[] gradient) where T : struct, IFloatingPointIeee754<T>
    {
        var force = new T[gradient.Length];
        for (int index = 0; index < gradient.Length; index++)
            force[index] = -gradient[index];
        return force;
    }

    static T NormalDraw<T>(System.Random random) where T : struct, IFloatingPointIeee754<T>
    {
        double unit = Math.Max(random.NextDouble(), 1e-12);
        double angle = random.NextDouble() * 2 * Math.PI;
        return T.CreateTruncating(Math.Sqrt(-2 * Math.Log(unit)) * Math.Cos(angle));
    }
}

using System.Numerics;
using Vorcyc.Mathematics.Calculus.Optimization;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Statistics;

namespace Vorcyc.Mathematics.MachineLearning.Regression;

/// <summary>Additional regression, factorization, and scaling methods.</summary>
public static class LearningRemaining
{
    /// <summary>Fits a linear mixed-effects model with a random intercept by restricted maximum likelihood.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Fixed-effect features.</param>
    /// <param name="y">Response values.</param>
    /// <param name="groups">Group index of each observation.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context. The variance iteration stays sequential.</param>
    /// <returns>Fixed effects, random-effect variance, residual variance, and random intercepts.</returns>
    public static (T[] FixedEffects, T RandomVariance, T ResidualVariance, T[] RandomEffects) LinearMixedEffects<T>(
        T[,] x, T[] y, int[] groups, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int groupCount = groups.Max() + 1;
        T randomVariance = T.One;
        T residualVariance = T.One;
        T[] fixedEffects = [];
        var randomEffects = new T[groupCount];
        for (int iteration = 0; iteration < 30; iteration++)
        {
            var weights = new T[n];
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                int size = 0;
                for (int j = 0; j < n; j++)
                    if (groups[j] == groups[i])
                        size++;
                weights[i] = residualVariance / (residualVariance + T.CreateChecked(size) * randomVariance);
            }, workPerItem: n);
            var fitted = MixedFit(x, y, groups, randomVariance, residualVariance, context);
            fixedEffects = fitted;
            var residual = new T[n];
            var currentEffects = fixedEffects;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                T prediction = currentEffects[0];
                for (int c = 0; c < x.GetLength(1); c++)
                    prediction += currentEffects[c + 1] * x[i, c];
                residual[i] = y[i] - prediction;
            }, workPerItem: x.GetLength(1));

            T nextRandom = T.Zero;
            for (int g = 0; g < groupCount; g++)
            {
                T sum = T.Zero;
                int size = 0;
                for (int i = 0; i < n; i++)
                    if (groups[i] == g)
                    {
                        sum += residual[i];
                        size++;
                    }

                randomEffects[g] = size == 0 ? T.Zero : randomVariance * sum / (residualVariance + T.CreateChecked(size) * randomVariance);
                nextRandom += randomEffects[g] * randomEffects[g];
            }

            nextRandom = groupCount == 0 ? T.Zero : nextRandom / T.CreateChecked(groupCount);
            T nextResidual = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T error = residual[i] - randomEffects[groups[i]];
                nextResidual += error * error;
            }

            nextResidual /= T.CreateChecked(Math.Max(n - fixedEffects.Length, 1));
            if (T.Abs(nextRandom - randomVariance) <= T.CreateChecked(1e-8) && T.Abs(nextResidual - residualVariance) <= T.CreateChecked(1e-8))
            {
                randomVariance = nextRandom;
                residualVariance = nextResidual;
                break;
            }

            randomVariance = T.Max(nextRandom, T.CreateChecked(1e-8));
            residualVariance = T.Max(nextResidual, T.CreateChecked(1e-8));
        }

        return (fixedEffects, randomVariance, residualVariance, randomEffects);
    }

    /// <summary>Selects linear-model terms by coefficient p-values.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Candidate features.</param>
    /// <param name="y">Response values.</param>
    /// <param name="enter">Largest p-value that admits a term. Default is 0.05.</param>
    /// <param name="remove">Smallest p-value that removes a term. Default is 0.10.</param>
    /// <param name="context">Execution policy forwarded to each fit. Null uses the ambient context.</param>
    /// <returns>Selected column indices and the fitted model.</returns>
    public static (int[] Selected, LinearModelResult<T> Model) StepwiseRegression<T>(
        T[,] x, T[] y, double enter = 0.05, double remove = 0.10, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int columns = x.GetLength(1);
        var selected = new List<int>();
        LinearModelResult<T>? model = null;
        for (int pass = 0; pass < columns * 2; pass++)
        {
            int best = -1;
            double bestP = enter;
            LinearModelResult<T>? bestModel = null;
            for (int column = 0; column < columns; column++)
            {
                if (selected.Contains(column))
                    continue;
                var trial = selected.Append(column).ToArray();
                var fitted = LinearModel.Fit(SelectColumns(x, trial, context), y, context);
                double p = double.CreateChecked(fitted.PValues[^1]);
                if (p < bestP)
                {
                    bestP = p;
                    best = column;
                    bestModel = fitted;
                }
            }

            if (best < 0)
                break;
            selected.Add(best);
            model = bestModel;
            for (int index = selected.Count - 1; index >= 0; index--)
            {
                if (selected.Count == 0)
                    break;
                var fitted = LinearModel.Fit(SelectColumns(x, selected.ToArray(), context), y, context);
                model = fitted;
                double worst = 0;
                int worstIndex = -1;
                for (int c = 0; c < selected.Count; c++)
                {
                    double p = double.CreateChecked(fitted.PValues[c + 1]);
                    if (p > worst)
                    {
                        worst = p;
                        worstIndex = c;
                    }
                }

                if (worstIndex >= 0 && worst > remove)
                    selected.RemoveAt(worstIndex);
                else
                    break;
            }
        }

        model ??= LinearModel.Fit(SelectColumns(x, selected.Count == 0 ? [0] : selected.ToArray(), context), y, context);
        return (selected.ToArray(), model);
    }

    /// <summary>Fits a robust linear model by iteratively reweighted least squares with Huber weights.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Feature matrix.</param>
    /// <param name="y">Response values.</param>
    /// <param name="context">Execution policy for independent residual weights. Null uses the ambient context.</param>
    /// <returns>Coefficient estimates, intercept first.</returns>
    public static T[] RobustRegression<T>(T[,] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        var coefficients = QuantileRegression(x, y, T.CreateChecked(0.5), context);
        for (int iteration = 0; iteration < 30; iteration++)
        {
            var residual = new T[n];
            var currentCoefficients = coefficients;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                T prediction = currentCoefficients[0];
                for (int c = 0; c < x.GetLength(1); c++)
                    prediction += currentCoefficients[c + 1] * x[i, c];
                residual[i] = y[i] - prediction;
            }, workPerItem: x.GetLength(1));

            var absolute = residual.Select(T.Abs).OrderBy(v => v).ToArray();
            T scale = absolute[absolute.Length / 2] / T.CreateChecked(0.6745);
            if (scale <= T.CreateChecked(1e-12))
                break;
            T cutoff = T.CreateChecked(1.345) * scale;
            var weights = new T[n];
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                T magnitude = T.Abs(residual[i]);
                weights[i] = magnitude <= cutoff ? T.One : cutoff / magnitude;
            }, workPerItem: 1);
            var next = WeightedFit(x, y, weights, context);
            T change = T.Zero;
            for (int i = 0; i < next.Length; i++)
                change = T.Max(change, T.Abs(next[i] - coefficients[i]));
            coefficients = next;
            if (change <= T.CreateChecked(1e-8))
                break;
        }

        return coefficients;
    }

    /// <summary>Fits a quantile regression by linear programming.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Feature matrix.</param>
    /// <param name="y">Response values.</param>
    /// <param name="quantile">Quantile in (0, 1).</param>
    /// <param name="context">Execution policy for independent constraint rows. Null uses the ambient context. The linear-program pivots stay sequential.</param>
    /// <returns>Coefficient estimates, intercept first.</returns>
    public static T[] QuantileRegression<T>(T[,] x, T[] y, T quantile, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int p = x.GetLength(1) + 1;
        int variables = 2 * p + 2 * n;
        var cost = new T[variables];
        for (int i = 0; i < p; i++)
        {
            cost[i] = T.Zero;
            cost[p + i] = T.Zero;
        }

        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            cost[2 * p + i] = quantile;
            cost[2 * p + n + i] = T.One - quantile;
        }, workPerItem: 1);

        var equality = new Matrix<T>(n, variables);
        var rhs = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            equality[i, 0] = T.One;
            equality[i, p] = -T.One;
            for (int c = 0; c < p - 1; c++)
            {
                equality[i, c + 1] = x[i, c];
                equality[i, p + c + 1] = -x[i, c];
            }

            equality[i, 2 * p + i] = T.One;
            equality[i, 2 * p + n + i] = -T.One;
            rhs[i] = y[i];
        }, workPerItem: p);

        var point = SolveEqualityProgram(cost, equality, rhs);
        var coefficients = new T[p];
        for (int i = 0; i < p; i++)
            coefficients[i] = point[i] - point[p + i];
        return coefficients;
    }

    /// <summary>Factors a nonnegative matrix by multiplicative updates.</summary>
    /// <typeparam name="T">Floating-point type of the entries.</typeparam>
    /// <param name="matrix">Nonnegative matrix.</param>
    /// <param name="rank">Inner dimension.</param>
    /// <param name="iterations">Number of multiplicative updates.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Left factor and right factor.</returns>
    public static (Matrix<T> W, Matrix<T> H) NonnegativeMatrixFactorization<T>(Matrix<T> matrix, int rank, int iterations = 80, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var w = new Matrix<T>(matrix.Rows, rank);
        var h = new Matrix<T>(rank, matrix.Columns);
        ComputingContextExecution.ForEach(context, 0, matrix.Rows, i =>
        {
            for (int k = 0; k < rank; k++)
                w[i, k] = T.CreateChecked(0.5 + ((i + k) % 5) * 0.1);
        }, workPerItem: rank);
        ComputingContextExecution.ForEach(context, 0, rank, k =>
        {
            for (int j = 0; j < matrix.Columns; j++)
                h[k, j] = T.CreateChecked(0.5 + ((j + k) % 5) * 0.1);
        }, workPerItem: matrix.Columns);
        T epsilon = T.CreateChecked(1e-12);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var wt = w.Transpose();
            var numeratorH = Matrix<T>.Multiply(wt, matrix, context);
            var denominatorH = Matrix<T>.Multiply(wt, Matrix<T>.Multiply(w, h, context), context);
            ComputingContextExecution.ForEach(context, 0, rank, k =>
            {
                for (int j = 0; j < matrix.Columns; j++)
                    h[k, j] *= numeratorH[k, j] / (denominatorH[k, j] + epsilon);
            }, workPerItem: matrix.Columns);
            var ht = h.Transpose();
            var numeratorW = Matrix<T>.Multiply(matrix, ht, context);
            var denominatorW = Matrix<T>.Multiply(Matrix<T>.Multiply(w, h, context), ht, context);
            ComputingContextExecution.ForEach(context, 0, matrix.Rows, i =>
            {
                for (int k = 0; k < rank; k++)
                    w[i, k] *= numeratorW[i, k] / (denominatorW[i, k] + epsilon);
            }, workPerItem: rank);
        }

        return (w, h);
    }

    /// <summary>Classical multidimensional scaling of a distance matrix.</summary>
    /// <typeparam name="T">Floating-point type of the distances.</typeparam>
    /// <param name="distances">Symmetric distance matrix.</param>
    /// <param name="dimensions">Number of coordinates to keep.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Coordinates, one row per point.</returns>
    public static Matrix<T> ClassicalMds<T>(Matrix<T> distances, int dimensions, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = distances.Rows;
        var gram = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                gram[i, j] = -distances[i, j] * distances[i, j] / T.CreateChecked(2);
        }, workPerItem: n);
        var rowMean = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            T sum = T.Zero;
            for (int j = 0; j < n; j++)
                sum += gram[i, j];
            rowMean[i] = sum / T.CreateChecked(n);
        }, workPerItem: n);
        T grand = T.Zero;
        for (int i = 0; i < n; i++)
            grand += rowMean[i];
        grand /= T.CreateChecked(n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                gram[i, j] = gram[i, j] - rowMean[i] - rowMean[j] + grand;
        }, workPerItem: n);
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(gram, context: context);
        int keep = Math.Min(dimensions, n);
        var coordinates = new Matrix<T>(n, keep);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int d = 0; d < keep; d++)
            {
                T scale = eigen.Eigenvalues[d] > T.Zero ? T.Sqrt(eigen.Eigenvalues[d]) : T.Zero;
                coordinates[i, d] = eigen.Eigenvectors[i, d] * scale;
            }
        }, workPerItem: keep);

        return coordinates;
    }

    /// <summary>Nonmetric multidimensional scaling by isotonic regression of the distances.</summary>
    /// <typeparam name="T">Floating-point type of the distances.</typeparam>
    /// <param name="distances">Symmetric distance matrix.</param>
    /// <param name="dimensions">Number of coordinates to keep.</param>
    /// <param name="iterations">Number of stress updates.</param>
    /// <param name="context">Execution policy for independent pairwise distances. Null uses the ambient context. Stress updates stay sequential.</param>
    /// <returns>Coordinates, one row per point.</returns>
    public static Matrix<T> NonmetricMds<T>(Matrix<T> distances, int dimensions, int iterations = 40, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var coordinates = ClassicalMds(distances, dimensions, context);
        int n = distances.Rows;
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            int pairCount = n * (n - 1) / 2;
            var pairValues = new (T Distance, T Target, int I, int J)[pairCount];
            var current = coordinates;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = i + 1; j < n; j++)
                {
                    T sum = T.Zero;
                    for (int d = 0; d < current.Columns; d++)
                    {
                        T diff = current[i, d] - current[j, d];
                        sum += diff * diff;
                    }

                    int index = i * (2 * n - i - 1) / 2 + (j - i - 1);
                    pairValues[index] = (T.Sqrt(sum), distances[i, j], i, j);
                }
            }, workPerItem: n);
            var pairs = pairValues.ToList();

            pairs.Sort((left, right) => left.Target.CompareTo(right.Target));
            var fitted = pairs.Select(pair => pair.Distance).ToArray();
            for (int i = 1; i < fitted.Length; i++)
                if (fitted[i] < fitted[i - 1])
                    fitted[i] = fitted[i - 1];
            var next = new Matrix<T>(n, coordinates.Columns);
            for (int p = 0; p < pairs.Count; p++)
            {
                var pair = pairs[p];
                T scale = pair.Distance <= T.CreateChecked(1e-12) ? T.One : fitted[p] / pair.Distance;
                for (int d = 0; d < coordinates.Columns; d++)
                {
                    T mid = (coordinates[pair.I, d] + coordinates[pair.J, d]) / T.CreateChecked(2);
                    T half = (coordinates[pair.I, d] - coordinates[pair.J, d]) * scale / T.CreateChecked(2);
                    next[pair.I, d] += mid + half;
                    next[pair.J, d] += mid - half;
                }
            }

            var scaled = next;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int d = 0; d < scaled.Columns; d++)
                    scaled[i, d] /= T.CreateChecked(Math.Max(n - 1, 1));
            }, workPerItem: coordinates.Columns);
            coordinates = next;
        }

        return coordinates;
    }

    /// <summary>Fits a linear support vector regression by subgradient descent.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Feature matrix.</param>
    /// <param name="y">Response values.</param>
    /// <param name="epsilon">Width of the insensitive tube.</param>
    /// <param name="penalty">Penalty of residuals outside the tube.</param>
    /// <param name="iterations">Number of gradient steps.</param>
    /// <param name="context">Execution policy for independent residual contributions. Null uses the ambient context.</param>
    /// <returns>Coefficients, intercept first.</returns>
    public static T[] SupportVectorRegression<T>(T[,] x, T[] y, T epsilon, T penalty, int iterations = 400, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int p = x.GetLength(1);
        var weights = new T[p];
        T intercept = T.Zero;
        T rate = T.CreateChecked(0.01);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var gradient = new T[p];
            var interceptGradient = new T[1];
            var parts = new T[n][];
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                T prediction = intercept;
                for (int c = 0; c < p; c++)
                    prediction += weights[c] * x[i, c];
                T error = prediction - y[i];
                T slope = error > epsilon ? T.One : error < -epsilon ? -T.One : T.Zero;
                var local = new T[p + 1];
                local[0] = slope;
                for (int c = 0; c < p; c++)
                    local[c + 1] = slope * x[i, c];
                parts[i] = local;
            }, workPerItem: p);
            for (int i = 0; i < n; i++)
            {
                interceptGradient[0] += parts[i][0];
                for (int c = 0; c < p; c++)
                    gradient[c] += parts[i][c + 1];
            }

            intercept -= rate * penalty * interceptGradient[0] / T.CreateChecked(n);
            for (int c = 0; c < p; c++)
                weights[c] -= rate * (weights[c] + penalty * gradient[c] / T.CreateChecked(n));
        }

        var coefficients = new T[p + 1];
        coefficients[0] = intercept;
        for (int c = 0; c < p; c++)
            coefficients[c + 1] = weights[c];
        return coefficients;
    }

    /// <summary>Fits least-squares boosting with regression stumps.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Feature matrix.</param>
    /// <param name="y">Response values.</param>
    /// <param name="rounds">Number of boosting rounds.</param>
    /// <param name="learningRate">Shrinkage applied to each stump.</param>
    /// <param name="context">Execution policy for independent split evaluations. Null uses the ambient context.</param>
    /// <returns>The fitted model.</returns>
    public static LeastSquaresBoost<T> LeastSquaresBoosting<T>(T[,] x, T[] y, int rounds = 50, T learningRate = default, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (learningRate == T.Zero)
            learningRate = T.CreateChecked(0.1);
        T mean = T.Zero;
        for (int i = 0; i < y.Length; i++)
            mean += y[i];
        mean /= T.CreateChecked(y.Length);
        var residual = new T[y.Length];
        for (int i = 0; i < y.Length; i++)
            residual[i] = y[i] - mean;
        var stumps = new List<(int Feature, T Threshold, T Left, T Right)>();
        for (int round = 0; round < rounds; round++)
        {
            var stump = BestStump(x, residual, context);
            stumps.Add(stump);
            var currentStump = stump;
            ComputingContextExecution.ForEach(context, 0, y.Length, i =>
            {
                T update = x[i, currentStump.Feature] <= currentStump.Threshold ? currentStump.Left : currentStump.Right;
                residual[i] -= learningRate * update;
            }, workPerItem: 1);
        }

        return new LeastSquaresBoost<T>(mean, learningRate, stumps);
    }

    static (int Feature, T Threshold, T Left, T Right) BestStump<T>(T[,] x, T[] residual, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = residual.Length;
        int p = x.GetLength(1);
        var best = (Feature: 0, Threshold: T.Zero, Left: T.Zero, Right: T.Zero, Score: T.PositiveInfinity);
        var scores = new (int Feature, T Threshold, T Left, T Right, T Score)[p];
        ComputingContextExecution.ForEach(context, 0, p, feature =>
        {
            var local = (Feature: feature, Threshold: x[0, feature], Left: T.Zero, Right: T.Zero, Score: T.PositiveInfinity);
            for (int i = 0; i < n; i++)
            {
                T threshold = x[i, feature];
                T leftSum = T.Zero, rightSum = T.Zero;
                int leftCount = 0, rightCount = 0;
                for (int j = 0; j < n; j++)
                {
                    if (x[j, feature] <= threshold)
                    {
                        leftSum += residual[j];
                        leftCount++;
                    }
                    else
                    {
                        rightSum += residual[j];
                        rightCount++;
                    }
                }

                T left = leftCount == 0 ? T.Zero : leftSum / T.CreateChecked(leftCount);
                T right = rightCount == 0 ? T.Zero : rightSum / T.CreateChecked(rightCount);
                T score = T.Zero;
                for (int j = 0; j < n; j++)
                {
                    T prediction = x[j, feature] <= threshold ? left : right;
                    T error = residual[j] - prediction;
                    score += error * error;
                }

                if (score < local.Score)
                    local = (feature, threshold, left, right, score);
            }

            scores[feature] = local;
        }, workPerItem: (long)n * n);
        foreach (var candidate in scores)
            if (candidate.Score < best.Score)
                best = candidate;
        return (best.Feature, best.Threshold, best.Left, best.Right);
    }

    static T[] WeightedFit<T>(T[,] x, T[] y, T[] weights, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int p = x.GetLength(1) + 1;
        var gram = new Matrix<T>(p, p);
        var rhs = new T[p];
        var rows = new T[n][];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            var row = new T[p];
            row[0] = T.One;
            for (int c = 0; c < p - 1; c++)
                row[c + 1] = x[i, c];
            rows[i] = row;
        }, workPerItem: p);
        for (int i = 0; i < n; i++)
        {
            var row = rows[i];
            for (int a = 0; a < p; a++)
            {
                rhs[a] += weights[i] * row[a] * y[i];
                for (int b = 0; b < p; b++)
                    gram[a, b] += weights[i] * row[a] * row[b];
            }
        }

        return SolveDense(gram, rhs);
    }

    static T[] MixedFit<T>(T[,] x, T[] y, int[] groups, T randomVariance, T residualVariance, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int p = x.GetLength(1) + 1;
        int groupCount = groups.Max() + 1;
        T sigma = T.Max(residualVariance, T.CreateChecked(1e-12));
        var gram = new Matrix<T>(p, p);
        var rhs = new T[p];
        var rows = new T[n][];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            var row = new T[p];
            row[0] = T.One;
            for (int c = 0; c < p - 1; c++)
                row[c + 1] = x[i, c];
            rows[i] = row;
        }, workPerItem: p);
        for (int i = 0; i < n; i++)
        {
            for (int a = 0; a < p; a++)
            {
                rhs[a] += rows[i][a] * y[i] / sigma;
                for (int b = 0; b < p; b++)
                    gram[a, b] += rows[i][a] * rows[i][b] / sigma;
            }
        }

        for (int g = 0; g < groupCount; g++)
        {
            var sumX = new T[p];
            T sumY = T.Zero;
            int size = 0;
            for (int i = 0; i < n; i++)
            {
                if (groups[i] != g)
                    continue;
                size++;
                for (int a = 0; a < p; a++)
                    sumX[a] += rows[i][a];
                sumY += y[i];
            }

            if (size == 0)
                continue;
            T lambda = randomVariance / (sigma + T.CreateChecked(size) * randomVariance);
            for (int a = 0; a < p; a++)
            {
                rhs[a] -= lambda * sumX[a] * sumY / sigma;
                for (int b = 0; b < p; b++)
                    gram[a, b] -= lambda * sumX[a] * sumX[b] / sigma;
            }
        }

        return SolveDense(gram, rhs);
    }

    static T[] SolveDense<T>(Matrix<T> matrix, T[] rightHandSide)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = rightHandSide.Length;
        var work = new T[n, n + 1];
        T scale = T.One;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                work[i, j] = matrix[i, j];
                scale = T.Max(scale, T.Abs(matrix[i, j]));
            }

            work[i, n] = rightHandSide[i];
        }

        T floor = scale * T.CreateChecked(1e-12);
        for (int column = 0; column < n; column++)
        {
            int pivot = column;
            for (int row = column + 1; row < n; row++)
                if (T.Abs(work[row, column]) > T.Abs(work[pivot, column]))
                    pivot = row;
            if (T.Abs(work[pivot, column]) <= floor)
            {
                work[column, column] += floor;
                pivot = column;
            }

            if (pivot != column)
                for (int j = column; j <= n; j++)
                    (work[column, j], work[pivot, j]) = (work[pivot, j], work[column, j]);
            for (int row = column + 1; row < n; row++)
            {
                T factor = work[row, column] / work[column, column];
                for (int j = column; j <= n; j++)
                    work[row, j] -= factor * work[column, j];
            }
        }

        var solution = new T[n];
        for (int i = n - 1; i >= 0; i--)
        {
            T sum = work[i, n];
            for (int j = i + 1; j < n; j++)
                sum -= work[i, j] * solution[j];
            solution[i] = work[i, i] == T.Zero ? T.Zero : sum / work[i, i];
        }

        return solution;
    }

    static T[] SolveEqualityProgram<T>(T[] cost, Matrix<T> equality, T[] rightHandSide)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = rightHandSide.Length;
        int cols = cost.Length;
        var a = new T[rows, cols];
        var b = (T[])rightHandSide.Clone();
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
                a[i, j] = equality[i, j];
            if (b[i] < T.Zero)
            {
                b[i] = -b[i];
                for (int j = 0; j < cols; j++)
                    a[i, j] = -a[i, j];
            }
        }

        int width = cols + rows;
        var tableau = new T[rows + 1, width + 1];
        var basis = new int[rows];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
                tableau[i, j] = a[i, j];
            tableau[i, cols + i] = T.One;
            tableau[i, width] = b[i];
            basis[i] = cols + i;
        }

        for (int j = 0; j < cols; j++)
        {
            T sum = T.Zero;
            for (int i = 0; i < rows; i++)
                sum += tableau[i, j];
            tableau[rows, j] = -sum;
        }

        PivotProgram(tableau, basis, rows, width, cols + rows, artificialLimit: width);
        for (int j = 0; j < width; j++)
        {
            T reduced = j < cols ? cost[j] : T.CreateChecked(1e6);
            for (int i = 0; i < rows; i++)
            {
                if (basis[i] < cols)
                    reduced -= cost[basis[i]] * tableau[i, j];
            }

            tableau[rows, j] = j < cols ? reduced : T.CreateChecked(1e6);
        }

        PivotProgram(tableau, basis, rows, width, cols, artificialLimit: cols);
        var solution = new T[cols];
        for (int i = 0; i < rows; i++)
            if (basis[i] < cols)
                solution[basis[i]] = tableau[i, width];
        return solution;
    }

    static void PivotProgram<T>(T[,] tableau, int[] basis, int rows, int width, int enterLimit, int artificialLimit)
        where T : struct, IFloatingPointIeee754<T>
    {
        _ = artificialLimit;
        T tolerance = T.CreateChecked(1e-10);
        for (int iteration = 0; iteration < 4000; iteration++)
        {
            int enter = -1;
            for (int j = 0; j < enterLimit; j++)
            {
                if (tableau[rows, j] < -tolerance && (enter < 0 || tableau[rows, j] < tableau[rows, enter] - tolerance || (T.Abs(tableau[rows, j] - tableau[rows, enter]) <= tolerance && j < enter)))
                    enter = j;
            }

            if (enter < 0)
                return;
            int leave = -1;
            T best = T.PositiveInfinity;
            for (int i = 0; i < rows; i++)
            {
                if (tableau[i, enter] <= tolerance)
                    continue;
                T ratio = tableau[i, width] / tableau[i, enter];
                if (ratio < best - tolerance || (T.Abs(ratio - best) <= tolerance && (leave < 0 || basis[i] < basis[leave])))
                {
                    best = ratio;
                    leave = i;
                }
            }

            if (leave < 0)
                return;
            T pivot = tableau[leave, enter];
            for (int j = 0; j <= width; j++)
                tableau[leave, j] /= pivot;
            for (int i = 0; i <= rows; i++)
            {
                if (i == leave)
                    continue;
                T factor = tableau[i, enter];
                for (int j = 0; j <= width; j++)
                    tableau[i, j] -= factor * tableau[leave, j];
            }

            basis[leave] = enter;
        }
    }

    static T[,] SelectColumns<T>(T[,] x, int[] columns, ComputingContext? context = null)
    {
        var selected = new T[x.GetLength(0), columns.Length];
        ComputingContextExecution.ForEach(context, 0, x.GetLength(0), i =>
        {
            for (int c = 0; c < columns.Length; c++)
                selected[i, c] = x[i, columns[c]];
        }, workPerItem: columns.Length);
        return selected;
    }
}

/// <summary>Least-squares boosting model made of regression stumps.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class LeastSquaresBoost<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T _mean;
    readonly T _learningRate;
    readonly List<(int Feature, T Threshold, T Left, T Right)> _stumps;

    internal LeastSquaresBoost(T mean, T learningRate, List<(int Feature, T Threshold, T Left, T Right)> stumps)
    {
        _mean = mean;
        _learningRate = learningRate;
        _stumps = stumps;
    }

    /// <summary>Predicts the response of one feature row.</summary>
    /// <param name="features">Feature values, one per column of the training matrix.</param>
    /// <returns>Predicted response.</returns>
    public T Predict(T[] features)
    {
        T value = _mean;
        foreach (var stump in _stumps)
        {
            T update = features[stump.Feature] <= stump.Threshold ? stump.Left : stump.Right;
            value += _learningRate * update;
        }

        return value;
    }
}

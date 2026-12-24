using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus;

public static partial class InterpolationMethods
{
    /// <summary>
    /// Fits a cubic smoothing spline to the samples.
    /// When the smoothing parameter is omitted, generalized cross-validation selects it.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">Sample abscissae, strictly increasing.</param>
    /// <param name="y">Sample values, one per abscissa.</param>
    /// <param name="query">Query abscissae. Values outside the sample range use the end cubic.</param>
    /// <param name="smoothing">Smoothing parameter. Null selects the parameter by generalized cross-validation.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context. The parameter search stays sequential.</param>
    /// <returns>Smoothed values at the query abscissae, and the smoothing parameter that was used.</returns>
    public static (T[] Values, T Smoothing) SmoothingSpline<T>(T[] x, T[] y, T[] query, T? smoothing = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length < 3)
            throw new ArgumentException("A smoothing spline needs at least three matching samples.");
        var penalty = Roughness<T>(x, context);
        T lambda = smoothing ?? SelectSmoothing(penalty, y, context);
        var fitted = SmoothValues(penalty, y, lambda, context);
        var result = new T[query.Length];
        ComputingContextExecution.ForEach(context, 0, query.Length, i => result[i] = EvalNatural(x, fitted, query[i]), workPerItem: x.Length);
        return (result, lambda);
    }

    internal static T Spline2<T>(T[] x, T[] y, T[,] values, T qx, T qy)
        where T : struct, IFloatingPointIeee754<T>
    {
        var column = new T[y.Length];
        var row = new T[x.Length];
        for (int j = 0; j < y.Length; j++)
        {
            for (int i = 0; i < x.Length; i++)
                row[i] = values[i, j];
            column[j] = EvalNatural(x, row, qx);
        }

        return EvalNatural(y, column, qy);
    }

    internal static T Makima2<T>(T[] x, T[] y, T[,] values, T qx, T qy)
        where T : struct, IFloatingPointIeee754<T>
    {
        var column = new T[y.Length];
        var row = new T[x.Length];
        for (int j = 0; j < y.Length; j++)
        {
            for (int i = 0; i < x.Length; i++)
                row[i] = values[i, j];
            column[j] = Makima(x, row).Evaluate(qx);
        }

        return Makima(y, column).Evaluate(qy);
    }

    internal static T Spline3<T>(T[] x, T[] y, T[] z, T[,,] values, T qx, T qy, T qz)
        where T : struct, IFloatingPointIeee754<T>
    {
        var plane = new T[z.Length];
        for (int k = 0; k < z.Length; k++)
        {
            var slice = new T[x.Length, y.Length];
            for (int i = 0; i < x.Length; i++)
                for (int j = 0; j < y.Length; j++)
                    slice[i, j] = values[i, j, k];
            plane[k] = Spline2(x, y, slice, qx, qy);
        }

        return EvalNatural(z, plane, qz);
    }

    internal static T Makima3<T>(T[] x, T[] y, T[] z, T[,,] values, T qx, T qy, T qz)
        where T : struct, IFloatingPointIeee754<T>
    {
        var plane = new T[z.Length];
        for (int k = 0; k < z.Length; k++)
        {
            var slice = new T[x.Length, y.Length];
            for (int i = 0; i < x.Length; i++)
                for (int j = 0; j < y.Length; j++)
                    slice[i, j] = values[i, j, k];
            plane[k] = Makima2(x, y, slice, qx, qy);
        }

        return Makima(z, plane).Evaluate(qz);
    }

    static Matrix<T> Roughness<T>(T[] x, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        int m = n - 2;
        var h = new T[n - 1];
        ComputingContextExecution.ForEach(context, 0, n - 1, i => h[i] = x[i + 1] - x[i], workPerItem: 1);
        var r = new Matrix<T>(m, m);
        for (int i = 0; i < m; i++)
        {
            r[i, i] = (h[i] + h[i + 1]) / T.CreateTruncating(3);
            if (i + 1 < m)
            {
                r[i, i + 1] = h[i + 1] / T.CreateTruncating(6);
                r[i + 1, i] = r[i, i + 1];
            }
        }

        var q = new Matrix<T>(n, m);
        for (int i = 0; i < m; i++)
        {
            q[i, i] = T.One / h[i];
            q[i + 1, i] = -T.One / h[i] - T.One / h[i + 1];
            q[i + 2, i] = T.One / h[i + 1];
        }

        var inverse = MatrixAdvanced.InverseLu(r, context);
        var qt = q.Transpose();
        return Matrix<T>.Multiply(q, Matrix<T>.Multiply(inverse, qt, context), context);
    }

    static T[] SmoothValues<T>(Matrix<T> penalty, T[] y, T lambda, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        var system = Matrix<T>.Eye(n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                system[i, j] += lambda * penalty[i, j];
        }, workPerItem: n);
        var inverse = MatrixAdvanced.InverseLu(system, context);
        var fitted = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            T sum = T.Zero;
            for (int j = 0; j < n; j++)
                sum += inverse[i, j] * y[j];
            fitted[i] = sum;
        }, workPerItem: n);

        return fitted;
    }

    static T SelectSmoothing<T>(Matrix<T> penalty, T[] y, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        T best = T.One;
        T bestScore = T.PositiveInfinity;
        for (int step = -6; step <= 6; step++)
        {
            T lambda = T.Pow(T.CreateTruncating(10), T.CreateTruncating(step));
            var fitted = SmoothValues(penalty, y, lambda, context);
            var squares = new T[y.Length];
            ComputingContextExecution.ForEach(context, 0, y.Length, i =>
                squares[i] = (y[i] - fitted[i]) * (y[i] - fitted[i]), workPerItem: 1);
            T rss = T.Zero;
            for (int i = 0; i < y.Length; i++)
                rss += squares[i];
            T trace = T.Zero;
            int n = y.Length;
            var system = Matrix<T>.Eye(n);
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = 0; j < n; j++)
                    system[i, j] += lambda * penalty[i, j];
            }, workPerItem: n);
            var inverse = MatrixAdvanced.InverseLu(system, context);
            for (int i = 0; i < n; i++)
                trace += inverse[i, i];
            T denom = T.One - trace / T.CreateTruncating(n);
            T score = denom == T.Zero ? T.PositiveInfinity : (rss / T.CreateTruncating(n)) / (denom * denom);
            if (score < bestScore)
            {
                bestScore = score;
                best = lambda;
            }
        }

        return best;
    }

    static T EvalNatural<T>(T[] x, T[] y, T query) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        if (n == 1)
            return y[0];
        if (n == 2)
        {
            T t = (query - x[0]) / (x[1] - x[0]);
            return y[0] + t * (y[1] - y[0]);
        }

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
            diag[i] = T.CreateTruncating(2) * (h0 + h1);
            upper[i] = h1;
            rhs[i] = T.CreateTruncating(6) * ((y[i + 1] - y[i]) / h1 - (y[i] - y[i - 1]) / h0);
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
            + ((a * a * a - a) * second[interval] + (b * b * b - b) * second[interval + 1]) * h * h / T.CreateTruncating(6);
    }
}

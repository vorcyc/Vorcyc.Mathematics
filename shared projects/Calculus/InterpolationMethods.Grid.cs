using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.CurveFitting;

namespace Vorcyc.Mathematics.Calculus;

public static partial class InterpolationMethods
{
    /// <summary>
    /// Interpolates samples on a regular two-dimensional grid.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the values.</typeparam>
    /// <param name="x">Grid abscissae along the first dimension, strictly increasing.</param>
    /// <param name="y">Grid abscissae along the second dimension, strictly increasing.</param>
    /// <param name="values">Sample values. The first index follows <paramref name="x"/> and the second follows <paramref name="y"/>.</param>
    /// <param name="queryX">Query coordinates along the first dimension.</param>
    /// <param name="queryY">Query coordinates along the second dimension, one per query.</param>
    /// <param name="method">Interpolation method: nearest, linear, cubic, spline, or makima. Spline and makima extrapolate from the boundary interval.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query.</returns>
    public static T[] InterpolateGrid2<T>(T[] x, T[] y, T[,] values, T[] queryX, T[] queryY, string method = "linear", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (queryX.Length != queryY.Length)
            throw new ArgumentException("Grid queries must have the same length.");
        if (values.GetLength(0) != x.Length || values.GetLength(1) != y.Length)
            throw new ArgumentException("Grid values must match the grid axes.");
        method = method.ToLowerInvariant();
        var result = new T[queryX.Length];
        ComputingContextExecution.ForEach(context, 0, queryX.Length, q =>
        {
            result[q] = method switch
            {
                "nearest" => Nearest2(x, y, values, queryX[q], queryY[q]),
                "cubic" => Cubic2(x, y, values, queryX[q], queryY[q]),
                "spline" => Spline2(x, y, values, queryX[q], queryY[q]),
                "makima" => Makima2(x, y, values, queryX[q], queryY[q]),
                _ => Linear2(x, y, values, queryX[q], queryY[q]),
            };
        }, workPerItem: 8);
        return result;
    }

    /// <summary>
    /// Interpolates samples on a regular three-dimensional grid.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the values.</typeparam>
    /// <param name="x">Grid abscissae along the first dimension, strictly increasing.</param>
    /// <param name="y">Grid abscissae along the second dimension, strictly increasing.</param>
    /// <param name="z">Grid abscissae along the third dimension, strictly increasing.</param>
    /// <param name="values">Sample values indexed by the three axes.</param>
    /// <param name="queryX">Query coordinates along the first dimension.</param>
    /// <param name="queryY">Query coordinates along the second dimension, one per query.</param>
    /// <param name="queryZ">Query coordinates along the third dimension, one per query.</param>
    /// <param name="method">Interpolation method: nearest, linear, cubic, spline, or makima. Spline and makima extrapolate from the boundary interval.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query.</returns>
    public static T[] InterpolateGrid3<T>(T[] x, T[] y, T[] z, T[,,] values, T[] queryX, T[] queryY, T[] queryZ, string method = "linear", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (queryX.Length != queryY.Length || queryX.Length != queryZ.Length)
            throw new ArgumentException("Grid queries must have the same length.");
        if (values.GetLength(0) != x.Length || values.GetLength(1) != y.Length || values.GetLength(2) != z.Length)
            throw new ArgumentException("Grid values must match the grid axes.");
        method = method.ToLowerInvariant();
        var result = new T[queryX.Length];
        ComputingContextExecution.ForEach(context, 0, queryX.Length, q =>
        {
            result[q] = method switch
            {
                "nearest" => Nearest3(x, y, z, values, queryX[q], queryY[q], queryZ[q]),
                "cubic" => Cubic3(x, y, z, values, queryX[q], queryY[q], queryZ[q]),
                "spline" => Spline3(x, y, z, values, queryX[q], queryY[q], queryZ[q]),
                "makima" => Makima3(x, y, z, values, queryX[q], queryY[q], queryZ[q]),
                _ => Linear3(x, y, z, values, queryX[q], queryY[q], queryZ[q]),
            };
        }, workPerItem: 16);
        return result;
    }

    /// <summary>
    /// Evaluates a cubic spline through the samples. The spline uses the existing cubic-spline coefficients.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples. The type must be unmanaged.</typeparam>
    /// <param name="x">Knot abscissae, strictly increasing.</param>
    /// <param name="y">Sample values, one per knot.</param>
    /// <param name="query">Query abscissae. Values outside the knot range use the nearest endpoint.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query.</returns>
    public static T[] CubicSpline<T>(T[] x, T[] y, T[] query, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var spline = new CubicSplineInterpolation<T>(x, y);
        var result = new T[query.Length];
        ComputingContextExecution.ForEach(context, 0, query.Length, i =>
        {
            T q = query[i];
            if (q < x[0]) q = x[0];
            if (q > x[^1]) q = x[^1];
            result[i] = spline.Predict(q);
        });
        return result;
    }

    /// <summary>
    /// Evaluates a natural cubic spline through the samples. The spline uses the existing natural-spline coefficients.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples. The type must be unmanaged.</typeparam>
    /// <param name="x">Knot abscissae, strictly increasing.</param>
    /// <param name="y">Sample values, one per knot.</param>
    /// <param name="query">Query abscissae.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query.</returns>
    public static T[] NaturalCubicSpline<T>(T[] x, T[] y, T[] query, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!SignalProcessing.Transforms.ModeDecomposition.NaturalCubicSpline<T>.TryCreate(x, y, out var spline))
            throw new ArgumentException("Natural cubic spline needs strictly increasing knots and matching values.");
        var result = new T[query.Length];
        ComputingContextExecution.ForEach(context, 0, query.Length, i => result[i] = spline.Evaluate(query[i]));
        return result;
    }

    static int Bracket<T>(T[] axis, T value) where T : struct, IFloatingPointIeee754<T>
    {
        if (value <= axis[0])
            return 0;
        if (value >= axis[^1])
            return Math.Max(axis.Length - 2, 0);
        int lo = 0, hi = axis.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (axis[mid] <= value) lo = mid;
            else hi = mid;
        }

        return lo;
    }

    static int NearestIndex<T>(T[] axis, T value) where T : struct, IFloatingPointIeee754<T>
    {
        int best = 0;
        T distance = T.Abs(axis[0] - value);
        for (int i = 1; i < axis.Length; i++)
        {
            T candidate = T.Abs(axis[i] - value);
            if (candidate < distance)
            {
                distance = candidate;
                best = i;
            }
        }

        return best;
    }

    static T Nearest2<T>(T[] x, T[] y, T[,] values, T qx, T qy) where T : struct, IFloatingPointIeee754<T>
        => values[NearestIndex(x, qx), NearestIndex(y, qy)];

    static T Linear2<T>(T[] x, T[] y, T[,] values, T qx, T qy) where T : struct, IFloatingPointIeee754<T>
    {
        int i = Bracket(x, qx);
        int j = Bracket(y, qy);
        T tx = x[i + 1] == x[i] ? T.Zero : (qx - x[i]) / (x[i + 1] - x[i]);
        T ty = y[j + 1] == y[j] ? T.Zero : (qy - y[j]) / (y[j + 1] - y[j]);
        T a = values[i, j] + (values[i + 1, j] - values[i, j]) * tx;
        T b = values[i, j + 1] + (values[i + 1, j + 1] - values[i, j + 1]) * tx;
        return a + (b - a) * ty;
    }

    static T CubicWeight<T>(T t) where T : struct, IFloatingPointIeee754<T>
    {
        T at = T.Abs(t);
        T half = T.CreateTruncating(0.5);
        if (at <= T.One)
            return (T.CreateTruncating(1.5) * at - T.CreateTruncating(2.5)) * at * at + T.One;
        if (at < T.CreateTruncating(2))
            return ((-half * at + T.CreateTruncating(2.5)) * at - T.CreateTruncating(4)) * at + T.CreateTruncating(2);
        return T.Zero;
    }

    static T Cubic2<T>(T[] x, T[] y, T[,] values, T qx, T qy) where T : struct, IFloatingPointIeee754<T>
    {
        int i = Bracket(x, qx);
        int j = Bracket(y, qy);
        T tx = x[i + 1] == x[i] ? T.Zero : (qx - x[i]) / (x[i + 1] - x[i]);
        T ty = y[j + 1] == y[j] ? T.Zero : (qy - y[j]) / (y[j + 1] - y[j]);
        T sum = T.Zero;
        T weight = T.Zero;
        for (int dx = -1; dx <= 2; dx++)
        {
            int ix = Math.Clamp(i + dx, 0, x.Length - 1);
            T wx = CubicWeight(tx - T.CreateTruncating(dx));
            for (int dy = -1; dy <= 2; dy++)
            {
                int iy = Math.Clamp(j + dy, 0, y.Length - 1);
                T w = wx * CubicWeight(ty - T.CreateTruncating(dy));
                sum += w * values[ix, iy];
                weight += w;
            }
        }

        return weight == T.Zero ? sum : sum / weight;
    }

    static T Nearest3<T>(T[] x, T[] y, T[] z, T[,,] values, T qx, T qy, T qz) where T : struct, IFloatingPointIeee754<T>
        => values[NearestIndex(x, qx), NearestIndex(y, qy), NearestIndex(z, qz)];

    static T Linear3<T>(T[] x, T[] y, T[] z, T[,,] values, T qx, T qy, T qz) where T : struct, IFloatingPointIeee754<T>
    {
        int i = Bracket(x, qx);
        int j = Bracket(y, qy);
        int k = Bracket(z, qz);
        T tx = (qx - x[i]) / (x[i + 1] - x[i]);
        T ty = (qy - y[j]) / (y[j + 1] - y[j]);
        T tz = (qz - z[k]) / (z[k + 1] - z[k]);
        T c00 = values[i, j, k] + (values[i + 1, j, k] - values[i, j, k]) * tx;
        T c10 = values[i, j + 1, k] + (values[i + 1, j + 1, k] - values[i, j + 1, k]) * tx;
        T c01 = values[i, j, k + 1] + (values[i + 1, j, k + 1] - values[i, j, k + 1]) * tx;
        T c11 = values[i, j + 1, k + 1] + (values[i + 1, j + 1, k + 1] - values[i, j + 1, k + 1]) * tx;
        T c0 = c00 + (c10 - c00) * ty;
        T c1 = c01 + (c11 - c01) * ty;
        return c0 + (c1 - c0) * tz;
    }

    static T Cubic3<T>(T[] x, T[] y, T[] z, T[,,] values, T qx, T qy, T qz) where T : struct, IFloatingPointIeee754<T>
    {
        int i = Bracket(x, qx);
        int j = Bracket(y, qy);
        int k = Bracket(z, qz);
        T tx = (qx - x[i]) / (x[i + 1] - x[i]);
        T ty = (qy - y[j]) / (y[j + 1] - y[j]);
        T tz = (qz - z[k]) / (z[k + 1] - z[k]);
        T sum = T.Zero;
        T weight = T.Zero;
        for (int dx = -1; dx <= 2; dx++)
        {
            int ix = Math.Clamp(i + dx, 0, x.Length - 1);
            T wx = CubicWeight(tx - T.CreateTruncating(dx));
            for (int dy = -1; dy <= 2; dy++)
            {
                int iy = Math.Clamp(j + dy, 0, y.Length - 1);
                T wy = wx * CubicWeight(ty - T.CreateTruncating(dy));
                for (int dz = -1; dz <= 2; dz++)
                {
                    int iz = Math.Clamp(k + dz, 0, z.Length - 1);
                    T w = wy * CubicWeight(tz - T.CreateTruncating(dz));
                    sum += w * values[ix, iy, iz];
                    weight += w;
                }
            }
        }

        return weight == T.Zero ? sum : sum / weight;
    }
}

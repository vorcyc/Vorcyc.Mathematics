using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>Piecewise cubic interpolant.</summary>
/// <typeparam name="T">Floating-point type of the abscissae and the values.</typeparam>
public sealed class PiecewisePolynomial<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Sample abscissae, strictly increasing.</summary>
    public required T[] Breaks { get; init; }

    /// <summary>Cubic coefficients per interval, highest power first. Coefficients[i] belongs to the interval that starts at Breaks[i].</summary>
    public required T[][] Coefficients { get; init; }

    /// <summary>Evaluates the interpolant at one abscissa.</summary>
    /// <param name="x">Abscissa. Values outside the sample range use the nearest end interval.</param>
    /// <returns>Interpolated value at <paramref name="x"/>.</returns>
    public T Evaluate(T x)
    {
        int interval = Find(x);
        T dx = x - Breaks[interval];
        T[] c = Coefficients[interval];
        return ((c[0] * dx + c[1]) * dx + c[2]) * dx + c[3];
    }

    /// <summary>Evaluates the derivative of the interpolant at one abscissa.</summary>
    /// <param name="x">Abscissa. Values outside the sample range use the nearest end interval.</param>
    /// <returns>Derivative of the interpolant at <paramref name="x"/>.</returns>
    public T Derivative(T x)
    {
        int interval = Find(x);
        T dx = x - Breaks[interval];
        T[] c = Coefficients[interval];
        return (T.CreateTruncating(3) * c[0] * dx + T.CreateTruncating(2) * c[1]) * dx + c[2];
    }

    /// <summary>Evaluates the interpolant at independent query points.</summary>
    /// <param name="queries">Abscissae to evaluate.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query.</returns>
    public T[] Evaluate(T[] queries, ComputingContext? context = null)
    {
        var result = new T[queries.Length];
        ComputingContextExecution.ForEach(context, 0, queries.Length, i => result[i] = Evaluate(queries[i]));
        return result;
    }

    /// <summary>Evaluates the derivative of the interpolant at independent query points.</summary>
    /// <param name="queries">Abscissae to evaluate.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Derivative values, one per query.</returns>
    public T[] Derivative(T[] queries, ComputingContext? context = null)
    {
        var result = new T[queries.Length];
        ComputingContextExecution.ForEach(context, 0, queries.Length, i => result[i] = Derivative(queries[i]));
        return result;
    }

    int Find(T x)
    {
        int last = Breaks.Length - 2;
        if (x >= Breaks[last + 1])
            return last;
        if (x <= Breaks[0])
            return 0;
        int lo = 0, hi = last;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (x >= Breaks[mid + 1])
                lo = mid + 1;
            else
                hi = mid;
        }

        return Math.Clamp(lo, 0, Coefficients.Length - 1);
    }
}

/// <summary>Shape-preserving interpolation, modified Akima interpolation, and scattered interpolation.</summary>
public static partial class InterpolationMethods
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Integrates a scalar function with adaptive Gauss-Kronrod 7-15 panels.
    /// If <paramref name="b"/> is less than <paramref name="a"/>, the integral is negated.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the limits and the integral.</typeparam>
    /// <param name="integrand">Function to integrate.</param>
    /// <param name="a">Lower limit. The value must be finite.</param>
    /// <param name="b">Upper limit. The value must be finite.</param>
    /// <param name="tolerance">Absolute tolerance of the adaptive subdivision. Null uses 1e-8.</param>
    /// <returns>Approximate integral from <paramref name="a"/> to <paramref name="b"/>.</returns>
    public static T GaussKronrod<T>(SingleVariableFunction<T> integrand, T a, T b, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!T.IsFinite(a) || !T.IsFinite(b))
            throw new ArgumentException("Gauss-Kronrod limits must be finite.");
        T tol = tolerance ?? N<T>(1e-8);
        if (!(tol > T.Zero))
            throw new ArgumentException("Gauss-Kronrod tolerance must be positive.");
        if (a == b)
            return T.Zero;
        if (b < a)
            return -GaussKronrod(integrand, b, a, tol);

        T span = b - a;
        var first = Panel(integrand, a, b);
        var waiting = new Stack<(T Left, T Right, T Value, T Error)>();
        waiting.Push((a, b, first.Value, first.Error));
        T accepted = T.Zero;
        int samples = 15;
        int guard = 0;
        while (waiting.Count > 0 && guard++ < 500)
        {
            var panel = waiting.Pop();
            T budget = tol * (panel.Right - panel.Left) / span;
            if (panel.Error <= T.Max(budget, N<T>(1e-15)) || samples > 6000)
            {
                accepted += panel.Value;
                continue;
            }

            T mid = (panel.Left + panel.Right) / N<T>(2);
            var left = Panel(integrand, panel.Left, mid);
            var right = Panel(integrand, mid, panel.Right);
            samples += 30;
            waiting.Push((mid, panel.Right, right.Value, right.Error));
            waiting.Push((panel.Left, mid, left.Value, left.Error));
        }

        while (waiting.Count > 0)
            accepted += waiting.Pop().Value;
        return accepted;
    }

    /// <summary>
    /// Builds a shape-preserving piecewise cubic Hermite interpolant.
    /// The sample abscissae must be strictly increasing.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the abscissae and the values.</typeparam>
    /// <param name="x">Strictly increasing sample abscissae.</param>
    /// <param name="y">Sample values, one per abscissa.</param>
    /// <returns>Piecewise cubic interpolant.</returns>
    public static PiecewisePolynomial<T> Pchip<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        Validate(x, y);
        int n = x.Length;
        var h = new T[n - 1];
        var delta = new T[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            h[i] = x[i + 1] - x[i];
            delta[i] = (y[i + 1] - y[i]) / h[i];
        }

        var slope = new T[n];
        if (n == 2)
        {
            slope[0] = delta[0];
            slope[1] = delta[0];
        }
        else
        {
            slope[0] = EndSlope(h[0], h[1], delta[0], delta[1]);
            slope[n - 1] = EndSlope(h[n - 2], h[n - 3], delta[n - 2], delta[n - 3]);
            for (int i = 1; i < n - 1; i++)
            {
                if (delta[i - 1] * delta[i] <= T.Zero)
                    continue;
                T w1 = N<T>(2) * h[i] + h[i - 1];
                T w2 = h[i] + N<T>(2) * h[i - 1];
                slope[i] = (w1 + w2) / (w1 / delta[i - 1] + w2 / delta[i]);
            }

            for (int i = 0; i < n - 1; i++)
            {
                if (delta[i] == T.Zero)
                {
                    slope[i] = T.Zero;
                    slope[i + 1] = T.Zero;
                    continue;
                }

                T a = slope[i] / delta[i];
                T b = slope[i + 1] / delta[i];
                if (a > N<T>(3))
                    slope[i] = N<T>(3) * delta[i];
                if (b > N<T>(3))
                    slope[i + 1] = N<T>(3) * delta[i];
            }
        }

        return FromSlopes(x, y, slope);
    }

    /// <summary>
    /// Builds a modified Akima piecewise cubic interpolant.
    /// The sample abscissae must be strictly increasing.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the abscissae and the values.</typeparam>
    /// <param name="x">Strictly increasing sample abscissae.</param>
    /// <param name="y">Sample values, one per abscissa.</param>
    /// <returns>Piecewise cubic interpolant.</returns>
    public static PiecewisePolynomial<T> Makima<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        Validate(x, y);
        return FromSlopes(x, y, ModifiedAkimaSlopes(x, y));
    }

    /// <summary>
    /// Interpolates scattered samples on the plane.
    /// Independent query points follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the values.</typeparam>
    /// <param name="x">Sample x coordinates.</param>
    /// <param name="y">Sample y coordinates, one per sample.</param>
    /// <param name="values">Sample values, one per sample.</param>
    /// <param name="queryX">Query x coordinates.</param>
    /// <param name="queryY">Query y coordinates, one per query.</param>
    /// <param name="method">Interpolation method: nearest, linear, cubic, natural, or v4.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query point.</returns>
    public static T[] ScatteredPlane<T>(T[] x, T[] y, T[] values, T[] queryX, T[] queryY, string method = "linear", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != values.Length || x.Length == 0)
            throw new ArgumentException("Scattered plane samples must be non-empty and the same length.");
        if (queryX.Length != queryY.Length)
            throw new ArgumentException("Scattered plane queries must have the same length.");

        method = method.ToLowerInvariant();
        var result = new T[queryX.Length];
        if (method == "nearest")
        {
            ComputingContextExecution.ForEach(context, 0, queryX.Length, q => result[q] = NearestPlane(x, y, values, queryX[q], queryY[q]), workPerItem: x.Length);
            return result;
        }

        if (method == "v4")
        {
            var coefficients = FitBiharmonic(x, y, values);
            ComputingContextExecution.ForEach(context, 0, queryX.Length, q => result[q] = EvalBiharmonic(x, y, coefficients, queryX[q], queryY[q]), workPerItem: x.Length);
            return result;
        }

        if (x.Length < 3)
            throw new ArgumentException("Scattered plane interpolation needs at least three points.");
        var triangles = Delaunay(x, y);
        T[]? slopeX = null;
        T[]? slopeY = null;
        if (method == "cubic")
            Gradients(x, y, values, out slopeX, out slopeY);

        ComputingContextExecution.ForEach(context, 0, queryX.Length, q =>
        {
            result[q] = method switch
            {
                "cubic" => Cubic(x, y, values, slopeX!, slopeY!, triangles, queryX[q], queryY[q]),
                "natural" => Natural(x, y, values, triangles, queryX[q], queryY[q]),
                _ => Inside(x, y, values, triangles, queryX[q], queryY[q]),
            };
        }, workPerItem: x.Length);
        return result;
    }

    /// <summary>
    /// Interpolates scattered samples in three dimensions. At most 512 samples are used.
    /// Independent query points follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates and the values.</typeparam>
    /// <param name="x">Sample x coordinates.</param>
    /// <param name="y">Sample y coordinates, one per sample.</param>
    /// <param name="z">Sample z coordinates, one per sample.</param>
    /// <param name="values">Sample values, one per sample.</param>
    /// <param name="queryX">Query x coordinates.</param>
    /// <param name="queryY">Query y coordinates, one per query.</param>
    /// <param name="queryZ">Query z coordinates, one per query.</param>
    /// <param name="method">Interpolation method: nearest, linear, or natural.</param>
    /// <param name="context">Execution policy for independent queries. Null uses the ambient context.</param>
    /// <returns>Interpolated values, one per query point.</returns>
    public static T[] ScatteredSpace<T>(T[] x, T[] y, T[] z, T[] values, T[] queryX, T[] queryY, T[] queryZ, string method = "linear", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != z.Length || x.Length != values.Length || x.Length == 0)
            throw new ArgumentException("Scattered space samples must be non-empty and the same length.");
        if (queryX.Length != queryY.Length || queryX.Length != queryZ.Length)
            throw new ArgumentException("Scattered space queries must have the same length.");
        if (x.Length > 512)
            throw new ArgumentException("Three-dimensional scattered interpolation accepts at most 512 points.");

        method = method.ToLowerInvariant();
        var result = new T[queryX.Length];
        if (method == "nearest")
        {
            ComputingContextExecution.ForEach(context, 0, queryX.Length, q => result[q] = NearestSpace(x, y, z, values, queryX[q], queryY[q], queryZ[q]), workPerItem: x.Length);
            return result;
        }

        if (x.Length < 4)
        {
            Array.Fill(result, T.NaN);
            return result;
        }

        var mesh = BuildMesh(x, y, z);
        ComputingContextExecution.ForEach(context, 0, queryX.Length, q =>
        {
            Locate(mesh, queryX[q], queryY[q], queryZ[q], out T px, out T py, out T pz);
            result[q] = method == "natural"
                ? Laplace(mesh, values, px, py, pz)
                : InsideTetra(mesh.X, mesh.Y, mesh.Z, values, mesh.Tets, px, py, pz);
        }, workPerItem: x.Length);
        return result;
    }

    static (T Value, T Error) Panel<T>(SingleVariableFunction<T> integrand, T a, T b) where T : struct, IFloatingPointIeee754<T>
    {
        double[] node = [0.9914553711208126, 0.9491079123427585, 0.8648644233597691, 0.7415311855993944, 0.5860872354676911, 0.4058451513773972, 0.2077849550078985, 0.0];
        double[] kronrodWeight = [0.022935322010529225, 0.06309209262997855, 0.10479001032225018, 0.14065325971552592, 0.16900472663926790, 0.19035057806478541, 0.20443294007529889, 0.20948214108472783];
        double[] gaussWeight = [0.1294849661688697, 0.27970539148927667, 0.38183005050511894, 0.4179591836734694];
        T mid = (a + b) / N<T>(2);
        T half = (b - a) / N<T>(2);
        T center = integrand(mid);
        T kronrod = N<T>(kronrodWeight[7]) * center;
        T gauss = N<T>(gaussWeight[3]) * center;
        for (int i = 0; i < 7; i++)
        {
            T dx = half * N<T>(node[i]);
            T sum = integrand(mid - dx) + integrand(mid + dx);
            kronrod += N<T>(kronrodWeight[i]) * sum;
            if ((i & 1) == 1)
                gauss += N<T>(gaussWeight[i >> 1]) * sum;
        }

        kronrod *= half;
        gauss *= half;
        return (kronrod, T.Abs(kronrod - gauss));
    }

    static void Validate<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length < 2)
            throw new ArgumentException("Interpolation requires at least two matching samples.");
        for (int i = 1; i < x.Length; i++)
            if (!(x[i] > x[i - 1]))
                throw new ArgumentException("Sample sites must be strictly increasing.");
    }

    static T EndSlope<T>(T h0, T h1, T d0, T d1) where T : struct, IFloatingPointIeee754<T>
    {
        T slope = ((N<T>(2) * h0 + h1) * d0 - h0 * d1) / (h0 + h1);
        if (slope * d0 <= T.Zero)
            return T.Zero;
        if (d0 * d1 < T.Zero && T.Abs(slope) > T.Abs(N<T>(3) * d0))
            return N<T>(3) * d0;
        return slope;
    }

    static T[] ModifiedAkimaSlopes<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        var slope = new T[n];
        var secant = new T[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            T width = x[i + 1] - x[i];
            secant[i] = width == T.Zero ? T.Zero : (y[i + 1] - y[i]) / width;
        }

        if (n == 2)
        {
            slope[0] = secant[0];
            slope[1] = secant[0];
            return slope;
        }

        var ext = new T[n + 3];
        ext[1] = N<T>(2) * secant[0] - secant[1];
        ext[0] = N<T>(2) * ext[1] - secant[0];
        Array.Copy(secant, 0, ext, 2, secant.Length);
        ext[n + 1] = N<T>(2) * secant[^1] - secant[^2];
        ext[n + 2] = N<T>(2) * ext[n + 1] - secant[^1];
        for (int i = 0; i < n; i++)
        {
            T left = ext[i];
            T midL = ext[i + 1];
            T midR = ext[i + 2];
            T right = ext[i + 3];
            T f1 = T.Abs(right - midR) + N<T>(0.5) * T.Abs(right + midR);
            T f2 = T.Abs(midL - left) + N<T>(0.5) * T.Abs(midL + left);
            slope[i] = f1 + f2 == T.Zero ? N<T>(0.5) * (midL + midR) : (f1 * midL + f2 * midR) / (f1 + f2);
        }

        return slope;
    }

    static PiecewisePolynomial<T> FromSlopes<T>(T[] x, T[] y, T[] slope) where T : struct, IFloatingPointIeee754<T>
    {
        var coefficients = new T[x.Length - 1][];
        for (int i = 0; i < coefficients.Length; i++)
        {
            T h = x[i + 1] - x[i];
            T delta = (y[i + 1] - y[i]) / h;
            T c0 = (slope[i] + slope[i + 1] - N<T>(2) * delta) / (h * h);
            T c1 = (N<T>(3) * delta - N<T>(2) * slope[i] - slope[i + 1]) / h;
            coefficients[i] = [c0, c1, slope[i], y[i]];
        }

        return new PiecewisePolynomial<T> { Breaks = (T[])x.Clone(), Coefficients = coefficients };
    }

    static T NearestPlane<T>(T[] x, T[] y, T[] values, T qx, T qy) where T : struct, IFloatingPointIeee754<T>
    {
        int best = 0;
        T distance = T.PositiveInfinity;
        for (int i = 0; i < x.Length; i++)
        {
            T dx = x[i] - qx;
            T dy = y[i] - qy;
            T squared = dx * dx + dy * dy;
            if (squared < distance)
            {
                distance = squared;
                best = i;
            }
        }

        return values[best];
    }

    static T NearestSpace<T>(T[] x, T[] y, T[] z, T[] values, T qx, T qy, T qz) where T : struct, IFloatingPointIeee754<T>
    {
        int best = 0;
        T distance = T.PositiveInfinity;
        for (int i = 0; i < x.Length; i++)
        {
            T dx = x[i] - qx;
            T dy = y[i] - qy;
            T dz = z[i] - qz;
            T squared = dx * dx + dy * dy + dz * dz;
            if (squared < distance)
            {
                distance = squared;
                best = i;
            }
        }

        return values[best];
    }

    static T Plate<T>(T radius) where T : struct, IFloatingPointIeee754<T>
        => radius < N<T>(1e-14) ? T.Zero : radius * radius * (T.Log(radius) - T.One);

    static T[] FitBiharmonic<T>(T[] x, T[] y, T[] values) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        if (n < 3)
            throw new ArgumentException("Scattered v4 interpolation needs at least three points.");
        int width = n + 3;
        var matrix = new T[width * width];
        var rhs = new T[width];
        for (int i = 0; i < n; i++)
        {
            rhs[i] = values[i];
            for (int j = 0; j < n; j++)
            {
                T dx = x[i] - x[j];
                T dy = y[i] - y[j];
                matrix[i * width + j] = Plate(T.Sqrt(dx * dx + dy * dy));
            }

            matrix[i * width + n] = T.One;
            matrix[i * width + n + 1] = x[i];
            matrix[i * width + n + 2] = y[i];
            matrix[n * width + i] = T.One;
            matrix[(n + 1) * width + i] = x[i];
            matrix[(n + 2) * width + i] = y[i];
        }

        if (!SolveDense(matrix, rhs, width))
            throw new ArgumentException("Scattered v4 interpolation could not fit these points.");
        return rhs;
    }

    static T EvalBiharmonic<T>(T[] x, T[] y, T[] coefficients, T qx, T qy) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        T value = coefficients[n] + coefficients[n + 1] * qx + coefficients[n + 2] * qy;
        for (int i = 0; i < n; i++)
        {
            T dx = x[i] - qx;
            T dy = y[i] - qy;
            value += coefficients[i] * Plate(T.Sqrt(dx * dx + dy * dy));
        }

        return value;
    }

    static bool SolveDense<T>(T[] matrix, T[] rhs, int n) where T : struct, IFloatingPointIeee754<T>
    {
        var coefficients = new Matrix<T>(n, n);
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
                coefficients[r, c] = matrix[r * n + c];
        }

        var solution = new T[n];
        try
        {
            LinearEquationSolver.GaussianEliminationSolve(coefficients, rhs, solution);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        Array.Copy(solution, rhs, n);
        return true;
    }

    static int[][] Delaunay<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
        => Vorcyc.Mathematics.Numerics.Geometry.Delaunay(x, y);

    static int[][] DelaunayCore<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        T minX = x[0], maxX = x[0], minY = y[0], maxY = y[0];
        for (int i = 1; i < n; i++)
        {
            minX = T.Min(minX, x[i]);
            maxX = T.Max(maxX, x[i]);
            minY = T.Min(minY, y[i]);
            maxY = T.Max(maxY, y[i]);
        }

        T span = T.Max(T.Max(maxX - minX, maxY - minY), T.One) * N<T>(16);
        T midX = (minX + maxX) / N<T>(2);
        T midY = (minY + maxY) / N<T>(2);
        var sx = new T[n + 3];
        var sy = new T[n + 3];
        Array.Copy(x, sx, n);
        Array.Copy(y, sy, n);
        sx[n] = midX - span;
        sy[n] = midY - span;
        sx[n + 1] = midX + span;
        sy[n + 1] = midY - span;
        sx[n + 2] = midX;
        sy[n + 2] = midY + span;
        var triangles = new List<(int A, int B, int C)> { (n, n + 1, n + 2) };
        for (int p = 0; p < n; p++)
        {
            var bad = new List<int>();
            for (int t = 0; t < triangles.Count; t++)
            {
                var tri = triangles[t];
                if (InCircle(sx[tri.A], sy[tri.A], sx[tri.B], sy[tri.B], sx[tri.C], sy[tri.C], sx[p], sy[p]))
                    bad.Add(t);
            }

            var edges = new List<(int U, int V)>();
            foreach (int index in bad)
            {
                var tri = triangles[index];
                Toggle(edges, tri.A, tri.B);
                Toggle(edges, tri.B, tri.C);
                Toggle(edges, tri.C, tri.A);
            }

            for (int i = bad.Count - 1; i >= 0; i--)
                triangles.RemoveAt(bad[i]);
            foreach (var edge in edges)
                triangles.Add((edge.U, edge.V, p));
        }

        var kept = new List<int[]>();
        foreach (var tri in triangles)
        {
            if (tri.A < n && tri.B < n && tri.C < n)
                kept.Add([tri.A, tri.B, tri.C]);
        }

        return kept.ToArray();
    }

    static void Toggle(List<(int U, int V)> edges, int u, int v)
    {
        for (int i = 0; i < edges.Count; i++)
        {
            if (edges[i].U == v && edges[i].V == u)
            {
                edges.RemoveAt(i);
                return;
            }
        }

        edges.Add((u, v));
    }

    static bool InCircle<T>(T ax, T ay, T bx, T by, T cx, T cy, T px, T py) where T : struct, IFloatingPointIeee754<T>
    {
        if ((bx - ax) * (cy - ay) - (by - ay) * (cx - ax) < T.Zero)
            (bx, by, cx, cy) = (cx, cy, bx, by);
        T apx = ax - px, apy = ay - py;
        T bpx = bx - px, bpy = by - py;
        T cpx = cx - px, cpy = cy - py;
        T det = (apx * apx + apy * apy) * (bpx * cpy - cpx * bpy)
            - (bpx * bpx + bpy * bpy) * (apx * cpy - cpx * apy)
            + (cpx * cpx + cpy * cpy) * (apx * bpy - bpx * apy);
        T scale = apx * apx + apy * apy + bpx * bpx + bpy * bpy + cpx * cpx + cpy * cpy;
        return det > N<T>(1e-10) * (scale * scale + T.One);
    }

    static T Inside<T>(T[] x, T[] y, T[] values, int[][] triangles, T px, T py) where T : struct, IFloatingPointIeee754<T>
    {
        foreach (var tri in triangles)
        {
            if (!Barycentric(x, y, tri, px, py, out T u, out T v, out T w))
                continue;
            return u * values[tri[0]] + v * values[tri[1]] + w * values[tri[2]];
        }

        return T.NaN;
    }

    static bool Barycentric<T>(T[] x, T[] y, int[] tri, T px, T py, out T u, out T v, out T w)
        where T : struct, IFloatingPointIeee754<T>
    {
        T ax = x[tri[0]], ay = y[tri[0]];
        T bx = x[tri[1]], by = y[tri[1]];
        T cx = x[tri[2]], cy = y[tri[2]];
        T den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy);
        u = v = w = T.Zero;
        if (T.Abs(den) < N<T>(1e-18))
            return false;
        u = ((by - cy) * (px - cx) + (cx - bx) * (py - cy)) / den;
        v = ((cy - ay) * (px - cx) + (ax - cx) * (py - cy)) / den;
        w = T.One - u - v;
        return u >= N<T>(-1e-9) && v >= N<T>(-1e-9) && w >= N<T>(-1e-9);
    }

    static void Gradients<T>(T[] x, T[] y, T[] values, out T[] dx, out T[] dy) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        dx = new T[n];
        dy = new T[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
                order[j] = j;
            int origin = i;
            Array.Sort(order, (a, b) =>
            {
                T da = (x[a] - x[origin]) * (x[a] - x[origin]) + (y[a] - y[origin]) * (y[a] - y[origin]);
                T db = (x[b] - x[origin]) * (x[b] - x[origin]) + (y[b] - y[origin]) * (y[b] - y[origin]);
                return da.CompareTo(db);
            });
            T a00 = T.Zero, a01 = T.Zero, a11 = T.Zero, b0 = T.Zero, b1 = T.Zero;
            int used = Math.Min(n - 1, 6);
            for (int k = 1; k <= used; k++)
            {
                int j = order[k];
                T ux = x[j] - x[i];
                T uy = y[j] - y[i];
                T dv = values[j] - values[i];
                a00 += ux * ux;
                a01 += ux * uy;
                a11 += uy * uy;
                b0 += ux * dv;
                b1 += uy * dv;
            }

            T det = a00 * a11 - a01 * a01;
            if (T.Abs(det) <= N<T>(1e-18) * (T.One + a00 * a11))
                continue;
            dx[i] = (b0 * a11 - a01 * b1) / det;
            dy[i] = (a00 * b1 - a01 * b0) / det;
        }
    }

    static T Cubic<T>(T[] x, T[] y, T[] values, T[] dx, T[] dy, int[][] triangles, T px, T py)
        where T : struct, IFloatingPointIeee754<T>
    {
        foreach (var tri in triangles)
        {
            if (!Barycentric(x, y, tri, px, py, out T u, out T v, out T w))
                continue;
            T p0x = x[tri[0]], p0y = y[tri[0]];
            T p1x = x[tri[1]], p1y = y[tri[1]];
            T p2x = x[tri[2]], p2y = y[tri[2]];
            T f0 = values[tri[0]], f1 = values[tri[1]], f2 = values[tri[2]];
            T Edge(T value, T gx, T gy, T ex, T ey) => value + (gx * ex + gy * ey) / N<T>(3);
            T b300 = f0, b030 = f1, b003 = f2;
            T b210 = Edge(f0, dx[tri[0]], dy[tri[0]], p1x - p0x, p1y - p0y);
            T b120 = Edge(f1, dx[tri[1]], dy[tri[1]], p0x - p1x, p0y - p1y);
            T b021 = Edge(f1, dx[tri[1]], dy[tri[1]], p2x - p1x, p2y - p1y);
            T b012 = Edge(f2, dx[tri[2]], dy[tri[2]], p1x - p2x, p1y - p2y);
            T b102 = Edge(f2, dx[tri[2]], dy[tri[2]], p0x - p2x, p0y - p2y);
            T b201 = Edge(f0, dx[tri[0]], dy[tri[0]], p2x - p0x, p2y - p0y);
            T b111 = (b210 + b120 + b021 + b012 + b102 + b201) / N<T>(4) - (b300 + b030 + b003) / N<T>(6);
            return b300 * u * u * u + b030 * v * v * v + b003 * w * w * w
                + N<T>(3) * b210 * u * u * v + N<T>(3) * b120 * u * v * v
                + N<T>(3) * b021 * v * v * w + N<T>(3) * b012 * v * w * w
                + N<T>(3) * b102 * w * w * u + N<T>(3) * b201 * w * u * u
                + N<T>(6) * b111 * u * v * w;
        }

        return T.NaN;
    }

    static T Natural<T>(T[] x, T[] y, T[] values, int[][] triangles, T px, T py) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < x.Length; i++)
        {
            T dx = x[i] - px;
            T dy = y[i] - py;
            if (dx * dx + dy * dy <= N<T>(1e-20))
                return values[i];
        }

        var cavity = new List<int>();
        for (int t = 0; t < triangles.Length; t++)
        {
            var tri = triangles[t];
            if (InCircle(x[tri[0]], y[tri[0]], x[tri[1]], y[tri[1]], x[tri[2]], y[tri[2]], px, py))
                cavity.Add(t);
        }

        if (cavity.Count == 0)
            return T.NaN;
        var edges = new List<(int U, int V)>();
        foreach (int index in cavity)
        {
            var tri = triangles[index];
            Toggle(edges, tri[0], tri[1]);
            Toggle(edges, tri[1], tri[2]);
            Toggle(edges, tri[2], tri[0]);
        }

        var centers = new (T X, T Y)[edges.Count];
        for (int i = 0; i < edges.Count; i++)
        {
            if (!Circumcenter(x[edges[i].U], y[edges[i].U], x[edges[i].V], y[edges[i].V], px, py, out T cx, out T cy))
                return Inside(x, y, values, triangles, px, py);
            centers[i] = (cx, cy);
        }

        T weightSum = T.Zero;
        T total = T.Zero;
        var seen = new bool[x.Length];
        for (int i = 0; i < edges.Count; i++)
        {
            Consider(edges[i].U);
            Consider(edges[i].V);
        }

        return weightSum <= T.Zero ? Inside(x, y, values, triangles, px, py) : total / weightSum;

        void Consider(int vertex)
        {
            if (seen[vertex])
                return;
            seen[vertex] = true;
            var hits = new List<int>();
            for (int e = 0; e < edges.Count; e++)
            {
                if (edges[e].U == vertex || edges[e].V == vertex)
                    hits.Add(e);
            }

            if (hits.Count != 2)
                return;
            T lx = centers[hits[0]].X - centers[hits[1]].X;
            T ly = centers[hits[0]].Y - centers[hits[1]].Y;
            T length = T.Sqrt(lx * lx + ly * ly);
            T dist = T.Sqrt((x[vertex] - px) * (x[vertex] - px) + (y[vertex] - py) * (y[vertex] - py));
            if (dist < N<T>(1e-14))
                return;
            T weight = length / dist;
            weightSum += weight;
            total += weight * values[vertex];
        }
    }

    static bool Circumcenter<T>(T ax, T ay, T bx, T by, T cx, T cy, out T ux, out T uy)
        where T : struct, IFloatingPointIeee754<T>
    {
        T d = N<T>(2) * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
        ux = uy = T.Zero;
        if (T.Abs(d) < N<T>(1e-18))
            return false;
        T a2 = ax * ax + ay * ay;
        T b2 = bx * bx + by * by;
        T c2 = cx * cx + cy * cy;
        ux = (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d;
        uy = (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d;
        return true;
    }

    sealed class Mesh3<T> where T : struct, IFloatingPointIeee754<T>
    {
        public required T Cx { get; init; }
        public required T Cy { get; init; }
        public required T Cz { get; init; }
        public required T Span { get; init; }
        public required T[] X { get; init; }
        public required T[] Y { get; init; }
        public required T[] Z { get; init; }
        public required List<(int A, int B, int C, int D)> Tets { get; init; }
    }

    static void Locate<T>(Mesh3<T> mesh, T x, T y, T z, out T px, out T py, out T pz)
        where T : struct, IFloatingPointIeee754<T>
    {
        px = (x - mesh.Cx) / mesh.Span;
        py = (y - mesh.Cy) / mesh.Span;
        pz = (z - mesh.Cz) / mesh.Span;
    }

    static Mesh3<T> BuildMesh<T>(T[] x, T[] y, T[] z) where T : struct, IFloatingPointIeee754<T>
    {
        int n = x.Length;
        T minX = x[0], maxX = x[0], minY = y[0], maxY = y[0], minZ = z[0], maxZ = z[0];
        for (int i = 1; i < n; i++)
        {
            minX = T.Min(minX, x[i]);
            maxX = T.Max(maxX, x[i]);
            minY = T.Min(minY, y[i]);
            maxY = T.Max(maxY, y[i]);
            minZ = T.Min(minZ, z[i]);
            maxZ = T.Max(maxZ, z[i]);
        }

        T cx = (minX + maxX) / N<T>(2);
        T cy = (minY + maxY) / N<T>(2);
        T cz = (minZ + maxZ) / N<T>(2);
        T span = T.Max(maxX - minX, T.Max(maxY - minY, maxZ - minZ));
        if (span < N<T>(1e-15))
            span = T.One;

        var workX = new T[n + 4];
        var workY = new T[n + 4];
        var workZ = new T[n + 4];
        for (int i = 0; i < n; i++)
        {
            workX[i] = (x[i] - cx) / span;
            workY[i] = (y[i] - cy) / span;
            workZ[i] = (z[i] - cz) / span;
        }

        T radius = N<T>(16);
        T unit = radius / T.Sqrt(N<T>(3));
        (double X, double Y, double Z)[] dirs = [(1, 1, 1), (1, -1, -1), (-1, 1, -1), (-1, -1, 1)];
        for (int k = 0; k < 4; k++)
        {
            workX[n + k] = N<T>(dirs[k].X) * unit;
            workY[n + k] = N<T>(dirs[k].Y) * unit;
            workZ[n + k] = N<T>(dirs[k].Z) * unit;
        }

        var meshX = (T[])workX.Clone();
        var meshY = (T[])workY.Clone();
        var meshZ = (T[])workZ.Clone();
        for (int i = 0; i < n; i++)
        {
            T shift = N<T>(i + 1) * N<T>(1e-8);
            meshX[i] += shift;
            meshY[i] += shift * N<T>(0.5);
            meshZ[i] += shift * N<T>(0.25);
        }

        var mesh = new List<(int A, int B, int C, int D)> { Orient(meshX, meshY, meshZ, n, n + 1, n + 2, n + 3) };
        for (int p = 0; p < n; p++)
            Insert(mesh, meshX, meshY, meshZ, p);

        var tets = new List<(int A, int B, int C, int D)>();
        foreach (var tet in mesh)
        {
            if (tet.A >= n || tet.B >= n || tet.C >= n || tet.D >= n)
                continue;
            T volume = Volume(workX, workY, workZ, tet.A, tet.B, tet.C, tet.D);
            if (T.Abs(volume) <= N<T>(1e-14))
                continue;
            tets.Add(volume > T.Zero ? tet : (tet.A, tet.C, tet.B, tet.D));
        }

        var samplesX = new T[n];
        var samplesY = new T[n];
        var samplesZ = new T[n];
        Array.Copy(workX, samplesX, n);
        Array.Copy(workY, samplesY, n);
        Array.Copy(workZ, samplesZ, n);
        return new Mesh3<T> { Cx = cx, Cy = cy, Cz = cz, Span = span, X = samplesX, Y = samplesY, Z = samplesZ, Tets = tets };
    }

    static (int A, int B, int C, int D) Orient<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d)
        where T : struct, IFloatingPointIeee754<T>
        => Volume(x, y, z, a, b, c, d) < T.Zero ? (a, c, b, d) : (a, b, c, d);

    static void Insert<T>(List<(int A, int B, int C, int D)> mesh, T[] x, T[] y, T[] z, int point)
        where T : struct, IFloatingPointIeee754<T>
    {
        var bad = new List<int>();
        for (int t = 0; t < mesh.Count; t++)
        {
            var tet = mesh[t];
            if (InSphere(x, y, z, tet.A, tet.B, tet.C, tet.D, point))
                bad.Add(t);
        }

        if (bad.Count == 0)
        {
            for (int t = 0; t < mesh.Count; t++)
            {
                if (!Contains(x, y, z, mesh[t], point))
                    continue;
                bad.Add(t);
                break;
            }
        }

        if (bad.Count == 0)
            return;

        var faces = new Dictionary<(int, int, int), int>();
        foreach (int index in bad)
        {
            var tet = mesh[index];
            Bump(faces, tet.A, tet.B, tet.C);
            Bump(faces, tet.A, tet.B, tet.D);
            Bump(faces, tet.A, tet.C, tet.D);
            Bump(faces, tet.B, tet.C, tet.D);
        }

        for (int i = bad.Count - 1; i >= 0; i--)
            mesh.RemoveAt(bad[i]);
        foreach (var face in faces)
        {
            if (face.Value != 1)
                continue;
            var (a, b, c) = face.Key;
            T volume = VolumeAt(x[a], y[a], z[a], x[b], y[b], z[b], x[c], y[c], z[c], x[point], y[point], z[point]);
            if (T.Abs(volume) <= N<T>(1e-14))
                continue;
            mesh.Add(volume > T.Zero ? (a, b, c, point) : (a, c, b, point));
        }
    }

    static bool InSphere<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d, int point)
        where T : struct, IFloatingPointIeee754<T>
    {
        T whole = Volume(x, y, z, a, b, c, d);
        if (T.Abs(whole) <= N<T>(1e-14))
            return false;
        T lifted = Lifted(x, y, z, a, b, c, d, point);
        bool inside = whole > T.Zero ? lifted < T.Zero : lifted > T.Zero;
        return inside && T.Abs(lifted) > N<T>(1e-8);
    }

    static bool InSpherePoint<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d, T px, T py, T pz)
        where T : struct, IFloatingPointIeee754<T>
    {
        T whole = Volume(x, y, z, a, b, c, d);
        if (T.Abs(whole) <= N<T>(1e-14))
            return false;
        T lifted = LiftedPoint(x, y, z, a, b, c, d, px, py, pz);
        bool inside = whole > T.Zero ? lifted < T.Zero : lifted > T.Zero;
        return inside && T.Abs(lifted) > N<T>(1e-8);
    }

    static bool Contains<T>(T[] x, T[] y, T[] z, (int A, int B, int C, int D) tetra, int point)
        where T : struct, IFloatingPointIeee754<T>
    {
        T whole = Volume(x, y, z, tetra.A, tetra.B, tetra.C, tetra.D);
        if (T.Abs(whole) <= N<T>(1e-14))
            return false;
        T wa = Volume(x, y, z, point, tetra.B, tetra.C, tetra.D) / whole;
        T wb = Volume(x, y, z, tetra.A, point, tetra.C, tetra.D) / whole;
        T wc = Volume(x, y, z, tetra.A, tetra.B, point, tetra.D) / whole;
        T wd = Volume(x, y, z, tetra.A, tetra.B, tetra.C, point) / whole;
        return wa >= N<T>(-1e-8) && wb >= N<T>(-1e-8) && wc >= N<T>(-1e-8) && wd >= N<T>(-1e-8);
    }

    static void Bump(Dictionary<(int, int, int), int> faces, int a, int b, int c)
    {
        if (a == b || b == c || a == c)
            return;
        if (a > b) (a, b) = (b, a);
        if (b > c) (b, c) = (c, b);
        if (a > b) (a, b) = (b, a);
        var key = (a, b, c);
        faces.TryGetValue(key, out int count);
        faces[key] = count + 1;
    }

    static T InsideTetra<T>(T[] x, T[] y, T[] z, T[] values, List<(int A, int B, int C, int D)> tetras, T px, T py, T pz)
        where T : struct, IFloatingPointIeee754<T>
    {
        foreach (var tetra in tetras)
        {
            T whole = Volume(x, y, z, tetra.A, tetra.B, tetra.C, tetra.D);
            if (T.Abs(whole) <= N<T>(1e-14))
                continue;
            T wa = VolumeAt(px, py, pz, x[tetra.B], y[tetra.B], z[tetra.B], x[tetra.C], y[tetra.C], z[tetra.C], x[tetra.D], y[tetra.D], z[tetra.D]) / whole;
            T wb = VolumeAt(x[tetra.A], y[tetra.A], z[tetra.A], px, py, pz, x[tetra.C], y[tetra.C], z[tetra.C], x[tetra.D], y[tetra.D], z[tetra.D]) / whole;
            T wc = VolumeAt(x[tetra.A], y[tetra.A], z[tetra.A], x[tetra.B], y[tetra.B], z[tetra.B], px, py, pz, x[tetra.D], y[tetra.D], z[tetra.D]) / whole;
            T wd = Volume(x, y, z, tetra.A, tetra.B, tetra.C, px, py, pz) / whole;
            if (wa >= N<T>(-1e-8) && wb >= N<T>(-1e-8) && wc >= N<T>(-1e-8) && wd >= N<T>(-1e-8))
                return wa * values[tetra.A] + wb * values[tetra.B] + wc * values[tetra.C] + wd * values[tetra.D];
        }

        return T.NaN;
    }

    static T Volume<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d) where T : struct, IFloatingPointIeee754<T>
        => VolumeAt(x[a], y[a], z[a], x[b], y[b], z[b], x[c], y[c], z[c], x[d], y[d], z[d]);

    static T Volume<T>(T[] x, T[] y, T[] z, int a, int b, int c, T px, T py, T pz) where T : struct, IFloatingPointIeee754<T>
        => VolumeAt(x[a], y[a], z[a], x[b], y[b], z[b], x[c], y[c], z[c], px, py, pz);

    static T VolumeAt<T>(T ax, T ay, T az, T bx, T by, T bz, T cx, T cy, T cz, T dx, T dy, T dz)
        where T : struct, IFloatingPointIeee754<T>
    {
        T bax = bx - ax, bay = by - ay, baz = bz - az;
        T cax = cx - ax, cay = cy - ay, caz = cz - az;
        T dax = dx - ax, day = dy - ay, daz = dz - az;
        T crossX = cay * daz - caz * day;
        T crossY = caz * dax - cax * daz;
        T crossZ = cax * day - cay * dax;
        return bax * crossX + bay * crossY + baz * crossZ;
    }

    static T Lifted<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d, int p) where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = new T[25];
        Fill(a, 0);
        Fill(b, 1);
        Fill(c, 2);
        Fill(d, 3);
        Fill(p, 4);
        return Determinant5(matrix);

        void Fill(int index, int row)
        {
            T px = x[index], py = y[index], pz = z[index];
            matrix[row * 5] = px;
            matrix[row * 5 + 1] = py;
            matrix[row * 5 + 2] = pz;
            matrix[row * 5 + 3] = px * px + py * py + pz * pz;
            matrix[row * 5 + 4] = T.One;
        }
    }

    static T LiftedPoint<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d, T px, T py, T pz)
        where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = new T[25];
        Fill(a, 0);
        Fill(b, 1);
        Fill(c, 2);
        Fill(d, 3);
        matrix[20] = px;
        matrix[21] = py;
        matrix[22] = pz;
        matrix[23] = px * px + py * py + pz * pz;
        matrix[24] = T.One;
        return Determinant5(matrix);

        void Fill(int index, int row)
        {
            T sx = x[index], sy = y[index], sz = z[index];
            matrix[row * 5] = sx;
            matrix[row * 5 + 1] = sy;
            matrix[row * 5 + 2] = sz;
            matrix[row * 5 + 3] = sx * sx + sy * sy + sz * sz;
            matrix[row * 5 + 4] = T.One;
        }
    }

    static T Determinant5<T>(T[] matrix) where T : struct, IFloatingPointIeee754<T>
    {
        T sign = T.One;
        for (int k = 0; k < 5; k++)
        {
            int pivot = k;
            T best = T.Abs(matrix[k * 5 + k]);
            for (int i = k + 1; i < 5; i++)
            {
                T value = T.Abs(matrix[i * 5 + k]);
                if (value > best)
                {
                    best = value;
                    pivot = i;
                }
            }

            if (best <= N<T>(1e-18))
                return T.Zero;
            if (pivot != k)
            {
                for (int col = k; col < 5; col++)
                    (matrix[k * 5 + col], matrix[pivot * 5 + col]) = (matrix[pivot * 5 + col], matrix[k * 5 + col]);
                sign = -sign;
            }

            T diag = matrix[k * 5 + k];
            for (int i = k + 1; i < 5; i++)
            {
                T factor = matrix[i * 5 + k] / diag;
                for (int col = k; col < 5; col++)
                    matrix[i * 5 + col] -= factor * matrix[k * 5 + col];
            }
        }

        T det = sign;
        for (int i = 0; i < 5; i++)
            det *= matrix[i * 5 + i];
        return det;
    }

    static T Laplace<T>(Mesh3<T> mesh, T[] values, T px, T py, T pz) where T : struct, IFloatingPointIeee754<T>
    {
        T[] x = mesh.X, y = mesh.Y, z = mesh.Z;
        for (int i = 0; i < x.Length; i++)
        {
            T dx = x[i] - px, dy = y[i] - py, dz = z[i] - pz;
            if (dx * dx + dy * dy + dz * dz <= N<T>(1e-20))
                return values[i];
        }

        T linear = InsideTetra(x, y, z, values, mesh.Tets, px, py, pz);
        if (T.IsNaN(linear))
            return T.NaN;

        var cavity = new List<int>();
        for (int t = 0; t < mesh.Tets.Count; t++)
        {
            var tet = mesh.Tets[t];
            if (InSpherePoint(x, y, z, tet.A, tet.B, tet.C, tet.D, px, py, pz))
                cavity.Add(t);
        }

        if (cavity.Count == 0)
            return linear;

        var faces = new Dictionary<(int, int, int), int>();
        foreach (int index in cavity)
        {
            var tet = mesh.Tets[index];
            Bump(faces, tet.A, tet.B, tet.C);
            Bump(faces, tet.A, tet.B, tet.D);
            Bump(faces, tet.A, tet.C, tet.D);
            Bump(faces, tet.B, tet.C, tet.D);
        }

        var centers = new List<(T X, T Y, T Z)>[x.Length];
        foreach (var face in faces)
        {
            if (face.Value != 1)
                continue;
            var (a, b, c) = face.Key;
            if (!Circumcenter3(px, py, pz, x[a], y[a], z[a], x[b], y[b], z[b], x[c], y[c], z[c], out T ux, out T uy, out T uz))
                return linear;
            Add(a);
            Add(b);
            Add(c);

            void Add(int vertex)
            {
                centers[vertex] ??= [];
                centers[vertex].Add((ux, uy, uz));
            }
        }

        T weightSum = T.Zero, total = T.Zero;
        for (int i = 0; i < centers.Length; i++)
        {
            var poly = centers[i];
            if (poly is null || poly.Count < 3)
                continue;
            T area = PolygonArea(poly, x[i] - px, y[i] - py, z[i] - pz);
            T dist = T.Sqrt((x[i] - px) * (x[i] - px) + (y[i] - py) * (y[i] - py) + (z[i] - pz) * (z[i] - pz));
            if (dist < N<T>(1e-14) || area <= T.Zero)
                continue;
            T weight = area / dist;
            weightSum += weight;
            total += weight * values[i];
        }

        return weightSum > T.Zero ? total / weightSum : linear;
    }

    static bool Circumcenter3<T>(T ax, T ay, T az, T bx, T by, T bz, T cx, T cy, T cz, T dx, T dy, T dz, out T ux, out T uy, out T uz)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rb = bx * bx + by * by + bz * bz - (ax * ax + ay * ay + az * az);
        T rc = cx * cx + cy * cy + cz * cz - (ax * ax + ay * ay + az * az);
        T rd = dx * dx + dy * dy + dz * dz - (ax * ax + ay * ay + az * az);
        return Solve3(
            N<T>(2) * (bx - ax), N<T>(2) * (by - ay), N<T>(2) * (bz - az),
            N<T>(2) * (cx - ax), N<T>(2) * (cy - ay), N<T>(2) * (cz - az),
            N<T>(2) * (dx - ax), N<T>(2) * (dy - ay), N<T>(2) * (dz - az),
            rb, rc, rd, out ux, out uy, out uz);
    }

    static bool Solve3<T>(T a11, T a12, T a13, T a21, T a22, T a23, T a31, T a32, T a33, T b1, T b2, T b3, out T x, out T y, out T z)
        where T : struct, IFloatingPointIeee754<T>
    {
        T det = Det3(a11, a12, a13, a21, a22, a23, a31, a32, a33);
        x = y = z = T.Zero;
        if (T.Abs(det) < N<T>(1e-14))
            return false;
        x = Det3(b1, a12, a13, b2, a22, a23, b3, a32, a33) / det;
        y = Det3(a11, b1, a13, a21, b2, a23, a31, b3, a33) / det;
        z = Det3(a11, a12, b1, a21, a22, b2, a31, a32, b3) / det;
        return true;
    }

    static T Det3<T>(T a11, T a12, T a13, T a21, T a22, T a23, T a31, T a32, T a33)
        where T : struct, IFloatingPointIeee754<T>
        => a11 * (a22 * a33 - a23 * a32) - a12 * (a21 * a33 - a23 * a31) + a13 * (a21 * a32 - a22 * a31);

    static T PolygonArea<T>(List<(T X, T Y, T Z)> points, T ax, T ay, T az) where T : struct, IFloatingPointIeee754<T>
    {
        T length = T.Sqrt(ax * ax + ay * ay + az * az);
        if (length < N<T>(1e-14) || points.Count < 3)
            return T.Zero;
        ax /= length;
        ay /= length;
        az /= length;
        T hx = T.Abs(ax) < N<T>(0.9) ? T.One : T.Zero;
        T hy = T.Abs(ax) < N<T>(0.9) ? T.Zero : T.One;
        T ux = -az * hy;
        T uy = az * hx;
        T uz = ax * hy - ay * hx;
        T ul = T.Sqrt(ux * ux + uy * uy + uz * uz);
        if (ul < N<T>(1e-14))
            return T.Zero;
        ux /= ul;
        uy /= ul;
        uz /= ul;
        T vx = ay * uz - az * uy;
        T vy = az * ux - ax * uz;
        T vz = ax * uy - ay * ux;
        var projected = new (T U, T V)[points.Count];
        for (int i = 0; i < points.Count; i++)
            projected[i] = (points[i].X * ux + points[i].Y * uy + points[i].Z * uz, points[i].X * vx + points[i].Y * vy + points[i].Z * vz);
        var order = new int[points.Count];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;
        Array.Sort(order, (left, right) => T.Atan2(projected[left].V, projected[left].U).CompareTo(T.Atan2(projected[right].V, projected[right].U)));
        T area = T.Zero;
        for (int i = 0; i < order.Length; i++)
        {
            var first = projected[order[i]];
            var second = projected[order[(i + 1) % order.Length]];
            area += first.U * second.V - second.U * first.V;
        }

        return T.Abs(area) / N<T>(2);
    }
}

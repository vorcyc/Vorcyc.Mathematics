using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

public static partial class AdvancedOdeSolvers
{
    internal static T Num<T>(double value) where T : struct, IFloatingPointIeee754<T>
        => T.CreateTruncating(value);

    internal static int Direction<T>(T delta) where T : struct, IFloatingPointIeee754<T>
        => delta > T.Zero ? 1 : delta < T.Zero ? -1 : 0;

    internal static T Ahead<T>(T t, T tEnd) where T : struct, IFloatingPointIeee754<T>
        => Num<T>(1e-14) * T.Max(T.One, T.Abs(tEnd - t) + T.Abs(t));

    internal static T ClampStep<T>(T h, T maxStep) where T : struct, IFloatingPointIeee754<T>
    {
        if (maxStep <= T.Zero || T.IsPositiveInfinity(maxStep))
            return h;
        T limit = T.Abs(maxStep);
        return T.Abs(h) > limit ? T.CopySign(limit, h == T.Zero ? T.One : h) : h;
    }

    internal static T[] Evaluate<T>(OdeSystemFunction<T> field, T t, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        var slope = new T[y.Length];
        field(t, y, slope);
        if (!AllFinite(slope))
            throw new InvalidOperationException("odefun must return a finite vector the same size as y0.");
        return slope;
    }

    internal static bool AllFinite<T>(T[] values) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < values.Length; i++)
        {
            if (!T.IsFinite(values[i]))
                return false;
        }

        return true;
    }

    internal static T[] Clone<T>(T[] values) => (T[])values.Clone();

    internal static OdeSolution<T> PackSolution<T>(List<T> times, List<T[]> series) where T : struct, IFloatingPointIeee754<T>
        => new() { Time = [.. times], States = [.. series] };

    internal static T ScaledError<T>(T[] y, T[] high, T[] low, T relTol, T absTol, T divisor)
        where T : struct, IFloatingPointIeee754<T>
    {
        T acc = T.Zero;
        for (int i = 0; i < y.Length; i++)
        {
            T scale = absTol + relTol * T.Max(T.Abs(y[i]), T.Abs(high[i]));
            if (scale == T.Zero)
                scale = T.Epsilon;
            T error = (high[i] - low[i]) / (divisor * scale);
            acc += error * error;
        }

        return T.Sqrt(acc / Num<T>(y.Length));
    }

    internal static T ScaledRms<T>(T[] values, T[] scale, T gain) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < values.Length; i++)
        {
            T v = gain * values[i] / scale[i];
            sum += v * v;
        }

        return T.Sqrt(sum / Num<T>(values.Length));
    }

    internal static T[] Scales<T>(T[] y, T relTol, T absTol) where T : struct, IFloatingPointIeee754<T>
    {
        var scale = new T[y.Length];
        for (int i = 0; i < y.Length; i++)
            scale[i] = absTol + relTol * T.Abs(y[i]);
        return scale;
    }

    internal static T InitialStep<T>(T t0, T tEnd, T[] y, T[] f, T relTol, double order, double spanFactor, double small)
        where T : struct, IFloatingPointIeee754<T>
    {
        T d0 = T.Zero, d1 = T.Zero;
        for (int i = 0; i < y.Length; i++)
        {
            d0 += y[i] * y[i];
            d1 += f[i] * f[i];
        }

        d0 = T.Sqrt(d0);
        d1 = T.Sqrt(d1);
        T span = T.Abs(tEnd - t0);
        T h = d0 < Num<T>(1e-5) || d1 < Num<T>(1e-5) ? Num<T>(small) : Num<T>(0.01) * d0 / d1;
        h = T.Min(h, Num<T>(spanFactor) * span);
        h *= T.Pow(T.Max(relTol, Num<T>(1e-14)), Num<T>(1.0 / order));
        if (h < Num<T>(1e-12) * span)
            h = Num<T>(1e-12) * span;
        int dir = Direction(tEnd - t0);
        return Num<T>(dir == 0 ? 1 : dir) * h;
    }

    internal static T AcceptFactor<T>(T err, double power, double low, double high) where T : struct, IFloatingPointIeee754<T>
    {
        if (err == T.Zero)
            return Num<T>(high);
        return T.Clamp(Num<T>(0.9) * T.Pow(err, Num<T>(-1.0 / power)), Num<T>(low), Num<T>(high));
    }

    internal static T RejectFactor<T>(T err, double power) where T : struct, IFloatingPointIeee754<T>
        => T.Clamp(Num<T>(0.9) * T.Pow(T.Max(err, Num<T>(1e-16)), Num<T>(-1.0 / power)), Num<T>(0.1), Num<T>(0.5));

    internal static T RelativeTolerance<T>(T? tolerance) where T : struct, IFloatingPointIeee754<T>
        => tolerance is T value && value > T.Zero ? value : Num<T>(1e-6);

    internal static T AbsoluteTolerance<T>(T? tolerance, T relTol) where T : struct, IFloatingPointIeee754<T>
        => tolerance is T value && value > T.Zero ? value : T.Max(Num<T>(1e-9), relTol * Num<T>(1e-3));

    internal static T StepLimit<T>(T? maxStep) where T : struct, IFloatingPointIeee754<T>
        => maxStep is T value && value > T.Zero ? value : T.PositiveInfinity;

    internal static bool SolveColumn<T>(T[] matrix, T[] rhs, T[] destination, int n) where T : struct, IFloatingPointIeee754<T>
    {
        var work = (T[])matrix.Clone();
        var b = (T[])rhs.Clone();
        var pivot = new int[n];
        for (int i = 0; i < n; i++)
            pivot[i] = i;

        for (int col = 0; col < n; col++)
        {
            int best = col;
            T bestAbs = T.Abs(work[col * n + col]);
            for (int row = col + 1; row < n; row++)
            {
                T candidate = T.Abs(work[col * n + row]);
                if (candidate > bestAbs)
                {
                    bestAbs = candidate;
                    best = row;
                }
            }

            if (!(bestAbs > T.Zero) || !T.IsFinite(bestAbs))
                return false;
            if (best != col)
            {
                for (int c = 0; c < n; c++)
                    (work[c * n + col], work[c * n + best]) = (work[c * n + best], work[c * n + col]);
                (b[col], b[best]) = (b[best], b[col]);
            }

            T diag = work[col * n + col];
            for (int row = col + 1; row < n; row++)
            {
                T factor = work[col * n + row] / diag;
                work[col * n + row] = factor;
                for (int c = col + 1; c < n; c++)
                    work[c * n + row] -= factor * work[c * n + col];
                b[row] -= factor * b[col];
            }
        }

        for (int row = n - 1; row >= 0; row--)
        {
            T sum = b[row];
            for (int col = row + 1; col < n; col++)
                sum -= work[col * n + row] * destination[col];
            T diag = work[row * n + row];
            if (diag == T.Zero)
                return false;
            destination[row] = sum / diag;
        }

        return AllFinite(destination);
    }

    internal static T[] MassMatrix<T>(Func<T, T[], T[]>? mass, T t, T[] y, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (mass is null)
            return [];
        T[] value = mass(t, y);
        int n = y.Length;
        if (value.Length != n * n || !AllFinite(value))
            throw new InvalidOperationException(name + " Mass must be a finite real n-by-n matrix.");
        return value;
    }

    internal static T[] Jacobian<T>(
        OdeSystemFunction<T> field,
        Func<T, T[], T[]>? jacobian,
        T t,
        T[] y,
        T[] fy,
        string name) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        if (jacobian is not null)
        {
            T[] given = jacobian(t, y);
            if (given.Length != n * n || !AllFinite(given))
                throw new InvalidOperationException(name + " Jacobian must be a finite real n-by-n matrix.");
            return given;
        }

        var j = new T[n * n];
        var probe = Clone(y);
        for (int col = 0; col < n; col++)
        {
            T step = Num<T>(1e-6) * T.Max(T.One, T.Abs(y[col]));
            probe[col] = y[col] + step;
            T[] fp = Evaluate(field, t, probe);
            probe[col] = y[col];
            for (int row = 0; row < n; row++)
                j[col * n + row] = (fp[row] - fy[row]) / step;
        }

        return j;
    }

    internal static T[] FactorMass<T>(T[] mass, T[] jacobian, int n, T coefficient)
        where T : struct, IFloatingPointIeee754<T>
    {
        var w = new T[n * n];
        bool identity = mass.Length == 0;
        for (int i = 0; i < w.Length; i++)
            w[i] = (identity ? T.Zero : mass[i]) - coefficient * jacobian[i];
        if (identity)
        {
            for (int i = 0; i < n; i++)
                w[i * n + i] += T.One;
        }

        return w;
    }

    internal static void MatVec<T>(T[] mass, T[] vector, T[] destination, int n) where T : struct, IFloatingPointIeee754<T>
    {
        if (mass.Length == 0)
        {
            Array.Copy(vector, destination, n);
            return;
        }

        for (int row = 0; row < n; row++)
        {
            T sum = T.Zero;
            for (int col = 0; col < n; col++)
                sum += mass[col * n + row] * vector[col];
            destination[row] = sum;
        }
    }

    internal static void PartialTime<T>(OdeSystemFunction<T> field, T t, T[] y, T[] f0, T[] dfdt)
        where T : struct, IFloatingPointIeee754<T>
    {
        T delta = Num<T>(1e-6) * T.Max(T.One, T.Abs(t));
        T[] shifted = Evaluate(field, t + delta, y);
        for (int i = 0; i < y.Length; i++)
            dfdt[i] = (shifted[i] - f0[i]) / delta;
    }

    internal static bool ShouldRecord<T>(T[]? hits, ref int hit, T t) where T : struct, IFloatingPointIeee754<T>
    {
        if (hits is null)
            return true;
        if (hit < hits.Length && T.Abs(t - hits[hit]) <= Num<T>(1e-9) * T.Max(T.One, T.Abs(hits[hit])))
        {
            hit++;
            return true;
        }

        return false;
    }

    internal static T ShortenToHit<T>(T h, T t, T[]? hits, int hit, int dir) where T : struct, IFloatingPointIeee754<T>
    {
        if (hits is null || hit >= hits.Length)
            return h;
        T toHit = hits[hit] - t;
        if (Direction(toHit) * dir > 0 && T.Abs(toHit) < T.Abs(h))
            return toHit;
        return h;
    }
}

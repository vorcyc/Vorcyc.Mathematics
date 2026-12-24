using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

public static partial class AdvancedOdeSolvers
{
    internal static OdeSolution<T> IntegrateDelay<T>(
        Func<T, T[], T[][], T[]> field, T[] lags, Func<T, T[]> history,
        T t0, T[] y0, T tEnd, T relTol, T absTol, T[]? hits, T maxStep)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (lags.Length == 0)
            throw new ArgumentException("dde23 requires at least one lag.");
        int n = y0.Length;
        if (n == 0)
            throw new ArgumentException("dde23 y0 cannot be empty.");
        T minLag = T.PositiveInfinity;
        for (int i = 0; i < lags.Length; i++)
        {
            if (lags[i] < T.Zero || !T.IsFinite(lags[i]))
                throw new ArgumentException("dde23 lags must be finite and nonnegative.");
            if (lags[i] > T.Zero)
                minLag = T.Min(minLag, lags[i]);
        }

        T[] y = Clone(y0);
        T[][] z0 = Delayed(history, [], lags, t0, y);
        T[] k1 = field(t0, y, z0);
        if (k1.Length != n)
            throw new InvalidOperationException("dde23: ddefun must return a vector the same size as y0.");
        var past = new List<(T Time, T[] Y, T[] Slope)> { (t0, Clone(y), Clone(k1)) };
        int dir = Direction(tEnd - t0);
        if (dir == 0)
            throw new InvalidOperationException("dde23 tspan endpoints must be distinct.");
        List<T> breaks = DelayBreaks(t0, tEnd, lags, hits);
        T h = DelayInitial(t0, tEnd, y, k1, relTol, minLag, maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 0;
        var stage = new T[n];
        for (int step = 0; step < 100_000 && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            while (hit < breaks.Count && (breaks[hit] - t0) * Num<T>(dir) <= Num<T>(1e-12) * (T.One + T.Abs(t0)))
                hit++;
            if (hit < breaks.Count)
            {
                T toBreak = breaks[hit] - t0;
                if (Direction(toBreak) * dir > 0 && T.Abs(toBreak) < T.Abs(h))
                    h = toBreak;
            }

            if (T.IsFinite(minLag) && T.Abs(h) > minLag)
                h = T.CopySign(minLag, h == T.Zero ? Num<T>(dir) : h);
            h = ClampStep(h, maxStep);
            if (!TryDelayStep(field, history, past, lags, t0, y, h, k1, relTol, absTol, stage, out T[] y3, out T[] k4, out T err))
            {
                h *= Num<T>(0.5);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("dde23 step size became too small.");
                continue;
            }

            t0 += h;
            y = y3;
            k1 = k4;
            past.Add((t0, Clone(y), Clone(k1)));
            h = ClampStep(h * AcceptFactor(err, 3, 0.5, 1.5), maxStep);
            bool record = hits is null || NearHit(hits, t0);
            if (record)
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("dde23 did not reach the end of tspan.");
        return PackSolution(times, series);
    }

    static bool TryDelayStep<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[]> history, List<(T Time, T[] Y, T[] Slope)> past, T[] lags,
        T t, T[] y, T h, T[] k1, T relTol, T absTol, T[] stage,
        out T[] y3, out T[] k4, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        T[] Slope(T time, T[] state)
        {
            T[][] z = Delayed(history, past, lags, time, state);
            T[] value = field(time, state, z);
            if (value.Length != y.Length)
                throw new InvalidOperationException("dde23: ddefun must return a vector the same size as y0.");
            return value;
        }

        T[] k2 = Slope(t + Num<T>(0.5) * h, DelayCombine(y, h, stage, (0.5, k1)));
        T[] k3 = Slope(t + Num<T>(0.75) * h, DelayCombine(y, h, stage, (0.75, k2)));
        y3 = DelayCombine(y, h, stage, (2.0 / 9, k1), (1.0 / 3, k2), (4.0 / 9, k3));
        k4 = Slope(t + h, y3);
        T[] y2 = DelayCombine(y, h, stage, (7.0 / 24, k1), (0.25, k2), (1.0 / 3, k3), (0.125, k4));
        err = ScaledError(y, y3, y2, relTol, absTol, T.One);
        return err <= T.One && AllFinite(y3) && AllFinite(k4);
    }

    static T[][] Delayed<T>(Func<T, T[]> history, List<(T Time, T[] Y, T[] Slope)> past, T[] lags, T t, T[] current)
        where T : struct, IFloatingPointIeee754<T>
    {
        var z = new T[lags.Length][];
        for (int lag = 0; lag < lags.Length; lag++)
            z[lag] = lags[lag] == T.Zero ? Clone(current) : DelayAt(history, past, t - lags[lag]);
        return z;
    }

    static T[] DelayAt<T>(Func<T, T[]> history, List<(T Time, T[] Y, T[] Slope)> past, T t)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (past.Count == 0 || t <= past[0].Time)
            return history(t);
        if (t >= past[^1].Time)
            return Clone(past[^1].Y);
        int hi = 1;
        while (hi < past.Count && past[hi].Time < t)
            hi++;
        var left = past[hi - 1];
        var right = past[hi];
        T span = right.Time - left.Time;
        if (span == T.Zero)
            return Clone(left.Y);
        T s = (t - left.Time) / span;
        var y = new T[left.Y.Length];
        T h00 = (Num<T>(2) * s - Num<T>(3)) * s * s + T.One;
        T h10 = s * (T.One - s) * (T.One - s);
        T h01 = (Num<T>(3) - Num<T>(2) * s) * s * s;
        T h11 = (s - T.One) * s * s;
        for (int i = 0; i < y.Length; i++)
            y[i] = h00 * left.Y[i] + h10 * span * left.Slope[i] + h01 * right.Y[i] + h11 * span * right.Slope[i];
        return y;
    }

    static List<T> DelayBreaks<T>(T t0, T tEnd, T[] lags, T[]? hits) where T : struct, IFloatingPointIeee754<T>
    {
        var values = new List<T>();
        if (hits is not null)
            values.AddRange(hits);
        int dir = Direction(tEnd - t0);
        foreach (T lag in lags)
        {
            if (!(lag > T.Zero))
                continue;
            for (int k = 1; k < 64; k++)
            {
                T time = t0 + Num<T>(dir) * Num<T>(k) * lag;
                if ((tEnd - time) * Num<T>(dir) < T.Zero)
                    break;
                values.Add(time);
            }
        }

        values.Sort();
        var unique = new List<T>();
        foreach (T time in values)
        {
            if (unique.Count == 0 || T.Abs(time - unique[^1]) > Num<T>(1e-12) * (T.One + T.Abs(time)))
                unique.Add(time);
        }

        return unique;
    }

    static bool NearHit<T>(T[] hits, T t) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < hits.Length; i++)
        {
            if (T.Abs(hits[i] - t) <= Num<T>(1e-9) * T.Max(T.One, T.Abs(hits[i])))
                return true;
        }

        return false;
    }

    static T[] DelayCombine<T>(T[] y, T h, T[] stage, params (double Weight, T[] Slope)[] terms)
        where T : struct, IFloatingPointIeee754<T>
    {
        Array.Clear(stage);
        foreach (var (weight, slope) in terms)
        {
            for (int i = 0; i < y.Length; i++)
                stage[i] += Num<T>(weight) * slope[i];
        }

        var next = new T[y.Length];
        for (int i = 0; i < y.Length; i++)
            next[i] = y[i] + h * stage[i];
        return next;
    }

    static T DelayInitial<T>(T t0, T tEnd, T[] y, T[] f, T relTol, T minLag, T maxStep)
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
        T h = d0 < Num<T>(1e-5) || d1 < Num<T>(1e-5) ? Num<T>(1e-6) : Num<T>(0.01) * d0 / d1;
        h = T.Min(h, Num<T>(0.1) * span);
        if (T.IsFinite(minLag))
            h = T.Min(h, minLag);
        h *= T.Pow(relTol, Num<T>(1.0 / 3));
        int dir = Direction(tEnd - t0);
        return ClampStep(Num<T>(dir) * T.Max(h, Num<T>(1e-12) * span), maxStep);
    }

    internal static OdeSolution<T> IntegrateDelayState<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[], T[]> delays, Func<T, T[]> history,
        T t0, T[] y0, T tEnd, T relTol, T absTol, T[]? hits, T maxStep)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y0.Length;
        T[] y = Clone(y0);
        T[] k1 = StateSlope(field, delays, history, [], t0, y, t0, y, T.Zero, k1: null);
        var past = new List<(T Time, T[] Y, T[] Slope)> { (t0, Clone(y), Clone(k1)) };
        int dir = Direction(tEnd - t0);
        if (dir == 0)
            throw new InvalidOperationException("ddesd tspan endpoints must be distinct.");
        T spanLength = T.Abs(tEnd - t0);
        T h = ClampStep(InitialStep(t0, tEnd, y, k1, relTol, 3, 0.1, 1e-6), maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        var stage = new T[n];
        for (int step = 0; step < 100_000 && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            T gap = MinStateDelay(delays, t0, y);
            if (gap > T.Zero && T.Abs(h) > gap)
                h = T.CopySign(gap, h == T.Zero ? Num<T>(dir) : h);
            h = ClampStep(h, maxStep);
            if (!TryStateStep(field, delays, history, past, t0, y, h, k1, relTol, absTol, stage, out T[] y3, out T[] k4, out T err))
            {
                h *= Num<T>(0.5);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ddesd step size became too small.");
                continue;
            }

            t0 += h;
            y = y3;
            k1 = k4;
            past.Add((t0, Clone(y), Clone(k1)));
            h = ClampStep(h * AcceptFactor(err, 3, 0.5, 1.5), maxStep);
            if (T.Abs(h) > Num<T>(0.2) * spanLength)
                h = T.CopySign(Num<T>(0.2) * spanLength, h);
            if (ShouldRecord(hits, ref hit, t0) || hits is null)
            {
                if (hits is null || times[^1] != t0)
                {
                    times.Add(t0);
                    series.Add(Clone(y));
                }
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ddesd did not reach the end of tspan.");
        return PackSolution(times, series);
    }

    static bool TryStateStep<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[], T[]> delays, Func<T, T[]> history,
        List<(T Time, T[] Y, T[] Slope)> past, T t, T[] y, T h, T[] k1, T relTol, T absTol, T[] stage,
        out T[] y3, out T[] k4, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        y3 = y;
        k4 = k1;
        err = T.PositiveInfinity;
        T[]? predict = null;
        T[]? predictSlope = null;
        for (int pass = 0; pass < 3; pass++)
        {
            T[] Slope(T time, T[] state)
                => StateSlope(field, delays, history, past, time, state, t, predict ?? y, h, predictSlope ?? k1);

            T[] k2 = Slope(t + Num<T>(0.5) * h, DelayCombine(y, h, stage, (0.5, k1)));
            T[] k3 = Slope(t + Num<T>(0.75) * h, DelayCombine(y, h, stage, (0.75, k2)));
            y3 = DelayCombine(y, h, stage, (2.0 / 9, k1), (1.0 / 3, k2), (4.0 / 9, k3));
            k4 = Slope(t + h, y3);
            if (!AllFinite(k2) || !AllFinite(k3) || !AllFinite(y3) || !AllFinite(k4))
                return false;
            T[] y2 = DelayCombine(y, h, stage, (7.0 / 24, k1), (0.25, k2), (1.0 / 3, k3), (0.125, k4));
            err = ScaledError(y, y3, y2, relTol, absTol, T.One);
            predict = y3;
            predictSlope = k4;
            if (err > T.One)
                return false;
        }

        return err <= T.One;
    }

    static T[] StateSlope<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[], T[]> delays, Func<T, T[]> history,
        List<(T Time, T[] Y, T[] Slope)> past, T time, T[] state, T stepStart, T[] predicted, T h, T[]? k1)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[][] z = StateDelays(delays, history, past, time, state, stepStart, predicted, h, k1);
        T[] value = field(time, state, z);
        if (value.Length != state.Length)
            throw new InvalidOperationException("ddesd: ddefun must return a vector the same size as y0.");
        return value;
    }

    static T[][] StateDelays<T>(
        Func<T, T[], T[]> delays, Func<T, T[]> history, List<(T Time, T[] Y, T[] Slope)> past,
        T time, T[] state, T stepStart, T[] predicted, T h, T[]? predictedSlope)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] when = delays(time, state);
        if (when.Length == 0)
            throw new InvalidOperationException("ddesd delays must return at least one time.");
        var z = new T[when.Length][];
        T ahead = Num<T>(1e-10) * T.Max(T.One, T.Abs(time));
        for (int i = 0; i < when.Length; i++)
        {
            T td = when[i];
            if (!T.IsFinite(td))
                throw new InvalidOperationException("ddesd delays must be finite.");
            if (td > time + ahead)
                throw new InvalidOperationException("ddesd delays must not point into the future.");
            if (past.Count > 0 && td > past[^1].Time + ahead && td <= stepStart + h + ahead)
            {
                T[] slope = predictedSlope ?? new T[state.Length];
                z[i] = ExtrapolateState(past[^1], predicted, slope, stepStart, h, td);
                continue;
            }

            z[i] = DelayAt(history, past, td);
        }

        return z;
    }

    static T[] ExtrapolateState<T>((T Time, T[] Y, T[] Slope) left, T[] right, T[] slope, T t, T h, T td)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (T.Abs(h) < Num<T>(1e-15))
            return Clone(left.Y);
        T s = (td - t) / h;
        var y = new T[left.Y.Length];
        for (int i = 0; i < y.Length; i++)
            y[i] = (T.One - s) * left.Y[i] + s * right[i];
        if (!AllFinite(y))
        {
            for (int i = 0; i < y.Length; i++)
                y[i] = left.Y[i] + (td - left.Time) * slope[i];
        }

        return y;
    }

    static T MinStateDelay<T>(Func<T, T[], T[]> delays, T t, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        T[] when = delays(t, y);
        T best = T.PositiveInfinity;
        foreach (T td in when)
        {
            T gap = t - td;
            if (gap > Num<T>(1e-12))
                best = T.Min(best, gap);
        }

        return best;
    }
}

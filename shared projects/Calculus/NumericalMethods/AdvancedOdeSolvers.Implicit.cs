using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

public static partial class AdvancedOdeSolvers
{
    internal static OdeSolution<T> IntegrateRosenbrock<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T initialStep, int maxSteps) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y0.Length;
        T[] y = Clone(y0);
        T[] f0 = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        T h = initialStep > T.Zero ? T.CopySign(initialStep, Num<T>(dir == 0 ? 1 : dir)) : InitialStep(t0, tEnd, y, f0, relTol, 3, 0.1, 1e-6);
        h = ClampStep(h, maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        var k1 = new T[n];
        var k2 = new T[n];
        var k3 = new T[n];
        var work = new T[n];
        var mk1 = new T[n];
        var mk2 = new T[n];
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            if (!TryRosenbrock(field, mass, jacobian, t0, y, h, relTol, absTol, k1, k2, k3, work, mk1, mk2, out T[] yNew, out T err))
            {
                h *= RejectFactor(err, 3);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode23s step size became too small.");
                continue;
            }

            t0 += h;
            y = yNew;
            h = ClampStep(h * AcceptFactor(err, 3, 0.2, 5), maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode23s did not reach the end of tspan.");
        return PackSolution(times, series);
    }

    static bool TryRosenbrock<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T t, T[] y, T h, T relTol, T absTol, T[] k1, T[] k2, T[] k3, T[] work, T[] mk1, T[] mk2,
        out T[] yNew, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        yNew = y;
        err = T.PositiveInfinity;
        int n = y.Length;
        T d = T.One / (Num<T>(2) + T.Sqrt(Num<T>(2)));
        T e32 = Num<T>(6) + T.Sqrt(Num<T>(2));
        T[] f0 = Evaluate(field, t, y);
        T[] jac = Jacobian(field, jacobian, t, y, f0, "ode23s");
        T[] m = MassMatrix(mass, t, y, "ode23s");
        T factor = h * d;
        T[] w = FactorMass(m, jac, n, factor);
        PartialTime(field, t, y, f0, work);
        for (int i = 0; i < n; i++)
            work[i] = f0[i] + factor * work[i];
        if (!SolveColumn(w, work, k1, n))
            return false;
        for (int i = 0; i < n; i++)
            work[i] = y[i] + Num<T>(0.5) * h * k1[i];
        T[] f1 = Evaluate(field, t + Num<T>(0.5) * h, work);
        MatVec(m, k1, mk1, n);
        for (int i = 0; i < n; i++)
            work[i] = f1[i] - mk1[i];
        if (!SolveColumn(w, work, k2, n))
            return false;
        for (int i = 0; i < n; i++)
            k2[i] += k1[i];
        yNew = new T[n];
        for (int i = 0; i < n; i++)
            yNew[i] = y[i] + h * k2[i];
        if (!AllFinite(yNew))
            return false;
        T[] f2 = Evaluate(field, t + h, yNew);
        MatVec(m, k2, mk2, n);
        PartialTime(field, t, y, f0, work);
        for (int i = 0; i < n; i++)
            work[i] = f2[i] - e32 * (mk2[i] - f0[i]) - Num<T>(2) * (mk1[i] - f0[i]) + factor * work[i];
        if (!SolveColumn(w, work, k3, n))
            return false;
        T acc = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T estimate = h / Num<T>(6) * (k1[i] - Num<T>(2) * k2[i] + k3[i]);
            T scale = absTol + relTol * T.Max(T.Abs(y[i]), T.Abs(yNew[i]));
            T e = estimate / scale;
            acc += e * e;
        }

        err = T.Sqrt(acc / Num<T>(n));
        return err <= T.One && AllFinite(k3);
    }

    internal static OdeSolution<T> IntegrateTrapezoidal<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T initialStep, int maxSteps) where T : struct, IFloatingPointIeee754<T>
    {
        T[] y = Clone(y0);
        T[] f0 = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        T span = T.Abs(tEnd - t0);
        T h0 = T.Min(Num<T>(0.05), Num<T>(0.2) * span);
        h0 = T.Max(Num<T>(1e-8), h0) * T.Pow(relTol, Num<T>(1.0 / 3));
        h0 = T.Min(h0, span);
        T h = initialStep > T.Zero ? T.CopySign(initialStep, Num<T>(dir == 0 ? 1 : dir)) : Num<T>(dir == 0 ? 1 : dir) * h0;
        h = ClampStep(h, maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        T target = Num<T>(0.1);
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            if (!TryTrapezoidal(field, mass, jacobian, t0, y, h, relTol, absTol, target, out T[] yNew, out T err))
            {
                h *= Num<T>(0.5);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode23t step size became too small.");
                continue;
            }

            t0 += h;
            y = yNew;
            T scaled = err / target;
            T factor = scaled < Num<T>(1e-14) ? Num<T>(1.5) : T.Clamp(Num<T>(0.9) * T.Pow(scaled, Num<T>(-1.0 / 3)), Num<T>(0.5), Num<T>(1.5));
            h = ClampStep(h * factor, maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode23t did not reach the end of tspan.");
        _ = f0;
        return PackSolution(times, series);
    }

    static bool TryTrapezoidal<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T t, T[] y, T h, T relTol, T absTol, T target, out T[] yNew, out T err)
        where T : struct, IFloatingPointIeee754<T>
    {
        yNew = y;
        err = T.PositiveInfinity;
        T half = h * Num<T>(0.5);
        T rest = h - half;
        if (half == T.Zero || rest == T.Zero)
            return false;
        if (!TrapezoidStep(field, mass, jacobian, t, y, h, out T[] yFull))
            return false;
        if (!TrapezoidStep(field, mass, jacobian, t, y, half, out T[] yMid))
            return false;
        if (!TrapezoidStep(field, mass, jacobian, t + half, yMid, rest, out yNew))
            return false;
        if (!AllFinite(yNew) || !AllFinite(yFull))
            return false;
        T acc = T.Zero;
        int n = y.Length;
        for (int i = 0; i < n; i++)
        {
            T estimate = (yNew[i] - yFull[i]) / Num<T>(3);
            T scale = absTol + relTol * T.Max(T.Abs(y[i]), T.Abs(yNew[i]));
            T e = estimate / scale;
            acc += e * e;
        }

        err = T.Sqrt(acc / Num<T>(n));
        return err <= target;
    }

    static bool TrapezoidStep<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T t, T[] y, T h, out T[] yNew) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        T[] f0 = Evaluate(field, t, y);
        T[] jac = Jacobian(field, jacobian, t, y, f0, "ode23t");
        T[] m = MassMatrix(mass, t, y, "ode23t");
        T weight = Num<T>(0.5) * h;
        T[] matrix = FactorMass(m, jac, n, weight);
        yNew = PredictSlope(m, y, f0, h, n);
        var delta = new T[n];
        bool converged = false;
        for (int iter = 0; iter < 8; iter++)
        {
            T[] f1 = Evaluate(field, t + h, yNew);
            var diff = new T[n];
            for (int i = 0; i < n; i++)
                diff[i] = yNew[i] - y[i];
            MatVec(m, diff, delta, n);
            for (int i = 0; i < n; i++)
                delta[i] -= weight * (f0[i] + f1[i]);
            if (!SolveColumn(matrix, delta, delta, n))
                return false;
            converged = CorrectNewton(yNew, delta);
            if (converged)
                break;
        }

        return converged && AllFinite(yNew);
    }

    static T[] PredictSlope<T>(T[] mass, T[] y, T[] f0, T h, int n) where T : struct, IFloatingPointIeee754<T>
    {
        var slope = new T[n];
        if (mass.Length == 0)
            Array.Copy(f0, slope, n);
        else if (!SolveColumn(mass, f0, slope, n))
            Array.Clear(slope);
        var next = new T[n];
        for (int i = 0; i < n; i++)
            next[i] = y[i] + h * slope[i];
        return next;
    }

    static bool CorrectNewton<T>(T[] value, T[] delta) where T : struct, IFloatingPointIeee754<T>
    {
        T norm = T.Zero, change = T.Zero;
        for (int i = 0; i < value.Length; i++)
        {
            value[i] -= delta[i];
            norm = T.Max(norm, T.Abs(value[i]));
            change = T.Max(change, T.Abs(delta[i]));
        }

        return change <= Num<T>(1e-12) * (T.One + norm);
    }

    internal static OdeSolution<T> IntegrateTrBdf2<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T initialStep, int maxSteps) where T : struct, IFloatingPointIeee754<T>
    {
        T[] y = Clone(y0);
        T[] f0 = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        T span = T.Abs(tEnd - t0);
        T h0 = T.Min(Num<T>(0.05), Num<T>(0.1) * span);
        h0 = T.Max(Num<T>(1e-6), h0) * T.Pow(relTol, Num<T>(1.0 / 3));
        h0 = T.Min(h0, span);
        T h = initialStep > T.Zero ? T.CopySign(initialStep, Num<T>(dir == 0 ? 1 : dir)) : Num<T>(dir == 0 ? 1 : dir) * h0;
        h = ClampStep(h, maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            if (!TryTrBdf2(field, mass, jacobian, t0, y, h, relTol, absTol, out T[] yNew, out T err))
            {
                h *= Num<T>(0.5);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode23tb step size became too small.");
                continue;
            }

            t0 += h;
            y = yNew;
            T factor = err < Num<T>(1e-12) ? Num<T>(1.5) : T.Clamp(Num<T>(0.9) * T.Pow(err, Num<T>(-1.0 / 3)), Num<T>(0.5), Num<T>(1.5));
            h = ClampStep(h * factor, maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode23tb did not reach the end of tspan.");
        _ = f0;
        return PackSolution(times, series);
    }

    static bool TryTrBdf2<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, Func<T, T[], T[]>? jacobian,
        T t, T[] y, T h, T relTol, T absTol, out T[] yNew, out T err)
        where T : struct, IFloatingPointIeee754<T>
    {
        yNew = y;
        err = T.PositiveInfinity;
        int n = y.Length;
        T gamma = Num<T>(2) - T.Sqrt(Num<T>(2));
        T[] f0 = Evaluate(field, t, y);
        T[] jac = Jacobian(field, jacobian, t, y, f0, "ode23tb");
        T[] m = MassMatrix(mass, t, y, "ode23tb");
        T stage = gamma * h;
        T rest = h - stage;
        if (stage == T.Zero || rest == T.Zero)
            return false;
        T[] trap = FactorMass(m, jac, n, Num<T>(0.5) * stage);
        T[] y1 = PredictSlope(m, y, f0, stage, n);
        if (m.Length != 0)
        {
            var slope = new T[n];
            if (!SolveColumn(m, f0, slope, n))
                Array.Copy(f0, slope, n);
            for (int i = 0; i < n; i++)
                y1[i] = y[i] + stage * slope[i];
        }

        T[] f1 = f0;
        bool converged = false;
        for (int iter = 0; iter < 6; iter++)
        {
            f1 = Evaluate(field, t + stage, y1);
            var residual = new T[n];
            var diff = new T[n];
            for (int i = 0; i < n; i++)
                diff[i] = y1[i] - y[i];
            MatVec(m, diff, residual, n);
            for (int i = 0; i < n; i++)
                residual[i] -= Num<T>(0.5) * stage * (f0[i] + f1[i]);
            if (!SolveColumn(trap, residual, residual, n))
                return false;
            converged = CorrectNewton(y1, residual);
            if (converged)
                break;
        }

        if (!converged)
            return false;
        T cNew = (Num<T>(2) * rest + stage) / (rest * h);
        T cMid = h / (stage * rest);
        T cOld = rest / (stage * h);
        T[] end = FactorMass(m, jac, n, T.One / cNew);
        for (int i = 0; i < end.Length; i++)
            end[i] *= cNew;
        yNew = Clone(y1);
        converged = false;
        var saved = new T[n];
        for (int iter = 0; iter < 6; iter++)
        {
            T[] f2 = Evaluate(field, t + h, yNew);
            var combo = new T[n];
            for (int i = 0; i < n; i++)
                combo[i] = cNew * yNew[i] - cMid * y1[i] + cOld * y[i];
            MatVec(m, combo, saved, n);
            for (int i = 0; i < n; i++)
                saved[i] -= f2[i];
            if (!SolveColumn(end, saved, saved, n))
                return false;
            converged = CorrectNewton(yNew, saved);
            if (converged)
                break;
        }

        if (!converged || !AllFinite(yNew))
            return false;
        f1 = Evaluate(field, t + stage, y1);
        T[] fEnd = Evaluate(field, t + h, yNew);
        T acc = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T d1 = (f1[i] - f0[i]) / stage;
            T d2 = (fEnd[i] - f1[i]) / rest;
            T estimate = h * h * h * (d2 - d1) / h / Num<T>(2);
            T scale = absTol + relTol * T.Max(T.Abs(y[i]), T.Abs(yNew[i]));
            T e = estimate / scale;
            acc += e * e;
        }

        err = T.Sqrt(acc / Num<T>(n));
        return err <= T.One;
    }
}

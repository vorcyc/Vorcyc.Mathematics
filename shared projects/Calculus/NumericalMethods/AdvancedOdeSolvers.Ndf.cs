using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>One evaluation of an ODE event function.</summary>
/// <typeparam name="T">Floating-point type of the event values.</typeparam>
/// <param name="Value">Event values. A zero of any component is a located event.</param>
/// <param name="Terminal">True when a zero of the corresponding component stops the integration.</param>
/// <param name="Direction">Crossing direction for each component: -1 decreasing, 1 increasing, 0 either direction.</param>
public readonly record struct OdeEventValue<T>(T[] Value, bool[] Terminal, int[] Direction)
    where T : struct, IFloatingPointIeee754<T>;

/// <summary>Samples of an ODE solution together with located events.</summary>
/// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
public sealed class OdeEventSolution<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Sample times, in the order produced by the integrator.</summary>
    public required T[] Time { get; init; }

    /// <summary>State at each sample, indexed as [step][component].</summary>
    public required T[][] States { get; init; }

    /// <summary>Times at which an event crossed zero.</summary>
    public T[] EventTimes { get; init; } = [];

    /// <summary>State at each located event, indexed as [event][component].</summary>
    public T[][] EventStates { get; init; } = [];

    /// <summary>One-based event index for each located event.</summary>
    public int[] EventIndex { get; init; } = [];
}

public static partial class AdvancedOdeSolvers
{
    const int NdfOrderCap = 5;
    const int NdfNewtonMax = 4;

    internal static OdeEventSolution<T> IntegrateNdf<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, bool bdf, T initialStep, int maxOrder,
        Func<T, T[], T[]>? mass, Func<T, T[], T[]>? userJacobian,
        Func<T, T[], OdeEventValue<T>>? events, int maxSteps)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!(relTol > T.Zero) || !(absTol > T.Zero) || T.IsInfinity(relTol) || T.IsInfinity(absTol))
            throw new ArgumentException("ode15s tolerances must be positive.");
        if (maxOrder is < 1 or > NdfOrderCap)
            throw new ArgumentOutOfRangeException(nameof(maxOrder));
        int n = y0.Length;
        if (n == 0)
            throw new ArgumentException("ode15s y0 cannot be empty.");
        T[] y = Clone(y0);
        if (!AllFinite(y))
            throw new InvalidOperationException("ode15s: y0 must be finite.");
        T[] f = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        if (dir == 0)
            throw new InvalidOperationException("ode15s tspan endpoints must be distinct.");

        T cap = maxStep > T.Zero && T.IsFinite(maxStep) ? maxStep : T.PositiveInfinity;
        var gamma = new T[NdfOrderCap + 1];
        for (int k = 1; k <= NdfOrderCap; k++)
            gamma[k] = gamma[k - 1] + T.One / Num<T>(k);
        T[] kappa = bdf
            ? new T[NdfOrderCap + 1]
            : [T.Zero, Num<T>(-0.1850), Num<T>(-1.0 / 9.0), Num<T>(-0.0823), Num<T>(-0.0415), T.Zero];
        var alpha = new T[NdfOrderCap + 1];
        var errorConst = new T[NdfOrderCap + 1];
        for (int k = 0; k <= NdfOrderCap; k++)
        {
            alpha[k] = (T.One - kappa[k]) * gamma[k];
            errorConst[k] = kappa[k] * gamma[k] + T.One / Num<T>(k + 1);
        }

        T eps = typeof(T) == typeof(float) ? Num<T>(1.1920929e-7) : Num<T>(2.2204460492503131e-16);
        T newtonTol = T.Max(Num<T>(10) * eps / relTol, T.Min(Num<T>(0.03), T.Sqrt(relTol)));
        T[] yp = mass is null ? f : MassSlope(field, mass, t0, y);
        T hAbs = initialStep > T.Zero
            ? T.Min(initialStep, T.Abs(tEnd - t0))
            : SelectInitialStep(field, mass, t0, y, tEnd, cap, yp, dir, relTol, absTol);
        if (hAbs > cap)
            hAbs = cap;
        if (!(hAbs > T.Zero) || !T.IsFinite(hAbs))
            throw new InvalidOperationException("ode15s step size became too small.");

        var d = new T[NdfOrderCap + 3][];
        for (int i = 0; i < d.Length; i++)
            d[i] = new T[n];
        Array.Copy(y, d[0], n);
        for (int i = 0; i < n; i++)
            d[1][i] = yp[i] * hAbs * Num<T>(dir);

        int order = 1;
        int nEqual = 0;
        T[] jac = Jacobian(field, userJacobian, t0, y, f, "ode15s");
        T t = t0;
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        var segments = hits is null ? null : new List<NdfSegment<T>>();
        var eventTimes = new List<T>();
        var eventStates = new List<T[]>();
        var eventIndex = new List<int>();
        T[]? eventPrev = events is null ? null : EventResidual(events(t0, y));
        bool terminalStop = false;

        for (int step = 0; step < maxSteps && (tEnd - t) * Num<T>(dir) > T.Zero; step++)
        {
            bool triedRefresh = false;
            bool accepted = false;
            int attempts = 0;
            T tNew = t;
            while (!accepted)
            {
                if (++attempts > 60)
                    throw new InvalidOperationException("ode15s step size became too small.");
                T minStep = Num<T>(10) * eps * T.Max(T.One, T.Abs(t));
                if (hAbs < minStep)
                    throw new InvalidOperationException("ode15s step size became too small.");

                T h = hAbs * Num<T>(dir);
                tNew = t + h;
                if (Num<T>(dir) * (tNew - tEnd) > T.Zero)
                {
                    T span = T.Abs(tEnd - t);
                    if (hAbs > T.Zero && span < hAbs)
                        ChangeD(d, order, span / hAbs);
                    hAbs = span;
                    tNew = tEnd;
                    h = tNew - t;
                    nEqual = 0;
                }

                if (!(T.Abs(h) > T.Zero))
                    throw new InvalidOperationException("ode15s step size became too small.");

                var yPredict = new T[n];
                for (int row = 0; row <= order; row++)
                {
                    for (int i = 0; i < n; i++)
                        yPredict[i] += d[row][i];
                }

                T[] scale = Scales(yPredict, relTol, absTol);
                var psi = new T[n];
                T alphaOrder = alpha[order];
                if (!(T.Abs(alphaOrder) > T.Zero))
                    throw new InvalidOperationException("ode15s step size became too small.");
                for (int row = 1; row <= order; row++)
                {
                    T weight = gamma[row] / alphaOrder;
                    for (int i = 0; i < n; i++)
                        psi[i] += d[row][i] * weight;
                }

                T c = h / alphaOrder;
                var newton = NewtonNdf(field, mass, tNew, yPredict, c, psi, jac, scale, newtonTol);
                if (!newton.Converged && !triedRefresh)
                {
                    if (userJacobian is null)
                    {
                        T[] fPredict;
                        try { fPredict = Evaluate(field, tNew, yPredict); }
                        catch (InvalidOperationException)
                        {
                            hAbs *= Num<T>(0.5);
                            ChangeD(d, order, Num<T>(0.5));
                            nEqual = 0;
                            continue;
                        }

                        jac = Jacobian(field, null, tNew, yPredict, fPredict, "ode15s");
                    }
                    else
                    {
                        jac = Jacobian(field, userJacobian, tNew, yPredict, yPredict, "ode15s");
                    }

                    triedRefresh = true;
                    newton = NewtonNdf(field, mass, tNew, yPredict, c, psi, jac, scale, newtonTol);
                }

                if (!newton.Converged)
                {
                    hAbs *= Num<T>(0.5);
                    ChangeD(d, order, Num<T>(0.5));
                    nEqual = 0;
                    continue;
                }

                T[] yNew = newton.Y;
                T[] correction = newton.D;
                if (!AllFinite(yNew) || !AllFinite(correction))
                {
                    hAbs *= Num<T>(0.5);
                    ChangeD(d, order, Num<T>(0.5));
                    nEqual = 0;
                    continue;
                }

                T safety = Num<T>(0.9) * Num<T>(2 * NdfNewtonMax + 1.0) / Num<T>(2 * NdfNewtonMax + newton.Iterations);
                T[] errScale = Scales(yNew, relTol, absTol);
                T errorNorm = ScaledRms(correction, errScale, errorConst[order]);
                if (!T.IsFinite(errorNorm) || errorNorm > T.One)
                {
                    T shrink = safety * T.Pow(errorNorm, Num<T>(-1.0 / (order + 1)));
                    if (!T.IsFinite(shrink))
                        shrink = Num<T>(0.2);
                    shrink = T.Max(Num<T>(0.2), shrink);
                    hAbs *= shrink;
                    ChangeD(d, order, shrink);
                    nEqual = 0;
                    continue;
                }

                nEqual++;
                d[order + 2] = Subtract(correction, d[order + 1]);
                d[order + 1] = Clone(correction);
                for (int row = order; row >= 0; row--)
                {
                    for (int i = 0; i < n; i++)
                        d[row][i] += d[row + 1][i];
                }

                y = Clone(d[0]);
                T hTaken = tNew - t;
                NdfSegment<T>? located = null;
                if (segments is not null || events is not null)
                {
                    var stepSeg = new NdfSegment<T>(t, tNew, hTaken, order, CopyRows(d, order + 1));
                    located = stepSeg;
                    segments?.Add(stepSeg);
                }

                T? stopTime = null;
                T[]? stopState = null;
                if (events is not null && eventPrev is not null)
                {
                    OdeEventValue<T> atEnd = events(tNew, y);
                    T[] residual = EventResidual(atEnd);
                    if (residual.Length != eventPrev.Length)
                        throw new InvalidOperationException("ode15s events function must return value, isterminal, and direction of the same length.");
                    foreach (var mark in Crossings(events, located!.Value, eventPrev, atEnd, dir))
                    {
                        eventTimes.Add(mark.Time);
                        eventStates.Add(mark.Y);
                        eventIndex.Add(mark.Index);
                        if (!mark.Terminal)
                            continue;
                        stopTime = mark.Time;
                        stopState = mark.Y;
                        break;
                    }

                    if (stopTime is null)
                        eventPrev = residual;
                }

                if (segments is null)
                {
                    if (stopTime is T stopped)
                    {
                        times.Add(stopped);
                        series.Add(Clone(stopState!));
                    }
                    else
                    {
                        times.Add(tNew);
                        series.Add(Clone(y));
                    }
                }

                if (stopTime is T stopAt)
                {
                    y = Clone(stopState!);
                    t = stopAt;
                    accepted = true;
                    terminalStop = true;
                    break;
                }

                t = tNew;
                accepted = true;
                if (nEqual < order + 1)
                    break;

                T errorM = order > 1 ? ScaledRms(d[order], errScale, errorConst[order - 1]) : T.PositiveInfinity;
                T errorP = order < maxOrder ? ScaledRms(d[order + 2], errScale, errorConst[order + 1]) : T.PositiveInfinity;
                T[] factors = [Growth(errorM, order), Growth(errorNorm, order + 1), Growth(errorP, order + 2)];
                int best = 0;
                for (int i = 1; i < factors.Length; i++)
                {
                    if (factors[i] > factors[best])
                        best = i;
                }

                int next = order + best - 1;
                if (next < 1)
                    next = 1;
                if (next > maxOrder)
                    next = maxOrder;
                T grow = safety * factors[best];
                if (!T.IsFinite(grow) || grow > Num<T>(10))
                    grow = Num<T>(10);
                if (grow < Num<T>(0.2))
                    grow = Num<T>(0.2);
                T target = hAbs * grow;
                if (!T.IsFinite(target) || target > cap)
                    target = cap < T.PositiveInfinity ? cap : hAbs;
                if (!(target > T.Zero))
                    target = hAbs;
                ChangeD(d, next, target / hAbs);
                hAbs = target;
                order = next;
                nEqual = 0;
            }

            if (terminalStop)
                break;
        }

        if (!terminalStop && (tEnd - t) * Num<T>(dir) > T.Zero)
            throw new InvalidOperationException("ode15s did not reach the end of tspan.");

        if (hits is not null && segments is not null)
        {
            T[] queries = terminalStop ? Reached(hits, t0, t, dir) : hits;
            var sampled = SampleNdf(queries, t0, y0, dir, segments, y);
            return new OdeEventSolution<T>
            {
                Time = sampled.Time,
                States = sampled.States,
                EventTimes = [.. eventTimes],
                EventStates = [.. eventStates],
                EventIndex = [.. eventIndex],
            };
        }

        return new OdeEventSolution<T>
        {
            Time = [.. times],
            States = [.. series],
            EventTimes = [.. eventTimes],
            EventStates = [.. eventStates],
            EventIndex = [.. eventIndex],
        };
    }

    readonly record struct NdfSegment<T>(T T0, T T1, T H, int Order, T[][] D) where T : struct, IFloatingPointIeee754<T>;

    readonly record struct EventMark<T>(T Time, T[] Y, int Index, bool Terminal) where T : struct, IFloatingPointIeee754<T>;

    readonly record struct NewtonOutcome<T>(bool Converged, int Iterations, T[] Y, T[] D) where T : struct, IFloatingPointIeee754<T>;

    static T[] MassSlope<T>(OdeSystemFunction<T> field, Func<T, T[], T[]> mass, T t, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] f = Evaluate(field, t, y);
        int n = y.Length;
        T[] m = mass(t, y);
        if (m.Length != n * n || !AllFinite(m))
            throw new InvalidOperationException("ode15s mass matrix must be a finite real n-by-n matrix.");
        var solved = new T[n];
        if (!SolveColumn(m, f, solved, n) || !AllFinite(solved))
            throw new InvalidOperationException("ode15s could not apply the mass matrix.");
        return solved;
    }

    static T[] EventResidual<T>(OdeEventValue<T> value) where T : struct, IFloatingPointIeee754<T>
    {
        if (value.Value.Length != value.Terminal.Length || value.Value.Length != value.Direction.Length)
            throw new InvalidOperationException("ode15s events function must return value, isterminal, and direction of the same length.");
        if (!AllFinite(value.Value))
            throw new InvalidOperationException("ode15s events function must return finite values.");
        return Clone(value.Value);
    }

    static List<EventMark<T>> Crossings<T>(
        Func<T, T[], OdeEventValue<T>> events, NdfSegment<T> segment, T[] previous, OdeEventValue<T> atEnd, int direction)
        where T : struct, IFloatingPointIeee754<T>
    {
        var found = new List<EventMark<T>>();
        int count = previous.Length;
        for (int i = 0; i < count; i++)
        {
            if (!Crossed(previous[i], atEnd.Value[i], atEnd.Direction[i]))
                continue;
            T te = BisectEvent(events, segment, i, previous[i]);
            T[] ye = EvaluateSegment(segment, te);
            OdeEventValue<T> here = events(te, ye);
            if (here.Value.Length != count || here.Terminal.Length != count)
                throw new InvalidOperationException("ode15s events function must return value, isterminal, and direction of the same length.");
            found.Add(new EventMark<T>(te, ye, i + 1, here.Terminal[i]));
        }

        found.Sort((a, b) => ((a.Time - segment.T0) * Num<T>(direction)).CompareTo((b.Time - segment.T0) * Num<T>(direction)));
        return found;
    }

    static bool Crossed<T>(T left, T right, int direction) where T : struct, IFloatingPointIeee754<T>
    {
        if (!T.IsFinite(left) || !T.IsFinite(right) || left == T.Zero || left * right > T.Zero)
            return false;
        if (direction > 0)
            return right > left;
        if (direction < 0)
            return right < left;
        return right != left;
    }

    static T BisectEvent<T>(Func<T, T[], OdeEventValue<T>> events, NdfSegment<T> segment, int index, T leftValue)
        where T : struct, IFloatingPointIeee754<T>
    {
        T lo = segment.T0;
        T hi = segment.T1;
        T vlo = leftValue;
        for (int it = 0; it < 50; it++)
        {
            T mid = Num<T>(0.5) * (lo + hi);
            T[] y = EvaluateSegment(segment, mid);
            OdeEventValue<T> value = events(mid, y);
            if (value.Value.Length <= index || !T.IsFinite(value.Value[index]))
                throw new InvalidOperationException("ode15s events function must return finite values.");
            T vm = value.Value[index];
            if (vlo * vm <= T.Zero)
                hi = mid;
            else
            {
                lo = mid;
                vlo = vm;
            }
        }

        return hi;
    }

    static T[] Reached<T>(T[] hits, T t0, T tStop, int dir) where T : struct, IFloatingPointIeee754<T>
    {
        var kept = new List<T>();
        T tol = Num<T>(1e-10) * (T.One + T.Abs(tStop));
        foreach (T query in hits)
        {
            if ((query - t0) * Num<T>(dir) < -tol)
                continue;
            if ((tStop - query) * Num<T>(dir) < -tol)
                continue;
            kept.Add(query);
        }

        return kept.Count == 0 ? [t0] : [.. kept];
    }

    static (T[] Time, T[][] States) SampleNdf<T>(T[] hits, T t0, T[] y0, int dir, List<NdfSegment<T>> segments, T[] yEnd)
        where T : struct, IFloatingPointIeee754<T>
    {
        var series = new List<T[]>(hits.Length);
        foreach (T query in hits)
        {
            if ((query - t0) * Num<T>(dir) <= T.Zero)
            {
                series.Add(Clone(y0));
                continue;
            }

            NdfSegment<T>? chosen = null;
            foreach (NdfSegment<T> segment in segments)
            {
                if ((query - segment.T0) * Num<T>(dir) > T.Zero && (segment.T1 - query) * Num<T>(dir) >= -Num<T>(1e-12) * (T.One + T.Abs(segment.T1)))
                {
                    chosen = segment;
                    break;
                }
            }

            series.Add(chosen is NdfSegment<T> seg ? EvaluateSegment(seg, query) : Clone(yEnd));
        }

        return ([.. hits], [.. series]);
    }

    static T[] EvaluateSegment<T>(NdfSegment<T> segment, T tQuery) where T : struct, IFloatingPointIeee754<T>
    {
        int n = segment.D[0].Length;
        T[] y = Clone(segment.D[0]);
        T p = T.One;
        T h = segment.H;
        if (h == T.Zero || segment.Order < 1)
            return y;
        for (int j = 0; j < segment.Order; j++)
        {
            T x = (tQuery - (segment.T1 - h * Num<T>(j))) / (h * Num<T>(1 + j));
            p *= x;
            T[] row = segment.D[j + 1];
            for (int i = 0; i < n; i++)
                y[i] += row[i] * p;
        }

        return y;
    }

    static T[][] CopyRows<T>(T[][] source, int rows)
    {
        var copy = new T[rows][];
        for (int i = 0; i < rows; i++)
            copy[i] = Clone(source[i]);
        return copy;
    }

    static NewtonOutcome<T> NewtonNdf<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, T tNew, T[] yPredict, T c, T[] psi,
        T[] jacobian, T[] scale, T newtonTol) where T : struct, IFloatingPointIeee754<T>
    {
        int n = yPredict.Length;
        T[] y = Clone(yPredict);
        var d = new T[n];
        T? previous = null;
        var rhs = new T[n];
        var dy = new T[n];
        var combined = new T[n];
        var weighted = new T[n];
        for (int k = 0; k < NdfNewtonMax; k++)
        {
            T[] f;
            try { f = Evaluate(field, tNew, y); }
            catch (InvalidOperationException) { return new NewtonOutcome<T>(false, k + 1, y, d); }
            T[]? m = null;
            if (mass is not null)
            {
                m = mass(tNew, y);
                if (m.Length != n * n || !AllFinite(m))
                    throw new InvalidOperationException("ode15s mass matrix must be a finite real n-by-n matrix.");
                for (int i = 0; i < n; i++)
                    combined[i] = psi[i] + d[i];
                MatVec(m, combined, weighted, n);
                for (int i = 0; i < n; i++)
                    rhs[i] = c * f[i] - weighted[i];
            }
            else
            {
                for (int i = 0; i < n; i++)
                    rhs[i] = c * f[i] - psi[i] - d[i];
            }

            if (!SolveMassJacobian(jacobian, c, rhs, dy, m))
                return new NewtonOutcome<T>(false, k + 1, y, d);

            T dyNorm = ScaledRms(dy, scale, T.One);
            T? rate = previous is null || previous.Value == T.Zero ? null : dyNorm / previous.Value;
            if (rate is T r && (r >= T.One || T.Pow(r, Num<T>(NdfNewtonMax - k)) / (T.One - r) * dyNorm > newtonTol))
                return new NewtonOutcome<T>(false, k + 1, y, d);

            for (int i = 0; i < n; i++)
            {
                y[i] += dy[i];
                d[i] += dy[i];
            }

            if (dyNorm == T.Zero || (rate is T rr && rr / (T.One - rr) * dyNorm < newtonTol))
                return new NewtonOutcome<T>(true, k + 1, y, d);
            previous = dyNorm;
        }

        return new NewtonOutcome<T>(false, NdfNewtonMax, y, d);
    }

    static bool SolveMassJacobian<T>(T[] jacobian, T c, T[] rhs, T[] dy, T[]? mass)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = rhs.Length;
        var a = new T[n * n];
        for (int col = 0; col < n; col++)
        {
            for (int row = 0; row < n; row++)
            {
                T diagonal = mass is null ? (row == col ? T.One : T.Zero) : mass[col * n + row];
                a[col * n + row] = diagonal - c * jacobian[col * n + row];
            }
        }

        return SolveColumn(a, rhs, dy, n);
    }

    static T SelectInitialStep<T>(
        OdeSystemFunction<T> field, Func<T, T[], T[]>? mass, T t0, T[] y0, T tEnd, T maxStep,
        T[] f0, int direction, T relTol, T absTol) where T : struct, IFloatingPointIeee754<T>
    {
        T interval = T.Abs(tEnd - t0);
        T[] scale = Scales(y0, relTol, absTol);
        T d0 = ScaledRms(y0, scale, T.One);
        T d1 = ScaledRms(f0, scale, T.One);
        T h0 = d0 < Num<T>(1e-5) || d1 < Num<T>(1e-5) ? Num<T>(1e-6) : Num<T>(0.01) * d0 / d1;
        if (!T.IsFinite(h0) || h0 <= T.Zero)
            h0 = Num<T>(1e-6);
        h0 = T.Min(h0, interval);
        var y1 = new T[y0.Length];
        for (int i = 0; i < y0.Length; i++)
            y1[i] = y0[i] + h0 * Num<T>(direction) * f0[i];
        T[] f1;
        try
        {
            f1 = mass is null ? Evaluate(field, t0 + h0 * Num<T>(direction), y1) : MassSlope(field, mass, t0 + h0 * Num<T>(direction), y1);
        }
        catch (InvalidOperationException)
        {
            f1 = [];
        }

        T h1;
        if (f1.Length != y0.Length || !AllFinite(f1))
        {
            h1 = h0;
        }
        else
        {
            var df = new T[y0.Length];
            for (int i = 0; i < y0.Length; i++)
                df[i] = f1[i] - f0[i];
            T d2 = ScaledRms(df, scale, T.One) / h0;
            h1 = d1 <= Num<T>(1e-15) && d2 <= Num<T>(1e-15)
                ? T.Max(Num<T>(1e-6), h0 * Num<T>(1e-3))
                : T.Pow(Num<T>(0.01) / T.Max(d1, d2), Num<T>(0.5));
        }

        T h = T.Min(Num<T>(100) * h0, T.Min(T.IsFinite(h1) && h1 > T.Zero ? h1 : h0, interval));
        if (maxStep > T.Zero && T.IsFinite(maxStep))
            h = T.Min(h, maxStep);
        return h > T.Zero && T.IsFinite(h) ? h : T.Min(interval, Num<T>(1e-6));
    }

    static void ChangeD<T>(T[][] d, int order, T factor) where T : struct, IFloatingPointIeee754<T>
    {
        if (order < 1 || T.Abs(factor - T.One) <= Num<T>(1e-14))
            return;
        T[,] r = ComputeR<T>(order, factor);
        T[,] u = ComputeR<T>(order, T.One);
        int m = order + 1;
        var ru = new T[m, m];
        for (int i = 0; i < m; i++)
        {
            for (int j = 0; j < m; j++)
            {
                T sum = T.Zero;
                for (int k = 0; k < m; k++)
                    sum += r[i, k] * u[k, j];
                ru[i, j] = sum;
            }
        }

        T[][] old = CopyRows(d, m);
        int n = d[0].Length;
        for (int j = 0; j < m; j++)
        {
            Array.Clear(d[j]);
            for (int i = 0; i < m; i++)
            {
                T weight = ru[i, j];
                for (int col = 0; col < n; col++)
                    d[j][col] += weight * old[i][col];
            }
        }
    }

    static T[,] ComputeR<T>(int order, T factor) where T : struct, IFloatingPointIeee754<T>
    {
        int m = order + 1;
        var r = new T[m, m];
        for (int j = 0; j < m; j++)
            r[0, j] = T.One;
        for (int i = 1; i <= order; i++)
        {
            for (int j = 1; j <= order; j++)
                r[i, j] = (Num<T>(i - 1) - factor * Num<T>(j)) / Num<T>(i);
        }

        for (int j = 0; j < m; j++)
        {
            for (int i = 1; i < m; i++)
                r[i, j] *= r[i - 1, j];
        }

        return r;
    }

    static T Growth<T>(T error, int power) where T : struct, IFloatingPointIeee754<T>
    {
        if (T.IsPositiveInfinity(error))
            return T.Zero;
        if (error <= T.Zero)
            return T.PositiveInfinity;
        return T.Pow(error, Num<T>(-1.0 / power));
    }

    static T[] Subtract<T>(T[] a, T[] b) where T : struct, IFloatingPointIeee754<T>
    {
        var d = new T[a.Length];
        for (int i = 0; i < a.Length; i++)
            d[i] = a[i] - b[i];
        return d;
    }

    internal static OdeSolution<T> IntegrateImplicit15<T>(
        Action<T, T[], T[], T[]> residual, T t0, T[] y0, T[] yp0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, T initialStep, int maxOrder,
        Func<T, T[], T[], T[]>? userJacobian, int maxSteps)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (!(relTol > T.Zero) || !(absTol > T.Zero) || T.IsInfinity(relTol) || T.IsInfinity(absTol))
            throw new ArgumentException("ode15i tolerances must be positive.");
        if (maxOrder is < 1 or > NdfOrderCap)
            throw new ArgumentOutOfRangeException(nameof(maxOrder));
        int n = y0.Length;
        if (n == 0)
            throw new ArgumentException("ode15i y0 cannot be empty.");
        if (yp0.Length != n)
            throw new ArgumentException("ode15i yp0 must be the same size as y0.");

        T[] y = Clone(y0);
        T[] yp = Clone(yp0);
        if (!AllFinite(y) || !AllFinite(yp))
            throw new InvalidOperationException("ode15i: y0 and yp0 must be finite.");
        T[] f0 = ResidualAt(residual, t0, y, yp);
        int dir = Direction(tEnd - t0);
        if (dir == 0)
            throw new InvalidOperationException("ode15i tspan endpoints must be distinct.");

        T cap = maxStep > T.Zero && T.IsFinite(maxStep) ? maxStep : T.PositiveInfinity;
        var gamma = new T[NdfOrderCap + 1];
        for (int k = 1; k <= NdfOrderCap; k++)
            gamma[k] = gamma[k - 1] + T.One / Num<T>(k);
        var alpha = new T[NdfOrderCap + 1];
        var errorConst = new T[NdfOrderCap + 1];
        for (int k = 1; k <= NdfOrderCap; k++)
        {
            alpha[k] = gamma[k];
            errorConst[k] = T.One / Num<T>(k + 1);
        }

        T eps = typeof(T) == typeof(float) ? Num<T>(1.1920929e-7) : Num<T>(2.2204460492503131e-16);
        T newtonTol = T.Max(Num<T>(10) * eps / relTol, T.Min(Num<T>(0.03), T.Sqrt(relTol)));
        T interval = T.Abs(tEnd - t0);
        T[] scale0 = Scales(y, relTol, absTol);
        T d0 = ScaledRms(y, scale0, T.One);
        T d1 = ScaledRms(yp, scale0, T.One);
        T hGuess = d0 < Num<T>(1e-5) || d1 < Num<T>(1e-5) ? Num<T>(1e-6) : Num<T>(0.01) * d0 / d1;
        if (!T.IsFinite(hGuess) || hGuess <= T.Zero)
            hGuess = Num<T>(1e-6);
        T hAbs = initialStep > T.Zero ? T.Min(initialStep, interval) : T.Min(hGuess, interval);
        if (hAbs > cap)
            hAbs = cap;
        if (!(hAbs > T.Zero) || !T.IsFinite(hAbs))
            throw new InvalidOperationException("ode15i step size became too small.");

        var d = new T[NdfOrderCap + 3][];
        for (int i = 0; i < d.Length; i++)
            d[i] = new T[n];
        Array.Copy(y, d[0], n);
        for (int i = 0; i < n; i++)
            d[1][i] = yp[i] * hAbs * Num<T>(dir);

        int order = 1;
        int nEqual = 0;
        T[] jac = ImplicitJacobian(residual, userJacobian, t0, y, yp, f0);
        T t = t0;
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        var segments = hits is null ? null : new List<NdfSegment<T>>();

        for (int step = 0; step < maxSteps && (tEnd - t) * Num<T>(dir) > T.Zero; step++)
        {
            bool triedRefresh = false;
            bool accepted = false;
            int attempts = 0;
            while (!accepted)
            {
                if (++attempts > 60)
                    throw new InvalidOperationException("ode15i step size became too small.");
                T minStep = Num<T>(10) * eps * T.Max(T.One, T.Abs(t));
                if (hAbs < minStep)
                    throw new InvalidOperationException("ode15i step size became too small.");

                T h = hAbs * Num<T>(dir);
                T tNew = t + h;
                if (Num<T>(dir) * (tNew - tEnd) > T.Zero)
                {
                    T span = T.Abs(tEnd - t);
                    if (hAbs > T.Zero && span < hAbs)
                        ChangeD(d, order, span / hAbs);
                    hAbs = span;
                    tNew = tEnd;
                    h = tNew - t;
                    nEqual = 0;
                }

                if (!(T.Abs(h) > T.Zero))
                    throw new InvalidOperationException("ode15i step size became too small.");

                var yPredict = new T[n];
                for (int row = 0; row <= order; row++)
                {
                    for (int i = 0; i < n; i++)
                        yPredict[i] += d[row][i];
                }

                T[] scale = Scales(yPredict, relTol, absTol);
                var psi = new T[n];
                T alphaOrder = alpha[order];
                if (!(T.Abs(alphaOrder) > T.Zero))
                    throw new InvalidOperationException("ode15i step size became too small.");
                for (int row = 1; row <= order; row++)
                {
                    T weight = gamma[row] / alphaOrder;
                    for (int i = 0; i < n; i++)
                        psi[i] += d[row][i] * weight;
                }

                T c = h / alphaOrder;
                var newton = NewtonImplicit(residual, tNew, yPredict, c, psi, jac, scale, newtonTol);
                if (!newton.Converged && !triedRefresh)
                {
                    var ypPredict = new T[n];
                    for (int i = 0; i < n; i++)
                        ypPredict[i] = psi[i] / c;
                    T[] fPredict;
                    try { fPredict = ResidualAt(residual, tNew, yPredict, ypPredict); }
                    catch (InvalidOperationException)
                    {
                        hAbs *= Num<T>(0.5);
                        ChangeD(d, order, Num<T>(0.5));
                        nEqual = 0;
                        continue;
                    }

                    jac = ImplicitJacobian(residual, userJacobian, tNew, yPredict, ypPredict, fPredict);
                    triedRefresh = true;
                    newton = NewtonImplicit(residual, tNew, yPredict, c, psi, jac, scale, newtonTol);
                }

                if (!newton.Converged)
                {
                    hAbs *= Num<T>(0.5);
                    ChangeD(d, order, Num<T>(0.5));
                    nEqual = 0;
                    continue;
                }

                T[] yNew = newton.Y;
                T[] correction = newton.D;
                if (!AllFinite(yNew) || !AllFinite(correction))
                {
                    hAbs *= Num<T>(0.5);
                    ChangeD(d, order, Num<T>(0.5));
                    nEqual = 0;
                    continue;
                }

                T safety = Num<T>(0.9) * Num<T>(2 * NdfNewtonMax + 1.0) / Num<T>(2 * NdfNewtonMax + newton.Iterations);
                T[] errScale = Scales(yNew, relTol, absTol);
                T errorNorm = ScaledRms(correction, errScale, errorConst[order]);
                if (!T.IsFinite(errorNorm) || errorNorm > T.One)
                {
                    T shrink = safety * T.Pow(errorNorm, Num<T>(-1.0 / (order + 1)));
                    if (!T.IsFinite(shrink))
                        shrink = Num<T>(0.2);
                    shrink = T.Max(Num<T>(0.2), shrink);
                    hAbs *= shrink;
                    ChangeD(d, order, shrink);
                    nEqual = 0;
                    continue;
                }

                nEqual++;
                d[order + 2] = Subtract(correction, d[order + 1]);
                d[order + 1] = Clone(correction);
                for (int row = order; row >= 0; row--)
                {
                    for (int i = 0; i < n; i++)
                        d[row][i] += d[row + 1][i];
                }

                y = Clone(d[0]);
                T hTaken = tNew - t;
                if (segments is null)
                {
                    times.Add(tNew);
                    series.Add(Clone(y));
                }
                else
                {
                    segments.Add(new NdfSegment<T>(t, tNew, hTaken, order, CopyRows(d, order + 1)));
                }

                t = tNew;
                accepted = true;
                if (nEqual < order + 1)
                    break;

                T errorM = order > 1 ? ScaledRms(d[order], errScale, errorConst[order - 1]) : T.PositiveInfinity;
                T errorP = order < maxOrder ? ScaledRms(d[order + 2], errScale, errorConst[order + 1]) : T.PositiveInfinity;
                T[] factors = [Growth(errorM, order), Growth(errorNorm, order + 1), Growth(errorP, order + 2)];
                int best = 0;
                for (int i = 1; i < factors.Length; i++)
                {
                    if (factors[i] > factors[best])
                        best = i;
                }

                int next = order + best - 1;
                if (next < 1)
                    next = 1;
                if (next > maxOrder)
                    next = maxOrder;
                T grow = safety * factors[best];
                if (!T.IsFinite(grow) || grow > Num<T>(10))
                    grow = Num<T>(10);
                if (grow < Num<T>(0.2))
                    grow = Num<T>(0.2);
                T target = hAbs * grow;
                if (!T.IsFinite(target) || target > cap)
                    target = cap < T.PositiveInfinity ? cap : hAbs;
                if (!(target > T.Zero))
                    target = hAbs;
                ChangeD(d, next, target / hAbs);
                hAbs = target;
                order = next;
                nEqual = 0;
            }
        }

        if ((tEnd - t) * Num<T>(dir) > T.Zero)
            throw new InvalidOperationException("ode15i did not reach the end of tspan.");

        if (hits is not null && segments is not null)
        {
            var sampled = SampleNdf(hits, t0, y0, dir, segments, y);
            return new OdeSolution<T> { Time = sampled.Time, States = sampled.States };
        }

        return PackSolution(times, series);
    }

    static T[] ResidualAt<T>(Action<T, T[], T[], T[]> residual, T t, T[] y, T[] yp)
        where T : struct, IFloatingPointIeee754<T>
    {
        var value = new T[y.Length];
        residual(t, y, yp, value);
        if (!AllFinite(value))
            throw new InvalidOperationException("ode15i: odefun must return a finite vector the same size as y0.");
        return value;
    }

    static T[] ImplicitJacobian<T>(
        Action<T, T[], T[], T[]> residual, Func<T, T[], T[], T[]>? user, T t, T[] y, T[] yp, T[] f)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        if (user is not null)
        {
            T[] given = user(t, y, yp);
            if (given.Length != 2 * n * n || !AllFinite(given))
                throw new InvalidOperationException("ode15i Jacobian must be a finite real n-by-2n matrix.");
            return given;
        }

        var j = new T[2 * n * n];
        var probe = Clone(y);
        for (int col = 0; col < n; col++)
        {
            T step = Num<T>(1e-6) * T.Max(T.One, T.Abs(y[col]));
            probe[col] = y[col] + step;
            T[] fp = ResidualAt(residual, t, probe, yp);
            probe[col] = y[col];
            for (int row = 0; row < n; row++)
                j[col * n + row] = (fp[row] - f[row]) / step;
        }

        var probeP = Clone(yp);
        int baseIndex = n * n;
        for (int col = 0; col < n; col++)
        {
            T step = Num<T>(1e-6) * T.Max(T.One, T.Abs(yp[col]));
            probeP[col] = yp[col] + step;
            T[] fp = ResidualAt(residual, t, y, probeP);
            probeP[col] = yp[col];
            for (int row = 0; row < n; row++)
                j[baseIndex + col * n + row] = (fp[row] - f[row]) / step;
        }

        return j;
    }

    static NewtonOutcome<T> NewtonImplicit<T>(
        Action<T, T[], T[], T[]> residual, T tNew, T[] yPredict, T c, T[] psi, T[] jacobian, T[] scale, T newtonTol)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = yPredict.Length;
        T[] y = Clone(yPredict);
        var d = new T[n];
        var yp = new T[n];
        T? previous = null;
        var rhs = new T[n];
        var dy = new T[n];
        for (int k = 0; k < NdfNewtonMax; k++)
        {
            for (int i = 0; i < n; i++)
                yp[i] = (psi[i] + d[i]) / c;
            T[] f;
            try { f = ResidualAt(residual, tNew, y, yp); }
            catch (InvalidOperationException) { return new NewtonOutcome<T>(false, k + 1, y, d); }
            for (int i = 0; i < n; i++)
                rhs[i] = -c * f[i];
            var a = new T[n * n];
            int fyp = n * n;
            for (int col = 0; col < n; col++)
            {
                for (int row = 0; row < n; row++)
                    a[col * n + row] = jacobian[fyp + col * n + row] + c * jacobian[col * n + row];
            }

            if (!SolveColumn(a, rhs, dy, n))
                return new NewtonOutcome<T>(false, k + 1, y, d);

            T dyNorm = ScaledRms(dy, scale, T.One);
            T? rate = previous is null || previous.Value == T.Zero ? null : dyNorm / previous.Value;
            if (rate is T r && (r >= T.One || T.Pow(r, Num<T>(NdfNewtonMax - k)) / (T.One - r) * dyNorm > newtonTol))
                return new NewtonOutcome<T>(false, k + 1, y, d);

            for (int i = 0; i < n; i++)
            {
                y[i] += dy[i];
                d[i] += dy[i];
            }

            if (dyNorm == T.Zero || (rate is T rr && rr / (T.One - rr) * dyNorm < newtonTol))
                return new NewtonOutcome<T>(true, k + 1, y, d);
            previous = dyNorm;
        }

        return new NewtonOutcome<T>(false, NdfNewtonMax, y, d);
    }

    internal static (T[] Y, T[] Yp) SolveConsistent<T>(
        Action<T, T[], T[], T[]> residual, T t0, T[] y0, bool[] fixedY, T[] yp0, bool[] fixedYp, T relTol, T absTol)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y0.Length;
        if (n == 0 || yp0.Length != n || fixedY.Length != n || fixedYp.Length != n)
            throw new ArgumentException("decic requires y0, yp0, and fixed masks of the same length.");
        if (!(relTol > T.Zero) || !(absTol > T.Zero))
            throw new ArgumentException("decic tolerances must be positive.");
        T[] y = Clone(y0);
        T[] yp = Clone(yp0);
        var freeY = new List<int>();
        var freeYp = new List<int>();
        for (int i = 0; i < n; i++)
        {
            if (!fixedY[i])
                freeY.Add(i);
            if (!fixedYp[i])
                freeYp.Add(i);
        }

        int free = freeY.Count + freeYp.Count;
        if (free == 0)
            return (y, yp);

        T lambda = Num<T>(1e-6);
        T last = T.PositiveInfinity;
        for (int iter = 0; iter < 40; iter++)
        {
            T[] f = ResidualAt(residual, t0, y, yp);
            last = VectorNorm(f);
            T scale = T.Zero;
            for (int i = 0; i < n; i++)
                scale = T.Max(scale, T.Abs(y[i]) + T.Abs(yp[i]));
            T tol = absTol + relTol * (T.One + scale);
            if (last <= tol * T.Sqrt(Num<T>(n)))
                return (y, yp);
            T[] jacobian = ConsistentJacobian(residual, t0, y, yp, f, freeY, freeYp);
            T[] step = DampedStep(jacobian, f, n, free, lambda);
            if (!AllFinite(step))
            {
                lambda *= Num<T>(10);
                continue;
            }

            T[] yTrial = Clone(y);
            T[] ypTrial = Clone(yp);
            ApplyConsistent(yTrial, ypTrial, freeY, freeYp, step, T.One);
            T[] trial = ResidualAt(residual, t0, yTrial, ypTrial);
            if (!AllFinite(trial) || VectorNorm(trial) > last)
            {
                lambda = T.Min(lambda * Num<T>(10), Num<T>(1e8));
                ApplyConsistent(y, yp, freeY, freeYp, step, Num<T>(0.25));
                continue;
            }

            y = yTrial;
            yp = ypTrial;
            lambda = T.Max(lambda * Num<T>(0.3), Num<T>(1e-12));
        }

        T[] end = ResidualAt(residual, t0, y, yp);
        T endNorm = VectorNorm(end);
        if (endNorm <= (absTol + relTol) * T.Sqrt(Num<T>(n)) * (T.One + endNorm))
            return (y, yp);
        throw new InvalidOperationException("decic did not find consistent initial conditions.");
    }

    static T VectorNorm<T>(T[] value) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < value.Length; i++)
            sum += value[i] * value[i];
        return T.Sqrt(sum);
    }

    static T[] ConsistentJacobian<T>(
        Action<T, T[], T[], T[]> residual, T t, T[] y, T[] yp, T[] f, List<int> freeY, List<int> freeYp)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        int free = freeY.Count + freeYp.Count;
        var jacobian = new T[free * n];
        for (int column = 0; column < freeY.Count; column++)
        {
            int index = freeY[column];
            T step = Num<T>(1e-8) * T.Max(T.One, T.Abs(y[index]));
            T[] shifted = Clone(y);
            shifted[index] += step;
            T[] fShift = ResidualAt(residual, t, shifted, yp);
            for (int row = 0; row < n; row++)
                jacobian[column * n + row] = (fShift[row] - f[row]) / step;
        }

        for (int column = 0; column < freeYp.Count; column++)
        {
            int index = freeYp[column];
            T step = Num<T>(1e-8) * T.Max(T.One, T.Abs(yp[index]));
            T[] shifted = Clone(yp);
            shifted[index] += step;
            T[] fShift = ResidualAt(residual, t, y, shifted);
            int slot = freeY.Count + column;
            for (int row = 0; row < n; row++)
                jacobian[slot * n + row] = (fShift[row] - f[row]) / step;
        }

        return jacobian;
    }

    static T[] DampedStep<T>(T[] jacobian, T[] residual, int n, int free, T lambda)
        where T : struct, IFloatingPointIeee754<T>
    {
        var gram = new T[free * free];
        var rhs = new T[free];
        for (int col = 0; col < free; col++)
        {
            for (int row = 0; row < n; row++)
                rhs[col] -= jacobian[col * n + row] * residual[row];
            for (int row = 0; row < free; row++)
            {
                T dot = T.Zero;
                for (int i = 0; i < n; i++)
                    dot += jacobian[row * n + i] * jacobian[col * n + i];
                gram[col * free + row] = dot;
            }

            gram[col * free + col] += lambda;
        }

        var solution = new T[free];
        if (!SolveColumn(gram, rhs, solution, free))
            return [T.NaN];
        return solution;
    }

    static void ApplyConsistent<T>(T[] y, T[] yp, List<int> freeY, List<int> freeYp, T[] step, T alpha)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < freeY.Count; i++)
            y[freeY[i]] += alpha * step[i];
        for (int i = 0; i < freeYp.Count; i++)
            yp[freeYp[i]] += alpha * step[freeY.Count + i];
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>ODE samples together with the derivative at each sample, used for interpolation inside a step.</summary>
/// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
public sealed class OdeDenseSolution<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Sample times, in integration order.</summary>
    public required T[] Time { get; init; }

    /// <summary>State at each sample, indexed as [step][component].</summary>
    public required T[][] States { get; init; }

    /// <summary>Derivative at each sample, indexed as [step][component].</summary>
    public required T[][] Derivatives { get; init; }
}

public static partial class AdvancedOdeSolvers
{
    /// <summary>
    /// Integrates y' = f(t, y) with the Dormand-Prince 5(4) pair.
    /// The step size adapts to the relative and absolute tolerances.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="maxSteps">Requested step budget. Values below 1000 are raised to 1000.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> DormandPrince54<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000,
        T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var dense = DormandPrince54Dense(field, t0, y0, tEnd, tolerance, maxSteps, absoluteTolerance, outputTimes, maxStep);
        return new OdeSolution<T> { Time = dense.Time, States = dense.States };
    }

    /// <summary>
    /// Integrates with Dormand-Prince 5(4) and keeps the derivative at each accepted sample for interpolation inside a step.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="maxSteps">Requested step budget. Values below 1000 are raised to 1000.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Samples and derivatives for dense evaluation.</returns>
    public static OdeDenseSolution<T> DormandPrince54Dense<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000,
        T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        T absTol = AbsoluteTolerance(absoluteTolerance, rel);
        int budget = Math.Max(maxSteps, 1000);
        int n = y0.Length;
        T[] y = (T[])y0.Clone();
        int dir = tEnd >= t0 ? 1 : -1;
        T h = (tEnd - t0) / T.CreateTruncating(100);
        if (h == T.Zero)
            h = T.CreateTruncating(dir) * T.CreateTruncating(1e-3);
        T limit = maxStep ?? T.PositiveInfinity;
        var times = new List<T> { t0 };
        var states = new List<T[]> { (T[])y.Clone() };
        var derivatives = new List<T[]> { EvaluateField(field, t0, y) };
        T time = t0;
        for (int step = 0; step < budget && (tEnd - time) * T.CreateTruncating(dir) > T.Zero; step++)
        {
            if (T.Abs(h) > limit)
                h = T.CreateTruncating(dir) * limit;
            if (T.Abs(h) > T.Abs(tEnd - time))
                h = tEnd - time;
            var trial = DopriStep(field, time, y, h, rel, absTol, out T error, out T[] nextDerivative);
            if (error > T.One)
            {
                h *= T.CreateTruncating(0.5);
                if (T.Abs(h) < T.CreateTruncating(1e-14) * T.Max(T.One, T.Abs(time)))
                    throw new InvalidOperationException("Dormand-Prince 5(4) step size became too small.");
                continue;
            }

            time += h;
            y = trial;
            times.Add(time);
            states.Add((T[])y.Clone());
            derivatives.Add(nextDerivative);
            T factor = error <= T.CreateTruncating(1e-8) ? T.CreateTruncating(2) : T.CreateTruncating(0.9) * T.Pow(T.One / error, T.CreateTruncating(0.2));
            h *= T.Min(T.CreateTruncating(2), T.Max(T.CreateTruncating(0.2), factor));
        }

        if (outputTimes != null)
        {
            var sampledStates = new T[outputTimes.Length][];
            var sampledDerivatives = new T[outputTimes.Length][];
            var dense = new OdeDenseSolution<T> { Time = times.ToArray(), States = states.ToArray(), Derivatives = derivatives.ToArray() };
            for (int i = 0; i < outputTimes.Length; i++)
            {
                sampledStates[i] = EvaluateDense(dense, outputTimes[i]);
                sampledDerivatives[i] = EvaluateField(field, outputTimes[i], sampledStates[i]);
            }

            return new OdeDenseSolution<T> { Time = (T[])outputTimes.Clone(), States = sampledStates, Derivatives = sampledDerivatives };
        }

        return new OdeDenseSolution<T> { Time = times.ToArray(), States = states.ToArray(), Derivatives = derivatives.ToArray() };
    }

    /// <summary>
    /// Evaluates a dense ODE solution at one time by cubic Hermite interpolation between the surrounding samples.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
    /// <param name="solution">Dense solution.</param>
    /// <param name="time">Query time. Values outside the sample range use the nearest endpoint state.</param>
    /// <returns>Interpolated state.</returns>
    public static T[] EvaluateDense<T>(OdeDenseSolution<T> solution, T time)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (solution.Time.Length == 0)
            throw new ArgumentException("Dense solution has no samples.");
        if (time <= solution.Time[0] && solution.Time[^1] >= solution.Time[0] || time >= solution.Time[0] && solution.Time[^1] <= solution.Time[0])
        {
            if (solution.Time[^1] >= solution.Time[0] ? time <= solution.Time[0] : time >= solution.Time[0])
                return (T[])solution.States[0].Clone();
        }

        if (solution.Time[^1] >= solution.Time[0] ? time >= solution.Time[^1] : time <= solution.Time[^1])
            return (T[])solution.States[^1].Clone();

        int index = 0;
        while (index < solution.Time.Length - 2 && (solution.Time[index + 1] - time) * (solution.Time[^1] - solution.Time[0]) < T.Zero)
            index++;
        while (index < solution.Time.Length - 2 && !Between(solution.Time[index], solution.Time[index + 1], time))
            index++;

        T t0 = solution.Time[index];
        T t1 = solution.Time[index + 1];
        T h = t1 - t0;
        T theta = h == T.Zero ? T.Zero : (time - t0) / h;
        T theta2 = theta * theta;
        T theta3 = theta2 * theta;
        T h00 = T.CreateTruncating(2) * theta3 - T.CreateTruncating(3) * theta2 + T.One;
        T h10 = theta3 - T.CreateTruncating(2) * theta2 + theta;
        T h01 = T.CreateTruncating(-2) * theta3 + T.CreateTruncating(3) * theta2;
        T h11 = theta3 - theta2;
        var state = new T[solution.States[index].Length];
        for (int i = 0; i < state.Length; i++)
        {
            state[i] = h00 * solution.States[index][i]
                + h10 * h * solution.Derivatives[index][i]
                + h01 * solution.States[index + 1][i]
                + h11 * h * solution.Derivatives[index + 1][i];
        }

        return state;
    }

    /// <summary>
    /// Locates zeros of an event function along an ODE solution.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
    /// <param name="solution">Sampled solution.</param>
    /// <param name="events">Event values at a time and state. A sign change of any component is an event.</param>
    /// <returns>The original samples together with the located events.</returns>
    public static OdeEventSolution<T> LocateEvents<T>(OdeSolution<T> solution, Func<T, T[], T[]> events)
        where T : struct, IFloatingPointIeee754<T>
    {
        var eventTimes = new List<T>();
        var eventStates = new List<T[]>();
        var eventIndex = new List<int>();
        for (int step = 1; step < solution.Time.Length; step++)
        {
            T[] previous = events(solution.Time[step - 1], solution.States[step - 1]);
            T[] current = events(solution.Time[step], solution.States[step]);
            int count = Math.Min(previous.Length, current.Length);
            for (int e = 0; e < count; e++)
            {
                if (previous[e] == T.Zero || previous[e] * current[e] < T.Zero)
                {
                    T left = solution.Time[step - 1];
                    T right = solution.Time[step];
                    T[] state = (T[])solution.States[step].Clone();
                    for (int iteration = 0; iteration < 40; iteration++)
                    {
                        T mid = (left + right) * T.CreateTruncating(0.5);
                        T weight = right == left ? T.Zero : (mid - solution.Time[step - 1]) / (solution.Time[step] - solution.Time[step - 1]);
                        state = new T[solution.States[step].Length];
                        for (int c = 0; c < state.Length; c++)
                            state[c] = solution.States[step - 1][c] + weight * (solution.States[step][c] - solution.States[step - 1][c]);
                        T value = events(mid, state)[e];
                        if (previous[e] * value <= T.Zero)
                            right = mid;
                        else
                            left = mid;
                    }

                    eventTimes.Add((left + right) * T.CreateTruncating(0.5));
                    eventStates.Add(state);
                    eventIndex.Add(e + 1);
                }
            }
        }

        return new OdeEventSolution<T>
        {
            Time = solution.Time,
            States = solution.States,
            EventTimes = eventTimes.ToArray(),
            EventStates = eventStates.ToArray(),
            EventIndex = eventIndex.ToArray(),
        };
    }

    /// <summary>Integrates with Bogacki-Shampine 3(2) and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> BogackiShampineEvents<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(BogackiShampine(field, t0, y0, tEnd, tolerance), events);

    /// <summary>Integrates with Dormand-Prince 8(5,3) and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> DormandPrince853Events<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(DormandPrince853(field, t0, y0, tEnd, tolerance), events);

    /// <summary>Integrates with Dormand-Prince 5(4) and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> DormandPrince54Events<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(DormandPrince54(field, t0, y0, tEnd, tolerance), events);

    /// <summary>Integrates with Adams formulas and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> AdamsEvents<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(Adams(field, t0, y0, tEnd, tolerance: tolerance), events);

    /// <summary>Integrates with Rosenbrock 2(3) and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> Rosenbrock23Events<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(Rosenbrock23(field, t0, y0, tEnd, tolerance: tolerance), events);

    /// <summary>Integrates with the trapezoidal rule and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> TrapezoidalEvents<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(Trapezoidal(field, t0, y0, tEnd, tolerance: tolerance), events);

    /// <summary>Integrates with TR-BDF2 and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> TrBdf2Events<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(TrBdf2(field, t0, y0, tEnd, tolerance: tolerance), events);

    /// <summary>Integrates with the implicit BDF method and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> ImplicitBdfEvents<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(ImplicitBdf(field, t0, y0, tEnd, tolerance: tolerance), events);

    /// <summary>Integrates with the implicit method of order up to 5 and locates events.</summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event function.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <returns>Samples and located events.</returns>
    public static OdeEventSolution<T> Implicit15Events<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, Func<T, T[], T[]> events, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
        => LocateEvents(ImplicitBdf(field, t0, y0, tEnd, tolerance: tolerance), events);

    static bool Between<T>(T a, T b, T value) where T : struct, IFloatingPointIeee754<T>
        => value >= T.Min(a, b) && value <= T.Max(a, b);

    static T[] EvaluateField<T>(OdeSystemFunction<T> field, T time, T[] state)
        where T : struct, IFloatingPointIeee754<T>
    {
        var derivative = new T[state.Length];
        field(time, state, derivative);
        return derivative;
    }

    static T[] DopriStep<T>(OdeSystemFunction<T> field, T time, T[] y, T h, T rel, T absTol, out T error, out T[] nextDerivative)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] k1 = EvaluateField(field, time, y);
        T[] k2 = EvaluateField(field, time + h * N(0.2), Add(y, h, (N(0.2), k1)));
        T[] k3 = EvaluateField(field, time + h * N(0.3), Add(y, h, (N(3.0 / 40), k1), (N(9.0 / 40), k2)));
        T[] k4 = EvaluateField(field, time + h * N(0.8), Add(y, h, (N(44.0 / 45), k1), (N(-56.0 / 15), k2), (N(32.0 / 9), k3)));
        T[] k5 = EvaluateField(field, time + h * N(8.0 / 9), Add(y, h, (N(19372.0 / 6561), k1), (N(-25360.0 / 2187), k2), (N(64448.0 / 6561), k3), (N(-212.0 / 729), k4)));
        T[] k6 = EvaluateField(field, time + h, Add(y, h, (N(9017.0 / 3168), k1), (N(-355.0 / 33), k2), (N(46732.0 / 5247), k3), (N(49.0 / 176), k4), (N(-5103.0 / 18656), k5)));
        T[] y5 = Add(y, h, (N(35.0 / 384), k1), (N(500.0 / 1113), k3), (N(125.0 / 192), k4), (N(-2187.0 / 6784), k5), (N(11.0 / 84), k6));
        T[] k7 = EvaluateField(field, time + h, y5);
        T[] y4 = Add(y, h, (N(5179.0 / 57600), k1), (N(7571.0 / 16695), k3), (N(393.0 / 640), k4), (N(-92097.0 / 339200), k5), (N(187.0 / 2100), k6), (N(1.0 / 40), k7));
        error = T.Zero;
        for (int i = 0; i < y.Length; i++)
        {
            T scale = absTol + rel * T.Max(T.Abs(y[i]), T.Abs(y5[i]));
            T ratio = scale == T.Zero ? T.Abs(y5[i] - y4[i]) : T.Abs(y5[i] - y4[i]) / scale;
            error = T.Max(error, ratio);
        }

        nextDerivative = k7;
        return y5;

        T N(double value) => T.CreateTruncating(value);
    }

    static T[] Add<T>(T[] y, T h, params (T A, T[] K)[] terms)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[y.Length];
        for (int i = 0; i < y.Length; i++)
        {
            T sum = y[i];
            foreach (var (a, k) in terms)
                sum += h * a * k[i];
            result[i] = sum;
        }

        return result;
    }
}

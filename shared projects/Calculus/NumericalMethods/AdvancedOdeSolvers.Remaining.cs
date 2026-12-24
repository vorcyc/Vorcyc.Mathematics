using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

public static partial class AdvancedOdeSolvers
{
    /// <summary>
    /// Integrates a neutral delay equation y'(t) = f(t, y(t), y(t-delay), y'(t-delay)).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side. The third argument is the delayed state and the fourth is the delayed derivative.</param>
    /// <param name="delay">Constant nonnegative delay.</param>
    /// <param name="history">State for times before <paramref name="t0"/>.</param>
    /// <param name="derivativeHistory">Derivative for times before <paramref name="t0"/>.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="steps">Number of fixed steps. The value must be positive.</param>
    /// <param name="context">Execution policy for independent state components. Null uses the ambient context. Time stepping stays sequential.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> NeutralDelay<T>(
        Func<T, T[], T[], T[], T[]> field,
        T delay,
        Func<T, T[]> history,
        Func<T, T[]> derivativeHistory,
        T t0,
        T[] y0,
        T tEnd,
        int steps = 200,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (steps <= 0)
            throw new ArgumentOutOfRangeException(nameof(steps));
        if (delay < T.Zero)
            throw new ArgumentOutOfRangeException(nameof(delay));
        T h = (tEnd - t0) / T.CreateTruncating(steps);
        var times = new List<T> { t0 };
        var states = new List<T[]> { (T[])y0.Clone() };
        var derivatives = new List<T[]> { field(t0, y0, history(t0 - delay), derivativeHistory(t0 - delay)) };
        T time = t0;
        T[] state = (T[])y0.Clone();
        for (int step = 0; step < steps; step++)
        {
            T[] Delayed(T at) => SampleHistory(times, states, history, at - delay, t0, context);
            T[] DelayedDerivative(T at) => SampleHistory(times, derivatives, derivativeHistory, at - delay, t0, context);
            T[] k1 = field(time, state, Delayed(time), DelayedDerivative(time));
            T[] mid1 = AddScaled(state, k1, h / T.CreateTruncating(2), context);
            T[] k2 = field(time + h / T.CreateTruncating(2), mid1, Delayed(time + h / T.CreateTruncating(2)), DelayedDerivative(time + h / T.CreateTruncating(2)));
            T[] mid2 = AddScaled(state, k2, h / T.CreateTruncating(2), context);
            T[] k3 = field(time + h / T.CreateTruncating(2), mid2, Delayed(time + h / T.CreateTruncating(2)), DelayedDerivative(time + h / T.CreateTruncating(2)));
            T[] end = AddScaled(state, k3, h, context);
            T[] k4 = field(time + h, end, Delayed(time + h), DelayedDerivative(time + h));
            var next = new T[state.Length];
            ComputingContextExecution.ForEach(context, 0, state.Length, i =>
                next[i] = state[i] + h * (k1[i] + T.CreateTruncating(2) * k2[i] + T.CreateTruncating(2) * k3[i] + k4[i]) / T.CreateTruncating(6), workPerItem: 1);
            time += h;
            state = next;
            times.Add(time);
            states.Add((T[])state.Clone());
            derivatives.Add(field(time, state, Delayed(time), DelayedDerivative(time)));
        }

        return new OdeSolution<T> { Time = times.ToArray(), States = states.ToArray() };
    }

    /// <summary>
    /// Integrates a delay equation whose delay times depend on the current time and state.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y, delayed).</param>
    /// <param name="delays">Delay times at (t, y).</param>
    /// <param name="history">State for times before <paramref name="t0"/>.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses the default of the state-delay integrator.</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> StateDependentDelay<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[], T[]> delays, Func<T, T[]> history, T t0, T[] y0, T tEnd,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
        => DelayState(field, delays, history, t0, y0, tEnd, tolerance, absoluteTolerance, outputTimes, maxStep);

    /// <summary>
    /// Solves a boundary-value problem with unknown parameters.
    /// The parameters are constant states and are solved together with the differential state by collocation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="mesh">Strictly increasing initial nodes, including both endpoints.</param>
    /// <param name="guess">Initial state guess, packed as one block of <paramref name="equations"/> values per node.</param>
    /// <param name="equations">Number of first-order equations, excluding the parameters.</param>
    /// <param name="parameterGuess">Initial parameter values.</param>
    /// <param name="field">Right-hand side f(x, y, parameters).</param>
    /// <param name="boundary">Boundary residual from the left state, the right state, and the parameters. The residual length must equal <paramref name="equations"/> plus the parameter count.</param>
    /// <param name="relativeTolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses 1e-6.</param>
    /// <param name="maxPoints">Largest mesh size after refinement. Zero uses the default collocation limit.</param>
    /// <param name="context">Execution policy for independent mesh nodes. Null uses the ambient context. Collocation stays sequential.</param>
    /// <returns>Collocation solution of the differential state, and the estimated parameters.</returns>
    public static (CollocationSolution<T> Solution, T[] Parameters) LobattoParameters<T>(
        T[] mesh,
        T[] guess,
        int equations,
        T[] parameterGuess,
        Func<T, T[], T[], T[]> field,
        Func<T[], T[], T[], T[]> boundary,
        T? relativeTolerance = null,
        T? absoluteTolerance = null,
        int maxPoints = 0,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int parameters = parameterGuess.Length;
        int width = equations + parameters;
        var augmented = new T[mesh.Length * width];
        ComputingContextExecution.ForEach(context, 0, mesh.Length, node =>
        {
            for (int i = 0; i < equations; i++)
                augmented[node * width + i] = guess[node * equations + i];
            for (int i = 0; i < parameters; i++)
                augmented[node * width + equations + i] = parameterGuess[i];
        }, workPerItem: width);

        var solved = LobattoCollocation(
            mesh,
            augmented,
            width,
            (x, state) =>
            {
                var values = new T[equations];
                var parametersNow = state[equations..];
                var derivative = field(x, state[..equations], parametersNow);
                var packed = new T[width];
                for (int i = 0; i < equations; i++)
                    packed[i] = derivative[i];
                _ = values;
                return packed;
            },
            (left, right) => boundary(left[..equations], right[..equations], left[equations..]),
            relativeTolerance,
            absoluteTolerance,
            maxPoints);
        var extracted = new T[parameters];
        for (int i = 0; i < parameters; i++)
            extracted[i] = solved.States[equations + i];
        var states = new T[solved.Mesh.Length * equations];
        var slopes = new T[states.Length];
        ComputingContextExecution.ForEach(context, 0, solved.Mesh.Length, node =>
        {
            for (int i = 0; i < equations; i++)
            {
                states[node * equations + i] = solved.States[node * width + i];
                slopes[node * equations + i] = solved.Derivative[node * width + i];
            }
        }, workPerItem: equations);

        return (new CollocationSolution<T> { Mesh = solved.Mesh, States = states, Derivative = slopes, Equations = equations }, extracted);
    }

    /// <summary>
    /// Integrates an ODE and locates events during the integration.
    /// A terminating event stops the integration. Direction 1 keeps rising crossings, -1 keeps falling crossings, and 0 keeps both.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y).</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="events">Event values at a time and state.</param>
    /// <param name="terminate">Whether a zero of each event stops the integration. Null continues through every event.</param>
    /// <param name="direction">Crossing direction of each event. Null keeps every crossing.</param>
    /// <param name="steps">Number of integration steps used to bracket events. The value must be positive.</param>
    /// <param name="context">Execution policy for independent event checks. Null uses the ambient context. Time stepping and event refinement stay sequential.</param>
    /// <returns>Samples and the events located during integration.</returns>
    public static OdeEventSolution<T> LocateEventsDuring<T>(
        Func<T, T[], T[]> field,
        T t0,
        T[] y0,
        T tEnd,
        Func<T, T[], T[]> events,
        bool[]? terminate = null,
        int[]? direction = null,
        int steps = 400,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (steps <= 0)
            throw new ArgumentOutOfRangeException(nameof(steps));
        T h = (tEnd - t0) / T.CreateTruncating(steps);
        var times = new List<T> { t0 };
        var states = new List<T[]> { (T[])y0.Clone() };
        var eventTimes = new List<T>();
        var eventStates = new List<T[]>();
        var eventIndex = new List<int>();
        T time = t0;
        T[] state = (T[])y0.Clone();
        T[] previousEvents = events(time, state);
        bool stopped = false;
        for (int step = 0; step < steps && !stopped; step++)
        {
            T[] next = Rk4(field, time, state, h, context);
            T nextTime = time + h;
            T[] currentEvents = events(nextTime, next);
            int count = Math.Min(previousEvents.Length, currentEvents.Length);
            var crossedFlags = new bool[count];
            ComputingContextExecution.ForEach(context, 0, count, e =>
            {
                crossedFlags[e] = previousEvents[e] == T.Zero || previousEvents[e] * currentEvents[e] < T.Zero;
            }, workPerItem: 1);
            for (int e = 0; e < count; e++)
            {
                if (!crossedFlags[e])
                    continue;
                bool rising = currentEvents[e] >= previousEvents[e];
                int wanted = direction is null || e >= direction.Length ? 0 : direction[e];
                if (wanted > 0 && !rising || wanted < 0 && rising)
                    continue;
                T left = time, right = nextTime;
                T[] leftState = state, rightState = next;
                for (int refine = 0; refine < 24; refine++)
                {
                    T mid = (left + right) / T.CreateTruncating(2);
                    T[] midState = Rk4(field, left, leftState, mid - left, context);
                    T value = events(mid, midState)[e];
                    if (value == T.Zero || events(left, leftState)[e] * value <= T.Zero)
                    {
                        right = mid;
                        rightState = midState;
                    }
                    else
                    {
                        left = mid;
                        leftState = midState;
                    }
                }

                T eventTime = (left + right) / T.CreateTruncating(2);
                T[] eventState = Rk4(field, left, leftState, eventTime - left, context);
                eventTimes.Add(eventTime);
                eventStates.Add(eventState);
                eventIndex.Add(e + 1);
                if (terminate != null && e < terminate.Length && terminate[e])
                {
                    time = eventTime;
                    state = eventState;
                    times.Add(time);
                    states.Add((T[])state.Clone());
                    stopped = true;
                    break;
                }
            }

            if (stopped)
                break;
            time = nextTime;
            state = next;
            times.Add(time);
            states.Add((T[])state.Clone());
            previousEvents = currentEvents;
        }

        return new OdeEventSolution<T>
        {
            Time = times.ToArray(),
            States = states.ToArray(),
            EventTimes = eventTimes.ToArray(),
            EventStates = eventStates.ToArray(),
            EventIndex = eventIndex.ToArray(),
        };
    }

    /// <summary>Integrates with Bogacki-Shampine and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> BogackiShampineDense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(BogackiShampine(field, t0, y0, tEnd, tolerance, maxSteps, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with Dormand-Prince 8(5,3) and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> DormandPrince853Dense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(DormandPrince853(field, t0, y0, tEnd, tolerance, maxSteps, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with the Adams method and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> AdamsDense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(Adams(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with Rosenbrock 2(3) and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> Rosenbrock23Dense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(Rosenbrock23(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with the trapezoidal rule and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> TrapezoidalDense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(Trapezoidal(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with TR-BDF2 and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> TrBdf2Dense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(TrBdf2(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with implicit BDF and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> ImplicitBdfDense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(ImplicitBdf(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>Integrates with the implicit 1.5 method and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> Implicit15Dense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var initialSlope = new T[y0.Length];
        field(t0, y0, initialSlope);
        return ToDense(Implicit15(
            (time, state, slope, residual) =>
            {
                var derivative = new T[state.Length];
                field(time, state, derivative);
                ComputingContextExecution.ForEach(context, 0, state.Length, i => residual[i] = slope[i] - derivative[i], workPerItem: 1);
            },
            t0, y0, initialSlope, tEnd, tolerance, absoluteTolerance, outputTimes, maxStep, steps: maxSteps), field, context);
    }

    /// <summary>Integrates with the numerical differentiation formula and stores derivatives for evaluation inside a step.</summary>
    public static OdeDenseSolution<T> NdfDense<T>(OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ToDense(Ndf(field, t0, y0, tEnd, maxSteps, tolerance, absoluteTolerance, outputTimes, maxStep), field, context);

    /// <summary>
    /// Evaluates a dense solution inside a step by cubic Hermite interpolation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the sample times and the state.</typeparam>
    /// <param name="solution">Dense solution.</param>
    /// <param name="time">Query time.</param>
    /// <param name="context">Execution policy for independent state components. Null uses the ambient context.</param>
    /// <returns>Interpolated state.</returns>
    public static T[] EvaluateIntraStep<T>(OdeDenseSolution<T> solution, T time, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (solution.Time.Length == 0)
            throw new ArgumentException("Dense solution has no samples.");
        if (time <= solution.Time[0] && solution.Time[^1] >= solution.Time[0] || time >= solution.Time[0] && solution.Time[^1] <= solution.Time[0])
        {
            if (solution.Time[^1] >= solution.Time[0] ? time <= solution.Time[0] : time >= solution.Time[0])
                return CopyState(solution.States[0], context);
        }

        if (solution.Time[^1] >= solution.Time[0] ? time >= solution.Time[^1] : time <= solution.Time[^1])
            return CopyState(solution.States[^1], context);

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
        int captured = index;
        ComputingContextExecution.ForEach(context, 0, state.Length, i =>
        {
            state[i] = h00 * solution.States[captured][i]
                + h10 * h * solution.Derivatives[captured][i]
                + h01 * solution.States[captured + 1][i]
                + h11 * h * solution.Derivatives[captured + 1][i];
        }, workPerItem: 1);
        return state;
    }

    static T[] CopyState<T>(T[] source, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var copy = new T[source.Length];
        ComputingContextExecution.ForEach(context, 0, source.Length, i => copy[i] = source[i], workPerItem: 1);
        return copy;
    }

    static OdeDenseSolution<T> ToDense<T>(OdeSolution<T> solution, OdeSystemFunction<T> field, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var derivatives = new T[solution.States.Length][];
        ComputingContextExecution.ForEach(context, 0, solution.States.Length, i =>
            derivatives[i] = EvaluateField(field, solution.Time[i], solution.States[i]), workPerItem: solution.States.Length == 0 ? 1 : solution.States[0].Length);
        return new OdeDenseSolution<T> { Time = solution.Time, States = solution.States, Derivatives = derivatives };
    }

    static T[] AddScaled<T>(T[] state, T[] slope, T scale, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var next = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, i => next[i] = state[i] + scale * slope[i], workPerItem: 1);
        return next;
    }

    static T[] Rk4<T>(Func<T, T[], T[]> field, T time, T[] state, T h, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        T[] k1 = field(time, state);
        T[] k2 = field(time + h / T.CreateTruncating(2), AddScaled(state, k1, h / T.CreateTruncating(2), context));
        T[] k3 = field(time + h / T.CreateTruncating(2), AddScaled(state, k2, h / T.CreateTruncating(2), context));
        T[] k4 = field(time + h, AddScaled(state, k3, h, context));
        var next = new T[state.Length];
        ComputingContextExecution.ForEach(context, 0, state.Length, i =>
            next[i] = state[i] + h * (k1[i] + T.CreateTruncating(2) * k2[i] + T.CreateTruncating(2) * k3[i] + k4[i]) / T.CreateTruncating(6), workPerItem: 1);
        return next;
    }

    static T[] SampleHistory<T>(List<T> times, List<T[]> values, Func<T, T[]> history, T at, T t0, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (at <= t0 || times.Count == 0)
            return history(at);
        if (at >= times[^1])
            return (T[])values[^1].Clone();
        int index = 0;
        while (index < times.Count - 2 && times[index + 1] < at)
            index++;
        T span = times[index + 1] - times[index];
        T weight = span == T.Zero ? T.Zero : (at - times[index]) / span;
        var sample = new T[values[index].Length];
        int captured = index;
        ComputingContextExecution.ForEach(context, 0, sample.Length, i =>
            sample[i] = values[captured][i] + weight * (values[captured + 1][i] - values[captured][i]), workPerItem: 1);
        return sample;
    }
}

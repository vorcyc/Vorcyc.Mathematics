using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Explicit, implicit, delay, and boundary-value solvers for ordinary differential equations.
/// Time stepping is sequential. Returned states use the layout [step][component].
/// </summary>
public static partial class AdvancedOdeSolvers
{
    /// <summary>
    /// Integrates y' = f(t, y) with the Bogacki-Shampine 3(2) pair and a first-same-as-last stage.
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
    public static OdeSolution<T> BogackiShampine<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000,
        T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateBogacki(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), Math.Max(maxSteps, 1000));
    }

    /// <summary>
    /// Integrates y' = f(t, y) with the Dormand-Prince 8(5,3) pair.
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
    public static OdeSolution<T> DormandPrince853<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T? tolerance = null, int maxSteps = 10000,
        T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateDop853(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), Math.Max(maxSteps, 1000));
    }

    /// <summary>
    /// Integrates y' = f(t, y) with variable-step Adams-Bashforth-Moulton predictor-corrector formulas of orders 1 through 12.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 accepted or rejected steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="maxOrder">Highest Adams order. Values are limited to the range 1 through 12.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Adams<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 100,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, int maxOrder = 12)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateAdams(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), Math.Max(steps, 1000) * 20, maxOrder);
    }

    /// <summary>
    /// Integrates a stiff system with the modified Rosenbrock method of order 2(3).
    /// A mass matrix, when supplied, is applied as M(t, y) y' = f(t, y).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="mass">Mass matrix M(t, y), stored row-major with one row after another. Null uses the identity.</param>
    /// <param name="jacobian">Jacobian of f with respect to y, stored row-major. Null uses finite differences.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Rosenbrock23<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 80,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        Func<T, T[], T[]>? mass = null, Func<T, T[], T[]>? jacobian = null, T? initialStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateRosenbrock(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), mass, jacobian, initialStep ?? T.Zero, Math.Max(steps, 1000) * 20);
    }

    /// <summary>
    /// Integrates a moderately stiff system with the implicit trapezoidal rule and a local error estimate from two half steps.
    /// A mass matrix, when supplied, is applied as M(t, y) y' = f(t, y).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="mass">Mass matrix M(t, y), stored row-major. Null uses the identity.</param>
    /// <param name="jacobian">Jacobian of f with respect to y, stored row-major. Null uses finite differences.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Trapezoidal<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 80,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        Func<T, T[], T[]>? mass = null, Func<T, T[], T[]>? jacobian = null, T? initialStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateTrapezoidal(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), mass, jacobian, initialStep ?? T.Zero, Math.Max(steps, 1000) * 20);
    }

    /// <summary>
    /// Integrates a stiff system with the TR-BDF2 method: a trapezoidal stage followed by a second-order backward difference stage.
    /// A mass matrix, when supplied, is applied as M(t, y) y' = f(t, y).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="mass">Mass matrix M(t, y), stored row-major. Null uses the identity.</param>
    /// <param name="jacobian">Jacobian of f with respect to y, stored row-major. Null uses finite differences.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> TrBdf2<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 80,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        Func<T, T[], T[]>? mass = null, Func<T, T[], T[]>? jacobian = null, T? initialStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateTrBdf2(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), mass, jacobian, initialStep ?? T.Zero, Math.Max(steps, 1000) * 20);
    }

    /// <summary>
    /// Integrates a stiff system with the variable-order numerical differentiation formula of orders 1 through 5.
    /// A mass matrix, when supplied, is applied as M(t, y) y' = f(t, y).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="mass">Mass matrix M(t, y), stored row-major. Null uses the identity.</param>
    /// <param name="jacobian">Jacobian of f with respect to y, stored row-major. Null uses finite differences.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <param name="maxOrder">Highest formula order. Values are limited to the range 1 through 5.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Ndf<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 80,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        Func<T, T[], T[]>? mass = null, Func<T, T[], T[]>? jacobian = null, T? initialStep = null, int maxOrder = 5)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        OdeEventSolution<T> solved = IntegrateNdf(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), false, initialStep ?? T.Zero, maxOrder, mass, jacobian, null, Math.Max(steps, 1000) * 20);
        return new OdeSolution<T> { Time = solved.Time, States = solved.States };
    }

    /// <summary>
    /// Integrates a stiff system with the variable-order numerical differentiation formula and locates roots of an event function.
    /// A terminal event stops the integration at the located root.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="events">Event function. Each component is monitored for a zero crossing.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="mass">Mass matrix M(t, y), stored row-major. Null uses the identity.</param>
    /// <param name="jacobian">Jacobian of f with respect to y, stored row-major. Null uses finite differences.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <param name="maxOrder">Highest formula order. Values are limited to the range 1 through 5.</param>
    /// <returns>Sampled solution together with the located event times, states, and event indices.</returns>
    public static OdeEventSolution<T> NdfEvents<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd,
        Func<T, T[], OdeEventValue<T>> events,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        Func<T, T[], T[]>? mass = null, Func<T, T[], T[]>? jacobian = null, T? initialStep = null, int maxOrder = 5)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateNdf(field, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), false, initialStep ?? T.Zero, maxOrder, mass, jacobian, events, 100_000);
    }

    /// <summary>
    /// Integrates y' = f(t, y) with the variable-order fully implicit backward differentiation formula.
    /// The initial derivative is taken from the right-hand side at (t0, y0).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y). The derivative is written to the output span.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the initial slope and the tolerances.</param>
    /// <param name="maxOrder">Highest formula order. Values are limited to the range 1 through 5.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> ImplicitBdf<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, int steps = 80,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null, T? initialStep = null, int maxOrder = 5)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] yp0 = Evaluate(field, t0, y0);
        return Implicit15(
            (t, y, yp, residual) =>
            {
                T[] slope = Evaluate(field, t, y);
                for (int i = 0; i < residual.Length; i++)
                    residual[i] = yp[i] - slope[i];
            },
            t0, y0, yp0, tEnd, tolerance, absoluteTolerance, outputTimes, maxStep, initialStep, maxOrder, null, steps);
    }

    /// <summary>
    /// Integrates the fully implicit equation F(t, y, y') = 0 with a variable-order backward differentiation formula.
    /// The initial state and derivative should already satisfy the residual.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="residual">Residual F(t, y, y'). The fourth argument receives one residual value per component.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state. The length is the system dimension.</param>
    /// <param name="yp0">Initial derivative, with the same length as <paramref name="y0"/>.</param>
    /// <param name="tEnd">Final time. Integration may run forward or backward.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <param name="initialStep">Initial step size. Null or zero selects a step from the tolerances.</param>
    /// <param name="maxOrder">Highest formula order. Values are limited to the range 1 through 5.</param>
    /// <param name="jacobian">Jacobian of the residual, stored row-major. Null uses finite differences.</param>
    /// <param name="steps">Requested work budget. The integrator allows max(steps, 1000) times 20 steps.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Implicit15<T>(
        Action<T, T[], T[], T[]> residual, T t0, T[] y0, T[] yp0, T tEnd,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null,
        T? initialStep = null, int maxOrder = 5, Func<T, T[], T[], T[]>? jacobian = null, int steps = 80)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateImplicit15(residual, t0, y0, yp0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep), initialStep ?? T.Zero, maxOrder, jacobian, Math.Max(steps, 1000) * 20);
    }

    /// <summary>
    /// Integrates the semi-explicit index-1 equation y' = f(t, y, z), 0 = g(t, y, z).
    /// The concatenated state is passed to <see cref="Implicit15{T}"/>. The initial values should already satisfy the algebraic equation.
    /// </summary>
    public static OdeSolution<T> Index1<T>(
        Func<T, T[], T[], T[]> differential, Func<T, T[], T[], T[]> algebraic,
        T t0, T[] differentialState, T[] algebraicState, T tEnd,
        T? tolerance = null, T[]? outputTimes = null, int steps = 80)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(differential);
        ArgumentNullException.ThrowIfNull(algebraic);
        ArgumentNullException.ThrowIfNull(differentialState);
        ArgumentNullException.ThrowIfNull(algebraicState);
        if (differentialState.Length < 1 || algebraicState.Length < 1)
            throw new ArgumentException("The differential and algebraic states must both be nonempty.");
        int differentialCount = differentialState.Length;
        int algebraicCount = algebraicState.Length;
        var state = new T[differentialCount + algebraicCount];
        var derivative = new T[state.Length];
        Array.Copy(differentialState, state, differentialCount);
        Array.Copy(algebraicState, 0, state, differentialCount, algebraicCount);
        T[] slope = differential(t0, differentialState, algebraicState);
        T[] constraint = algebraic(t0, differentialState, algebraicState);
        if (slope.Length != differentialCount || constraint.Length != algebraicCount)
            throw new ArgumentException("The differential and algebraic maps must preserve their state lengths.");
        Array.Copy(slope, derivative, differentialCount);
        return Implicit15(
            (time, current, currentDerivative, residual) =>
            {
                var y = new T[differentialCount];
                var z = new T[algebraicCount];
                Array.Copy(current, y, differentialCount);
                Array.Copy(current, differentialCount, z, 0, algebraicCount);
                T[] nextSlope = differential(time, y, z);
                T[] nextConstraint = algebraic(time, y, z);
                for (int index = 0; index < differentialCount; index++)
                    residual[index] = currentDerivative[index] - nextSlope[index];
                for (int index = 0; index < algebraicCount; index++)
                    residual[differentialCount + index] = nextConstraint[index];
            },
            t0, state, derivative, tEnd, tolerance, outputTimes: outputTimes, steps: steps);
    }

    /// <summary>
    /// Finds a derivative that satisfies F(t0, y0, y') = 0 while holding every component of y fixed.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="residual">Residual F(t, y, y'). The fourth argument receives one residual value per component.</param>
    /// <param name="t0">Time at which the residual is evaluated.</param>
    /// <param name="y0">State held fixed during the solve.</param>
    /// <param name="ypGuess">Initial guess of the derivative, with the same length as <paramref name="y0"/>.</param>
    /// <param name="iterations">Accepted for compatibility. The solve uses damped Gauss-Newton iteration.</param>
    /// <returns>Derivative that makes the residual small.</returns>
    public static T[] ConsistentInitial<T>(Action<T, T[], T[], T[]> residual, T t0, T[] y0, T[] ypGuess, int iterations = 12)
        where T : struct, IFloatingPointIeee754<T>
    {
        _ = iterations;
        var fixedY = new bool[y0.Length];
        Array.Fill(fixedY, true);
        var fixedYp = new bool[y0.Length];
        return SolveConsistent(residual, t0, y0, fixedY, ypGuess, fixedYp, Num<T>(1e-6), Num<T>(1e-9)).Yp;
    }

    /// <summary>
    /// Finds a state and derivative that satisfy F(t0, y, y') = 0.
    /// Components marked fixed keep their supplied values; the remaining components may change.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="residual">Residual F(t, y, y'). The fourth argument receives one residual value per component.</param>
    /// <param name="t0">Time at which the residual is evaluated.</param>
    /// <param name="y0">Initial state. Fixed components keep these values.</param>
    /// <param name="fixedY">True for each state component that must stay equal to <paramref name="y0"/>.</param>
    /// <param name="yp0">Initial derivative guess. Fixed components keep these values.</param>
    /// <param name="fixedYp">True for each derivative component that must stay equal to <paramref name="yp0"/>.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <returns>Consistent state and derivative.</returns>
    public static (T[] Y, T[] Yp) ConsistentInitial<T>(
        Action<T, T[], T[], T[]> residual, T t0, T[] y0, bool[] fixedY, T[] yp0, bool[] fixedYp,
        T? tolerance = null, T? absoluteTolerance = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return SolveConsistent(residual, t0, y0, fixedY, yp0, fixedYp, rel, AbsoluteTolerance(absoluteTolerance, rel));
    }

    /// <summary>
    /// Integrates y'(t) = f(t, y(t), y(t - delay)) for one constant nonnegative delay.
    /// History values before t0 come from <paramref name="history"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y, delayed). The delayed argument is the state at t minus <paramref name="delay"/>.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state at <paramref name="t0"/>.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="delay">Constant delay. The value must be nonnegative.</param>
    /// <param name="history">State for times before <paramref name="t0"/>.</param>
    /// <param name="steps">Accepted for compatibility. The integrator uses adaptive steps.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> Delay<T>(
        Func<T, T[], T[], T[]> field, T t0, T[] y0, T tEnd, T delay, Func<T, T[]> history, int steps = 100,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        _ = steps;
        T rel = RelativeTolerance(tolerance);
        return IntegrateDelay(
            (t, y, delayed) => field(t, y, delayed[0]),
            [delay], history, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep));
    }

    /// <summary>
    /// Integrates a delay equation with several constant nonnegative lags.
    /// The delayed states are interpolated with a cubic Hermite polynomial, and steps are shortened at multiples of the lags.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y, delayed). The third argument holds one delayed state per lag.</param>
    /// <param name="lags">Constant delays. Each value must be nonnegative.</param>
    /// <param name="history">State for times before <paramref name="t0"/>.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state at <paramref name="t0"/>.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> DelayLags<T>(
        Func<T, T[], T[][], T[]> field, T[] lags, Func<T, T[]> history, T t0, T[] y0, T tEnd,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateDelay(field, lags, history, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep));
    }

    /// <summary>
    /// Integrates a delay equation whose delay times depend on the current time and state.
    /// Each delay time must not exceed the current time.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="field">Right-hand side f(t, y, delayed). The third argument holds one delayed state per delay time.</param>
    /// <param name="delays">Delay times at (t, y). Each returned time is the abscissa of the corresponding delayed state.</param>
    /// <param name="history">State for times before <paramref name="t0"/>.</param>
    /// <param name="t0">Initial time.</param>
    /// <param name="y0">Initial state at <paramref name="t0"/>.</param>
    /// <param name="tEnd">Final time.</param>
    /// <param name="tolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses max(1e-9, relative tolerance times 1e-3).</param>
    /// <param name="outputTimes">Times at which the solution is sampled. Null records the accepted steps.</param>
    /// <param name="maxStep">Largest absolute step. Null leaves the step unbounded except by the interval.</param>
    /// <returns>Sample times and the state at each sample.</returns>
    public static OdeSolution<T> DelayState<T>(
        Func<T, T[], T[][], T[]> field, Func<T, T[], T[]> delays, Func<T, T[]> history, T t0, T[] y0, T tEnd,
        T? tolerance = null, T? absoluteTolerance = null, T[]? outputTimes = null, T? maxStep = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T rel = RelativeTolerance(tolerance);
        return IntegrateDelayState(field, delays, history, t0, y0, tEnd, rel, AbsoluteTolerance(absoluteTolerance, rel), outputTimes, StepLimit(maxStep));
    }

    /// <summary>
    /// Solves the scalar boundary-value problem y'' = f(x, y) with y(a) = ya and y(b) = yb.
    /// The equation is written as a first-order system and solved by fourth-order Lobatto collocation with mesh refinement.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the solution.</typeparam>
    /// <param name="rightHandSide">Right-hand side f(x, y) of y'' = f(x, y).</param>
    /// <param name="a">Left endpoint.</param>
    /// <param name="b">Right endpoint.</param>
    /// <param name="ya">Boundary value y(a).</param>
    /// <param name="yb">Boundary value y(b).</param>
    /// <param name="nodes">Initial mesh size. Values below 3 are raised to 3.</param>
    /// <returns>Mesh abscissae and the solution y at those abscissae.</returns>
    public static (T[] X, T[] Y) LobattoBvp<T>(Func<T, T, T> rightHandSide, T a, T b, T ya, T yb, int nodes = 9)
        where T : struct, IFloatingPointIeee754<T>
    {
        nodes = Math.Max(nodes, 3);
        var mesh = new T[nodes];
        var guess = new T[2 * nodes];
        for (int i = 0; i < nodes; i++)
        {
            T s = Num<T>(i) / Num<T>(nodes - 1);
            mesh[i] = a + (b - a) * s;
            guess[2 * i] = ya + (yb - ya) * s;
            guess[2 * i + 1] = (yb - ya) / (b - a);
        }

        CollocationSolution<T> solved = SolveLobatto4(
            mesh, guess, 2,
            (x, state) => [state[1], rightHandSide(x, state[0])],
            (left, right) => [left[0] - ya, right[0] - yb],
            Num<T>(1e-6), Num<T>(1e-8), Math.Max(nodes * 8, 64));
        var xOut = solved.Mesh;
        var yOut = new T[xOut.Length];
        for (int i = 0; i < xOut.Length; i++)
            yOut[i] = solved.States[2 * i];
        return (xOut, yOut);
    }

    /// <summary>
    /// Solves a first-order boundary-value system by fourth-order Lobatto IIIa collocation.
    /// The mesh is refined where the collocation residual is large.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="mesh">Strictly increasing initial nodes, including both endpoints.</param>
    /// <param name="guess">Initial state guess, packed as one block of <paramref name="equations"/> values per node.</param>
    /// <param name="equations">Number of first-order equations.</param>
    /// <param name="field">Right-hand side f(x, y). The returned array has length <paramref name="equations"/>.</param>
    /// <param name="boundary">Boundary residual from the state at the left endpoint and the state at the right endpoint.</param>
    /// <param name="relativeTolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses 1e-6.</param>
    /// <param name="maxPoints">Largest mesh size after refinement. Zero uses max(8 times the initial length, 64).</param>
    /// <returns>Refined mesh, states, and derivatives.</returns>
    public static CollocationSolution<T> LobattoCollocation<T>(
        T[] mesh, T[] guess, int equations, Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary,
        T? relativeTolerance = null, T? absoluteTolerance = null, int maxPoints = 0)
        where T : struct, IFloatingPointIeee754<T>
        => SolveLobatto4(mesh, guess, equations, field, boundary, RelativeTolerance(relativeTolerance), absoluteTolerance ?? Num<T>(1e-6), maxPoints > 0 ? maxPoints : Math.Max(mesh.Length * 8, 64));

    /// <summary>
    /// Solves a first-order boundary-value system by fifth-order four-point Lobatto collocation.
    /// The mesh is refined where the midpoint residual is large.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="mesh">Strictly increasing initial nodes, including both endpoints.</param>
    /// <param name="guess">Initial state guess, packed as one block of <paramref name="equations"/> values per node.</param>
    /// <param name="equations">Number of first-order equations.</param>
    /// <param name="field">Right-hand side f(x, y). The returned array has length <paramref name="equations"/>.</param>
    /// <param name="boundary">Boundary residual from the state at the left endpoint and the state at the right endpoint.</param>
    /// <param name="relativeTolerance">Relative tolerance. Null uses 1e-6.</param>
    /// <param name="absoluteTolerance">Absolute tolerance. Null uses 1e-6.</param>
    /// <param name="maxPoints">Largest mesh size after refinement. Zero uses max(8 times the initial length, 64).</param>
    /// <returns>Refined mesh, states, derivatives, and interior Lobatto slopes.</returns>
    public static CollocationSolution<T> Lobatto5<T>(
        T[] mesh, T[] guess, int equations, Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary,
        T? relativeTolerance = null, T? absoluteTolerance = null, int maxPoints = 0)
        where T : struct, IFloatingPointIeee754<T>
        => SolveLobatto5(mesh, guess, equations, field, boundary, RelativeTolerance(relativeTolerance), absoluteTolerance ?? Num<T>(1e-6), maxPoints > 0 ? maxPoints : Math.Max(mesh.Length * 8, 64));

    /// <summary>
    /// Evaluates a collocation solution at one abscissa.
    /// A fourth-order solution uses cubic Hermite interpolation. A fifth-order solution uses the collocation polynomial.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the independent variable and the state.</typeparam>
    /// <param name="solution">Solution returned by <see cref="LobattoCollocation"/> or <see cref="Lobatto5"/>.</param>
    /// <param name="x">Abscissa at which the state is evaluated. Values outside the mesh use the nearest interval.</param>
    /// <returns>State at <paramref name="x"/>, with one value per equation.</returns>
    public static T[] EvaluateCollocation<T>(CollocationSolution<T> solution, T x)
        where T : struct, IFloatingPointIeee754<T>
        => solution.InternalSlope is null
            ? InterpolateHermite(solution.Mesh, solution.States, solution.Derivative, solution.Equations, x)
            : InterpolateLobatto5(solution.Mesh, solution.States, solution.Derivative, solution.InternalSlope, solution.Equations, x);

    /// <summary>
    /// Integrates dX = a(t, X) dt + b(t, X) dW by the Euler–Maruyama method.
    /// The Wiener increment is a standard normal sample scaled by the square root of the step.
    /// </summary>
    public static OdeSolution<T> EulerMaruyama<T>(
        Func<T, T[], T[]> drift, Func<T, T[], T[]> diffusion, T t0, T[] y0, T tEnd, int steps, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
        => IntegrateStochastic(drift, diffusion, t0, y0, tEnd, steps, seed, milstein: false);

    /// <summary>
    /// Integrates a diagonal-noise equation by the Milstein method.
    /// The extra term is 0.5 b (db/dx) ((dW)^2 - dt), with the derivative taken componentwise.
    /// </summary>
    public static OdeSolution<T> Milstein<T>(
        Func<T, T[], T[]> drift, Func<T, T[], T[]> diffusion, T t0, T[] y0, T tEnd, int steps, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
        => IntegrateStochastic(drift, diffusion, t0, y0, tEnd, steps, seed, milstein: true);

    static OdeSolution<T> IntegrateStochastic<T>(
        Func<T, T[], T[]> drift, Func<T, T[], T[]> diffusion, T t0, T[] y0, T tEnd, int steps, int seed, bool milstein)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(drift);
        ArgumentNullException.ThrowIfNull(diffusion);
        if (steps < 1)
            throw new ArgumentOutOfRangeException(nameof(steps));
        if (y0.Length < 1)
            throw new ArgumentException("The state must be nonempty.", nameof(y0));
        T step = (tEnd - t0) / T.CreateTruncating(steps);
        T root = T.Sqrt(T.Abs(step));
        var random = new System.Random(seed);
        var time = new T[steps + 1];
        var states = new T[steps + 1][];
        var state = (T[])y0.Clone();
        time[0] = t0;
        states[0] = (T[])state.Clone();
        for (int index = 0; index < steps; index++)
        {
            T now = t0 + step * T.CreateTruncating(index);
            T[] slope = drift(now, state);
            T[] noise = diffusion(now, state);
            if (slope.Length != state.Length || noise.Length != state.Length)
                throw new ArgumentException("The drift and diffusion must preserve the state length.");
            var next = (T[])state.Clone();
            for (int component = 0; component < state.Length; component++)
            {
                T increment = root * NormalSample<T>(random);
                T correction = T.Zero;
                if (milstein)
                {
                    T probeStep = T.CreateTruncating(1e-6) * T.Max(T.One, T.Abs(state[component]));
                    var probe = (T[])state.Clone();
                    probe[component] += probeStep;
                    T bumped = diffusion(now, probe)[component];
                    T derivative = (bumped - noise[component]) / probeStep;
                    correction = T.CreateTruncating(0.5) * noise[component] * derivative * (increment * increment - step);
                }

                next[component] += slope[component] * step + noise[component] * increment + correction;
            }

            state = next;
            time[index + 1] = now + step;
            states[index + 1] = (T[])state.Clone();
        }

        return new OdeSolution<T> { Time = time, States = states };
    }

    static T NormalSample<T>(System.Random random) where T : struct, IFloatingPointIeee754<T>
    {
        double unit = Math.Max(random.NextDouble(), 1e-12);
        double angle = random.NextDouble() * 2 * Math.PI;
        return T.CreateTruncating(Math.Sqrt(-2 * Math.Log(unit)) * Math.Cos(angle));
    }
}

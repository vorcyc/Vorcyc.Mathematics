namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

using System.Numerics;
using Vorcyc.Mathematics.Calculus;

/// <summary>
/// Solves an ODE system dy/dx = f(x, y) with the classical fourth-order Runge-Kutta method.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class RungeKuttaSystem<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly OdeSystemFunction<T> _func;
    private readonly T _two;
    private readonly T _six;
    private readonly T _invSix;

    private T[]? _k1;
    private T[]? _k2;
    private T[]? _k3;
    private T[]? _k4;
    private T[]? _temp;
    private int _bufDim;

    /// <summary>
    /// Creates an RK4 solver for the system <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The right-hand side dy/dx = f(x, y).</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public RungeKuttaSystem(OdeSystemFunction<T> func)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _two = T.CreateChecked(2);
        _six = T.CreateChecked(6);
        _invSix = T.One / _six;
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and returns the final state.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y0">The initial state. It must contain at least one component.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <returns>The state at <paramref name="xEnd"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1 or <paramref name="y0"/> is empty.</exception>
    public T[] Solve(T x0, ReadOnlySpan<T> y0, T xEnd, int steps = 100, T? h = null)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));
        if (y0.IsEmpty) throw new ArgumentException("Initial state cannot be empty.", nameof(y0));

        var y = y0.ToArray();
        SolveInPlace(x0, y, xEnd, steps, h);
        return y;
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and replaces <paramref name="y"/> with the final state.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y">The state buffer. On entry it holds the initial state, and on return it holds the final state.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1 or <paramref name="y"/> is empty.</exception>
    public void SolveInPlace(T x0, Span<T> y, T xEnd, int steps = 100, T? h = null)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));
        if (y.IsEmpty) throw new ArgumentException("Initial state cannot be empty.", nameof(y));
        if (x0 == xEnd) return;

        EnsureBuffers(y.Length);
        T step = NumericalStep.ResolveStep(x0, xEnd, steps, h);
        T x = x0;
        bool forward = xEnd > x0;
        T endTol = T.CreateChecked(1e-14);

        while (forward ? x < xEnd - endTol : x > xEnd + endTol)
        {
            T remaining = xEnd - x;
            T currentStep = T.Abs(remaining) < T.Abs(step) ? remaining : step;
            StepInPlace(x, y, currentStep);
            x += currentStep;
        }
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and records the samples.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y0">The initial state. It must contain at least one component.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null. It also limits the stored sample count.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <param name="odeEvent">An optional callback. Returning <see langword="true"/> stops the integration.</param>
    /// <param name="maxPoints">The maximum number of stored samples, including the initial sample.</param>
    /// <returns>The recorded samples, with states indexed as [component][step].</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1 or <paramref name="y0"/> is empty.</exception>
    public OdeSystemTrajectory<T> SolveTrajectory(
        T x0, ReadOnlySpan<T> y0, T xEnd,
        int steps = 100,
        T? h = null,
        OdeSystemEvent<T>? odeEvent = null,
        int maxPoints = 10_000)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));
        if (y0.IsEmpty) throw new ArgumentException("Initial state cannot be empty.", nameof(y0));

        int dim = y0.Length;
        int cap = Math.Min(maxPoints, steps + 1);
        var xs = new T[cap];
        var states = new T[dim][];
        for (int i = 0; i < dim; i++)
            states[i] = new T[cap];

        var y = y0.ToArray();
        EnsureBuffers(dim);

        int count = 0;
        xs[count] = x0;
        for (int i = 0; i < dim; i++)
            states[i][count] = y[i];
        count++;

        if (x0 == xEnd)
            return TrimTrajectory(xs, states, dim, count);

        if (odeEvent != null && odeEvent(x0, y))
            return TrimTrajectory(xs, states, dim, count);

        T step = NumericalStep.ResolveStep(x0, xEnd, steps, h);
        T x = x0;
        bool forward = xEnd > x0;
        T endTol = T.CreateChecked(1e-14);

        while (forward ? x < xEnd - endTol : x > xEnd + endTol)
        {
            if (count >= cap)
                break;

            T remaining = xEnd - x;
            T currentStep = T.Abs(remaining) < T.Abs(step) ? remaining : step;
            StepInPlace(x, y, currentStep);
            x += currentStep;

            xs[count] = x;
            for (int i = 0; i < dim; i++)
                states[i][count] = y[i];
            count++;

            if (odeEvent != null && odeEvent(x, y))
                break;
        }

        return TrimTrajectory(xs, states, dim, count);
    }

    /// <summary>
    /// Advances one classical RK4 step and writes the new state to <paramref name="output"/>.
    /// </summary>
    /// <param name="x">The independent variable at the start of the step.</param>
    /// <param name="y">The state at the start of the step.</param>
    /// <param name="h">The step length.</param>
    /// <param name="output">The buffer that receives the updated state. Its length must equal the length of <paramref name="y"/>.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="y"/> and <paramref name="output"/> have different lengths.</exception>
    public void Step(T x, ReadOnlySpan<T> y, T h, Span<T> output)
    {
        if (y.Length != output.Length)
            throw new ArgumentException("State vector dimensions do not match.");

        EnsureBuffers(y.Length);
        y.CopyTo(output);
        StepInPlace(x, output, h);
    }

    private void StepInPlace(T x, Span<T> y, T step)
    {
        T half = step / _two;
        T stepOverSix = step * _invSix;
        T twoStepOverSix = _two * stepOverSix;
        T[] temp = _temp!;
        T[] k1 = _k1!;
        T[] k2 = _k2!;
        T[] k3 = _k3!;
        T[] k4 = _k4!;

        _func(x, y, k1);

        CalculusVectorOps.AssignPlusScaled(temp, y, k1, half);
        _func(x + half, temp, k2);

        CalculusVectorOps.AssignPlusScaled(temp, y, k2, half);
        _func(x + half, temp, k3);

        CalculusVectorOps.AssignPlusScaled(temp, y, k3, step);
        _func(x + step, temp, k4);

        CalculusVectorOps.Rk4Accumulate(y, k1, k2, k3, k4, stepOverSix, twoStepOverSix);
    }

    private void EnsureBuffers(int dim)
    {
        if (dim <= _bufDim && _k1 is not null)
            return;

        _bufDim = dim;
        _k1 = new T[dim];
        _k2 = new T[dim];
        _k3 = new T[dim];
        _k4 = new T[dim];
        _temp = new T[dim];
    }

    private static OdeSystemTrajectory<T> TrimTrajectory(T[] xs, T[][] states, int dim, int count)
    {
        if (count == xs.Length)
            return new OdeSystemTrajectory<T>(xs, states);

        var xTrim = new T[count];
        Array.Copy(xs, xTrim, count);
        var stateTrim = new T[dim][];
        for (int i = 0; i < dim; i++)
        {
            stateTrim[i] = new T[count];
            Array.Copy(states[i], stateTrim[i], count);
        }
        return new OdeSystemTrajectory<T>(xTrim, stateTrim);
    }
}

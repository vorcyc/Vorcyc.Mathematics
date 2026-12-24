namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

using System.Numerics;

/// <summary>
/// Solves a scalar ODE dy/dx = f(x, y) with the classical fourth-order Runge-Kutta method.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class RungeKutta<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly DifferentialFunction<T> _func;
    private readonly T _two;
    private readonly T _invSix;
    private readonly T _endTol;

    /// <summary>
    /// Creates an RK4 solver for <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The right-hand side dy/dx = f(x, y).</param>
    /// <param name="defaultH">Accepted by the signature and not used. Pass the step to <see cref="Solve"/>, <see cref="SolveTrajectory"/>, or <see cref="Step"/>.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public RungeKutta(DifferentialFunction<T> func, T defaultH)
    {
        _ = defaultH;
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _two = T.CreateChecked(2);
        _invSix = T.One / T.CreateChecked(6);
        _endTol = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and returns the final y value.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y0">The initial dependent variable.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <returns>The value of y at <paramref name="xEnd"/>. When the endpoints are equal, returns <paramref name="y0"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1.</exception>
    public T Solve(T x0, T y0, T xEnd, int steps = 100, T? h = null)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));
        if (x0 == xEnd) return y0;

        T step = NumericalStep.ResolveStep(x0, xEnd, steps, h);
        T x = x0;
        T y = y0;

        while (T.Abs(xEnd - x) > _endTol)
        {
            T remaining = xEnd - x;
            T currentStep = T.Abs(remaining) < T.Abs(step) ? remaining : step;
            y = Rk4Step(x, y, currentStep);
            x += currentStep;
        }

        return y;
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and records the samples.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y0">The initial dependent variable.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null. It also limits the stored sample count.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <param name="odeEvent">An optional callback. Returning <see langword="true"/> stops the integration.</param>
    /// <param name="maxPoints">The maximum number of stored samples, including the initial sample.</param>
    /// <returns>The recorded samples. Storage stops at the smaller of <paramref name="maxPoints"/> and <paramref name="steps"/> + 1.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1.</exception>
    public OdeTrajectory<T> SolveTrajectory(
        T x0, T y0, T xEnd,
        int steps = 100,
        T? h = null,
        OdeEvent<T>? odeEvent = null,
        int maxPoints = 10_000)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));

        int cap = Math.Min(maxPoints, steps + 1);
        var xs = new T[cap];
        var ys = new T[cap];
        int count = 0;

        xs[count] = x0;
        ys[count] = y0;
        count++;

        if (x0 == xEnd)
            return TrimTrajectory(xs, ys, count);

        if (odeEvent != null && odeEvent(x0, y0))
            return TrimTrajectory(xs, ys, count);

        T step = NumericalStep.ResolveStep(x0, xEnd, steps, h);
        T x = x0;
        T y = y0;

        while (T.Abs(xEnd - x) > _endTol)
        {
            if (count >= cap)
                break;

            T remaining = xEnd - x;
            T currentStep = T.Abs(remaining) < T.Abs(step) ? remaining : step;
            y = Rk4Step(x, y, currentStep);
            x += currentStep;

            xs[count] = x;
            ys[count] = y;
            count++;

            if (odeEvent != null && odeEvent(x, y))
                break;
        }

        return TrimTrajectory(xs, ys, count);
    }

    /// <summary>
    /// Advances one classical RK4 step.
    /// </summary>
    /// <param name="x">The independent variable at the start of the step.</param>
    /// <param name="y">The dependent variable at the start of the step.</param>
    /// <param name="step">The step length.</param>
    /// <returns>The dependent variable at <paramref name="x"/> + <paramref name="step"/>.</returns>
    public T Step(T x, T y, T step) => Rk4Step(x, y, step);

    private T Rk4Step(T x, T y, T step)
    {
        T half = step / _two;
        T stepOverSix = step * _invSix;
        T twoStepOverSix = _two * stepOverSix;

        T k1 = _func(x, y);
        T k2 = _func(x + half, y + k1 * half);
        T k3 = _func(x + half, y + k2 * half);
        T k4 = _func(x + step, y + k3 * step);
        return y + stepOverSix * (k1 + k4) + twoStepOverSix * (k2 + k3);
    }

    private static OdeTrajectory<T> TrimTrajectory(T[] xs, T[] ys, int count)
    {
        if (count == xs.Length)
            return new OdeTrajectory<T>(xs, ys);

        var xTrim = new T[count];
        var yTrim = new T[count];
        Array.Copy(xs, xTrim, count);
        Array.Copy(ys, yTrim, count);
        return new OdeTrajectory<T>(xTrim, yTrim);
    }

    /// <summary>
    /// Does nothing. This solver does not cache step results.
    /// </summary>
    public void ClearCache() { }
}

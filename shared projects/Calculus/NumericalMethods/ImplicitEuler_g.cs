using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Integrates a scalar ODE with the implicit Euler method. Each step solves the implicit equation by Newton iteration.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class ImplicitEuler<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly DifferentialFunction<T> _func;
    private readonly T _fdStep;
    private readonly T _invFdStep;
    private readonly T _endTol;
    private readonly T _minDg;

    /// <summary>
    /// Creates an implicit Euler solver for <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The right-hand side dy/dx = f(x, y).</param>
    /// <param name="fdStep">The finite-difference step used to approximate df/dy inside each Newton iteration.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public ImplicitEuler(DifferentialFunction<T> func, T fdStep)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _fdStep = fdStep;
        _invFdStep = T.One / fdStep;
        _endTol = T.CreateChecked(1e-14);
        _minDg = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Integrates from <paramref name="x0"/> to <paramref name="xEnd"/> and returns the final y value.
    /// </summary>
    /// <param name="x0">The initial independent variable.</param>
    /// <param name="y0">The initial dependent variable.</param>
    /// <param name="xEnd">The final independent variable.</param>
    /// <param name="steps">The number of steps used to choose the step size when <paramref name="h"/> is null.</param>
    /// <param name="h">The fixed step. Null derives the step from the interval and <paramref name="steps"/>.</param>
    /// <param name="newtonIterations">The number of Newton iterations performed in each implicit step.</param>
    /// <returns>The value of y at <paramref name="xEnd"/>. When the endpoints are equal, returns <paramref name="y0"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="steps"/> is less than 1.</exception>
    public T Solve(T x0, T y0, T xEnd, int steps = 100, T? h = null, int newtonIterations = 8)
    {
        if (steps < 1) throw new ArgumentException("Step count must be greater than or equal to 1.", nameof(steps));
        if (x0 == xEnd) return y0;

        T step = NumericalStep.ResolveStep(x0, xEnd, steps, h);
        T x = x0;
        T y = y0;
        bool forward = xEnd > x0;

        while (forward ? x < xEnd - _endTol : x > xEnd + _endTol)
        {
            T remaining = xEnd - x;
            T currentStep = T.Abs(remaining) < T.Abs(step) ? remaining : step;
            T xNext = x + currentStep;
            y = ImplicitStep(xNext, y, currentStep, newtonIterations);
            x = xNext;
        }

        return y;
    }

    private T ImplicitStep(T xNext, T yPrev, T h, int iterations)
    {
        T y = yPrev;
        for (int i = 0; i < iterations; i++)
        {
            T f = _func(xNext, y);
            T g = y - yPrev - h * f;
            T df = (_func(xNext, y + _fdStep) - f) * _invFdStep;
            T dg = T.One - h * df;
            if (T.Abs(dg) < _minDg)
                break;
            y -= g / dg;
        }

        return y;
    }
}

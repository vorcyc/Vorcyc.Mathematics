using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Finds a root of f(x) = 0 on a bracket by bisection.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class Bisection<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly T _half;

    /// <summary>
    /// Creates a bisection solver for <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The function whose root is sought.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Bisection(SingleVariableFunction<T> func)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _half = T.CreateChecked(0.5);
    }

    /// <summary>
    /// Searches for a root on [<paramref name="a"/>, <paramref name="b"/>]. The endpoint values must have opposite signs or be zero.
    /// </summary>
    /// <param name="a">The left endpoint.</param>
    /// <param name="b">The right endpoint.</param>
    /// <param name="maxIterations">The maximum number of bisections.</param>
    /// <param name="tolerance">The absolute tolerance on the function value or the interval width. Null uses 1e-10.</param>
    /// <returns>An approximate root. An endpoint is returned when the function is already zero there.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="maxIterations"/> is less than 1 or the endpoint values have the same strict sign.</exception>
    public T Solve(T a, T b, int maxIterations = 100, T? tolerance = null)
    {
        if (maxIterations < 1) throw new ArgumentException("Iteration count must be greater than or equal to 1.", nameof(maxIterations));
        T tol = tolerance ?? T.CreateChecked(1e-10);

        T fa = _func(a);
        T fb = _func(b);
        if (fa == T.Zero) return a;
        if (fb == T.Zero) return b;
        if (fa * fb > T.Zero)
            throw new ArgumentException("The function values at the interval endpoints must have opposite signs.", nameof(b));

        T left = a;
        T right = b;

        for (int i = 0; i < maxIterations; i++)
        {
            T mid = (left + right) * _half;
            T fmid = _func(mid);

            if (T.Abs(fmid) < tol || T.Abs(right - left) < tol)
                return mid;

            if (fa * fmid < T.Zero)
            {
                right = mid;
                fb = fmid;
            }
            else
            {
                left = mid;
                fa = fmid;
            }
        }

        return (left + right) * _half;
    }
}

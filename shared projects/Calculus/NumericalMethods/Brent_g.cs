using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Finds a root of f(x) = 0 on a bracket by Brent's method.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class Brent<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly T _half;
    private readonly T _two;
    private readonly T _three;

    /// <summary>
    /// Creates a Brent solver for <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The function whose root is sought.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Brent(SingleVariableFunction<T> func)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _half = T.CreateChecked(0.5);
        _two = T.CreateChecked(2);
        _three = T.CreateChecked(3);
    }

    /// <summary>
    /// Searches for a root on [<paramref name="a"/>, <paramref name="b"/>]. The endpoint values must have opposite signs or be zero.
    /// </summary>
    /// <param name="a">The left endpoint.</param>
    /// <param name="b">The right endpoint.</param>
    /// <param name="maxIterations">The maximum number of iterations.</param>
    /// <param name="tolerance">The convergence tolerance. Null uses 1e-10.</param>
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

        T c = a;
        T fc = fa;
        T d = b - a;
        T e = d;

        for (int iter = 0; iter < maxIterations; iter++)
        {
            if (T.Abs(fc) < T.Abs(fb))
            {
                (a, b) = (b, a);
                (fa, fb) = (fb, fa);
                (c, fc) = (b, fb);
            }

            T m = _half * (c - b);
            T tol1 = _two * tol * T.Max(T.One, T.Abs(b)) + T.Epsilon;
            if (T.Abs(m) <= tol1 || fb == T.Zero)
                return b;

            if (T.Abs(e) >= tol1 && T.Abs(fa) > T.Abs(fb))
            {
                T s = fb / fa;
                T p, q;

                if (a == c)
                {
                    p = _two * m * s;
                    q = T.One - s;
                }
                else
                {
                    q = fa / fc;
                    T r = fb / fc;
                    p = s * (_two * m * q * (q - r) - (b - a) * (r - T.One));
                    q = (q - T.One) * (r - T.One) * (s - T.One);
                }

                if (p > T.Zero) q = -q;
                else p = -p;

                T min1 = _three * m * q - T.Abs(tol1 * q);
                T min2 = T.Abs(e * q);
                if (_two * p < T.Min(min1, min2))
                {
                    e = d;
                    d = p / q;
                }
                else
                {
                    d = m;
                    e = m;
                }
            }
            else
            {
                d = m;
                e = m;
            }

            a = b;
            fa = fb;

            if (T.Abs(d) > tol1)
                b += d;
            else
                b += m > T.Zero ? tol1 : -tol1;

            fb = _func(b);
            if (fb * fc > T.Zero)
            {
                c = a;
                fc = fa;
                e = b - a;
                d = e;
            }
        }

        return b;
    }
}

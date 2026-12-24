namespace Vorcyc.Mathematics.Calculus;

using System.Numerics;

/// <summary>
/// Estimates the limit of a function by approaching the target from the left, the right, or both sides.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class Limits<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly T _defaultH;
    private readonly T _minH;
    private readonly T _half;
    private readonly T _two;
    private readonly T _aitkenEps;

    private T _s0;
    private T _s1;
    private T _s2;

    /// <summary>The side from which <see cref="Limits{T}"/> approaches the target point.</summary>
    public enum Direction
    {
        /// <summary>Approach the point from values less than the target.</summary>
        Left,

        /// <summary>Approach the point from values greater than the target.</summary>
        Right,

        /// <summary>Accept the limit only when the left and right estimates agree.</summary>
        Both
    }

    /// <summary>
    /// Creates a limit estimator for <paramref name="func"/>.
    /// </summary>
    /// <param name="func">The function whose limit is estimated.</param>
    /// <param name="defaultH">The initial approach step used when a call does not supply one.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public Limits(SingleVariableFunction<T> func, T defaultH)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _defaultH = defaultH;
        _minH = T.CreateChecked(1e-15);
        _half = T.CreateChecked(0.5);
        _two = T.CreateChecked(2);
        _aitkenEps = T.CreateChecked(1e-20);
    }

    /// <summary>
    /// Estimates the limit of the bound function at <paramref name="a"/>.
    /// </summary>
    /// <param name="a">The target point.</param>
    /// <param name="direction">The side from which the point is approached.</param>
    /// <param name="maxSteps">The maximum number of step halvings.</param>
    /// <param name="tolerance">The relative agreement tolerance. Null uses 1e-10.</param>
    /// <param name="h">The initial step. Null uses the constructor step.</param>
    /// <returns>The estimated limit. A two-sided request returns the average of the two sides when they agree.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="maxSteps"/> is less than 1, <paramref name="h"/> is not greater than the minimum step, <paramref name="direction"/> is not a defined value, or the left and right estimates do not agree.</exception>
    public T CalculateLimit(T a, Direction direction = Direction.Both, int maxSteps = 100, T? tolerance = null, T? h = null)
    {
        if (maxSteps < 1) throw new ArgumentException("Iteration step count must be greater than or equal to 1.", nameof(maxSteps));
        T step = h ?? _defaultH;
        if (step <= _minH) throw new ArgumentException($"Step size must be greater than {_minH}.", nameof(h));
        T tol = tolerance ?? T.CreateChecked(1e-10);

        return direction switch
        {
            Direction.Left => CalculateOneSidedLimit(a, step, maxSteps, tol, fromLeft: true),
            Direction.Right => CalculateOneSidedLimit(a, step, maxSteps, tol, fromLeft: false),
            Direction.Both => CalculateBothLimit(a, step, maxSteps, tol),
            _ => throw new ArgumentException("Unsupported approach direction.")
        };
    }

    private T CalculateOneSidedLimit(T a, T h, int maxSteps, T tolerance, bool fromLeft)
    {
        T currentH = h;
        T prev = T.Zero;
        T value = T.Zero;
        int history = 0;

        for (int i = 0; i < maxSteps; i++)
        {
            T x = fromLeft ? a - currentH : a + currentH;
            value = _func(x);

            if (i > 0)
            {
                T scale = T.Max(T.Max(T.Abs(value), T.Abs(prev)), T.One);
                if (T.Abs(value - prev) < tolerance * scale)
                    return value;
            }

            if (history < 3)
            {
                if (history == 0) _s0 = value;
                else if (history == 1) _s1 = value;
                else _s2 = value;
                history++;
            }
            else
            {
                _s0 = _s1;
                _s1 = _s2;
                _s2 = value;
            }

            if (history == 3)
            {
                T denom = _s0 - _two * _s1 + _s2;
                if (T.Abs(denom) > _aitkenEps)
                {
                    T delta = _s2 - _s1;
                    T aitken = _s2 - delta * delta / denom;
                    T scale = T.Max(T.Max(T.Abs(aitken), T.Abs(_s2)), T.One);
                    if (T.Abs(aitken - _s2) < tolerance * scale)
                        return aitken;
                }
            }

            prev = value;
            currentH *= _half;
            if (currentH < _minH)
                return value;
        }

        return value;
    }

    private T CalculateBothLimit(T a, T h, int maxSteps, T tolerance)
    {
        T leftLimit = CalculateOneSidedLimit(a, h, maxSteps, tolerance, fromLeft: true);
        T rightLimit = CalculateOneSidedLimit(a, h, maxSteps, tolerance, fromLeft: false);
        T scale = T.Max(T.Max(T.Abs(leftLimit), T.Abs(rightLimit)), T.One);

        if (T.Abs(leftLimit - rightLimit) < tolerance * scale)
            return (leftLimit + rightLimit) * _half;

        throw new ArgumentException("The left and right limits are not equal; the limit does not exist.");
    }

    /// <summary>
    /// Does nothing. This instance does not cache limit values.
    /// </summary>
    public void ClearCache() { }
}

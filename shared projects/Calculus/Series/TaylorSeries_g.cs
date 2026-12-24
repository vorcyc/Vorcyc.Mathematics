namespace Vorcyc.Mathematics.Calculus.Series;

using System.Numerics;

/// <summary>
/// Builds and evaluates a Taylor expansion of a single-variable function about a center.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class TaylorSeries<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly T _center;
    private readonly Derivative<T> _derivative;
    private T[] _coefficients;
    private T[] _factorials;
    private int _cachedMaxOrder;

    /// <summary>
    /// Creates a Taylor expansion of <paramref name="func"/> about <paramref name="center"/>.
    /// </summary>
    /// <param name="func">The function to expand.</param>
    /// <param name="center">The expansion point.</param>
    /// <param name="defaultH">The step used by the numerical derivatives.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public TaylorSeries(SingleVariableFunction<T> func, T center, T defaultH)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _center = center;
        _derivative = new Derivative<T>(func, defaultH);
        _coefficients = new T[4];
        _factorials = [T.One];
        _cachedMaxOrder = -1;
    }

    /// <summary>
    /// Evaluates the Taylor polynomial of degree <paramref name="order"/> at <paramref name="x"/> with Horner's method.
    /// </summary>
    /// <param name="x">The evaluation point.</param>
    /// <param name="order">The highest degree retained. It must be non-negative.</param>
    /// <returns>The truncated series value.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="order"/> is negative.</exception>
    public T Calculate(T x, int order = 5)
    {
        if (order < 0) throw new ArgumentException("Order must be greater than or equal to 0.", nameof(order));

        EnsureCoefficients(order);
        T dx = x - _center;
        T sum = _coefficients[order];
        for (int n = order - 1; n >= 0; n--)
            sum = sum * dx + _coefficients[n];
        return sum;
    }

    /// <summary>
    /// Returns the Taylor coefficient of degree <paramref name="order"/>, which is the derivative of that order divided by its factorial.
    /// </summary>
    /// <param name="order">The degree. It must be non-negative. Degree 0 is the function value at the center.</param>
    /// <returns>The coefficient of (x - center) to the power <paramref name="order"/>.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="order"/> is negative.</exception>
    public T GetTaylorCoefficient(int order)
    {
        if (order < 0) throw new ArgumentException("Order must be greater than or equal to 0.", nameof(order));
        EnsureCoefficients(order);
        return _coefficients[order];
    }

    /// <summary>
    /// Returns a function that evaluates the Taylor polynomial of degree <paramref name="order"/>.
    /// </summary>
    /// <param name="order">The highest degree retained.</param>
    /// <returns>A function of the evaluation point. Evaluating it uses <see cref="Calculate"/>.</returns>
    public SingleVariableFunction<T> GetSeries(int order = 5) => x => Calculate(x, order);

    private void EnsureCoefficients(int order)
    {
        if (_cachedMaxOrder >= order)
            return;

        if (_coefficients.Length <= order)
            Array.Resize(ref _coefficients, Math.Max(order + 1, _coefficients.Length * 2));

        if (_cachedMaxOrder < 0)
        {
            _coefficients[0] = _func(_center);
            _cachedMaxOrder = 0;
        }

        for (int n = _cachedMaxOrder + 1; n <= order; n++)
            _coefficients[n] = _derivative.Calculate(_center, n) / Factorial(n);

        _cachedMaxOrder = order;
    }

    private T Factorial(int n)
    {
        if (n <= 0) return T.One;
        EnsureFactorialTable(n);
        return _factorials[n];
    }

    private void EnsureFactorialTable(int n)
    {
        if (_factorials.Length > n)
            return;

        int oldLen = _factorials.Length;
        Array.Resize(ref _factorials, n + 1);
        for (int i = oldLen; i <= n; i++)
            _factorials[i] = _factorials[i - 1] * T.CreateChecked(i);
    }

    /// <summary>
    /// Discards the cached Taylor coefficients so the next evaluation recomputes them.
    /// </summary>
    public void ClearCache()
    {
        _cachedMaxOrder = -1;
        _derivative.ClearCache();
    }
}

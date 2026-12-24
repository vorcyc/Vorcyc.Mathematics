using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>
/// Solves a scalar equation f(x) = 0 by the Newton-Raphson method.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public sealed class NewtonRaphson<T> where T : struct, IFloatingPointIeee754<T>
{
    private readonly SingleVariableFunction<T> _func;
    private readonly Derivative<T> _derivative;
    private readonly T _minDerivative;

    /// <summary>
    /// Creates a Newton-Raphson solver for f(x) = 0.
    /// </summary>
    /// <param name="func">The function whose root is sought.</param>
    /// <param name="defaultH">The default step used by the numerical derivative.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="func"/> is null.</exception>
    public NewtonRaphson(SingleVariableFunction<T> func, T defaultH)
    {
        _func = func ?? throw new ArgumentNullException(nameof(func));
        _derivative = new Derivative<T>(func, defaultH);
        _minDerivative = T.CreateChecked(1e-15);
    }

    /// <summary>
    /// Approximates a root of f(x) = 0 from <paramref name="initialGuess"/>.
    /// </summary>
    /// <param name="initialGuess">The starting value.</param>
    /// <param name="maxIterations">The maximum number of iterations. The default is 100.</param>
    /// <param name="tolerance">The tolerance on the Newton step. Null uses 1e-10.</param>
    /// <returns>The approximate root.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="maxIterations"/> is less than 1.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the derivative is near zero or the iteration does not converge.</exception>
    public T Solve(T initialGuess, int maxIterations = 100, T? tolerance = null)
    {
        if (maxIterations < 1) throw new ArgumentException("Iteration count must be greater than or equal to 1.", nameof(maxIterations));
        T tol = tolerance ?? T.CreateChecked(1e-10);

        T x = initialGuess;
        for (int i = 0; i < maxIterations; i++)
        {
            T fx = _func(x);
            T dfx = _derivative.Calculate(x);

            if (T.Abs(dfx) < _minDerivative)
                throw new InvalidOperationException("The derivative is near zero; Newton's method cannot continue.");

            T dx = fx / dfx;
            if (T.Abs(dx) < tol)
                return x - dx;

            x -= dx;
        }

        throw new InvalidOperationException("Newton's method did not converge within the specified number of iterations.");
    }
}

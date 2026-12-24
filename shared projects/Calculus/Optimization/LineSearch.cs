using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Armijo backtracking line search for unconstrained minimization.</summary>
public static class LineSearch
{
    /// <summary>
    /// Finds a step length that satisfies the Armijo condition f(x + alpha d) &lt;= f(x) + c1 alpha (gradient · direction).
    /// </summary>
    /// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
    /// <param name="x">The current point.</param>
    /// <param name="direction">The search direction. Its length must equal the length of <paramref name="x"/>.</param>
    /// <param name="fx">The objective value at <paramref name="x"/>.</param>
    /// <param name="gradient">The gradient at <paramref name="x"/>. Its length must equal the length of <paramref name="x"/>.</param>
    /// <param name="func">The objective.</param>
    /// <param name="c1">The Armijo constant. Zero selects 1e-4.</param>
    /// <param name="alpha0">The initial step length. Zero selects 1.</param>
    /// <param name="rho">The contraction factor. Zero selects 0.5.</param>
    /// <param name="maxIterations">The maximum number of contractions.</param>
    /// <returns>The accepted step length, the last contracted length if the iteration limit is reached, or zero when the directional derivative is not negative.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="x"/>, <paramref name="direction"/>, and <paramref name="gradient"/> do not have the same length.</exception>
    public static T ArmijoBacktracking<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> direction,
        T fx,
        ReadOnlySpan<T> gradient,
        MultiVariableFunction<T> func,
        T c1 = default,
        T alpha0 = default,
        T rho = default,
        int maxIterations = 40) where T : struct, IFloatingPointIeee754<T>
    {
        var rented = new T[x.Length];
        try
        {
            return ArmijoBacktracking(x, direction, fx, gradient, func, rented, c1, alpha0, rho, maxIterations);
        }
        finally
        {
            Array.Clear(rented);
        }
    }

    /// <summary>
    /// Finds an Armijo step length and writes each trial point into <paramref name="trial"/>.
    /// </summary>
    /// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
    /// <param name="x">The current point.</param>
    /// <param name="direction">The search direction. Its length must equal the length of <paramref name="x"/>.</param>
    /// <param name="fx">The objective value at <paramref name="x"/>.</param>
    /// <param name="gradient">The gradient at <paramref name="x"/>. Its length must equal the length of <paramref name="x"/>.</param>
    /// <param name="func">The objective.</param>
    /// <param name="trial">The buffer that receives the trial point. Its length must be at least the length of <paramref name="x"/>.</param>
    /// <param name="c1">The Armijo constant. Zero selects 1e-4.</param>
    /// <param name="alpha0">The initial step length. Zero selects 1.</param>
    /// <param name="rho">The contraction factor. Zero selects 0.5.</param>
    /// <param name="maxIterations">The maximum number of contractions.</param>
    /// <returns>The accepted step length, the last contracted length if the iteration limit is reached, or zero when the directional derivative is not negative.</returns>
    /// <exception cref="ArgumentException">Thrown when the vector lengths differ or <paramref name="trial"/> is shorter than <paramref name="x"/>.</exception>
    public static T ArmijoBacktracking<T>(
        ReadOnlySpan<T> x,
        ReadOnlySpan<T> direction,
        T fx,
        ReadOnlySpan<T> gradient,
        MultiVariableFunction<T> func,
        Span<T> trial,
        T c1 = default,
        T alpha0 = default,
        T rho = default,
        int maxIterations = 40) where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != direction.Length || x.Length != gradient.Length)
            throw new ArgumentException("Vector dimensions do not match.");
        if (trial.Length < x.Length)
            throw new ArgumentException("Trial vector buffer length is insufficient.", nameof(trial));

        c1 = c1 == T.Zero ? T.CreateChecked(1e-4) : c1;
        alpha0 = alpha0 == T.Zero ? T.One : alpha0;
        rho = rho == T.Zero ? T.CreateChecked(0.5) : rho;

        T slope = CalculusVectorOps.Dot(gradient, direction);
        if (slope >= T.Zero)
            return T.Zero;

        T alpha = alpha0;
        var trialSlice = trial[..x.Length];
        for (int iter = 0; iter < maxIterations; iter++)
        {
            for (int i = 0; i < x.Length; i++)
                trialSlice[i] = x[i] + alpha * direction[i];

            T fTrial = func(trialSlice);
            if (fTrial <= fx + c1 * alpha * slope)
                return alpha;

            alpha *= rho;
        }

        return alpha;
    }

}

using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>Second-kind integral equations on the unit interval and a uniform Grünwald–Letnikov derivative.</summary>
public static class IntegralEquations
{
    /// <summary>
    /// Solves u(x) - λ ∫₀¹ K(x, y) u(y) dy = f(x) by the trapezoidal Nyström method.
    /// </summary>
    public static T[] FredholmSecondKind<T>(Func<T, T, T> kernel, Func<T, T> force, T lambda, int nodes, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (nodes < 2)
            throw new ArgumentOutOfRangeException(nameof(nodes));
        var grid = Grid<T>(nodes);
        T step = grid[1] - grid[0];
        var matrix = new Matrix<T>(nodes, nodes);
        var load = new T[nodes];
        for (int row = 0; row < nodes; row++)
        {
            load[row] = force(grid[row]);
            for (int column = 0; column < nodes; column++)
            {
                T weight = column == 0 || column == nodes - 1 ? step / N<T>(2) : step;
                matrix[row, column] = -lambda * weight * kernel(grid[row], grid[column]);
            }

            matrix[row, row] += T.One;
        }

        return matrix.Solve(load);
    }

    /// <summary>
    /// Solves u(x) - λ ∫₀ˣ K(x, y) u(y) dy = f(x) by a causal trapezoidal recurrence.
    /// </summary>
    public static T[] VolterraSecondKind<T>(Func<T, T, T> kernel, Func<T, T> force, T lambda, int nodes)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (nodes < 2)
            throw new ArgumentOutOfRangeException(nameof(nodes));
        var grid = Grid<T>(nodes);
        T step = grid[1] - grid[0];
        var solution = new T[nodes];
        for (int row = 0; row < nodes; row++)
        {
            T accumulated = T.Zero;
            for (int column = 0; column < row; column++)
            {
                T weight = column == 0 ? step / N<T>(2) : step;
                accumulated += weight * kernel(grid[row], grid[column]) * solution[column];
            }

            T self = row == 0 ? T.Zero : step / N<T>(2) * kernel(grid[row], grid[row]);
            T diagonal = T.One - lambda * self;
            if (T.Abs(diagonal) <= N<T>(1e-14))
                throw new InvalidOperationException("The Volterra recurrence hit a zero diagonal.");
            solution[row] = (force(grid[row]) + lambda * accumulated) / diagonal;
        }

        return solution;
    }

    /// <summary>
    /// Applies the Grünwald–Letnikov derivative of order <paramref name="order"/> on a uniform grid.
    /// The order must lie in (0, 2].
    /// </summary>
    public static T[] FractionalDerivative<T>(T[] samples, T order, T step)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!(order > T.Zero) || order > N<T>(2))
            throw new ArgumentOutOfRangeException(nameof(order));
        if (!(step > T.Zero) || !T.IsFinite(step))
            throw new ArgumentOutOfRangeException(nameof(step));
        var result = new T[samples.Length];
        var weights = new T[samples.Length];
        if (weights.Length > 0)
            weights[0] = T.One;
        for (int k = 1; k < weights.Length; k++)
            weights[k] = weights[k - 1] * (N<T>(k - 1) - order) / N<T>(k);
        T scale = T.One / T.Pow(step, order);
        for (int n = 0; n < samples.Length; n++)
        {
            T sum = T.Zero;
            for (int k = 0; k <= n; k++)
                sum += weights[k] * samples[n - k];
            result[n] = scale * sum;
        }

        return result;
    }

    /// <summary>
    /// Applies the Grünwald–Letnikov integral of order <paramref name="order"/> on a uniform grid.
    /// The order must lie in (0, 2]. The weights are the derivative weights of order -order.
    /// </summary>
    public static T[] FractionalIntegral<T>(T[] samples, T order, T step)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (!(order > T.Zero) || order > N<T>(2))
            throw new ArgumentOutOfRangeException(nameof(order));
        if (!(step > T.Zero) || !T.IsFinite(step))
            throw new ArgumentOutOfRangeException(nameof(step));
        var result = new T[samples.Length];
        var weights = new T[samples.Length];
        if (weights.Length > 0)
            weights[0] = T.One;
        for (int k = 1; k < weights.Length; k++)
            weights[k] = weights[k - 1] * (N<T>(k - 1) + order) / N<T>(k);
        T scale = T.Pow(step, order);
        for (int n = 0; n < samples.Length; n++)
        {
            T sum = T.Zero;
            for (int k = 0; k <= n; k++)
                sum += weights[k] * samples[n - k];
            result[n] = scale * sum;
        }

        return result;
    }

    static T[] Grid<T>(int nodes) where T : struct, IFloatingPointIeee754<T>
    {
        var grid = new T[nodes];
        T last = N<T>(nodes - 1);
        for (int i = 0; i < nodes; i++)
            grid[i] = N<T>(i) / last;
        return grid;
    }

    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);
}

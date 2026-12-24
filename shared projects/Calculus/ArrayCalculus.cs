using System.Numerics;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>Integration and differential operators on sampled arrays.</summary>
public static class ArrayCalculus
{
    /// <summary>
    /// Integrates sampled values by the trapezoidal rule. The samples are assumed to be unit-spaced.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="y">Sample values.</param>
    /// <param name="context">Execution policy. The accumulation itself is sequential; the value is accepted for API consistency.</param>
    /// <returns>Trapezoidal integral.</returns>
    public static T Trapz<T>(ReadOnlySpan<T> y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (y.Length < 2)
            return T.Zero;
        var parts = new T[y.Length - 1];
        var samples = y.ToArray();
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, parts.Length, i =>
            parts[i] = (samples[i + 1] + samples[i]) * half, workPerItem: 1);
        T sum = T.Zero;
        for (int i = 0; i < parts.Length; i++)
            sum += parts[i];
        return sum;
    }

    /// <summary>
    /// Integrates sampled values by the trapezoidal rule on the given abscissae.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="x">Sample abscissae, one per value.</param>
    /// <param name="y">Sample values.</param>
    /// <param name="context">Execution policy. The accumulation itself is sequential; the value is accepted for API consistency.</param>
    /// <returns>Trapezoidal integral.</returns>
    public static T Trapz<T>(ReadOnlySpan<T> x, ReadOnlySpan<T> y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Abscissae and samples must have the same length.");
        if (y.Length < 2)
            return T.Zero;
        var parts = new T[y.Length - 1];
        var abscissae = x.ToArray();
        var samples = y.ToArray();
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, parts.Length, i =>
            parts[i] = (samples[i + 1] + samples[i]) * half * (abscissae[i + 1] - abscissae[i]), workPerItem: 1);
        T sum = T.Zero;
        for (int i = 0; i < parts.Length; i++)
            sum += parts[i];
        return sum;
    }

    /// <summary>
    /// Computes the cumulative trapezoidal integral. The first entry is zero.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="y">Sample values.</param>
    /// <param name="context">Execution policy. The accumulation itself is sequential; the value is accepted for API consistency.</param>
    /// <returns>Cumulative integral, the same length as <paramref name="y"/>.</returns>
    public static T[] CumTrapz<T>(ReadOnlySpan<T> y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[y.Length];
        if (y.Length == 0)
            return result;
        var samples = y.ToArray();
        var parts = new T[Math.Max(samples.Length - 1, 0)];
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, parts.Length, i =>
            parts[i] = (samples[i + 1] + samples[i]) * half, workPerItem: 1);
        for (int i = 1; i < samples.Length; i++)
            result[i] = result[i - 1] + parts[i - 1];
        return result;
    }

    /// <summary>
    /// Estimates the gradient of unit-spaced samples. Endpoints use one-sided differences.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="y">Sample values.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Gradient values, the same length as <paramref name="y"/>.</returns>
    public static T[] Gradient<T>(T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[y.Length];
        if (y.Length == 0)
            return result;
        if (y.Length == 1)
            return result;
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, y.Length, i =>
        {
            if (i == 0)
                result[i] = y[1] - y[0];
            else if (i == y.Length - 1)
                result[i] = y[i] - y[i - 1];
            else
                result[i] = (y[i + 1] - y[i - 1]) * half;
        });
        return result;
    }

    /// <summary>
    /// Estimates the discrete Laplacian of a unit-spaced two-dimensional field.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="values">Sampled field.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Discrete Laplacian, the same shape as <paramref name="values"/>.</returns>
    public static T[,] Del2<T>(T[,] values, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = values.GetLength(0), columns = values.GetLength(1);
        var result = new T[rows, columns];
        T quarter = T.CreateTruncating(0.25);
        ComputingContextExecution.ForEach(context, 0, rows, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T center = values[i, j];
                T left = values[i, Math.Max(j - 1, 0)];
                T right = values[i, Math.Min(j + 1, columns - 1)];
                T down = values[Math.Max(i - 1, 0), j];
                T up = values[Math.Min(i + 1, rows - 1), j];
                result[i, j] = (left + right + down + up) * quarter - center;
            }
        }, workPerItem: columns);
        return result;
    }

    /// <summary>
    /// Estimates the divergence of a two-dimensional vector field on a unit grid.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="fx">X component of the field.</param>
    /// <param name="fy">Y component of the field.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Divergence field.</returns>
    public static T[,] Divergence<T>(T[,] fx, T[,] fy, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = fx.GetLength(0), columns = fx.GetLength(1);
        if (fy.GetLength(0) != rows || fy.GetLength(1) != columns)
            throw new ArgumentException("Vector field components must have the same shape.");
        var result = new T[rows, columns];
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, rows, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T dfx = columns < 2 ? T.Zero : j == 0 ? fx[i, 1] - fx[i, 0] : j == columns - 1 ? fx[i, j] - fx[i, j - 1] : (fx[i, j + 1] - fx[i, j - 1]) * half;
                T dfy = rows < 2 ? T.Zero : i == 0 ? fy[1, j] - fy[0, j] : i == rows - 1 ? fy[i, j] - fy[i - 1, j] : (fy[i + 1, j] - fy[i - 1, j]) * half;
                result[i, j] = dfx + dfy;
            }
        }, workPerItem: columns);
        return result;
    }

    /// <summary>
    /// Estimates the scalar curl of a two-dimensional vector field on a unit grid.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="fx">X component of the field.</param>
    /// <param name="fy">Y component of the field.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Scalar curl, d fy / dx - d fx / dy.</returns>
    public static T[,] Curl<T>(T[,] fx, T[,] fy, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = fx.GetLength(0), columns = fx.GetLength(1);
        var result = new T[rows, columns];
        T half = T.CreateTruncating(0.5);
        ComputingContextExecution.ForEach(context, 0, rows, i =>
        {
            for (int j = 0; j < columns; j++)
            {
                T dfy = columns < 2 ? T.Zero : j == 0 ? fy[i, 1] - fy[i, 0] : j == columns - 1 ? fy[i, j] - fy[i, j - 1] : (fy[i, j + 1] - fy[i, j - 1]) * half;
                T dfx = rows < 2 ? T.Zero : i == 0 ? fx[1, j] - fx[0, j] : i == rows - 1 ? fx[i, j] - fx[i - 1, j] : (fx[i + 1, j] - fx[i - 1, j]) * half;
                result[i, j] = dfy - dfx;
            }
        }, workPerItem: columns);
        return result;
    }

    /// <summary>
    /// Estimates the curl of a three-dimensional vector field on a unit grid.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="fx">X component of the field.</param>
    /// <param name="fy">Y component of the field.</param>
    /// <param name="fz">Z component of the field.</param>
    /// <param name="context">Execution policy for independent slices. Null uses the ambient context.</param>
    /// <returns>Curl components along x, y, and z.</returns>
    public static (T[,,] X, T[,,] Y, T[,,] Z) Curl<T>(T[,,] fx, T[,,] fy, T[,,] fz, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int nx = fx.GetLength(0), ny = fx.GetLength(1), nz = fx.GetLength(2);
        var cx = new T[nx, ny, nz];
        var cy = new T[nx, ny, nz];
        var cz = new T[nx, ny, nz];
        ComputingContextExecution.ForEach(context, 0, nx, i =>
        {
            for (int j = 0; j < ny; j++)
            {
                for (int k = 0; k < nz; k++)
                {
                    cx[i, j, k] = Difference(fz, i, j, k, 1) - Difference(fy, i, j, k, 2);
                    cy[i, j, k] = Difference(fx, i, j, k, 2) - Difference(fz, i, j, k, 0);
                    cz[i, j, k] = Difference(fy, i, j, k, 0) - Difference(fx, i, j, k, 1);
                }
            }
        }, workPerItem: ny * nz);
        return (cx, cy, cz);
    }

    static T Difference<T>(T[,,] field, int i, int j, int k, int axis)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = field.GetLength(axis);
        if (n < 2)
            return T.Zero;
        int index = axis == 0 ? i : axis == 1 ? j : k;
        T Sample(int at)
        {
            int ii = i, jj = j, kk = k;
            if (axis == 0) ii = at;
            else if (axis == 1) jj = at;
            else kk = at;
            return field[ii, jj, kk];
        }

        if (index == 0)
            return Sample(1) - Sample(0);
        if (index == n - 1)
            return Sample(n - 1) - Sample(n - 2);
        return (Sample(index + 1) - Sample(index - 1)) * T.CreateTruncating(0.5);
    }
}

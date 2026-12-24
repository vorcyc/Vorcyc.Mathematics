using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Trend removed from a sequence.</summary>
public enum DetrendMode
{
    /// <summary>Subtract the mean.</summary>
    Mean,
    /// <summary>Subtract the least-squares line.</summary>
    Linear,
    /// <summary>Subtract a polynomial fitted on samples mapped to [-1, 1].</summary>
    Polynomial
}

/// <summary>Removes a constant, linear, or polynomial trend.</summary>
public static class Detrend
{
    /// <summary>
    /// Removes a constant, linear, or polynomial trend from a sequence.
    /// Subtraction of the fitted trend follows <paramref name="context"/>.
    /// </summary>
    /// <param name="input">Samples to detrend.</param>
    /// <param name="mode">Trend to remove: the mean, a least-squares line, or a polynomial.</param>
    /// <param name="polynomialDegree">Polynomial degree used when <paramref name="mode"/> is <see cref="DetrendMode.Polynomial"/>. The degree is limited to 2 through min(8, length - 1).</param>
    /// <param name="context">Execution policy for the subtraction. Null uses the ambient context.</param>
    /// <returns>Detrended samples, with the same length as <paramref name="input"/>.</returns>
    public static float[] Apply(ReadOnlySpan<float> input, DetrendMode mode, int polynomialDegree = 3, ComputingContext? context = null)
        => Apply<float>(input, mode, polynomialDegree, context);

    /// <summary>
    /// Removes a constant, linear, or polynomial trend from a sequence.
    /// A polynomial is fitted on sample positions mapped to [-1, 1]. If that fit fails, a line is subtracted instead.
    /// Subtraction of the fitted trend follows <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="input">Samples to detrend.</param>
    /// <param name="mode">Trend to remove: the mean, a least-squares line, or a polynomial.</param>
    /// <param name="polynomialDegree">Polynomial degree used when <paramref name="mode"/> is <see cref="DetrendMode.Polynomial"/>. The degree is limited to 2 through min(8, length - 1).</param>
    /// <param name="context">Execution policy for the subtraction. Null uses the ambient context.</param>
    /// <returns>Detrended samples, with the same length as <paramref name="input"/>.</returns>
    public static T[] Apply<T>(ReadOnlySpan<T> input, DetrendMode mode, int polynomialDegree = 3, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = input.Length;
        var output = new T[n];
        if (n == 0)
            return output;

        if (mode == DetrendMode.Mean || n < 2)
        {
            T mean = T.Zero;
            for (int i = 0; i < n; i++)
                mean += input[i];
            mean /= AnalysisSupport.Num<T>(n);
            var source = input.ToArray();
            ComputingContextExecution.ForEach(context, 0, n, i => output[i] = source[i] - mean, workPerItem: 1);
            return output;
        }

        if (mode == DetrendMode.Linear)
        {
            SubtractLine(input, output, context);
            return output;
        }

        int degree = Math.Clamp(polynomialDegree, 2, Math.Min(8, n - 1));
        if (!TrySubtractPolynomial(input, output, degree, context))
            SubtractLine(input, output, context);
        return output;
    }

    static void SubtractLine<T>(ReadOnlySpan<T> input, T[] output, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = input.Length;
        T sumX = T.Zero, sumY = T.Zero, sumXX = T.Zero, sumXY = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T x = AnalysisSupport.Num<T>(i);
            T y = input[i];
            sumX += x;
            sumY += y;
            sumXX += x * x;
            sumXY += x * y;
        }

        T count = AnalysisSupport.Num<T>(n);
        T denom = count * sumXX - sumX * sumX;
        T slope = T.Abs(denom) < T.Epsilon ? T.Zero : (count * sumXY - sumX * sumY) / denom;
        T intercept = (sumY - slope * sumX) / count;
        var source = input.ToArray();
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            output[i] = source[i] - (intercept + slope * AnalysisSupport.Num<T>(i));
        }, workPerItem: 1);
    }

    static bool TrySubtractPolynomial<T>(ReadOnlySpan<T> input, T[] output, int degree, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = input.Length;
        int m = degree + 1;
        var ata = new T[m * m];
        var atb = new T[m];
        var powers = new T[m];
        T denom = AnalysisSupport.Num<T>(Math.Max(n - 1, 1));
        for (int i = 0; i < n; i++)
        {
            T x = AnalysisSupport.Num<T>(2) * AnalysisSupport.Num<T>(i) / denom - T.One;
            powers[0] = T.One;
            for (int p = 1; p < m; p++)
                powers[p] = powers[p - 1] * x;
            for (int r = 0; r < m; r++)
            {
                atb[r] += powers[r] * input[i];
                for (int c = 0; c < m; c++)
                    ata[r * m + c] += powers[r] * powers[c];
            }
        }

        if (!Solve(ata, atb, m))
            return false;

        var source = input.ToArray();
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            T x = AnalysisSupport.Num<T>(2) * AnalysisSupport.Num<T>(i) / denom - T.One;
            T trend = T.Zero;
            T xp = T.One;
            for (int p = 0; p < m; p++)
            {
                trend += atb[p] * xp;
                xp *= x;
            }

            output[i] = source[i] - trend;
        }, workPerItem: m);
        return true;
    }

    static bool Solve<T>(T[] a, T[] b, int n)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        var matrix = new Matrix<T>(n, n);
        for (int r = 0; r < n; r++)
        {
            for (int c = 0; c < n; c++)
                matrix[r, c] = a[r * n + c];
        }

        var solution = new T[n];
        try
        {
            LinearEquationSolver.GaussianEliminationSolve(matrix, b, solution);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        Array.Copy(solution, b, n);
        return true;
    }
}

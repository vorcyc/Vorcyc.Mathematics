using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    /// <summary>
    /// Expands a rational function in the discrete partial-fraction form used for z-transforms.
    /// Residues multiply 1 / (1 - pole * z^(-order)). Repeated poles keep the higher-order terms.
    /// Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="numerator">Numerator coefficients, highest degree first.</param>
    /// <param name="denominator">Denominator coefficients, highest degree first.</param>
    /// <param name="context">Execution policy for independent sample evaluations. Null uses the ambient context. The residue solve stays sequential.</param>
    /// <returns>Direct terms, residues, poles, and the order of each residue term.</returns>
    public static (T[] Direct, Complex<T>[] Residues, Complex<T>[] Poles, int[] Orders) PolynomialPartialFractionsDiscrete<T>(
        T[] numerator, T[] denominator, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var (quotient, residues, poles) = PolynomialPartialFractions(numerator, denominator, context);
        var orders = new int[poles.Length];
        var discrete = new Complex<T>[poles.Length];
        var used = new bool[poles.Length];
        for (int i = 0; i < poles.Length; i++)
        {
            if (used[i])
                continue;
            used[i] = true;
            T tolerance = T.CreateChecked(1e-6) * (T.One + Complex<T>.Abs(poles[i]));
            for (int j = i + 1; j < poles.Length; j++)
            {
                if (!used[j] && Complex<T>.Abs(poles[j] - poles[i]) <= tolerance)
                    used[j] = true;
            }

            int seen = 0;
            for (int j = 0; j < poles.Length; j++)
            {
                if (Complex<T>.Abs(poles[j] - poles[i]) > tolerance)
                    continue;
                seen++;
                orders[j] = seen;
            }
        }

        ComputingContextExecution.ForEach(context, 0, poles.Length, j =>
        {
            int seen = orders[j];
            // Continuous residue of (z - p)^(-k) converts to the discrete residue of (1 - p z^(-1))^(-k).
            Complex<T> scale = poles[j] == Complex<T>.Zero ? Complex<T>.One : Complex<T>.Pow(poles[j], seen - 1);
            discrete[j] = scale == Complex<T>.Zero ? residues[j] : residues[j] / (poles[j] == Complex<T>.Zero ? Complex<T>.One : poles[j]);
            if (seen > 1 && poles[j] != Complex<T>.Zero)
                discrete[j] = residues[j] / Complex<T>.Pow(poles[j], seen);
        }, workPerItem: 1);

        return (quotient, discrete, poles, orders);
    }

    /// <summary>
    /// Approximates a floating-point value by a rational number whose absolute error is within the tolerance.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the value.</typeparam>
    /// <param name="value">Value to approximate.</param>
    /// <param name="tolerance">Largest accepted absolute error. Null uses 1e-6.</param>
    /// <returns>Numerator and positive denominator of the approximation.</returns>
    public static (long Numerator, long Denominator) RationalApproximation<T>(T value, T? tolerance = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        double target = double.CreateChecked(value);
        double tol = tolerance is T given ? Math.Abs(double.CreateChecked(given)) : 1e-6;
        if (tol <= 0)
            tol = 1e-6;
        if (double.IsNaN(target) || double.IsInfinity(target))
            throw new ArgumentException("Rational approximation requires a finite value.");
        bool negative = target < 0;
        target = Math.Abs(target);
        long n0 = 0, d0 = 1, n1 = 1, d1 = 0;
        double remaining = target;
        for (int step = 0; step < 64; step++)
        {
            long whole = (long)Math.Floor(remaining);
            long numerator = whole * n1 + n0;
            long denominator = whole * d1 + d0;
            if (denominator == 0)
                break;
            n0 = n1;
            d0 = d1;
            n1 = numerator;
            d1 = denominator;
            double approx = (double)numerator / denominator;
            if (Math.Abs(approx - target) <= tol || Math.Abs(remaining - whole) < 1e-15)
                return (negative ? -numerator : numerator, denominator);
            remaining = 1.0 / (remaining - whole);
            if (Math.Abs(d1) > 1e12)
                break;
        }

        return (negative ? -n1 : n1, d1 == 0 ? 1 : d1);
    }
}

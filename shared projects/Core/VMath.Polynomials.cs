using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    /// <summary>
    /// Differentiates a real polynomial. Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="coefficients">Polynomial coefficients, highest degree first.</param>
    /// <returns>Coefficients of the derivative, highest degree first. A constant polynomial returns a single zero.</returns>
    public static T[] PolynomialDerivative<T>(T[] coefficients)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Length <= 1)
            return [T.Zero];
        int degree = coefficients.Length - 1;
        var derivative = new T[degree];
        for (int i = 0; i < degree; i++)
            derivative[i] = coefficients[i] * T.CreateChecked(degree - i);
        return derivative;
    }

    /// <summary>
    /// Integrates a real polynomial and uses zero as the constant of integration. Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="coefficients">Polynomial coefficients, highest degree first.</param>
    /// <returns>Coefficients of the antiderivative, highest degree first.</returns>
    public static T[] PolynomialIntegral<T>(T[] coefficients)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Length == 0)
            return [T.Zero];
        int degree = coefficients.Length - 1;
        var integral = new T[coefficients.Length + 1];
        for (int i = 0; i < coefficients.Length; i++)
            integral[i] = coefficients[i] / T.CreateChecked(degree - i + 1);
        integral[^1] = T.Zero;
        return integral;
    }

    /// <summary>
    /// Builds the monic polynomial with the given real roots. Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the roots and the coefficients.</typeparam>
    /// <param name="roots">Real roots of the polynomial.</param>
    /// <returns>Monic coefficients, highest degree first. An empty root list returns the constant 1.</returns>
    public static T[] PolynomialFromRoots<T>(T[] roots)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(roots);
        var coefficients = new T[roots.Length + 1];
        coefficients[0] = T.One;
        for (int r = 0; r < roots.Length; r++)
        {
            for (int i = r + 1; i >= 1; i--)
                coefficients[i] = coefficients[i] - roots[r] * coefficients[i - 1];
        }

        return coefficients;
    }

    /// <summary>
    /// Expands a rational function into a polynomial part and partial fractions for simple poles.
    /// Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="numerator">Numerator coefficients, highest degree first.</param>
    /// <param name="denominator">Denominator coefficients, highest degree first.</param>
    /// <param name="context">Execution policy for independent pole groups. Null uses the ambient context. Pole grouping stays sequential.</param>
    /// <returns>Polynomial quotient, residues, and poles. Residues and poles are complex because the poles may be complex.</returns>
    public static (T[] Quotient, Complex<T>[] Residues, Complex<T>[] Poles) PolynomialPartialFractions<T>(T[] numerator, T[] denominator, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(numerator);
        ArgumentNullException.ThrowIfNull(denominator);
        if (denominator.Length == 0 || denominator[0] == T.Zero)
            throw new ArgumentException("The denominator must have a nonzero leading coefficient.");

        T[] quotient;
        T[] remainder;
        if (numerator.Length < denominator.Length)
        {
            quotient = [T.Zero];
            remainder = (T[])numerator.Clone();
        }
        else
        {
            remainder = (T[])numerator.Clone();
            int qLength = numerator.Length - denominator.Length + 1;
            quotient = new T[qLength];
            for (int i = 0; i < qLength; i++)
            {
                T factor = remainder[i] / denominator[0];
                quotient[i] = factor;
                for (int j = 0; j < denominator.Length; j++)
                    remainder[i + j] -= factor * denominator[j];
            }

            remainder = remainder[^Math.Max(denominator.Length - 1, 1)..];
            if (denominator.Length == 1)
                remainder = [T.Zero];
        }

        var poles = PolynomialRoots(denominator) ?? [];
        var residues = new Complex<T>[poles.Length];
        var used = new bool[poles.Length];
        var groups = new List<List<int>>();
        for (int i = 0; i < poles.Length; i++)
        {
            if (used[i])
                continue;
            var group = new List<int> { i };
            used[i] = true;
            T tolerance = T.CreateChecked(1e-6) * (T.One + Complex<T>.Abs(poles[i]));
            for (int j = i + 1; j < poles.Length; j++)
            {
                if (!used[j] && Complex<T>.Abs(poles[j] - poles[i]) <= tolerance)
                {
                    used[j] = true;
                    group.Add(j);
                }
            }

            groups.Add(group);
        }

        ComputingContextExecution.ForEach(context, 0, groups.Count, index =>
        {
            var group = groups[index];
            var orders = RepeatedResidues(remainder, denominator, poles[group[0]], group.Count);
            for (int k = 0; k < group.Count; k++)
                residues[group[k]] = orders[k];
        }, workPerItem: denominator.Length);

        return (quotient, residues, poles);
    }

    static Complex<T>[] RepeatedResidues<T>(T[] remainder, T[] denominator, Complex<T> pole, int multiplicity)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var result = new Complex<T>[multiplicity];
        if (multiplicity == 1)
        {
            var derivative = PolynomialDerivative(denominator);
            var simpleDen = EvaluateRealPolynomial(derivative, pole);
            result[0] = simpleDen == Complex<T>.Zero ? Complex<T>.Zero : EvaluateRealPolynomial(remainder, pole) / simpleDen;
            return result;
        }

        var den = ToComplex(denominator);
        for (int factor = 0; factor < multiplicity; factor++)
            den = DivideByRoot(den, pole);
        var num = ToComplex(remainder);
        var derivativesNum = num;
        var derivativesDen = den;
        var factorial = T.One;
        var orders = new Complex<T>[multiplicity];
        for (int k = 0; k < multiplicity; k++)
        {
            var value = EvaluateComplexPolynomial(derivativesNum, pole);
            var denom = EvaluateComplexPolynomial(derivativesDen, pole);
            // Quotient derivatives are recovered from the differentiated numerator after clearing the denominator.
            orders[k] = denom == Complex<T>.Zero ? Complex<T>.Zero : value / denom;
            if (k + 1 < multiplicity)
            {
                derivativesNum = DerivativeComplex(derivativesNum);
                derivativesDen = DerivativeComplex(derivativesDen);
                factorial *= T.CreateChecked(k + 1);
            }
        }

        // Convert Taylor coefficients of the deflated rational function into partial-fraction residues.
        var g = new Complex<T>[multiplicity];
        g[0] = orders[0];
        for (int k = 1; k < multiplicity; k++)
        {
            var sum = EvaluateDerivativeQuotient(num, den, pole, k);
            g[k] = sum;
        }

        for (int k = 0; k < multiplicity; k++)
            result[k] = g[multiplicity - 1 - k];
        return result;
    }

    static Complex<T> EvaluateDerivativeQuotient<T>(Complex<T>[] numerator, Complex<T>[] denominator, Complex<T> pole, int order)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var numD = numerator;
        var denD = denominator;
        var numValues = new Complex<T>[order + 1];
        var denValues = new Complex<T>[order + 1];
        numValues[0] = EvaluateComplexPolynomial(numD, pole);
        denValues[0] = EvaluateComplexPolynomial(denD, pole);
        for (int k = 1; k <= order; k++)
        {
            numD = DerivativeComplex(numD);
            denD = DerivativeComplex(denD);
            numValues[k] = EvaluateComplexPolynomial(numD, pole);
            denValues[k] = EvaluateComplexPolynomial(denD, pole);
        }

        var quotient = new Complex<T>[order + 1];
        for (int k = 0; k <= order; k++)
        {
            var sum = numValues[k];
            for (int j = 1; j <= k; j++)
                sum -= new Complex<T>(Binomial<T>(k, j), T.Zero) * denValues[j] * quotient[k - j];
            quotient[k] = denValues[0] == Complex<T>.Zero ? Complex<T>.Zero : sum / denValues[0];
        }

        T factorial = T.One;
        for (int k = 2; k <= order; k++)
            factorial *= T.CreateChecked(k);
        return quotient[order] / factorial;
    }

    static T Binomial<T>(int n, int k) where T : struct, IFloatingPointIeee754<T>
    {
        if (k < 0 || k > n)
            return T.Zero;
        T value = T.One;
        for (int i = 1; i <= k; i++)
            value *= T.CreateChecked(n - k + i) / T.CreateChecked(i);
        return value;
    }

    static Complex<T>[] ToComplex<T>(T[] coefficients)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var result = new Complex<T>[coefficients.Length];
        for (int i = 0; i < coefficients.Length; i++)
            result[i] = new Complex<T>(coefficients[i], T.Zero);
        return result;
    }

    static Complex<T>[] DivideByRoot<T>(Complex<T>[] coefficients, Complex<T> root)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length <= 1)
            return [Complex<T>.Zero];
        var quotient = new Complex<T>[coefficients.Length - 1];
        quotient[0] = coefficients[0];
        for (int i = 1; i < quotient.Length; i++)
            quotient[i] = coefficients[i] + quotient[i - 1] * root;
        return quotient;
    }

    static Complex<T>[] DerivativeComplex<T>(Complex<T>[] coefficients)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length <= 1)
            return [Complex<T>.Zero];
        int degree = coefficients.Length - 1;
        var derivative = new Complex<T>[degree];
        for (int i = 0; i < degree; i++)
            derivative[i] = coefficients[i] * T.CreateChecked(degree - i);
        return derivative;
    }

    static Complex<T> EvaluateComplexPolynomial<T>(Complex<T>[] coefficients, Complex<T> x)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length == 0)
            return Complex<T>.Zero;
        var result = coefficients[0];
        for (int i = 1; i < coefficients.Length; i++)
            result = result * x + coefficients[i];
        return result;
    }

    static Complex<T> EvaluateRealPolynomial<T>(T[] coefficients, Complex<T> x)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length == 0)
            return Complex<T>.Zero;
        var result = new Complex<T>(coefficients[0], T.Zero);
        for (int i = 1; i < coefficients.Length; i++)
        {
            result *= x;
            result += new Complex<T>(coefficients[i], T.Zero);
        }

        return result;
    }
}

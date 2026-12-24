using System.Numerics;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>
/// A hyper-dual number for second derivatives and mixed partial derivatives. The nilpotent units square to zero.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public struct HyperDualNumber<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>The primal value.</summary>
    public T Value;

    /// <summary>The coefficient of the first nilpotent unit.</summary>
    public T E1;

    /// <summary>The coefficient of the second nilpotent unit.</summary>
    public T E2;

    /// <summary>The coefficient of the product of the nilpotent units, which carries the second derivative.</summary>
    public T E12;

    /// <summary>
    /// Creates a hyper-dual number from its four coefficients.
    /// </summary>
    /// <param name="value">The primal value.</param>
    /// <param name="e1">The first-unit coefficient. The default is zero.</param>
    /// <param name="e2">The second-unit coefficient. The default is zero.</param>
    /// <param name="e12">The mixed coefficient. The default is zero.</param>
    public HyperDualNumber(T value, T e1 = default, T e2 = default, T e12 = default)
    {
        Value = value;
        E1 = e1;
        E2 = e2;
        E12 = e12;
    }

    /// <summary>Adds two hyper-dual numbers.</summary>
    /// <param name="a">The first hyper-dual number.</param>
    /// <param name="b">The second hyper-dual number.</param>
    /// <returns>The sum of each coefficient.</returns>
    public static HyperDualNumber<T> operator +(HyperDualNumber<T> a, HyperDualNumber<T> b) =>
        new(a.Value + b.Value, a.E1 + b.E1, a.E2 + b.E2, a.E12 + b.E12);

    /// <summary>Adds a real number to a hyper-dual number.</summary>
    /// <param name="a">The hyper-dual number.</param>
    /// <param name="b">The real number, which has zero dual coefficients.</param>
    /// <returns>The sum. Only the primal value changes.</returns>
    public static HyperDualNumber<T> operator +(HyperDualNumber<T> a, T b) =>
        new(a.Value + b, a.E1, a.E2, a.E12);

    /// <summary>Adds a hyper-dual number to a real number.</summary>
    /// <param name="a">The real number, which has zero dual coefficients.</param>
    /// <param name="b">The hyper-dual number.</param>
    /// <returns>The sum. Only the primal value changes.</returns>
    public static HyperDualNumber<T> operator +(T a, HyperDualNumber<T> b) =>
        new(a + b.Value, b.E1, b.E2, b.E12);

    /// <summary>Subtracts one hyper-dual number from another.</summary>
    /// <param name="a">The hyper-dual number to subtract from.</param>
    /// <param name="b">The hyper-dual number to subtract.</param>
    /// <returns>The difference of each coefficient.</returns>
    public static HyperDualNumber<T> operator -(HyperDualNumber<T> a, HyperDualNumber<T> b) =>
        new(a.Value - b.Value, a.E1 - b.E1, a.E2 - b.E2, a.E12 - b.E12);

    /// <summary>Subtracts a real number from a hyper-dual number.</summary>
    /// <param name="a">The hyper-dual number.</param>
    /// <param name="b">The real number, which has zero dual coefficients.</param>
    /// <returns>The difference. Only the primal value changes.</returns>
    public static HyperDualNumber<T> operator -(HyperDualNumber<T> a, T b) =>
        new(a.Value - b, a.E1, a.E2, a.E12);

    /// <summary>Subtracts a hyper-dual number from a real number.</summary>
    /// <param name="a">The real number, which has zero dual coefficients.</param>
    /// <param name="b">The hyper-dual number to subtract.</param>
    /// <returns>The difference, with every dual coefficient of <paramref name="b"/> negated.</returns>
    public static HyperDualNumber<T> operator -(T a, HyperDualNumber<T> b) =>
        new(a - b.Value, -b.E1, -b.E2, -b.E12);

    /// <summary>Negates a hyper-dual number.</summary>
    /// <param name="a">The hyper-dual number to negate.</param>
    /// <returns>The negation of every coefficient.</returns>
    public static HyperDualNumber<T> operator -(HyperDualNumber<T> a) =>
        new(-a.Value, -a.E1, -a.E2, -a.E12);

    /// <summary>Multiplies two hyper-dual numbers, including the second-order term.</summary>
    /// <param name="a">The first hyper-dual number.</param>
    /// <param name="b">The second hyper-dual number.</param>
    /// <returns>The product and its first and second derivatives.</returns>
    public static HyperDualNumber<T> operator *(HyperDualNumber<T> a, HyperDualNumber<T> b) =>
        new(
            a.Value * b.Value,
            a.Value * b.E1 + a.E1 * b.Value,
            a.Value * b.E2 + a.E2 * b.Value,
            a.Value * b.E12 + a.E1 * b.E2 + a.E2 * b.E1 + a.E12 * b.Value);

    /// <summary>Multiplies a hyper-dual number by a real number.</summary>
    /// <param name="a">The hyper-dual number.</param>
    /// <param name="b">The real scale factor.</param>
    /// <returns>Every coefficient scaled by <paramref name="b"/>.</returns>
    public static HyperDualNumber<T> operator *(HyperDualNumber<T> a, T b) =>
        new(a.Value * b, a.E1 * b, a.E2 * b, a.E12 * b);

    /// <summary>Multiplies a real number by a hyper-dual number.</summary>
    /// <param name="a">The real scale factor.</param>
    /// <param name="b">The hyper-dual number.</param>
    /// <returns>Every coefficient scaled by <paramref name="a"/>.</returns>
    public static HyperDualNumber<T> operator *(T a, HyperDualNumber<T> b) =>
        new(a * b.Value, a * b.E1, a * b.E2, a * b.E12);

    /// <summary>Divides one hyper-dual number by another, including the second-order term.</summary>
    /// <param name="a">The numerator.</param>
    /// <param name="b">The denominator.</param>
    /// <returns>The quotient and its first and second derivatives.</returns>
    public static HyperDualNumber<T> operator /(HyperDualNumber<T> a, HyperDualNumber<T> b)
    {
        T inv = T.One / b.Value;
        T inv2 = inv * inv;
        return new HyperDualNumber<T>(
            a.Value * inv,
            (a.E1 * b.Value - a.Value * b.E1) * inv2,
            (a.E2 * b.Value - a.Value * b.E2) * inv2,
            (a.E12 * b.Value - a.Value * b.E12 - a.E1 * b.E2 - a.E2 * b.E1 + T.CreateChecked(2) * a.Value * b.E1 * b.E2 * inv) * inv2);
    }

    /// <summary>Divides a hyper-dual number by a real number.</summary>
    /// <param name="a">The hyper-dual numerator.</param>
    /// <param name="b">The real denominator.</param>
    /// <returns>Every coefficient divided by <paramref name="b"/>.</returns>
    public static HyperDualNumber<T> operator /(HyperDualNumber<T> a, T b) =>
        new(a.Value / b, a.E1 / b, a.E2 / b, a.E12 / b);

    /// <summary>Returns the hyper-dual extension of the sine.</summary>
    /// <param name="x">The hyper-dual input.</param>
    /// <returns>The sine of the value together with the first and second derivatives.</returns>
    public static HyperDualNumber<T> Sin(HyperDualNumber<T> x)
    {
        T s = T.Sin(x.Value);
        T c = T.Cos(x.Value);
        return new HyperDualNumber<T>(s, x.E1 * c, x.E2 * c, x.E12 * c - x.E1 * x.E2 * s);
    }

    /// <summary>Returns the hyper-dual extension of the cosine.</summary>
    /// <param name="x">The hyper-dual input.</param>
    /// <returns>The cosine of the value together with the first and second derivatives.</returns>
    public static HyperDualNumber<T> Cos(HyperDualNumber<T> x)
    {
        T s = T.Sin(x.Value);
        T c = T.Cos(x.Value);
        return new HyperDualNumber<T>(c, -x.E1 * s, -x.E2 * s, -x.E12 * s - x.E1 * x.E2 * c);
    }

    /// <summary>Returns the hyper-dual extension of the exponential.</summary>
    /// <param name="x">The hyper-dual input.</param>
    /// <returns>The exponential of the value together with the first and second derivatives.</returns>
    public static HyperDualNumber<T> Exp(HyperDualNumber<T> x)
    {
        T v = T.Exp(x.Value);
        return new HyperDualNumber<T>(v, x.E1 * v, x.E2 * v, (x.E12 + x.E1 * x.E2) * v);
    }

    /// <summary>Returns the hyper-dual extension of the natural logarithm.</summary>
    /// <param name="x">The hyper-dual input.</param>
    /// <returns>The logarithm of the value together with the first and second derivatives.</returns>
    public static HyperDualNumber<T> Log(HyperDualNumber<T> x)
    {
        T inv = T.One / x.Value;
        T inv2 = inv * inv;
        return new HyperDualNumber<T>(
            T.Log(x.Value),
            x.E1 * inv,
            x.E2 * inv,
            (x.E12 - x.E1 * x.E2) * inv2);
    }

    /// <summary>Returns the hyper-dual extension of a power with a constant exponent.</summary>
    /// <param name="b">The hyper-dual base.</param>
    /// <param name="exponent">The constant exponent.</param>
    /// <returns>The power together with the first and second derivatives with respect to the base.</returns>
    public static HyperDualNumber<T> Pow(HyperDualNumber<T> b, T exponent)
    {
        T v = T.Pow(b.Value, exponent);
        T coeff = exponent * T.Pow(b.Value, exponent - T.One);
        T coeff2 = exponent * (exponent - T.One) * T.Pow(b.Value, exponent - T.CreateChecked(2));
        return new HyperDualNumber<T>(
            v,
            coeff * b.E1,
            coeff * b.E2,
            coeff * b.E12 + coeff2 * b.E1 * b.E2);
    }

    /// <summary>Returns the hyper-dual extension of the square root.</summary>
    /// <param name="x">The hyper-dual input.</param>
    /// <returns>The square root of the value together with the first and second derivatives.</returns>
    public static HyperDualNumber<T> Sqrt(HyperDualNumber<T> x)
    {
        T s = T.Sqrt(x.Value);
        T halfInv = T.One / (T.CreateChecked(2) * s);
        T quadInv = -halfInv / (T.CreateChecked(2) * x.Value);
        return new HyperDualNumber<T>(
            s,
            x.E1 * halfInv,
            x.E2 * halfInv,
            x.E12 * halfInv + x.E1 * x.E2 * quadInv);
    }
}

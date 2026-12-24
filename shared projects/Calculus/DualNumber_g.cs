using System.Numerics;

namespace Vorcyc.Mathematics.Calculus;

/// <summary>
/// A dual number used for forward-mode automatic differentiation.
/// </summary>
/// <typeparam name="T">The floating-point type. Must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
public struct DualNumber<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>The primal value.</summary>
    public T Value;

    /// <summary>The first derivative carried with the value.</summary>
    public T Deriv;

    /// <summary>
    /// Creates a dual number with the given value and derivative.
    /// </summary>
    /// <param name="value">The primal value.</param>
    /// <param name="deriv">The derivative. The default is zero.</param>
    public DualNumber(T value, T deriv = default)
    {
        Value = value;
        Deriv = deriv;
    }

    /// <summary>Adds two dual numbers.</summary>
    /// <param name="a">The first dual number.</param>
    /// <param name="b">The second dual number.</param>
    /// <returns>The sum, with the derivatives added.</returns>
    public static DualNumber<T> operator +(DualNumber<T> a, DualNumber<T> b) =>
        new(a.Value + b.Value, a.Deriv + b.Deriv);

    /// <summary>Adds a real number to a dual number.</summary>
    /// <param name="a">The dual number.</param>
    /// <param name="b">The real number, which has derivative zero.</param>
    /// <returns>The sum. The derivative is the derivative of <paramref name="a"/>.</returns>
    public static DualNumber<T> operator +(DualNumber<T> a, T b) =>
        new(a.Value + b, a.Deriv);

    /// <summary>Adds a dual number to a real number.</summary>
    /// <param name="a">The real number, which has derivative zero.</param>
    /// <param name="b">The dual number.</param>
    /// <returns>The sum. The derivative is the derivative of <paramref name="b"/>.</returns>
    public static DualNumber<T> operator +(T a, DualNumber<T> b) =>
        new(a + b.Value, b.Deriv);

    /// <summary>Subtracts one dual number from another.</summary>
    /// <param name="a">The dual number to subtract from.</param>
    /// <param name="b">The dual number to subtract.</param>
    /// <returns>The difference, with the derivatives subtracted.</returns>
    public static DualNumber<T> operator -(DualNumber<T> a, DualNumber<T> b) =>
        new(a.Value - b.Value, a.Deriv - b.Deriv);

    /// <summary>Subtracts a real number from a dual number.</summary>
    /// <param name="a">The dual number.</param>
    /// <param name="b">The real number, which has derivative zero.</param>
    /// <returns>The difference. The derivative is the derivative of <paramref name="a"/>.</returns>
    public static DualNumber<T> operator -(DualNumber<T> a, T b) =>
        new(a.Value - b, a.Deriv);

    /// <summary>Subtracts a dual number from a real number.</summary>
    /// <param name="a">The real number, which has derivative zero.</param>
    /// <param name="b">The dual number to subtract.</param>
    /// <returns>The difference. The derivative is the negation of the derivative of <paramref name="b"/>.</returns>
    public static DualNumber<T> operator -(T a, DualNumber<T> b) =>
        new(a - b.Value, -b.Deriv);

    /// <summary>Negates a dual number.</summary>
    /// <param name="a">The dual number to negate.</param>
    /// <returns>The negation of the value and of the derivative.</returns>
    public static DualNumber<T> operator -(DualNumber<T> a) =>
        new(-a.Value, -a.Deriv);

    /// <summary>Multiplies two dual numbers by the product rule.</summary>
    /// <param name="a">The first dual number.</param>
    /// <param name="b">The second dual number.</param>
    /// <returns>The product and its derivative.</returns>
    public static DualNumber<T> operator *(DualNumber<T> a, DualNumber<T> b) =>
        new(a.Value * b.Value, a.Value * b.Deriv + a.Deriv * b.Value);

    /// <summary>Multiplies a dual number by a real number.</summary>
    /// <param name="a">The dual number.</param>
    /// <param name="b">The real scale factor.</param>
    /// <returns>The scaled value and derivative.</returns>
    public static DualNumber<T> operator *(DualNumber<T> a, T b) =>
        new(a.Value * b, a.Deriv * b);

    /// <summary>Multiplies a real number by a dual number.</summary>
    /// <param name="a">The real scale factor.</param>
    /// <param name="b">The dual number.</param>
    /// <returns>The scaled value and derivative.</returns>
    public static DualNumber<T> operator *(T a, DualNumber<T> b) =>
        new(a * b.Value, a * b.Deriv);

    /// <summary>Divides one dual number by another by the quotient rule.</summary>
    /// <param name="a">The numerator.</param>
    /// <param name="b">The denominator.</param>
    /// <returns>The quotient and its derivative.</returns>
    public static DualNumber<T> operator /(DualNumber<T> a, DualNumber<T> b) =>
        new(a.Value / b.Value, (a.Deriv * b.Value - a.Value * b.Deriv) / (b.Value * b.Value));

    /// <summary>Divides a dual number by a real number.</summary>
    /// <param name="a">The dual numerator.</param>
    /// <param name="b">The real denominator.</param>
    /// <returns>The scaled value and derivative.</returns>
    public static DualNumber<T> operator /(DualNumber<T> a, T b) =>
        new(a.Value / b, a.Deriv / b);

    /// <summary>Divides a real number by a dual number.</summary>
    /// <param name="a">The real numerator.</param>
    /// <param name="b">The dual denominator.</param>
    /// <returns>The quotient and its derivative.</returns>
    public static DualNumber<T> operator /(T a, DualNumber<T> b) =>
        new(a / b.Value, -a * b.Deriv / (b.Value * b.Value));

    /// <summary>Returns the dual extension of the sine.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The sine of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Sin(DualNumber<T> x) =>
        new(T.Sin(x.Value), x.Deriv * T.Cos(x.Value));

    /// <summary>Returns the dual extension of the cosine.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The cosine of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Cos(DualNumber<T> x) =>
        new(T.Cos(x.Value), -x.Deriv * T.Sin(x.Value));

    /// <summary>Returns the dual extension of the exponential.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The exponential of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Exp(DualNumber<T> x)
    {
        T v = T.Exp(x.Value);
        return new DualNumber<T>(v, x.Deriv * v);
    }

    /// <summary>Returns the dual extension of the natural logarithm.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The logarithm of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Log(DualNumber<T> x) =>
        new(T.Log(x.Value), x.Deriv / x.Value);

    /// <summary>Returns the dual extension of a power with a constant exponent.</summary>
    /// <param name="baseValue">The dual base.</param>
    /// <param name="exponent">The constant exponent.</param>
    /// <returns>The power and its derivative with respect to the base.</returns>
    public static DualNumber<T> Pow(DualNumber<T> baseValue, T exponent)
    {
        T v = T.Pow(baseValue.Value, exponent);
        return new DualNumber<T>(v, exponent * T.Pow(baseValue.Value, exponent - T.One) * baseValue.Deriv);
    }

    /// <summary>Returns the dual extension of the square root.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The square root of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Sqrt(DualNumber<T> x) =>
        new(T.Sqrt(x.Value), x.Deriv / (T.CreateChecked(2) * T.Sqrt(x.Value)));

    /// <summary>Returns the dual extension of the tangent.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The tangent of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Tan(DualNumber<T> x)
    {
        T t = T.Tan(x.Value);
        return new DualNumber<T>(t, x.Deriv * (T.One + t * t));
    }

    /// <summary>Returns the dual extension of the inverse sine.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The inverse sine of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Asin(DualNumber<T> x)
    {
        T s = T.Sqrt(T.One - x.Value * x.Value);
        return new DualNumber<T>(T.Asin(x.Value), x.Deriv / s);
    }

    /// <summary>Returns the dual extension of the inverse tangent.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The inverse tangent of the value and the corresponding derivative.</returns>
    public static DualNumber<T> Atan(DualNumber<T> x)
    {
        T d = T.One + x.Value * x.Value;
        return new DualNumber<T>(T.Atan(x.Value), x.Deriv / d);
    }

    /// <summary>Returns the dual extension of the two-argument inverse tangent.</summary>
    /// <param name="y">The dual vertical coordinate.</param>
    /// <param name="x">The dual horizontal coordinate.</param>
    /// <returns>The inverse tangent of <paramref name="y"/> / <paramref name="x"/> and its derivative.</returns>
    public static DualNumber<T> Atan2(DualNumber<T> y, DualNumber<T> x)
    {
        T r2 = x.Value * x.Value + y.Value * y.Value;
        T v = T.Atan2(y.Value, x.Value);
        T d = (x.Value * y.Deriv - y.Value * x.Deriv) / r2;
        return new DualNumber<T>(v, d);
    }

    /// <summary>Returns the dual extension of the absolute value. The derivative at zero is zero.</summary>
    /// <param name="x">The dual input.</param>
    /// <returns>The absolute value and its derivative.</returns>
    public static DualNumber<T> Abs(DualNumber<T> x) =>
        new(T.Abs(x.Value), x.Value == T.Zero ? T.Zero : T.CopySign(T.One, x.Value) * x.Deriv);

    /// <summary>Returns the dual number with the larger value.</summary>
    /// <param name="a">The first dual number.</param>
    /// <param name="b">The second dual number.</param>
    /// <returns><paramref name="a"/> when its value is greater than or equal to the value of <paramref name="b"/>; otherwise <paramref name="b"/>.</returns>
    public static DualNumber<T> Max(DualNumber<T> a, DualNumber<T> b) =>
        a.Value >= b.Value ? a : b;

    /// <summary>Returns the dual number with the smaller value.</summary>
    /// <param name="a">The first dual number.</param>
    /// <param name="b">The second dual number.</param>
    /// <returns><paramref name="a"/> when its value is less than or equal to the value of <paramref name="b"/>; otherwise <paramref name="b"/>.</returns>
    public static DualNumber<T> Min(DualNumber<T> a, DualNumber<T> b) =>
        a.Value <= b.Value ? a : b;

    /// <summary>Returns the dual extension of a power when both the base and the exponent are dual numbers.</summary>
    /// <param name="a">The dual base.</param>
    /// <param name="b">The dual exponent.</param>
    /// <returns>The power and the derivative with respect to both inputs.</returns>
    public static DualNumber<T> Pow(DualNumber<T> a, DualNumber<T> b)
    {
        T v = T.Pow(a.Value, b.Value);
        T da = b.Value * T.Pow(a.Value, b.Value - T.One) * a.Deriv;
        T db = v * T.Log(a.Value) * b.Deriv;
        return new DualNumber<T>(v, da + db);
    }
}

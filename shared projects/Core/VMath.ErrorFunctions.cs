using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    /// <summary>Computes the complementary error function.</summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument.</param>
    /// <returns>Value of erfc(x).</returns>
    public static T Erfc<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(x))
            return x;
        if (x < T.Zero)
            return T.CreateChecked(2) - Erfc(-x);
        if (x == T.Zero)
            return T.One;
        if (x < T.CreateChecked(2))
            return ErfcSeries(x);
        return ErfcTail(x);
    }

    static T ErfcSeries<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T sum = x;
        T term = x;
        T square = x * x;
        for (int k = 1; k < 200; k++)
        {
            term *= -square / T.CreateChecked(k);
            T add = term / T.CreateChecked(2 * k + 1);
            sum += add;
            if (T.Abs(add) <= T.CreateChecked(1e-18) * (T.One + T.Abs(sum)))
                break;
        }

        return T.One - T.CreateChecked(2) / T.Sqrt(T.Pi) * sum;
    }

    static T ErfcTail<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T fraction = x + T.CreateChecked(40);
        for (int k = 80; k >= 1; k--)
            fraction = x + (T.CreateChecked(k) / T.CreateChecked(2)) / fraction;
        return T.Exp(-x * x) / (T.Sqrt(T.Pi) * fraction);
    }

    /// <summary>Computes the scaled complementary error function exp(x^2) erfc(x).</summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument.</param>
    /// <returns>Value of erfcx(x).</returns>
    public static T Erfcx<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(x))
            return x;
        if (x >= T.CreateChecked(2))
        {
            T fraction = x + T.CreateChecked(40);
            for (int k = 80; k >= 1; k--)
                fraction = x + (T.CreateChecked(k) / T.CreateChecked(2)) / fraction;
            return T.One / (T.Sqrt(T.Pi) * fraction);
        }

        if (x <= T.CreateChecked(-2))
            return T.CreateChecked(2) * T.Exp(x * x) - Erfcx(-x);
        return T.Exp(x * x) * Erfc(x);
    }

    /// <summary>Computes the imaginary error function.</summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument.</param>
    /// <returns>Value of erfi(x).</returns>
    public static T Erfi<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T sum = x;
        T term = x;
        T square = x * x;
        for (int k = 1; k < 80; k++)
        {
            term *= square / T.CreateChecked(k);
            T add = term / T.CreateChecked(2 * k + 1);
            sum += add;
            if (T.Abs(add) <= T.CreateChecked(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return T.CreateChecked(2) / T.Sqrt(T.Pi) * sum;
    }

    /// <summary>Computes the inverse error function.</summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument in (-1, 1).</param>
    /// <returns>Value of erfinv(x).</returns>
    public static T ErfInv<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (x <= T.NegativeOne || x >= T.One)
            return x == T.One ? T.PositiveInfinity : x == T.NegativeOne ? T.NegativeInfinity : T.NaN;
        if (x == T.Zero)
            return T.Zero;

        T a = T.CreateChecked(0.147);
        T logTerm = T.Log(T.One - x * x);
        T term = T.CreateChecked(2) / (T.Pi * a) + logTerm / T.CreateChecked(2);
        T estimate = (x < T.Zero ? T.NegativeOne : T.One) * T.Sqrt(T.Max(T.Zero, T.Sqrt(term * term - logTerm / a) - term));
        T scale = T.CreateChecked(2) / T.Sqrt(T.Pi);
        for (int i = 0; i < 8; i++)
        {
            T derivative = scale * T.Exp(-estimate * estimate);
            if (derivative == T.Zero)
                break;
            estimate -= (Erf(estimate) - x) / derivative;
        }

        return estimate;
    }

    /// <summary>Computes the inverse complementary error function.</summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument in (0, 2).</param>
    /// <returns>Value of erfcinv(x).</returns>
    public static T ErfcInv<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (x <= T.Zero)
            return x == T.Zero ? T.PositiveInfinity : T.NaN;
        if (x >= T.CreateChecked(2))
            return x == T.CreateChecked(2) ? T.NegativeInfinity : T.NaN;
        if (x == T.One)
            return T.Zero;
        if (x > T.One)
            return -ErfcInv(T.CreateChecked(2) - x);

        T estimate = x < T.CreateChecked(0.1)
            ? T.Sqrt(-T.Log(x))
            : ErfInv(T.One - x);
        T scale = T.CreateChecked(2) / T.Sqrt(T.Pi);
        for (int i = 0; i < 12; i++)
        {
            T derivative = -scale * T.Exp(-estimate * estimate);
            if (derivative == T.Zero)
                break;
            T next = estimate - (Erfc(estimate) - x) / derivative;
            if (T.Abs(next - estimate) <= T.CreateChecked(1e-14) * (T.One + T.Abs(next)))
            {
                estimate = next;
                break;
            }

            estimate = next;
        }

        return estimate;
    }

    /// <summary>Computes the Hankel function of the first kind from Bessel J and Y.</summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result parts.</typeparam>
    /// <param name="nu">Order.</param>
    /// <param name="x">Real argument.</param>
    /// <returns>Value of H_ν^(1)(x).</returns>
    public static Complex<T> HankelH1<T>(T nu, T x)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new(BesselJ(nu, x), BesselY(nu, x));

    /// <summary>Computes the Hankel function of the second kind from Bessel J and Y.</summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result parts.</typeparam>
    /// <param name="nu">Order.</param>
    /// <param name="x">Real argument.</param>
    /// <returns>Value of H_ν^(2)(x).</returns>
    public static Complex<T> HankelH2<T>(T nu, T x)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new(BesselJ(nu, x), -BesselY(nu, x));

    /// <summary>Computes the Hankel function of the first kind for a complex argument.</summary>
    /// <typeparam name="T">Floating-point type of the order and the result parts.</typeparam>
    /// <param name="nu">Real order.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of H_ν^(1)(z).</returns>
    public static Complex<T> HankelH1<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var j = BesselJ(nu, z);
        var y = BesselY(nu, z);
        return j + new Complex<T>(T.Zero, T.One) * y;
    }

    /// <summary>Computes the Hankel function of the second kind for a complex argument.</summary>
    /// <typeparam name="T">Floating-point type of the order and the result parts.</typeparam>
    /// <param name="nu">Real order.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of H_ν^(2)(z).</returns>
    public static Complex<T> HankelH2<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var j = BesselJ(nu, z);
        var y = BesselY(nu, z);
        return j - new Complex<T>(T.Zero, T.One) * y;
    }
}

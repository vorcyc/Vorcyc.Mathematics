using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    /// <summary>
    /// Computes the Bessel function of the first kind, J_ν(x).
    /// A negative argument is accepted only for an integer order. Large positive arguments use an asymptotic expansion.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result.</typeparam>
    /// <param name="nu">Order ν.</param>
    /// <param name="x">Argument x.</param>
    /// <returns>Value of J_ν(x).</returns>
    public static T BesselJ<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(nu) || T.IsNaN(x))
            return T.NaN;
        if (x < T.Zero)
        {
            if (T.Abs(nu - T.Round(nu)) > N<T>(1e-12))
                return T.NaN;
            int nInt = int.CreateTruncating(T.Round(nu));
            return ((nInt & 1) == 0 ? T.One : -T.One) * BesselJ(nu, -x);
        }

        if (x == T.Zero)
            return nu == T.Zero ? T.One : nu > T.Zero ? T.Zero : T.NaN;
        if (x > N<T>(40))
            return BesselJLarge(nu, x);

        T half = x / N<T>(2);
        T term = T.Pow(half, nu) / Gamma(nu + T.One);
        if (T.IsNaN(term) || T.IsInfinity(term))
            return term;
        T sum = term;
        T xx = half * half;
        for (int k = 1; k < 80; k++)
        {
            term *= -xx / (N<T>(k) * (nu + N<T>(k)));
            sum += term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return sum;
    }

    /// <summary>
    /// Computes the Bessel function of the second kind, Y_ν(x).
    /// Negative arguments return NaN. Integer orders use a recurrence from Y_0 and Y_1.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result.</typeparam>
    /// <param name="nu">Order ν.</param>
    /// <param name="x">Argument x. The value must be nonnegative.</param>
    /// <returns>Value of Y_ν(x).</returns>
    public static T BesselY<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(nu) || T.IsNaN(x) || x < T.Zero)
            return T.NaN;
        if (x == T.Zero)
            return nu == T.Zero ? T.NegativeInfinity : T.NaN;
        if (T.IsPositiveInfinity(x))
            return T.Zero;
        if (x > N<T>(25))
            return BesselYLarge(nu, x);

        T nInt = T.Round(nu);
        if (T.Abs(nu - nInt) < N<T>(1e-12))
            return BesselYInt(int.CreateTruncating(nInt), x);
        T s = T.Sin(T.Pi * nu);
        if (T.Abs(s) < N<T>(1e-12))
            return BesselYInt(int.CreateTruncating(T.Round(nu)), x);
        return (BesselJ(nu, x) * T.Cos(T.Pi * nu) - BesselJ(-nu, x)) / s;
    }

    /// <summary>
    /// Computes the modified Bessel function of the first kind, I_ν(x).
    /// Order zero delegates to the modified Bessel function I_0. A negative argument is accepted only for an integer order.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result.</typeparam>
    /// <param name="nu">Order ν.</param>
    /// <param name="x">Argument x.</param>
    /// <returns>Value of I_ν(x).</returns>
    public static T BesselI<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(nu) || T.IsNaN(x))
            return T.NaN;
        if (nu == T.Zero)
            return I0(T.Abs(x));
        if (x < T.Zero)
        {
            if (T.Abs(nu - T.Round(nu)) > N<T>(1e-12))
                return T.NaN;
            int nInt = int.CreateTruncating(T.Round(nu));
            return ((nInt & 1) == 0 ? T.One : -T.One) * BesselI(nu, -x);
        }

        if (x == T.Zero)
            return nu == T.Zero ? T.One : T.Zero;

        T half = x / N<T>(2);
        T term = T.Pow(half, nu) / Gamma(nu + T.One);
        if (T.IsNaN(term) || T.IsInfinity(term))
            return term;
        T sum = term;
        T xx = half * half;
        for (int k = 1; k < 80; k++)
        {
            term *= xx / (N<T>(k) * (nu + N<T>(k)));
            sum += term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return sum;
    }

    /// <summary>
    /// Computes the modified Bessel function of the second kind, K_ν(x).
    /// Negative arguments return NaN. The order is taken in absolute value. Integer orders use a recurrence from K_0 and K_1.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result.</typeparam>
    /// <param name="nu">Order ν.</param>
    /// <param name="x">Argument x. The value must be nonnegative.</param>
    /// <returns>Value of K_ν(x).</returns>
    public static T BesselK<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(nu) || T.IsNaN(x) || x < T.Zero)
            return T.NaN;
        if (x == T.Zero)
            return T.PositiveInfinity;
        if (T.IsPositiveInfinity(x))
            return T.Zero;
        nu = T.Abs(nu);
        if (x > N<T>(15))
        {
            T z = T.One / x;
            T mu = N<T>(4) * nu * nu;
            T s = T.One + (mu - T.One) * z / N<T>(8) + (mu - T.One) * (mu - N<T>(9)) * z * z / N<T>(128);
            return T.Sqrt(T.Pi / (N<T>(2) * x)) * T.Exp(-x) * s;
        }

        T nInt = T.Round(nu);
        if (T.Abs(nu - nInt) < N<T>(1e-12))
            return BesselKInt(int.CreateTruncating(nInt), x);
        T sPi = T.Sin(T.Pi * nu);
        if (T.Abs(sPi) < N<T>(1e-12))
            return BesselKInt(int.CreateTruncating(T.Round(nu)), x);
        return (T.Pi * N<T>(0.5)) * (BesselI(-nu, x) - BesselI(nu, x)) / sPi;
    }

    static T BesselJLarge<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        BesselPhase(nu, x, out T p, out T q);
        T chi = x - (nu * N<T>(0.5) + N<T>(0.25)) * T.Pi;
        T scale = T.Sqrt(N<T>(2) / (T.Pi * x));
        return scale * (T.Cos(chi) * p - T.Sin(chi) * q);
    }

    static T BesselYLarge<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        BesselPhase(nu, x, out T p, out T q);
        T chi = x - (nu * N<T>(0.5) + N<T>(0.25)) * T.Pi;
        T scale = T.Sqrt(N<T>(2) / (T.Pi * x));
        return scale * (T.Sin(chi) * p + T.Cos(chi) * q);
    }

    static void BesselPhase<T>(T nu, T x, out T p, out T q) where T : IFloatingPointIeee754<T>
    {
        T mu = N<T>(4) * nu * nu;
        T term = T.One;
        p = T.One;
        q = T.Zero;
        T previous = T.One;
        for (int k = 1; k <= 16; k++)
        {
            term *= (mu - N<T>(2 * k - 1) * N<T>(2 * k - 1)) / (N<T>(k) * N<T>(8) * x);
            T mag = T.Abs(term);
            if (k > 2 && mag > previous)
                break;
            previous = mag;
            if ((k & 1) == 0)
                p += ((k / 2) & 1) == 0 ? term : -term;
            else
                q += ((k / 2) & 1) == 0 ? term : -term;
            if (mag < N<T>(1e-15))
                break;
        }
    }

    static T BesselYInt<T>(int n, T x) where T : IFloatingPointIeee754<T>
    {
        if (n < 0)
            return ((-n & 1) == 0 ? T.One : -T.One) * BesselYInt(-n, x);
        T y0 = BesselY0(x);
        if (n == 0)
            return y0;
        T y1 = BesselY1(x, y0);
        if (n == 1)
            return y1;
        T ym2 = y0;
        T ym1 = y1;
        for (int k = 1; k < n; k++)
        {
            T yn = (N<T>(2 * k) / x) * ym1 - ym2;
            ym2 = ym1;
            ym1 = yn;
        }

        return ym1;
    }

    static T BesselY0<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T j0 = BesselJ(T.Zero, x);
        T xx = (x * N<T>(0.5)) * (x * N<T>(0.5));
        T sum = T.Zero;
        T term = T.One;
        T harm = T.Zero;
        for (int m = 1; m < 80; m++)
        {
            harm += T.One / N<T>(m);
            term *= -xx / N<T>(m * m);
            sum += harm * term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return (N<T>(2) / T.Pi) * ((T.Log(x * N<T>(0.5)) + N<T>(0.5772156649015328606)) * j0 - sum);
    }

    static T BesselY1<T>(T x, T y0) where T : IFloatingPointIeee754<T>
    {
        T j0 = BesselJ(T.Zero, x);
        if (T.Abs(j0) > N<T>(1e-8))
            return (BesselJ(T.One, x) * y0 - N<T>(2) / (T.Pi * x)) / j0;
        T j1 = BesselJ(T.One, x);
        T xx = (x * N<T>(0.5)) * (x * N<T>(0.5));
        T sum = T.Zero;
        T term = T.One;
        T harm = T.Zero;
        for (int m = 1; m < 80; m++)
        {
            harm += T.One / N<T>(m);
            term *= -xx / N<T>(m * (m + 1));
            sum += (harm * N<T>(2) + T.One / N<T>(m + 1)) * term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return (N<T>(2) / T.Pi) * ((T.Log(x * N<T>(0.5)) + N<T>(0.5772156649015328606)) * j1 - T.One / x - N<T>(0.5) * x * sum);
    }

    static T BesselKInt<T>(int n, T x) where T : IFloatingPointIeee754<T>
    {
        n = Math.Abs(n);
        T k0 = BesselK0(x);
        if (n == 0)
            return k0;
        T i0 = BesselI(T.Zero, x);
        T k1 = T.Abs(i0) > N<T>(1e-30)
            ? (T.One / x - BesselI(T.One, x) * k0) / i0
            : T.Sqrt(T.Pi / (N<T>(2) * x)) * T.Exp(-x) * (T.One + N<T>(0.375) / x);
        if (n == 1)
            return k1;
        T km2 = k0;
        T km1 = k1;
        for (int k = 1; k < n; k++)
        {
            T kn = km2 + (N<T>(2 * k) / x) * km1;
            km2 = km1;
            km1 = kn;
        }

        return km1;
    }

    static T BesselK0<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T i0 = BesselI(T.Zero, x);
        T xx = (x * N<T>(0.5)) * (x * N<T>(0.5));
        T sum = T.Zero;
        T term = T.One;
        T harm = T.Zero;
        for (int m = 1; m < 80; m++)
        {
            harm += T.One / N<T>(m);
            term *= xx / N<T>(m * m);
            sum += harm * term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return -(T.Log(x * N<T>(0.5)) + N<T>(0.5772156649015328606)) * i0 + sum;
    }

    /// <summary>Computes the Struve function H_ν(x).</summary>
    public static T Struve<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(nu) || T.IsNaN(x))
            return T.NaN;
        if (x == T.Zero)
            return nu > N<T>(-1) ? T.Zero : T.NaN;
        if (x < T.Zero)
            return T.NaN;
        if (x > N<T>(12))
            return StruveAsymptotic(nu, x);
        return StruveSeries(nu, x);
    }

    /// <summary>Computes the Struve function H_ν(z) for a complex argument.</summary>
    public static Complex<T> Struve<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (z.Imaginary == T.Zero && z.Real >= T.Zero)
        {
            T real = Struve(nu, z.Real);
            return new Complex<T>(real, T.Zero);
        }

        return StruveSeries(nu, z);
    }

    static T StruveSeries<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        T half = x / N<T>(2);
        T term = T.Pow(half, nu + T.One) / (Gamma(N<T>(1.5)) * Gamma(nu + N<T>(1.5)));
        T sum = term;
        T xx = half * half;
        for (int k = 1; k < 80; k++)
        {
            term *= -xx / (N<T>(k + 0.5) * (nu + N<T>(k + 0.5)));
            sum += term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return sum;
    }

    static Complex<T> StruveSeries<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> half = z / new Complex<T>(N<T>(2), T.Zero);
        Complex<T> power = Complex<T>.Pow(half, new Complex<T>(nu + T.One, T.Zero));
        T scale = Gamma(N<T>(1.5)) * Gamma(nu + N<T>(1.5));
        Complex<T> term = power / new Complex<T>(scale, T.Zero);
        Complex<T> sum = term;
        Complex<T> xx = half * half;
        for (int k = 1; k < 80; k++)
        {
            T denom = N<T>(k + 0.5) * (nu + N<T>(k + 0.5));
            term *= -xx / new Complex<T>(denom, T.Zero);
            sum += term;
            if (term.Magnitude <= N<T>(1e-14) * (T.One + sum.Magnitude))
                break;
        }

        return sum;
    }

    static T StruveAsymptotic<T>(T nu, T x) where T : IFloatingPointIeee754<T>
    {
        T half = x / N<T>(2);
        T sum = T.Zero;
        T power = T.Pow(half, nu - T.One);
        for (int k = 0; k < 8; k++)
        {
            T numerator = Gamma(N<T>(k) + N<T>(0.5));
            T denominator = Gamma(nu + N<T>(0.5) - N<T>(k));
            if (T.IsInfinity(denominator) || denominator == T.Zero || T.IsNaN(denominator))
                break;
            sum += numerator / denominator * power;
            power /= half * half;
        }

        return BesselY(nu, x) + sum / N<T>(Math.PI);
    }
}

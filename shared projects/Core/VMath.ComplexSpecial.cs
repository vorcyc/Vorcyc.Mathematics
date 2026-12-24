using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    static Complex<T> C<T>(double real, double imag = 0)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new(N<T>(real), N<T>(imag));

    static T Mag<T>(Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => Complex<T>.Abs(z);

    static bool Bad<T>(Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => T.IsNaN(z.Real) || T.IsNaN(z.Imaginary) || T.IsInfinity(z.Real) || T.IsInfinity(z.Imaginary);

    static bool NonPositiveInteger<T>(Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => z.Imaginary == T.Zero && z.Real <= T.Zero && T.Abs(z.Real - T.Round(z.Real)) < N<T>(1e-10);

    /// <summary>
    /// Computes the complex logarithm of the gamma function by the Lanczos approximation.
    /// Arguments with a real part below 1/2 use the reflection formula. Nonpositive integers return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of log Γ(z).</returns>
    public static Complex<T> LogGamma<T>(Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(z) || NonPositiveInteger(z))
            return Complex<T>.NaN;
        if (z.Real < N<T>(0.5))
            return Complex<T>.Log(C<T>(Math.PI)) - Complex<T>.Log(Complex<T>.Sin(C<T>(Math.PI) * z)) - LogGamma(Complex<T>.One - z);

        z -= Complex<T>.One;
        Complex<T> x = C<T>(0.99999999999980993);
        T[] lanczos =
        [
            N<T>(676.5203681218851),
            N<T>(-1259.1392167224028),
            N<T>(771.32342877765313),
            N<T>(-176.61502916214059),
            N<T>(12.507343278686905),
            N<T>(-0.13857109526572012),
            N<T>(9.9843695780195716e-6),
            N<T>(1.5056327351493116e-7),
        ];
        for (int i = 0; i < lanczos.Length; i++)
            x += lanczos[i] / (z + N<T>(i + 1));
        Complex<T> t = z + N<T>(7.5);
        return N<T>(0.5) * Complex<T>.Log(C<T>(2 * Math.PI)) + (z + N<T>(0.5)) * Complex<T>.Log(t) - t + Complex<T>.Log(x);
    }

    /// <summary>
    /// Computes the complex digamma function ψ(z).
    /// The argument is shifted until its real part is at least 8, and an asymptotic expansion is then applied.
    /// Nonpositive integers return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of ψ(z).</returns>
    public static Complex<T> Digamma<T>(Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(z) || NonPositiveInteger(z))
            return Complex<T>.NaN;
        Complex<T> result = Complex<T>.Zero;
        int guard = 0;
        while (z.Real < N<T>(8) && guard++ < 64)
        {
            result -= Complex<T>.One / z;
            z += Complex<T>.One;
        }

        Complex<T> inv = Complex<T>.One / z;
        Complex<T> inv2 = inv * inv;
        result += Complex<T>.Log(z) - N<T>(0.5) * inv
            - inv2 * (N<T>(1.0 / 12)
                - inv2 * (N<T>(1.0 / 120)
                    - inv2 * (N<T>(1.0 / 252)
                        - inv2 * (N<T>(1.0 / 240)
                            - inv2 * N<T>(1.0 / 132)))));
        return result;
    }

    /// <summary>
    /// Computes the Riemann zeta function for a complex argument.
    /// Large real parts use the Dirichlet series, moderate real parts use the eta series, and smaller real parts use the functional equation.
    /// The pole at 1 returns positive infinity.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="s">Complex argument.</param>
    /// <returns>Value of ζ(s).</returns>
    public static Complex<T> Zeta<T>(Complex<T> s)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(s))
            return Complex<T>.NaN;
        if (Mag(s - Complex<T>.One) <= N<T>(1e-12))
            return new Complex<T>(T.PositiveInfinity, T.Zero);
        if (s.Real > N<T>(6))
            return Dirichlet(s);
        if (s.Real > N<T>(0.5))
            return Eta(s);
        Complex<T> chi = Complex<T>.Pow(C<T>(2), s) * Complex<T>.Pow(C<T>(Math.PI), s - Complex<T>.One) * Complex<T>.Sin(C<T>(Math.PI) * s / N<T>(2)) * Complex<T>.Exp(LogGamma(Complex<T>.One - s));
        return chi * Zeta(Complex<T>.One - s);
    }

    /// <summary>
    /// Computes a complex Airy function or its derivative.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="kind">Selector: 0 for Ai, 1 for Ai', 2 for Bi, and 3 for Bi'. Any other value returns NaN.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Selected complex Airy value.</returns>
    public static Complex<T> Airy<T>(int kind, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (kind < 0 || kind > 3 || Bad(z))
            return Complex<T>.NaN;
        AiryAll(z, out var ai, out var aip, out var bi, out var bip);
        return kind switch
        {
            0 => ai,
            1 => aip,
            2 => bi,
            3 => bip,
            _ => Complex<T>.NaN,
        };
    }

    /// <summary>
    /// Computes the Bessel function of the first kind for a real order and a complex argument.
    /// Large magnitudes use an asymptotic expansion. Smaller magnitudes use the power series.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order and of the real and imaginary parts.</typeparam>
    /// <param name="nu">Real order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of J_ν(z).</returns>
    public static Complex<T> BesselJ<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => Mag(z) > N<T>(40) ? BesselJAsymptotic(nu, z) : BesselSeries(nu, z, modified: false);

    /// <summary>
    /// Computes the Bessel function of the second kind for a real order and a complex argument.
    /// Integer orders use the integer-order expansion. A zero argument returns NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order and of the real and imaginary parts.</typeparam>
    /// <param name="nu">Real order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of Y_ν(z).</returns>
    public static Complex<T> BesselY<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(z) || z == Complex<T>.Zero)
            return Complex<T>.NaN;
        if (Mag(z) > N<T>(40))
            return BesselYAsymptotic(nu, z);
        T nearest = T.Round(nu);
        if (T.Abs(nu - nearest) < N<T>(1e-12))
            return BesselYInteger(int.CreateTruncating(nearest), z);
        Complex<T> s = Complex<T>.Sin(C<T>(Math.PI) * nu);
        if (Mag(s) < N<T>(1e-14))
            return Complex<T>.NaN;
        return (BesselJ(nu, z) * Complex<T>.Cos(C<T>(Math.PI) * nu) - BesselJ(-nu, z)) / s;
    }

    /// <summary>
    /// Computes the modified Bessel function of the first kind for a real order and a complex argument.
    /// Large magnitudes use an asymptotic expansion. Smaller magnitudes use the power series.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order and of the real and imaginary parts.</typeparam>
    /// <param name="nu">Real order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of I_ν(z).</returns>
    public static Complex<T> BesselI<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => Mag(z) > N<T>(40) ? BesselIAsymptotic(nu, z) : BesselSeries(nu, z, modified: true);

    /// <summary>
    /// Computes the modified Bessel function of the second kind for a real order and a complex argument.
    /// Integer orders use the integer-order expansion. A zero argument returns NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order and of the real and imaginary parts.</typeparam>
    /// <param name="nu">Real order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of K_ν(z).</returns>
    public static Complex<T> BesselK<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(z) || z == Complex<T>.Zero)
            return Complex<T>.NaN;
        if (Mag(z) > N<T>(40) && z.Real > T.Zero)
            return BesselKAsymptotic(T.Abs(nu), z);
        T nearest = T.Round(nu);
        if (T.Abs(nu - nearest) < N<T>(1e-12))
            return BesselKInteger(int.CreateTruncating(T.Abs(nearest)), z);
        Complex<T> s = Complex<T>.Sin(C<T>(Math.PI) * nu);
        if (Mag(s) < N<T>(1e-14))
            return Complex<T>.NaN;
        return C<T>(Math.PI / 2) * (BesselI(-nu, z) - BesselI(nu, z)) / s;
    }

    /// <summary>
    /// Computes the Bessel function of the first kind for a complex order and a complex argument, using the power series.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="nu">Complex order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of J_ν(z).</returns>
    public static Complex<T> BesselJ<T>(Complex<T> nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => BesselSeries(nu, z, false);

    /// <summary>
    /// Computes the Bessel function of the second kind for a complex order that is not an integer.
    /// An order close to an integer returns NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="nu">Complex order ν. The order must not be an integer.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of Y_ν(z).</returns>
    public static Complex<T> BesselY<T>(Complex<T> nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> sine = Complex<T>.Sin(C<T>(Math.PI) * nu);
        if (Mag(sine) < N<T>(1e-10))
            return Complex<T>.NaN;
        return (BesselJ(nu, z) * Complex<T>.Cos(C<T>(Math.PI) * nu) - BesselJ(-nu, z)) / sine;
    }

    /// <summary>
    /// Computes the modified Bessel function of the first kind for a complex order and a complex argument, using the power series.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="nu">Complex order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of I_ν(z).</returns>
    public static Complex<T> BesselI<T>(Complex<T> nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => BesselSeries(nu, z, true);

    /// <summary>
    /// Computes the modified Bessel function of the second kind for a complex order that is not an integer.
    /// An order close to an integer returns NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="nu">Complex order ν. The order must not be an integer.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of K_ν(z).</returns>
    public static Complex<T> BesselK<T>(Complex<T> nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> sine = Complex<T>.Sin(C<T>(Math.PI) * nu);
        if (Mag(sine) < N<T>(1e-10))
            return Complex<T>.NaN;
        return N<T>(0.5) * N<T>(Math.PI) * (BesselI(-nu, z) - BesselI(nu, z)) / sine;
    }

    /// <summary>
    /// Computes the Hankel function H_ν^(kind)(x) from Bessel J and Y.
    /// Kind 1 is J + iY. Kind 2 is J - iY.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order, the argument, and the result parts.</typeparam>
    /// <param name="kind">1 for the first kind, 2 for the second kind.</param>
    /// <param name="nu">Order ν.</param>
    /// <param name="x">Real argument.</param>
    /// <returns>Value of the Hankel function.</returns>
    public static Complex<T> BesselH<T>(int kind, T nu, T x)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T sign = HankelSign<T>(kind);
        return new Complex<T>(BesselJ(nu, x), sign * BesselY(nu, x));
    }

    /// <summary>
    /// Computes the Hankel function H_ν^(kind)(z) for a real order and a complex argument.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the order and the result parts.</typeparam>
    /// <param name="kind">1 for the first kind, 2 for the second kind.</param>
    /// <param name="nu">Real order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of the Hankel function.</returns>
    public static Complex<T> BesselH<T>(int kind, T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => CombineHankel(kind, BesselJ(nu, z), BesselY(nu, z));

    /// <summary>
    /// Computes the Hankel function H_ν^(kind)(z) for a complex order and a complex argument.
    /// An order close to an integer returns NaN, matching <see cref="BesselY{T}(Complex{T}, Complex{T})"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="kind">1 for the first kind, 2 for the second kind.</param>
    /// <param name="nu">Complex order ν.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of the Hankel function.</returns>
    public static Complex<T> BesselH<T>(int kind, Complex<T> nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => CombineHankel(kind, BesselJ(nu, z), BesselY(nu, z));

    static T HankelSign<T>(int kind)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>
    {
        if (kind == 1)
            return T.One;
        if (kind == 2)
            return -T.One;
        throw new ArgumentOutOfRangeException(nameof(kind), kind, "Hankel kind must be 1 or 2.");
    }

    static Complex<T> CombineHankel<T>(int kind, Complex<T> j, Complex<T> y)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var imaginaryUnit = new Complex<T>(T.Zero, HankelSign<T>(kind));
        return j + imaginaryUnit * y;
    }

    /// <summary>
    /// Computes the generalized hypergeometric function pFq(a; b; z).
    /// The cases 0F0, 1F0, 1F1, and 2F1 use dedicated evaluations. Other cases use the power series.
    /// A lower parameter that is a nonpositive integer returns NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="a">Upper parameters.</param>
    /// <param name="b">Lower parameters.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of the hypergeometric function, or NaN when the series does not converge in the supported region.</returns>
    public static Complex<T> Hypergeometric<T>(ReadOnlySpan<Complex<T>> a, ReadOnlySpan<Complex<T>> b, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(z))
            return Complex<T>.NaN;
        foreach (var parameter in b)
        {
            if (NonPositiveInteger(parameter))
                return Complex<T>.NaN;
        }

        if (a.Length == 1 && b.Length == 0)
            return Complex<T>.Pow(Complex<T>.One - z, -a[0]);
        if (a.Length == 0 && b.Length == 0)
            return Complex<T>.Exp(z);
        if (a.Length == 1 && b.Length == 1)
            return HyperM(a[0], b[0], z);
        if (a.Length == 2 && b.Length == 1)
            return HyperF21(a[0], a[1], b[0], z);
        if (a.Length > b.Length + 1 && z != Complex<T>.Zero)
            return Complex<T>.NaN;
        return HyperSeries(a, b, z, 200);
    }

    /// <summary>
    /// Computes the regularized lower incomplete gamma function P(a, x).
    /// Small magnitudes use the series. Larger magnitudes use one minus the upper incomplete gamma.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="x">Upper limit of the incomplete integral.</param>
    /// <param name="a">Shape parameter. A nonpositive integer returns NaN.</param>
    /// <returns>Value of P(a, x).</returns>
    public static Complex<T> GammaP<T>(Complex<T> x, Complex<T> a)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(x) || Bad(a) || NonPositiveInteger(a))
            return Complex<T>.NaN;
        if (x == Complex<T>.Zero)
            return Complex<T>.Zero;
        T limit = Mag(a) + N<T>(8);
        if (limit < N<T>(20))
            limit = N<T>(20);
        if (Mag(x) < limit)
        {
            Complex<T> term = Complex<T>.Exp(-x + a * Complex<T>.Log(x) - LogGamma(a + Complex<T>.One));
            Complex<T> sum = term;
            for (int n = 1; n < 200; n++)
            {
                term *= x / (a + N<T>(n));
                sum += term;
                if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(sum)))
                    return sum;
            }

            return sum;
        }

        Complex<T> upper = GammaQFraction(x, a);
        return T.IsNaN(upper.Real) ? Complex<T>.NaN : Complex<T>.One - upper;
    }

    /// <summary>
    /// Computes the regularized upper incomplete gamma function Q(a, x) as 1 - P(a, x).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="x">Upper limit of the incomplete integral.</param>
    /// <param name="a">Shape parameter. A nonpositive integer returns NaN.</param>
    /// <returns>Value of Q(a, x).</returns>
    public static Complex<T> GammaQ<T>(Complex<T> x, Complex<T> a)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> lower = GammaP(x, a);
        return T.IsNaN(lower.Real) ? Complex<T>.NaN : Complex<T>.One - lower;
    }

    /// <summary>
    /// Computes the regularized incomplete beta function I_x(a, b) by a continued fraction.
    /// Arguments with a nonpositive real part for a or b return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="x">Upper limit of the incomplete integral.</param>
    /// <param name="a">First shape parameter.</param>
    /// <param name="b">Second shape parameter.</param>
    /// <returns>Value of I_x(a, b).</returns>
    public static Complex<T> BetaI<T>(Complex<T> x, Complex<T> a, Complex<T> b)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(x) || Bad(a) || Bad(b) || a.Real <= T.Zero || b.Real <= T.Zero)
            return Complex<T>.NaN;
        if (x == Complex<T>.Zero)
            return Complex<T>.Zero;
        if (x == Complex<T>.One)
            return Complex<T>.One;
        if (Mag(Complex<T>.One - x) < Mag(x))
            return Complex<T>.One - BetaI(Complex<T>.One - x, b, a);
        Complex<T> logFront = a * Complex<T>.Log(x) + b * Complex<T>.Log(Complex<T>.One - x) - Complex<T>.Log(a) - (LogGamma(a) + LogGamma(b) - LogGamma(a + b));
        return Complex<T>.Exp(logFront) * BetaFraction(x, a, b);
    }

    /// <summary>
    /// Computes the complete elliptic integrals K(m) and E(m) for a complex parameter, using hypergeometric functions.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="m">Complex elliptic parameter m.</param>
    /// <param name="k">Complete elliptic integral of the first kind, K(m).</param>
    /// <param name="e">Complete elliptic integral of the second kind, E(m).</param>
    public static void Elliptic<T>(Complex<T> m, out Complex<T> k, out Complex<T> e)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        k = C<T>(Math.PI / 2) * Hypergeometric<T>([C<T>(0.5), C<T>(0.5)], [Complex<T>.One], m);
        e = C<T>(Math.PI / 2) * Hypergeometric<T>([C<T>(-0.5), C<T>(0.5)], [Complex<T>.One], m);
    }

    /// <summary>
    /// Computes the complex Jacobi elliptic functions sn, cn, and dn by the descending Landen transformation.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="u">Complex argument.</param>
    /// <param name="m">Complex elliptic parameter m.</param>
    /// <param name="sn">Jacobi elliptic sine sn(u, m).</param>
    /// <param name="cn">Jacobi elliptic cosine cn(u, m).</param>
    /// <param name="dn">Jacobi elliptic function dn(u, m).</param>
    /// <returns>True when the evaluation produced finite values.</returns>
    public static bool JacobiElliptic<T>(Complex<T> u, Complex<T> m, out Complex<T> sn, out Complex<T> cn, out Complex<T> dn)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        sn = cn = dn = Complex<T>.NaN;
        if (Bad(u) || Bad(m))
            return false;
        if (m == Complex<T>.Zero)
        {
            sn = Complex<T>.Sin(u);
            cn = Complex<T>.Cos(u);
            dn = Complex<T>.One;
            return true;
        }

        var a = new Complex<T>[9];
        var c = new Complex<T>[9];
        a[0] = Complex<T>.One;
        Complex<T> b = Complex<T>.Sqrt(Complex<T>.One - m);
        c[0] = Complex<T>.Sqrt(m);
        T twon = T.One;
        int i = 0;
        while (Mag(c[i]) > N<T>(1e-15) * Mag(a[i]) && i < 7)
        {
            Complex<T> ai = a[i];
            c[i + 1] = N<T>(0.5) * (ai - b);
            Complex<T> t = Complex<T>.Sqrt(ai * b);
            a[i + 1] = N<T>(0.5) * (ai + b);
            b = t;
            twon *= N<T>(2);
            i++;
            if (Bad(a[i]) || Bad(b))
                return false;
        }

        Complex<T> phi = twon * a[i] * u;
        while (i > 0)
        {
            Complex<T> s = c[i] * Complex<T>.Sin(phi) / a[i];
            phi = N<T>(0.5) * (Complex<T>.Asin(s) + phi);
            i--;
            if (Bad(phi))
                return false;
        }

        sn = Complex<T>.Sin(phi);
        cn = Complex<T>.Cos(phi);
        dn = Complex<T>.Sqrt(Complex<T>.One - m * sn * sn);
        return !Bad(sn) && !Bad(cn) && !Bad(dn);
    }

    /// <summary>
    /// Computes the associated Legendre function P_l^m(x) for a complex argument, with the Condon-Shortley phase.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="degree">Degree l. The value must be nonnegative.</param>
    /// <param name="order">Order m. The value must be between 0 and <paramref name="degree"/>.</param>
    /// <param name="x">Complex argument.</param>
    /// <returns>Value of P_l^m(x), or NaN when the degree or order is outside the supported range.</returns>
    public static Complex<T> Legendre<T>(int degree, int order, Complex<T> x)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (degree < 0 || order < 0 || order > degree || Bad(x))
            return Complex<T>.NaN;
        Complex<T> somx2 = Complex<T>.Sqrt((Complex<T>.One - x) * (Complex<T>.One + x));
        Complex<T> pmm = Complex<T>.One;
        for (int i = 1; i <= order; i++)
            pmm *= -N<T>(2 * i - 1) * somx2;
        if (degree == order)
            return pmm;
        Complex<T> pmmp1 = x * N<T>(2 * order + 1) * pmm;
        if (degree == order + 1)
            return pmmp1;
        Complex<T> previous = pmm;
        Complex<T> current = pmmp1;
        for (int ll = order + 2; ll <= degree; ll++)
        {
            Complex<T> next = (x * N<T>(2 * ll - 1) * current - N<T>(ll + order - 1) * previous) / N<T>(ll - order);
            previous = current;
            current = next;
        }

        return current;
    }

    /// <summary>
    /// Computes a complex branch of the Lambert W function.
    /// A nearly real argument first tries the corresponding real branch.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="branch">Branch index. Supported values are -2 through 2.</param>
    /// <param name="z">Complex argument.</param>
    /// <returns>Value of the selected branch, or NaN when the iteration does not satisfy W exp(W) = z.</returns>
    public static Complex<T> LambertW<T>(int branch, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (branch is < -2 or > 2)
            return Complex<T>.NaN;
        if (T.Abs(z.Imaginary) <= N<T>(1e-14) * (T.One + T.Abs(z.Real)))
        {
            T real = LambertW(branch, z.Real);
            if (!T.IsNaN(real))
                return new Complex<T>(real, T.Zero);
            if (branch != 0)
                return Complex<T>.NaN;
        }

        if (Mag(z) < N<T>(1e-14) && branch == 0)
            return Complex<T>.Zero;
        Complex<T> log = Complex<T>.Log(z) + new Complex<T>(T.Zero, N<T>(2) * T.Pi * N<T>(branch));
        if (Mag(log) < N<T>(1e-14))
            return Complex<T>.Zero;
        Complex<T> w = log - Complex<T>.Log(log);
        for (int iter = 0; iter < 40; iter++)
        {
            Complex<T> exp = Complex<T>.Exp(w);
            Complex<T> residual = w * exp - z;
            if (Mag(residual) <= N<T>(1e-12) * (T.One + Mag(z)))
                return w;
            Complex<T> denom = exp * (w + Complex<T>.One) - (w + N<T>(2)) * residual / (N<T>(2) * w + N<T>(2));
            if (Mag(denom) < N<T>(1e-14))
                break;
            w -= residual / denom;
            if (!T.IsFinite(w.Real) || !T.IsFinite(w.Imaginary))
                break;
        }

        Complex<T> check = w * Complex<T>.Exp(w) - z;
        return Mag(check) <= N<T>(1e-8) * (T.One + Mag(z)) ? w : Complex<T>.NaN;
    }

    /// <summary>
    /// Computes a complex incomplete elliptic integral along the segment from 0 to the amplitude.
    /// The integral is evaluated by Gauss-Legendre quadrature.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="phi">Complex amplitude.</param>
    /// <param name="parameter">Elliptic parameter m.</param>
    /// <param name="characteristic">Characteristic n, used when <paramref name="kind"/> is 3.</param>
    /// <param name="kind">Integral selector: 1 for F, 2 for E, and 3 for Π. Any other value returns NaN.</param>
    /// <returns>Value of the selected incomplete elliptic integral.</returns>
    public static Complex<T> EllipticComplex<T>(Complex<T> phi, Complex<T> parameter, Complex<T> characteristic, int kind)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (kind is < 1 or > 3)
            return Complex<T>.NaN;
        if (Mag(phi) < N<T>(1e-14))
            return Complex<T>.Zero;

        const int n = 24;
        var nodes = new T[n];
        var weights = new T[n];
        for (int i = 0; i < n; i++)
        {
            T x = T.Cos(T.Pi * N<T>(i + 0.75) / N<T>(n + 0.5));
            for (int iter = 0; iter < 40; iter++)
            {
                LegendreEval(n, x, out T value, out T slope);
                T step = value / slope;
                x -= step;
                if (T.Abs(step) < N<T>(1e-15))
                    break;
            }

            LegendreEval(n, x, out _, out T derivative);
            nodes[i] = x;
            weights[i] = N<T>(2) / ((T.One - x * x) * derivative * derivative);
        }

        Complex<T> sum = Complex<T>.Zero;
        for (int i = 0; i < n; i++)
        {
            T u = N<T>(0.5) * (nodes[i] + T.One);
            T weight = N<T>(0.5) * weights[i];
            Complex<T> sine = Complex<T>.Sin(phi * u);
            Complex<T> sine2 = sine * sine;
            Complex<T> root = Complex<T>.Sqrt(Complex<T>.One - parameter * sine2);
            if (Mag(root) < N<T>(1e-14))
                return Complex<T>.NaN;
            Complex<T> sample = kind switch
            {
                1 => phi / root,
                2 => phi * root,
                _ => phi / ((Complex<T>.One - characteristic * sine2) * root),
            };
            if (!T.IsFinite(sample.Real) || !T.IsFinite(sample.Imaginary))
                return Complex<T>.NaN;
            sum += weight * sample;
        }

        return sum;
    }

    static void LegendreEval<T>(int n, T x, out T value, out T derivative) where T : IFloatingPointIeee754<T>
    {
        T previous = T.One;
        T current = x;
        for (int k = 2; k <= n; k++)
        {
            T next = (N<T>(2 * k - 1) * x * current - N<T>(k - 1) * previous) / N<T>(k);
            previous = current;
            current = next;
        }

        value = current;
        derivative = N<T>(n) * (previous - x * current) / (T.One - x * x);
    }

    static Complex<T> Dirichlet<T>(Complex<T> s)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> sum = Complex<T>.Zero;
        for (int n = 1; n <= 40; n++)
            sum += Complex<T>.Exp(-s * Complex<T>.Log(C<T>(n)));
        return sum;
    }

    static Complex<T> Eta<T>(Complex<T> s)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> sum = Complex<T>.Zero;
        for (int n = 1; n <= 80; n++)
        {
            Complex<T> term = Complex<T>.Exp(-s * Complex<T>.Log(C<T>(n)));
            sum += (n & 1) == 1 ? term : -term;
        }

        return sum / (Complex<T>.One - Complex<T>.Pow(C<T>(2), Complex<T>.One - s));
    }

    static Complex<T> HyperM<T>(Complex<T> a, Complex<T> c, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (z.Real < T.Zero)
            return Complex<T>.Exp(z) * HyperSeries([c - a], [c], -z, 200);
        return HyperSeries([a], [c], z, 200);
    }

    static Complex<T> HyperF21<T>(Complex<T> a, Complex<T> b, Complex<T> c, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Mag(z) < N<T>(0.9))
            return HyperSeries([a, b], [c], z, 200);
        Complex<T> mapped = z / (z - Complex<T>.One);
        if (Mag(mapped) < N<T>(0.9))
            return Complex<T>.Pow(Complex<T>.One - z, -a) * HyperSeries([a, c - b], [c], mapped, 200);
        if (Mag(Complex<T>.One - z) < N<T>(0.9))
        {
            Complex<T> g1 = Complex<T>.Exp(LogGamma(c) + LogGamma(c - a - b) - LogGamma(c - a) - LogGamma(c - b));
            Complex<T> g2 = Complex<T>.Exp(LogGamma(c) + LogGamma(a + b - c) - LogGamma(a) - LogGamma(b));
            Complex<T> f1 = HyperSeries([a, b], [a + b - c + Complex<T>.One], Complex<T>.One - z, 200);
            Complex<T> f2 = HyperSeries([c - a, c - b], [c - a - b + Complex<T>.One], Complex<T>.One - z, 200);
            return g1 * f1 + g2 * Complex<T>.Pow(Complex<T>.One - z, c - a - b) * f2;
        }

        return Complex<T>.NaN;
    }

    static Complex<T> HyperSeries<T>(ReadOnlySpan<Complex<T>> a, ReadOnlySpan<Complex<T>> b, Complex<T> z, int limit)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (z == Complex<T>.Zero)
            return Complex<T>.One;
        Complex<T> term = Complex<T>.One;
        Complex<T> sum = Complex<T>.One;
        for (int k = 0; k < limit; k++)
        {
            Complex<T> factor = z / N<T>(k + 1);
            foreach (var parameter in a)
                factor *= parameter + N<T>(k);
            foreach (var parameter in b)
                factor /= parameter + N<T>(k);
            term *= factor;
            sum += term;
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(sum)))
                return sum;
            if (T.IsInfinity(Mag(sum)))
                return Complex<T>.NaN;
        }

        return Mag(term) <= N<T>(1e-8) * (T.One + Mag(sum)) ? sum : Complex<T>.NaN;
    }

    static Complex<T> BesselSeries<T>(Complex<T> nu, Complex<T> z, bool modified)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (Bad(nu) || Bad(z) || Mag(z) > N<T>(40))
            return Complex<T>.NaN;
        if (z == Complex<T>.Zero)
            return nu == Complex<T>.Zero ? Complex<T>.One : Complex<T>.NaN;
        Complex<T> logPref = nu * Complex<T>.Log(z / N<T>(2)) - LogGamma(nu + Complex<T>.One);
        if (Bad(logPref))
            return Complex<T>.NaN;
        Complex<T> term = Complex<T>.Exp(logPref);
        Complex<T> sum = term;
        Complex<T> sign = modified ? Complex<T>.One : -Complex<T>.One;
        for (int k = 1; k < 200; k++)
        {
            term *= sign * (z / N<T>(2)) * (z / N<T>(2)) / (N<T>(k) * (nu + N<T>(k)));
            sum += term;
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(sum)))
                break;
        }

        return sum;
    }

    static Complex<T> BesselSeries<T>(T nu, Complex<T> z, bool modified)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (T.IsNaN(nu) || Bad(z))
            return Complex<T>.NaN;
        if (z == Complex<T>.Zero)
            return nu == T.Zero ? Complex<T>.One : nu > T.Zero ? Complex<T>.Zero : Complex<T>.NaN;
        Complex<T> logPref = nu * Complex<T>.Log(z / N<T>(2)) - LogGamma(new Complex<T>(nu + T.One, T.Zero));
        if (Bad(logPref))
            return Complex<T>.NaN;
        Complex<T> term = Complex<T>.Exp(logPref);
        Complex<T> sum = term;
        T sign = modified ? T.One : -T.One;
        for (int k = 1; k < 200; k++)
        {
            term *= sign * (z / N<T>(2)) * (z / N<T>(2)) / (N<T>(k) * (nu + N<T>(k)));
            sum += term;
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(sum)))
                break;
        }

        return sum;
    }

    static Complex<T> BesselJAsymptotic<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (T.IsNaN(nu) || Bad(z) || z == Complex<T>.Zero)
            return Complex<T>.NaN;
        PhaseSeries(nu, z, out var p, out var q);
        Complex<T> chi = z - (nu * N<T>(0.5) + N<T>(0.25)) * N<T>(Math.PI);
        Complex<T> scale = Complex<T>.Sqrt(N<T>(2) / (N<T>(Math.PI) * z));
        return scale * (Complex<T>.Cos(chi) * p - Complex<T>.Sin(chi) * q);
    }

    static Complex<T> BesselYAsymptotic<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        PhaseSeries(nu, z, out var p, out var q);
        Complex<T> chi = z - (nu * N<T>(0.5) + N<T>(0.25)) * N<T>(Math.PI);
        Complex<T> scale = Complex<T>.Sqrt(N<T>(2) / (N<T>(Math.PI) * z));
        return scale * (Complex<T>.Sin(chi) * p + Complex<T>.Cos(chi) * q);
    }

    static Complex<T> BesselIAsymptotic<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (z.Real >= T.Zero)
            return Complex<T>.Exp(new Complex<T>(T.Zero, -nu * N<T>(Math.PI / 2))) * BesselJAsymptotic(nu, Complex<T>.ImaginaryOne * z);
        return Complex<T>.Exp(new Complex<T>(T.Zero, nu * N<T>(Math.PI / 2))) * BesselJAsymptotic(nu, -Complex<T>.ImaginaryOne * z);
    }

    static Complex<T> BesselKAsymptotic<T>(T nu, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T mu = N<T>(4) * nu * nu;
        Complex<T> term = Complex<T>.One;
        Complex<T> sum = Complex<T>.One;
        T previous = T.One;
        for (int k = 1; k <= 12; k++)
        {
            term *= (mu - N<T>(2 * k - 1) * N<T>(2 * k - 1)) / (N<T>(k) * N<T>(8) * z);
            if (k > 2 && Mag(term) > previous)
                break;
            previous = Mag(term);
            sum += term;
            if (Mag(term) < N<T>(1e-15))
                break;
        }

        return Complex<T>.Sqrt(N<T>(Math.PI) / (N<T>(2) * z)) * Complex<T>.Exp(-z) * sum;
    }

    static void PhaseSeries<T>(T nu, Complex<T> z, out Complex<T> p, out Complex<T> q)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T mu = N<T>(4) * nu * nu;
        Complex<T> term = Complex<T>.One;
        p = Complex<T>.One;
        q = Complex<T>.Zero;
        T previous = T.One;
        for (int k = 1; k <= 16; k++)
        {
            term *= (mu - N<T>(2 * k - 1) * N<T>(2 * k - 1)) / (N<T>(k) * N<T>(8) * z);
            if (k > 2 && Mag(term) > previous)
                break;
            previous = Mag(term);
            if ((k & 1) == 0)
                p += ((k / 2) & 1) == 0 ? term : -term;
            else
                q += ((k / 2) & 1) == 0 ? term : -term;
            if (Mag(term) < N<T>(1e-15))
                break;
        }
    }

    static Complex<T> BesselYInteger<T>(int n, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        n = Math.Abs(n);
        Complex<T> j = BesselJ(N<T>(n), z);
        Complex<T> sum = (N<T>(2) / N<T>(Math.PI)) * Complex<T>.Log(z / N<T>(2)) * j;
        for (int k = 0; k < n; k++)
        {
            Complex<T> logTerm = new Complex<T>(LogFactorial<T>(n - k - 1) - LogFactorial<T>(k), T.Zero) + N<T>(2 * k - n) * Complex<T>.Log(z / N<T>(2));
            sum -= Complex<T>.Exp(logTerm) / N<T>(Math.PI);
        }

        Complex<T> series = Complex<T>.Zero;
        Complex<T> term = Complex<T>.Exp(N<T>(n) * Complex<T>.Log(z / N<T>(2)) - new Complex<T>(LogFactorial<T>(n), T.Zero));
        for (int k = 0; k < 80; k++)
        {
            T weight = Digamma(N<T>(k + 1)) + Digamma(N<T>(k + n + 1));
            Complex<T> signed = (k & 1) == 0 ? term : -term;
            series += signed * weight;
            term *= (z / N<T>(2)) * (z / N<T>(2)) / (N<T>(k + 1) * N<T>(k + n + 1));
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(series)))
                break;
        }

        return sum - series / N<T>(Math.PI);
    }

    static Complex<T> BesselKInteger<T>(int n, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> i = BesselI(N<T>(n), z);
        Complex<T> front = N<T>(Math.Pow(-1, n)) * Complex<T>.Log(z / N<T>(2)) * i;
        Complex<T> series = Complex<T>.Zero;
        Complex<T> term = Complex<T>.Exp(N<T>(n) * Complex<T>.Log(z / N<T>(2)) - new Complex<T>(LogFactorial<T>(n), T.Zero));
        for (int k = 0; k < 80; k++)
        {
            T weight = Digamma(N<T>(k + 1)) + Digamma(N<T>(k + n + 1));
            series += term * weight;
            term *= (z / N<T>(2)) * (z / N<T>(2)) / (N<T>(k + 1) * N<T>(k + n + 1));
            if (Mag(term) <= N<T>(1e-15))
                break;
        }

        Complex<T> finite = n == 0 ? Complex<T>.Zero : FiniteK(n, z);
        return finite + front - N<T>(0.5) * series;
    }

    static Complex<T> FiniteK<T>(int n, Complex<T> z)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> sum = Complex<T>.Zero;
        for (int k = 0; k < n; k++)
        {
            Complex<T> logTerm = new Complex<T>(LogFactorial<T>(n - k - 1) - LogFactorial<T>(k), T.Zero) - N<T>(n - 2 * k) * Complex<T>.Log(z / N<T>(2));
            sum += Complex<T>.Exp(logTerm);
        }

        return N<T>(0.5) * N<T>(Math.Pow(-1, n - 1)) * sum;
    }

    static Complex<T> GammaQFraction<T>(Complex<T> x, Complex<T> a)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T tiny = N<T>(1e-30);
        Complex<T> b = x + Complex<T>.One - a;
        Complex<T> c = Complex<T>.One / tiny;
        Complex<T> d = Complex<T>.One / b;
        Complex<T> h = d;
        for (int i = 1; i <= 80; i++)
        {
            Complex<T> an = -N<T>(i) * (N<T>(i) - a);
            b += N<T>(2);
            d = an * d + b;
            if (Mag(d) < tiny) d = new Complex<T>(tiny, T.Zero);
            d = Complex<T>.One / d;
            c = b + an / c;
            if (Mag(c) < tiny) c = new Complex<T>(tiny, T.Zero);
            Complex<T> delta = c * d;
            h *= delta;
            if (Mag(delta - Complex<T>.One) < N<T>(1e-12))
                break;
        }

        return Complex<T>.Exp(-x + a * Complex<T>.Log(x) - LogGamma(a)) * h;
    }

    static Complex<T> BetaFraction<T>(Complex<T> x, Complex<T> a, Complex<T> b)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T tiny = N<T>(1e-30);
        Complex<T> c = Complex<T>.One;
        Complex<T> d = Complex<T>.One - (a + b) * x / (a + Complex<T>.One);
        if (Mag(d) < tiny) d = new Complex<T>(tiny, T.Zero);
        d = Complex<T>.One / d;
        Complex<T> h = d;
        for (int m = 1; m <= 80; m++)
        {
            int m2 = 2 * m;
            Complex<T> num = N<T>(m) * (b - N<T>(m)) * x / ((a + N<T>(m2 - 1)) * (a + N<T>(m2)));
            d = Complex<T>.One + num * d;
            if (Mag(d) < tiny) d = new Complex<T>(tiny, T.Zero);
            c = Complex<T>.One + num / c;
            if (Mag(c) < tiny) c = new Complex<T>(tiny, T.Zero);
            d = Complex<T>.One / d;
            h *= d * c;
            num = -(a + N<T>(m)) * (a + b + N<T>(m)) * x / ((a + N<T>(m2)) * (a + N<T>(m2 + 1)));
            d = Complex<T>.One + num * d;
            if (Mag(d) < tiny) d = new Complex<T>(tiny, T.Zero);
            c = Complex<T>.One + num / c;
            if (Mag(c) < tiny) c = new Complex<T>(tiny, T.Zero);
            d = Complex<T>.One / d;
            Complex<T> delta = d * c;
            h *= delta;
            if (Mag(delta - Complex<T>.One) < N<T>(1e-12))
                break;
        }

        return h;
    }

    static void AiryAll<T>(Complex<T> z, out Complex<T> ai, out Complex<T> aip, out Complex<T> bi, out Complex<T> bip)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T c1 = N<T>(0.35502805388781723926);
        T c2 = N<T>(0.25881940379280679841);
        if (z == Complex<T>.Zero)
        {
            T root0 = T.Sqrt(N<T>(3));
            ai = new Complex<T>(c1, T.Zero);
            aip = new Complex<T>(-c2, T.Zero);
            bi = new Complex<T>(root0 * c1, T.Zero);
            bip = new Complex<T>(root0 * c2, T.Zero);
            return;
        }

        if (Mag(z) > N<T>(12) || (z.Real < T.Zero && Mag(z) > N<T>(8)))
        {
            AiryAsymptotic(z, out ai, out aip, out bi, out bip);
            return;
        }

        Complex<T> z3 = z * z * z;
        Complex<T> f = Complex<T>.One;
        Complex<T> fp = Complex<T>.Zero;
        Complex<T> term = Complex<T>.One;
        for (int k = 0; k < 80; k++)
        {
            term *= z3 / (N<T>(3 * k + 2) * N<T>(3 * k + 3));
            f += term;
            fp += N<T>(3 * (k + 1)) * term / z;
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(f)))
                break;
        }

        Complex<T> g = z;
        Complex<T> gp = Complex<T>.One;
        term = z;
        for (int k = 0; k < 80; k++)
        {
            term *= z3 / (N<T>(3 * k + 3) * N<T>(3 * k + 4));
            g += term;
            gp += N<T>(3 * (k + 1) + 1) * term / z;
            if (Mag(term) <= N<T>(1e-15) * (T.One + Mag(g)))
                break;
        }

        T root = T.Sqrt(N<T>(3));
        ai = c1 * f - c2 * g;
        aip = c1 * fp - c2 * gp;
        bi = root * (c1 * f + c2 * g);
        bip = root * (c1 * fp + c2 * gp);
    }

    static void AiryAsymptotic<T>(Complex<T> z, out Complex<T> ai, out Complex<T> aip, out Complex<T> bi, out Complex<T> bip)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> root = Complex<T>.Sqrt(z);
        Complex<T> zeta = N<T>(2.0 / 3.0) * z * root;
        Complex<T> fourth = Complex<T>.Sqrt(root);
        Complex<T> scale = Complex<T>.One / (Complex<T>.Sqrt(C<T>(Math.PI)) * fourth);
        if (z.Real >= T.Zero)
        {
            Complex<T> sumA = AiryFactor(zeta, alternate: true);
            Complex<T> sumB = AiryFactor(zeta, alternate: false);
            ai = N<T>(0.5) * scale * Complex<T>.Exp(-zeta) * sumA;
            bi = scale * Complex<T>.Exp(zeta) * sumB;
            aip = -root * N<T>(0.5) * scale * Complex<T>.Exp(-zeta) * sumA;
            bip = root * scale * Complex<T>.Exp(zeta) * sumB;
            return;
        }

        Complex<T> positive = -z;
        Complex<T> posRoot = Complex<T>.Sqrt(positive);
        Complex<T> posZeta = N<T>(2.0 / 3.0) * positive * posRoot;
        Complex<T> posFourth = Complex<T>.Sqrt(posRoot);
        Complex<T> posScale = Complex<T>.One / (Complex<T>.Sqrt(C<T>(Math.PI)) * posFourth);
        AiryOscillatory(posZeta, out var p, out var q);
        Complex<T> theta = posZeta + N<T>(Math.PI / 4);
        ai = posScale * (Complex<T>.Sin(theta) * p - Complex<T>.Cos(theta) * q);
        bi = posScale * (Complex<T>.Cos(theta) * p + Complex<T>.Sin(theta) * q);
        aip = -posRoot * posScale * (Complex<T>.Cos(theta) * p + Complex<T>.Sin(theta) * q);
        bip = posRoot * posScale * (Complex<T>.Sin(theta) * p - Complex<T>.Cos(theta) * q);
    }

    static Complex<T> AiryFactor<T>(Complex<T> zeta, bool alternate)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> u = Complex<T>.One;
        Complex<T> sum = Complex<T>.One;
        T previous = T.One;
        for (int k = 1; k <= 10; k++)
        {
            u *= N<T>(6 * k - 1) * N<T>(6 * k - 5) / (N<T>(72 * k) * zeta);
            if (k > 2 && Mag(u) > previous)
                break;
            previous = Mag(u);
            Complex<T> term = alternate && (k & 1) == 1 ? -u : u;
            sum += term;
        }

        return sum;
    }

    static void AiryOscillatory<T>(Complex<T> zeta, out Complex<T> p, out Complex<T> q)
        where T : struct, INumberBase<T>, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> u = Complex<T>.One;
        p = Complex<T>.One;
        q = Complex<T>.Zero;
        T previous = T.One;
        for (int k = 1; k <= 10; k++)
        {
            u *= N<T>(6 * k - 1) * N<T>(6 * k - 5) / N<T>(72 * k);
            Complex<T> term = u / Complex<T>.Pow(zeta, N<T>(k));
            if (k > 2 && Mag(term) > previous)
                break;
            previous = Mag(term);
            Complex<T> sign = ((k / 2) & 1) == 0 ? Complex<T>.One : -Complex<T>.One;
            if ((k & 1) == 0) p += sign * term;
            else q += sign * term;
        }
    }

    static T LogFactorial<T>(int n) where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 2; i <= n; i++)
            sum += T.Log(N<T>(i));
        return sum;
    }
}

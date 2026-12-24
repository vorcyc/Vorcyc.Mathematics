using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics;

public static partial class VMath
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Computes the digamma function ψ(x), the logarithmic derivative of the gamma function.
    /// Nonpositive integers and non-finite arguments return NaN. Negative arguments use the reflection formula.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument of the digamma function.</param>
    /// <returns>Value of ψ(x).</returns>
    public static T Digamma<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(x) || T.IsInfinity(x))
            return T.NaN;
        if (x <= T.Zero && T.Abs(x - T.Round(x)) < N<T>(1e-12))
            return T.NaN;

        T result = T.Zero;
        if (x < T.Zero)
        {
            T reflect = T.Pi / T.Tan(T.Pi * x);
            if (T.IsNaN(reflect) || T.IsInfinity(reflect))
                return T.NaN;
            result = -reflect;
            x = T.One - x;
        }

        while (x < N<T>(8))
        {
            result -= T.One / x;
            x += T.One;
        }

        T inv = T.One / x;
        T inv2 = inv * inv;
        result += T.Log(x) - N<T>(0.5) * inv
            - inv2 * (N<T>(1.0 / 12)
                - inv2 * (N<T>(1.0 / 120)
                    - inv2 * (N<T>(1.0 / 252)
                        - inv2 * (N<T>(1.0 / 240)
                            - inv2 * N<T>(1.0 / 132)))));
        return result;
    }

    /// <summary>
    /// Computes the Riemann zeta function for a real argument, using the Dirichlet eta series.
    /// The pole at 1 returns positive infinity. Positive infinity returns 1.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="s">Real argument of the zeta function.</param>
    /// <returns>Value of ζ(s).</returns>
    public static T Zeta<T>(T s) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(s) || T.IsNegativeInfinity(s))
            return T.NaN;
        if (T.IsPositiveInfinity(s))
            return T.One;
        if (T.Abs(s - T.One) <= N<T>(1e-12))
            return T.PositiveInfinity;

        T factor = T.One / (T.One - T.Pow(N<T>(2), T.One - s));
        T sum = T.Zero;
        for (int n = 0; n <= 36; n++)
        {
            T inner = T.Zero;
            T binom = T.One;
            for (int k = 0; k <= n; k++)
            {
                if (k > 0)
                    binom *= N<T>(n - k + 1) / N<T>(k);
                T term = binom * T.Pow(N<T>(k + 1), -s);
                inner += (k & 1) == 0 ? term : -term;
            }

            sum += inner * T.Pow(N<T>(0.5), N<T>(n + 1));
        }

        return factor * sum;
    }

    /// <summary>
    /// Computes the polygamma function of the given order.
    /// Order 0 is the digamma function. Orders outside 0 through 8 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="order">Derivative order of the digamma function. Supported values are 0 through 8.</param>
    /// <param name="x">Argument of the polygamma function.</param>
    /// <returns>Value of the polygamma function.</returns>
    public static T Polygamma<T>(int order, T x) where T : IFloatingPointIeee754<T>
    {
        if (order < 0 || order > 8 || T.IsNaN(x) || T.IsInfinity(x))
            return T.NaN;
        if (order == 0)
            return Digamma(x);
        if (x <= T.Zero && T.Abs(x - T.Round(x)) <= N<T>(1e-12))
            return T.NaN;

        T carry = T.Zero;
        int guard = 0;
        while (x < N<T>(10) && guard++ < 10000)
        {
            T sign = (order & 1) == 0 ? T.One : -T.One;
            carry -= sign * Factorial<T>(order) / T.Pow(x, N<T>(order + 1));
            x += T.One;
        }

        if (x < N<T>(10))
            return T.NaN;
        return carry + PolygammaTail(order, x);
    }

    /// <summary>
    /// Computes the Hurwitz zeta function ζ(s, a).
    /// When a is 1, the result is the Riemann zeta function. The implemented series requires s greater than 1.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the result.</typeparam>
    /// <param name="s">Exponent argument. Values at or below 1 return NaN, except positive infinity, which returns 0.</param>
    /// <param name="a">Shift argument. The value must be positive.</param>
    /// <returns>Value of ζ(s, a).</returns>
    public static T HurwitzZeta<T>(T s, T a) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(s) || T.IsNaN(a) || !(a > T.Zero))
            return T.NaN;
        if (T.Abs(a - T.One) <= N<T>(1e-14))
            return Zeta(s);
        if (!(s > T.One) || T.IsInfinity(s))
            return T.IsPositiveInfinity(s) ? T.Zero : T.NaN;

        const int panels = 48;
        T sum = T.Zero;
        for (int k = 0; k < panels; k++)
            sum += T.Pow(N<T>(k) + a, -s);
        T x = N<T>(panels) + a;
        sum += T.Pow(x, T.One - s) / (s - T.One);
        sum += N<T>(0.5) * T.Pow(x, -s);
        sum += s / N<T>(12) * T.Pow(x, -s - T.One);
        return sum;
    }

    /// <summary>
    /// Computes the exponential integral E1(x).
    /// A negative argument uses the branch whose imaginary part is π. Zero and negative infinity return positive infinity.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result parts.</typeparam>
    /// <param name="x">Argument of the exponential integral.</param>
    /// <param name="real">Real part of E1(x).</param>
    /// <param name="imag">Imaginary part of E1(x). The value is zero for a positive argument.</param>
    public static void ExpInt<T>(T x, out T real, out T imag) where T : IFloatingPointIeee754<T>
    {
        real = T.NaN;
        imag = T.Zero;
        if (T.IsNaN(x))
            return;
        if (x == T.Zero || T.IsNegativeInfinity(x))
        {
            real = T.PositiveInfinity;
            return;
        }

        if (T.IsPositiveInfinity(x))
        {
            real = T.Zero;
            return;
        }

        if (x > T.Zero)
        {
            real = x < N<T>(2) ? ExpIntSeries(x) : ExpIntFraction(x);
            return;
        }

        T u = -x;
        T term = u;
        T sum = term;
        for (int n = 2; n <= 200; n++)
        {
            term *= u / N<T>(n);
            sum += term / N<T>(n);
            if (T.Abs(term / N<T>(n)) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        real = -(N<T>(0.5772156649015328606) + T.Log(u) + sum);
        imag = T.Pi;
    }

    /// <summary>
    /// Computes the complete elliptic integrals K(m) and E(m) by the arithmetic-geometric mean.
    /// The parameter m is the square of the modulus and must lie in [0, 1]. Values outside that range return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the parameter and the integrals.</typeparam>
    /// <param name="m">Elliptic parameter m, in the closed interval [0, 1].</param>
    /// <param name="k">Complete elliptic integral of the first kind, K(m).</param>
    /// <param name="e">Complete elliptic integral of the second kind, E(m).</param>
    public static void Elliptic<T>(T m, out T k, out T e) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(m) || m < T.Zero || m > T.One)
        {
            k = T.NaN;
            e = T.NaN;
            return;
        }

        if (m == T.Zero)
        {
            k = T.Pi / N<T>(2);
            e = k;
            return;
        }

        if (m == T.One)
        {
            k = T.PositiveInfinity;
            e = T.One;
            return;
        }

        T a = T.One;
        T b = T.Sqrt(T.One - m);
        T c = T.Sqrt(m);
        T sum = T.Zero;
        T two = T.One;
        for (int n = 0; n < 40; n++)
        {
            sum += two * c * c;
            two *= N<T>(2);
            T nextA = N<T>(0.5) * (a + b);
            T nextB = T.Sqrt(a * b);
            c = N<T>(0.5) * (a - b);
            a = nextA;
            b = nextB;
            if (T.Abs(c) <= N<T>(1e-15) * a)
                break;
        }

        k = T.Pi / (N<T>(2) * a);
        e = k * (T.One - N<T>(0.5) * sum);
    }

    /// <summary>
    /// Computes an Airy function or its derivative.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="kind">Selector: 0 for Ai, 1 for Ai', 2 for Bi, and 3 for Bi'. Any other value returns NaN.</param>
    /// <param name="x">Argument of the Airy function.</param>
    /// <returns>Selected Airy value.</returns>
    public static T Airy<T>(int kind, T x) where T : IFloatingPointIeee754<T>
    {
        AiryAll(x, out T ai, out T aip, out T bi, out T bip);
        return kind switch
        {
            0 => ai,
            1 => aip,
            2 => bi,
            3 => bip,
            _ => T.NaN,
        };
    }

    /// <summary>
    /// Computes the associated Legendre function P_l^m(x) with the Condon-Shortley phase.
    /// The argument must lie in [-1, 1], and the order must be between 0 and the degree.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="degree">Degree l. The value must be nonnegative.</param>
    /// <param name="order">Order m. The value must be between 0 and <paramref name="degree"/>.</param>
    /// <param name="x">Argument in the closed interval [-1, 1].</param>
    /// <returns>Value of P_l^m(x), or NaN when the arguments are outside the supported range.</returns>
    public static T Legendre<T>(int degree, int order, T x) where T : IFloatingPointIeee754<T>
    {
        if (degree < 0 || order < 0 || order > degree || T.IsNaN(x) || x < -T.One || x > T.One)
            return T.NaN;
        T somx2 = T.Sqrt((T.One - x) * (T.One + x));
        T pmm = T.One;
        for (int i = 1; i <= order; i++)
            pmm *= -N<T>(2 * i - 1) * somx2;
        if (degree == order)
            return pmm;
        T pmmp1 = x * N<T>(2 * order + 1) * pmm;
        if (degree == order + 1)
            return pmmp1;
        T previous = pmm;
        T current = pmmp1;
        for (int ll = order + 2; ll <= degree; ll++)
        {
            T next = (x * N<T>(2 * ll - 1) * current - N<T>(ll + order - 1) * previous) / N<T>(ll - order);
            previous = current;
            current = next;
        }

        return current;
    }

    /// <summary>
    /// Computes the Jacobi elliptic functions sn, cn, and dn by the descending Landen transformation.
    /// The parameter m must lie in [0, 1]. Arguments outside the supported range leave the outputs as NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the results.</typeparam>
    /// <param name="u">Argument of the Jacobi functions.</param>
    /// <param name="m">Elliptic parameter m, in the closed interval [0, 1].</param>
    /// <param name="sn">Jacobi elliptic sine sn(u, m).</param>
    /// <param name="cn">Jacobi elliptic cosine cn(u, m).</param>
    /// <param name="dn">Jacobi elliptic function dn(u, m).</param>
    public static void JacobiElliptic<T>(T u, T m, out T sn, out T cn, out T dn) where T : IFloatingPointIeee754<T>
    {
        sn = cn = dn = T.NaN;
        if (T.IsNaN(u) || T.IsNaN(m) || T.IsInfinity(u) || m < T.Zero || m > T.One)
            return;
        if (m == T.Zero)
        {
            sn = T.Sin(u);
            cn = T.Cos(u);
            dn = T.One;
            return;
        }

        if (m == T.One)
        {
            sn = T.Tanh(u);
            T sech = T.One / T.Cosh(u);
            cn = sech;
            dn = sech;
            return;
        }

        var a = new T[9];
        var c = new T[9];
        a[0] = T.One;
        T b = T.Sqrt(T.One - m);
        c[0] = T.Sqrt(m);
        T twon = T.One;
        int i = 0;
        T tol = T.Epsilon;
        while (T.Abs(c[i]) > tol * T.Abs(a[i]) && i < 7)
        {
            T ai = a[i];
            c[i + 1] = N<T>(0.5) * (ai - b);
            T t = T.Sqrt(ai * b);
            a[i + 1] = N<T>(0.5) * (ai + b);
            b = t;
            twon *= N<T>(2);
            i++;
        }

        T phi = twon * a[i] * u;
        while (i > 0)
        {
            T s = c[i] * T.Sin(phi) / a[i];
            if (s > T.One) s = T.One;
            else if (s < -T.One) s = -T.One;
            phi = N<T>(0.5) * (T.Asin(s) + phi);
            i--;
        }

        sn = T.Sin(phi);
        cn = T.Cos(phi);
        T dnsq = T.One - m * sn * sn;
        dn = dnsq <= T.Zero ? T.Zero : T.Sqrt(dnsq);
    }

    /// <summary>
    /// Computes the Fresnel integrals C(x) and S(x).
    /// Small arguments use a power series, and larger arguments use an asymptotic expansion. The integrals are odd functions.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the integrals.</typeparam>
    /// <param name="x">Argument of the Fresnel integrals.</param>
    /// <param name="c">Fresnel cosine integral C(x).</param>
    /// <param name="s">Fresnel sine integral S(x).</param>
    public static void Fresnel<T>(T x, out T c, out T s) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(x) || T.IsInfinity(x))
        {
            c = T.IsInfinity(x) ? (x > T.Zero ? N<T>(0.5) : N<T>(-0.5)) : T.NaN;
            s = c;
            return;
        }

        if (x == T.Zero)
        {
            c = T.Zero;
            s = T.Zero;
            return;
        }

        T sign = x < T.Zero ? -T.One : T.One;
        T ax = T.Abs(x);
        if (ax < N<T>(4))
            FresnelSeries(ax, out c, out s);
        else
            FresnelAsymptotic(ax, out c, out s);
        c *= sign;
        s *= sign;
    }

    /// <summary>
    /// Computes the real polylogarithm Li_s(z) of positive integer order on the interval [-1, 1].
    /// Order 1 is -log(1 - z). The value at z = 1 is the Riemann zeta function of the order, or positive infinity when the order is 1.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="order">Positive integer order s.</param>
    /// <param name="z">Argument in the closed interval [-1, 1].</param>
    /// <returns>Value of Li_s(z), or NaN when the arguments are outside the supported range.</returns>
    public static T Polylog<T>(int order, T z) where T : IFloatingPointIeee754<T>
    {
        if (order < 1 || T.IsNaN(z) || z > T.One || z < -T.One)
            return T.NaN;
        if (T.Abs(z - T.One) <= N<T>(1e-15))
            return order == 1 ? T.PositiveInfinity : Zeta(N<T>(order));
        if (order == 1)
            return -T.Log(T.One - z);

        T sum = T.Zero;
        T power = T.One;
        for (int k = 1; k <= 200; k++)
        {
            power *= z;
            T term = power / T.Pow(N<T>(k), N<T>(order));
            sum += term;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return sum;
    }

    /// <summary>
    /// Computes the Laguerre polynomial L_n(x), or the generalized Laguerre polynomial L_n^(α)(x) when alpha is nonzero.
    /// Degrees outside 0 through 180 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="n">Polynomial degree.</param>
    /// <param name="x">Argument of the polynomial.</param>
    /// <param name="alpha">Generalized Laguerre parameter α. The default value 0 gives the ordinary Laguerre polynomial.</param>
    /// <returns>Value of the Laguerre polynomial.</returns>
    public static T Laguerre<T>(int n, T x, T alpha = default) where T : IFloatingPointIeee754<T>
    {
        if (n < 0 || n > 180 || T.IsNaN(x) || T.IsNaN(alpha))
            return T.NaN;
        T prev = T.One;
        if (n == 0)
            return prev;
        T curr = T.One + alpha - x;
        for (int k = 1; k < n; k++)
        {
            T next = ((N<T>(2 * k + 1) + alpha - x) * curr - (N<T>(k) + alpha) * prev) / N<T>(k + 1);
            prev = curr;
            curr = next;
        }

        return curr;
    }

    /// <summary>
    /// Computes the physicist Hermite polynomial H_n(x).
    /// Degrees outside 0 through 180 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="n">Polynomial degree.</param>
    /// <param name="x">Argument of the polynomial.</param>
    /// <returns>Value of H_n(x).</returns>
    public static T Hermite<T>(int n, T x) where T : IFloatingPointIeee754<T>
    {
        if (n < 0 || n > 180 || T.IsNaN(x))
            return T.NaN;
        T prev = T.One;
        if (n == 0)
            return prev;
        T curr = N<T>(2) * x;
        for (int k = 1; k < n; k++)
        {
            T next = N<T>(2) * x * curr - N<T>(2 * k) * prev;
            prev = curr;
            curr = next;
        }

        return curr;
    }

    /// <summary>
    /// Computes the Jacobi polynomial P_n^(α, β)(x) by recurrence.
    /// Degrees outside 0 through 180 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the result.</typeparam>
    /// <param name="n">Polynomial degree.</param>
    /// <param name="alpha">Jacobi parameter α.</param>
    /// <param name="beta">Jacobi parameter β.</param>
    /// <param name="x">Argument of the polynomial.</param>
    /// <returns>Value of the Jacobi polynomial.</returns>
    public static T JacobiPolynomial<T>(int n, T alpha, T beta, T x) where T : IFloatingPointIeee754<T>
    {
        if (n < 0 || n > 180 || T.IsNaN(alpha) || T.IsNaN(beta) || T.IsNaN(x))
            return T.NaN;
        T prev = T.One;
        if (n == 0)
            return prev;
        T curr = N<T>(0.5) * (alpha - beta) + N<T>(0.5) * (alpha + beta + N<T>(2)) * x;
        for (int k = 1; k < n; k++)
        {
            T a1 = N<T>(2) * N<T>(k + 1) * (N<T>(k) + alpha + beta + T.One) * (N<T>(2 * k) + alpha + beta);
            T span = N<T>(2 * k) + alpha + beta;
            T a2 = (span + T.One) * (span * (span + N<T>(2)) * x + alpha * alpha - beta * beta);
            T a3 = N<T>(2) * (N<T>(k) + alpha) * (N<T>(k) + beta) * (span + N<T>(2));
            if (T.Abs(a1) <= N<T>(1e-14) * (T.One + T.Abs(a2) + T.Abs(a3)))
                return T.NaN;
            T next = (a2 * curr - a3 * prev) / a1;
            prev = curr;
            curr = next;
        }

        return curr;
    }

    /// <summary>
    /// Computes the principal branch of the Lambert W function, W_0(x).
    /// Arguments below -1/e return NaN. The value satisfies W exp(W) = x.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="x">Argument of the Lambert W function.</param>
    /// <returns>Principal value W_0(x).</returns>
    public static T LambertW<T>(T x) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(x) || x < N<T>(-0.36787944117144232))
            return T.NaN;
        if (x == T.Zero)
            return T.Zero;
        if (T.IsPositiveInfinity(x))
            return T.PositiveInfinity;
        T w = x < T.Zero
            ? -T.One + T.Sqrt(N<T>(2) * (T.E * x + T.One))
            : x < N<T>(3) ? T.Log(T.One + x) : T.Log(x) - T.Log(T.Log(x));
        for (int iter = 0; iter < 30; iter++)
        {
            T exp = T.Exp(w);
            T residual = w * exp - x;
            T denom = exp * (w + T.One) - (w + N<T>(2)) * residual / (N<T>(2) * w + N<T>(2));
            if (T.Abs(denom) < N<T>(1e-14))
                break;
            w -= residual / denom;
            if (T.Abs(residual) <= N<T>(1e-14) * (T.One + T.Abs(x)))
                break;
        }

        return w;
    }

    /// <summary>
    /// Computes a real branch of the Lambert W function.
    /// Branch 0 is the principal branch. Branch -1 is the lower real branch on [-1/e, 0).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="branch">Branch index. Supported values are 0 and -1.</param>
    /// <param name="x">Argument of the Lambert W function.</param>
    /// <returns>Value of the selected real branch, or NaN when the branch or argument is unsupported.</returns>
    public static T LambertW<T>(int branch, T x) where T : IFloatingPointIeee754<T>
    {
        if (branch == 0)
            return LambertW(x);
        if (branch != -1 || T.IsNaN(x))
            return T.NaN;
        T branchPoint = -T.Exp(-T.One);
        if (x == T.Zero)
            return T.NegativeInfinity;
        if (x > T.Zero || x < branchPoint - N<T>(1e-15))
            return T.NaN;
        if (x <= branchPoint + N<T>(1e-15))
            return -T.One;
        T w = x < N<T>(-0.25)
            ? -T.One - T.Sqrt(N<T>(2) * (T.E * x + T.One))
            : LambertBranchGuess(x);
        for (int iter = 0; iter < 40; iter++)
        {
            T exp = T.Exp(w);
            T residual = w * exp - x;
            T denom = exp * (w + T.One) - (w + N<T>(2)) * residual / (N<T>(2) * w + N<T>(2));
            if (T.Abs(denom) < N<T>(1e-14))
                break;
            T step = residual / denom;
            w -= step;
            if (w > -T.One)
                w = -T.One - T.Abs(step);
            if (T.Abs(residual) <= N<T>(1e-14) * (T.One + T.Abs(x)))
                break;
        }

        return w <= -T.One ? w : T.NaN;
    }

    /// <summary>
    /// Computes the Chebyshev polynomial of the first kind, T_n(x).
    /// Degrees outside 0 through 180 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="degree">Polynomial degree n.</param>
    /// <param name="x">Argument of the polynomial.</param>
    /// <returns>Value of T_n(x).</returns>
    public static T ChebyshevT<T>(int degree, T x) where T : IFloatingPointIeee754<T>
    {
        if (degree < 0 || degree > 180 || T.IsNaN(x))
            return T.NaN;
        T previous = T.One;
        T current = x;
        if (degree == 0)
            return previous;
        for (int k = 1; k < degree; k++)
        {
            T next = N<T>(2) * x * current - previous;
            previous = current;
            current = next;
        }

        return current;
    }

    /// <summary>
    /// Computes the Chebyshev polynomial of the second kind, U_n(x).
    /// Degrees outside 0 through 180 return NaN.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the argument and the result.</typeparam>
    /// <param name="degree">Polynomial degree n.</param>
    /// <param name="x">Argument of the polynomial.</param>
    /// <returns>Value of U_n(x).</returns>
    public static T ChebyshevU<T>(int degree, T x) where T : IFloatingPointIeee754<T>
    {
        if (degree < 0 || degree > 180 || T.IsNaN(x))
            return T.NaN;
        T previous = T.One;
        T current = N<T>(2) * x;
        if (degree == 0)
            return previous;
        for (int k = 1; k < degree; k++)
        {
            T next = N<T>(2) * x * current - previous;
            previous = current;
            current = next;
        }

        return current;
    }

    /// <summary>
    /// Computes the incomplete elliptic integral of the first kind, F(φ, m).
    /// The amplitude φ must lie in [0, π/2], and the parameter m must lie in [0, 1].
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the result.</typeparam>
    /// <param name="phi">Amplitude φ, in radians.</param>
    /// <param name="m">Elliptic parameter m, in the closed interval [0, 1].</param>
    /// <returns>Value of F(φ, m), or NaN when the arguments are outside the supported range.</returns>
    public static T EllipticF<T>(T phi, T m) where T : IFloatingPointIeee754<T>
        => EllipticIncomplete(phi, m, T.Zero, first: true);

    /// <summary>
    /// Computes the incomplete elliptic integral of the second kind, E(φ, m).
    /// The amplitude φ must lie in [0, π/2], and the parameter m must lie in [0, 1].
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the result.</typeparam>
    /// <param name="phi">Amplitude φ, in radians.</param>
    /// <param name="m">Elliptic parameter m, in the closed interval [0, 1].</param>
    /// <returns>Value of E(φ, m), or NaN when the arguments are outside the supported range.</returns>
    public static T EllipticE<T>(T phi, T m) where T : IFloatingPointIeee754<T>
        => EllipticIncomplete(phi, m, T.Zero, first: false);

    /// <summary>
    /// Computes the incomplete elliptic integral of the third kind, Π(n, φ, m).
    /// The amplitude φ must lie in [0, π/2], and the parameter m must lie in [0, 1].
    /// </summary>
    /// <typeparam name="T">Floating-point type of the arguments and the result.</typeparam>
    /// <param name="characteristic">Characteristic n of the third-kind integral.</param>
    /// <param name="phi">Amplitude φ, in radians.</param>
    /// <param name="m">Elliptic parameter m, in the closed interval [0, 1].</param>
    /// <returns>Value of Π(n, φ, m), or NaN when the arguments are outside the supported range.</returns>
    public static T EllipticPi<T>(T characteristic, T phi, T m) where T : IFloatingPointIeee754<T>
        => EllipticIncomplete(phi, m, characteristic, first: true);

    /// <summary>
    /// Angular Mathieu cosine ce_r(z, q) for an integer order. The Fourier coefficients come from the truncated symmetric tridiagonal matrix.
    /// At q = 0 the order-one function is cos(z), and the order-zero function is the constant 1/√2.
    /// </summary>
    public static T MathieuC<T>(int order, T q, T z) where T : struct, IFloatingPointIeee754<T>
        => MathieuValue(order, q, z, sine: false);

    /// <summary>
    /// Angular Mathieu sine se_r(z, q) for a positive integer order. The Fourier coefficients come from the truncated symmetric tridiagonal matrix.
    /// At q = 0 the order-one function is sin(z).
    /// </summary>
    public static T MathieuS<T>(int order, T q, T z) where T : struct, IFloatingPointIeee754<T>
        => MathieuValue(order, q, z, sine: true);

    static T MathieuValue<T>(int order, T q, T z, bool sine) where T : struct, IFloatingPointIeee754<T>
    {
        if (order < 0 || (sine && order < 1) || !T.IsFinite(q) || !T.IsFinite(z))
            return T.NaN;
        const int terms = 12;
        bool even = order % 2 == 0;
        int harmonic = sine
            ? (even ? (order - 2) / 2 : (order - 1) / 2)
            : (even ? order / 2 : (order - 1) / 2);
        if (harmonic < 0 || harmonic >= terms)
            return T.NaN;
        var matrix = new Matrix<T>(terms, terms);
        for (int index = 0; index < terms; index++)
        {
            int frequency = sine
                ? (even ? 2 * index + 2 : 2 * index + 1)
                : (even ? 2 * index : 2 * index + 1);
            matrix[index, index] = N<T>(frequency * frequency);
            if (index + 1 >= terms)
                continue;
            T coupling = q;
            if (!sine && even && index == 0)
                coupling *= N<T>(Math.Sqrt(2));
            matrix[index, index + 1] = coupling;
            matrix[index + 1, index] = coupling;
        }

        if (!even)
            matrix[0, 0] += sine ? -q : q;
        var factors = MatrixDecomposition.SymmetricEigendecomposition(matrix);
        int column = 0;
        T target = N<T>(order * order);
        T best = T.Abs(factors.Eigenvalues[0] - target);
        for (int index = 1; index < terms; index++)
        {
            T distance = T.Abs(factors.Eigenvalues[index] - target);
            if (distance < best)
            {
                best = distance;
                column = index;
            }
        }

        T leading = factors.Eigenvectors[harmonic, column];
        T sign = leading < T.Zero ? -T.One : T.One;
        T value = T.Zero;
        for (int index = 0; index < terms; index++)
        {
            T coefficient = sign * factors.Eigenvectors[index, column];
            if (!sine && even && index == 0)
            {
                value += coefficient / N<T>(Math.Sqrt(2));
                continue;
            }

            int frequency = sine
                ? (even ? 2 * index + 2 : 2 * index + 1)
                : (even ? 2 * index : 2 * index + 1);
            T angle = N<T>(frequency) * z;
            value += coefficient * (sine ? T.Sin(angle) : T.Cos(angle));
        }

        return value;
    }

    /// <summary>
    /// Evaluates a scalar function on each element.
    /// Independent elements follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the values.</typeparam>
    /// <param name="values">Input values.</param>
    /// <param name="function">Function applied to each element.</param>
    /// <param name="context">Execution policy for independent elements. Null uses the ambient context.</param>
    /// <returns>Function values, one per input element.</returns>
    public static T[] Map<T>(ReadOnlySpan<T> values, Func<T, T> function, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(function);
        var source = values.ToArray();
        var result = new T[source.Length];
        ComputingContextExecution.ForEach(context, 0, source.Length, i => result[i] = function(source[i]), workPerItem: 32);
        return result;
    }

    static T Factorial<T>(int n) where T : IFloatingPointIeee754<T>
    {
        T v = T.One;
        for (int i = 2; i <= n; i++)
            v *= N<T>(i);
        return v;
    }

    static T PolygammaTail<T>(int order, T x) where T : IFloatingPointIeee754<T>
    {
        T sign = (order & 1) == 0 ? -T.One : T.One;
        int m = order;
        T lead = Factorial<T>(m - 1) / T.Pow(x, N<T>(m));
        T half = Factorial<T>(m) / (N<T>(2) * T.Pow(x, N<T>(m + 1)));
        T bernoulli = T.Zero;
        T[] b = [N<T>(1.0 / 6), N<T>(-1.0 / 30), N<T>(1.0 / 42), N<T>(-1.0 / 30)];
        int[] fact2 = [2, 24, 720, 40320];
        for (int k = 1; k <= 4; k++)
        {
            T rising = Factorial<T>(m + 2 * k - 1) / Factorial<T>(m - 1);
            bernoulli += b[k - 1] * rising / N<T>(fact2[k - 1]) / T.Pow(x, N<T>(m + 2 * k));
        }

        return sign * (lead + half + bernoulli * Factorial<T>(m - 1));
    }

    static T ExpIntSeries<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T term = x;
        T sum = term;
        for (int n = 2; n <= 200; n++)
        {
            term *= -x / N<T>(n);
            T add = term / N<T>(n);
            sum += add;
            if (T.Abs(add) <= N<T>(1e-16) * (T.One + T.Abs(sum)))
                break;
        }

        return -N<T>(0.5772156649015328606) - T.Log(x) + sum;
    }

    static T ExpIntFraction<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T tiny = N<T>(1e-30);
        T b = x + T.One;
        T c = T.One / tiny;
        T d = T.One / b;
        T h = d;
        for (int i = 1; i <= 80; i++)
        {
            T a = -N<T>(i) * N<T>(i);
            b += N<T>(2);
            d = a * d + b;
            if (T.Abs(d) < tiny) d = tiny;
            d = T.One / d;
            c = b + a / c;
            if (T.Abs(c) < tiny) c = tiny;
            T delta = c * d;
            h *= delta;
            if (T.Abs(delta - T.One) < N<T>(1e-14))
                break;
        }

        return h * T.Exp(-x);
    }

    static void AiryAll<T>(T x, out T ai, out T aip, out T bi, out T bip) where T : IFloatingPointIeee754<T>
    {
        T c1 = N<T>(0.35502805388781723926);
        T c2 = N<T>(0.25881940379280679841);
        if (T.IsNaN(x))
        {
            ai = aip = bi = bip = T.NaN;
            return;
        }

        if (T.IsPositiveInfinity(x))
        {
            ai = T.Zero;
            aip = T.Zero;
            bi = T.PositiveInfinity;
            bip = T.PositiveInfinity;
            return;
        }

        if (T.IsNegativeInfinity(x) || T.Abs(x) > N<T>(8))
        {
            AiryAsymptotic(x, out ai, out aip, out bi, out bip);
            return;
        }

        if (x == T.Zero)
        {
            T root3 = T.Sqrt(N<T>(3));
            ai = c1;
            aip = -c2;
            bi = root3 * c1;
            bip = root3 * c2;
            return;
        }

        T z3 = x * x * x;
        T f = T.One;
        T fp = T.Zero;
        T term = T.One;
        for (int k = 0; k < 80; k++)
        {
            term *= z3 / ((N<T>(3 * k + 2)) * N<T>(3 * k + 3));
            f += term;
            fp += N<T>(3 * (k + 1)) * term / x;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(f)))
                break;
        }

        T g = x;
        T gp = T.One;
        term = x;
        for (int k = 0; k < 80; k++)
        {
            term *= z3 / (N<T>(3 * k + 3) * N<T>(3 * k + 4));
            g += term;
            gp += N<T>(3 * (k + 1) + 1) * term / x;
            if (T.Abs(term) <= N<T>(1e-16) * (T.One + T.Abs(g)))
                break;
        }

        T root = T.Sqrt(N<T>(3));
        ai = c1 * f - c2 * g;
        aip = c1 * fp - c2 * gp;
        bi = root * (c1 * f + c2 * g);
        bip = root * (c1 * fp + c2 * gp);
    }

    static void AiryAsymptotic<T>(T x, out T ai, out T aip, out T bi, out T bip) where T : IFloatingPointIeee754<T>
    {
        T ax = T.Abs(x);
        T zeta = N<T>(2.0 / 3.0) * T.Pow(ax, N<T>(1.5));
        T fourth = T.Pow(ax, N<T>(0.25));
        T root = T.Sqrt(T.Pi);
        if (x > T.Zero)
        {
            T sumA = AirySeriesFactor(zeta, alternate: true);
            T sumB = AirySeriesFactor(zeta, alternate: false);
            T expMinus = T.Exp(-zeta);
            T expPlus = T.Exp(zeta);
            ai = expMinus / (N<T>(2) * root * fourth) * sumA;
            bi = expPlus / (root * fourth) * sumB;
            aip = -T.Sqrt(ax) * expMinus / (N<T>(2) * root * fourth) * sumA;
            bip = T.Sqrt(ax) * expPlus / (root * fourth) * sumB;
            return;
        }

        AiryOscillatory(zeta, out T p, out T q);
        T theta = zeta + T.Pi / N<T>(4);
        T scale = T.One / (root * fourth);
        ai = scale * (T.Sin(theta) * p - T.Cos(theta) * q);
        bi = scale * (T.Cos(theta) * p + T.Sin(theta) * q);
        T dTheta = -T.Sqrt(ax);
        aip = scale * (T.Cos(theta) * p + T.Sin(theta) * q) * dTheta;
        bip = scale * (-T.Sin(theta) * p + T.Cos(theta) * q) * dTheta;
    }

    static void AiryOscillatory<T>(T zeta, out T p, out T q) where T : IFloatingPointIeee754<T>
    {
        T u = T.One;
        p = T.One;
        q = T.Zero;
        T previous = T.One;
        for (int k = 1; k <= 10; k++)
        {
            u *= N<T>(6 * k - 1) * N<T>(6 * k - 5) / N<T>(72 * k);
            T term = u / T.Pow(zeta, N<T>(k));
            T mag = T.Abs(term);
            if (k > 2 && mag > previous)
                break;
            previous = mag;
            T sign = ((k / 2) & 1) == 0 ? T.One : -T.One;
            if ((k & 1) == 0) p += sign * term;
            else q += sign * term;
        }
    }

    static T AirySeriesFactor<T>(T zeta, bool alternate) where T : IFloatingPointIeee754<T>
    {
        T u = T.One;
        T sum = T.One;
        for (int k = 1; k <= 10; k++)
        {
            u *= N<T>(6 * k - 1) * N<T>(6 * k - 5) / N<T>(72 * k);
            T term = u / T.Pow(zeta, N<T>(k));
            if (alternate && (k & 1) == 1)
                term = -term;
            sum += term;
        }

        return sum;
    }

    static void FresnelSeries<T>(T x, out T c, out T s) where T : IFloatingPointIeee754<T>
    {
        T x4 = x * x * x * x;
        T halfPi2 = N<T>(0.25) * T.Pi * T.Pi;
        T termC = x;
        T termS = T.Pi / N<T>(2) * x * x * x / N<T>(3);
        c = termC;
        s = termS;
        for (int n = 0; n < 40; n++)
        {
            termC *= -halfPi2 * x4 / (N<T>(2 * n + 1) * N<T>(2 * n + 2)) * N<T>(4 * n + 1) / N<T>(4 * n + 5);
            termS *= -halfPi2 * x4 / (N<T>(2 * n + 2) * N<T>(2 * n + 3)) * N<T>(4 * n + 3) / N<T>(4 * n + 7);
            c += termC;
            s += termS;
            if (T.Abs(termC) <= N<T>(1e-16) * (T.One + T.Abs(c)) && T.Abs(termS) <= N<T>(1e-16) * (T.One + T.Abs(s)))
                break;
        }
    }

    static void FresnelAsymptotic<T>(T x, out T c, out T s) where T : IFloatingPointIeee754<T>
    {
        T u = T.Pi * x * x;
        T inv = T.One / (u * u);
        T fSeries = T.One;
        T gSeries = T.One;
        T fTerm = T.One;
        T gTerm = T.One;
        for (int k = 1; k <= 5; k++)
        {
            fTerm *= -N<T>(4 * k - 3) * N<T>(4 * k - 1) * inv;
            gTerm *= -N<T>(4 * k - 1) * N<T>(4 * k + 1) * inv;
            fSeries += fTerm;
            gSeries += gTerm;
        }

        T f = fSeries / (T.Pi * x);
        T g = gSeries / (T.Pi * T.Pi * x * x);
        T theta = N<T>(0.5) * u;
        T sin = T.Sin(theta);
        T cos = T.Cos(theta);
        c = N<T>(0.5) + f * sin - g * cos;
        s = N<T>(0.5) - f * cos - g * sin;
    }

    static T LambertBranchGuess<T>(T x) where T : IFloatingPointIeee754<T>
    {
        T first = T.Log(-x);
        T second = T.Log(-first);
        T guess = first - second + second / first;
        return guess < -T.One ? guess : first - second;
    }

    static T EllipticIncomplete<T>(T phi, T m, T characteristic, bool first) where T : IFloatingPointIeee754<T>
    {
        if (T.IsNaN(phi) || T.IsNaN(m) || m < T.Zero || m > T.One || phi < T.Zero || phi > T.Pi / N<T>(2) + N<T>(1e-12))
            return T.NaN;
        if (phi <= N<T>(1e-14))
            return T.Zero;
        if (m == T.One && phi >= T.Pi / N<T>(2) - N<T>(1e-12))
            return first ? T.PositiveInfinity : T.One;
        T sine = T.Sin(phi);
        T cosine2 = T.Cos(phi) * T.Cos(phi);
        T delta = T.One - m * sine * sine;
        if (delta < T.Zero)
            return T.NaN;
        T rf = CarlsonRF(cosine2, delta, T.One);
        if (first && characteristic == T.Zero)
            return sine * rf;
        if (!first)
            return sine * rf - m * sine * sine * sine * CarlsonRD(cosine2, delta, T.One) / N<T>(3);
        T last = T.One - characteristic * sine * sine;
        if (last <= T.Zero)
            return T.NaN;
        return sine * rf + characteristic * sine * sine * sine * CarlsonRJ(cosine2, delta, T.One, last) / N<T>(3);
    }

    static T CarlsonRF<T>(T x, T y, T z) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero || y < T.Zero || z < T.Zero)
            return T.NaN;
        for (int n = 0; n < 40; n++)
        {
            T lam = T.Sqrt(x) * T.Sqrt(y) + T.Sqrt(y) * T.Sqrt(z) + T.Sqrt(z) * T.Sqrt(x);
            x = N<T>(0.25) * (x + lam);
            y = N<T>(0.25) * (y + lam);
            z = N<T>(0.25) * (z + lam);
            T ave = (x + y + z) / N<T>(3);
            if (T.Abs(x - y) <= N<T>(1e-14) * ave && T.Abs(x - z) <= N<T>(1e-14) * ave)
                return T.One / T.Sqrt(ave);
        }

        return T.One / T.Sqrt((x + y + z) / N<T>(3));
    }

    static T CarlsonRD<T>(T x, T y, T z) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero || y < T.Zero || z <= T.Zero)
            return T.NaN;
        T sum = T.Zero;
        T fac = T.One;
        for (int n = 0; n < 40; n++)
        {
            T sx = T.Sqrt(x);
            T sy = T.Sqrt(y);
            T sz = T.Sqrt(z);
            T lam = sx * sy + sy * sz + sz * sx;
            sum += fac / (sz * (z + lam));
            fac *= N<T>(0.25);
            x = N<T>(0.25) * (x + lam);
            y = N<T>(0.25) * (y + lam);
            z = N<T>(0.25) * (z + lam);
            T ave = N<T>(0.2) * (x + y + N<T>(3) * z);
            if (T.Abs(x - ave) <= N<T>(1e-12) * ave && T.Abs(y - ave) <= N<T>(1e-12) * ave && T.Abs(z - ave) <= N<T>(1e-12) * ave)
            {
                T delx = (ave - x) / ave;
                T dely = (ave - y) / ave;
                T delz = (ave - z) / ave;
                T ea = delx * dely;
                T eb = delz * delz;
                T ec = ea - eb;
                T ed = ea - N<T>(6) * eb;
                T ee = ed + ec + ec;
                T c1 = N<T>(3.0 / 14);
                T c2 = N<T>(1.0 / 6);
                T c3 = N<T>(9.0 / 22);
                T c4 = N<T>(3.0 / 26);
                T c5 = N<T>(0.25) * c3;
                T c6 = N<T>(1.5) * c4;
                return N<T>(3) * sum + fac * (T.One + ed * (-c1 + c5 * ed - c6 * delz * ee) + delz * (c2 * ee + delz * (-c3 * ec + delz * c4 * ea))) / (ave * T.Sqrt(ave));
            }
        }

        return T.NaN;
    }

    static T CarlsonRJ<T>(T x, T y, T z, T p) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero || y < T.Zero || z < T.Zero || p <= T.Zero)
            return T.NaN;
        T sum = T.Zero;
        T fac = T.One;
        for (int n = 0; n < 40; n++)
        {
            T sx = T.Sqrt(x);
            T sy = T.Sqrt(y);
            T sz = T.Sqrt(z);
            T lam = sx * (sy + sz) + sy * sz;
            T alpha = p * (sx + sy + sz) + sx * sy * sz;
            alpha *= alpha;
            T beta = p * (p + lam) * (p + lam);
            sum += fac * CarlsonRC(alpha, beta);
            fac *= N<T>(0.25);
            x = N<T>(0.25) * (x + lam);
            y = N<T>(0.25) * (y + lam);
            z = N<T>(0.25) * (z + lam);
            p = N<T>(0.25) * (p + lam);
            T ave = N<T>(0.2) * (x + y + z + N<T>(2) * p);
            if (T.Abs(x - ave) <= N<T>(1e-12) * ave && T.Abs(y - ave) <= N<T>(1e-12) * ave && T.Abs(z - ave) <= N<T>(1e-12) * ave && T.Abs(p - ave) <= N<T>(1e-12) * ave)
            {
                T delx = (ave - x) / ave;
                T dely = (ave - y) / ave;
                T delz = (ave - z) / ave;
                T delp = (ave - p) / ave;
                T ea = delx * (dely + delz) + dely * delz;
                T eb = delx * dely * delz;
                T ec = delp * delp;
                T ed = ea - N<T>(3) * ec;
                T ee = eb + N<T>(2) * delp * (ea - ec);
                T c1 = N<T>(3.0 / 14);
                T c2 = N<T>(1.0 / 3);
                T c3 = N<T>(3.0 / 22);
                T c4 = N<T>(3.0 / 26);
                T c5 = N<T>(0.75) * c3;
                T c6 = N<T>(1.5) * c4;
                T c7 = N<T>(0.5) * c2;
                T c8 = c3 + c3;
                return N<T>(3) * sum + fac * (T.One + ed * (-c1 + c5 * ed - c6 * ee) + eb * (c7 + delp * (-c8 + delp * c4)) + delp * ea * (c2 - delp * c3) - c2 * delp * ec) / (ave * T.Sqrt(ave));
            }
        }

        return T.NaN;
    }

    static T CarlsonRC<T>(T x, T y) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero || y == T.Zero)
            return T.NaN;
        T xt = x;
        T yt = y;
        T weight = T.One;
        if (y < T.Zero)
        {
            xt = x - y;
            yt = -y;
            weight = T.Sqrt(x) / T.Sqrt(xt);
        }

        for (int n = 0; n < 40; n++)
        {
            T lam = N<T>(2) * T.Sqrt(xt) * T.Sqrt(yt) + yt;
            xt = N<T>(0.25) * (xt + lam);
            yt = N<T>(0.25) * (yt + lam);
            T ave = (xt + yt + yt) / N<T>(3);
            T s = (yt - ave) / ave;
            if (T.Abs(s) < N<T>(1e-12))
                return weight * (T.One + s * s * (N<T>(0.3) + s * (N<T>(1.0 / 7) + s * (N<T>(0.375) + s * N<T>(9.0 / 22))))) / T.Sqrt(ave);
        }

        return T.NaN;
    }
}

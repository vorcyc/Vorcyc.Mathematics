using System.Numerics;

namespace Vorcyc.Mathematics.Random;


/// <summary>
/// Simple random number generator for floating generic type numbers.
/// </summary>
/// <typeparam name="T">
/// The floating-point type used by this generator. The type must implement <see cref="IFloatingPointIeee754{TSelf}"/>.
/// </typeparam>
public static class RandomNumberGenerator<T>
    where T : IFloatingPointIeee754<T>
{
    private static uint m_w;
    private static uint m_z;

    static RandomNumberGenerator()
    {
        // These values are not magical, just the default values Marsaglia used.
        // Any pair of unsigned integers should be fine.
        m_w = 521288629;
        m_z = 362436069;
    }

    // The random generator seed can be set three ways:
    // 1) specifying two non-zero unsigned integers
    // 2) specifying one non-zero unsigned integer and taking a default value for the second
    // 3) setting the seed from the system time

    /// <summary>
    /// Sets the seed using two unsigned integer values.
    /// </summary>
    /// <param name="u">The first seed value.</param>
    /// <param name="v">The second seed value.</param>
    public static void SetSeed(uint u, uint v)
    {
        if (u != 0) m_w = u;
        if (v != 0) m_z = v;
    }

    /// <summary>
    /// Sets the seed using a single unsigned integer value.
    /// </summary>
    /// <param name="u">The seed value.</param>
    public static void SetSeed(uint u)
    {
        m_w = u;
    }

    /// <summary>
    /// Sets the seed from the current system time.
    /// </summary>
    public static void SetSeedFromSystemTime()
    {
        System.DateTime dt = System.DateTime.Now;
        long x = dt.ToFileTime();
        SetSeed((uint)(x >> 16), (uint)(x % 4294967296));
    }

    /// <summary>
    /// Produces a uniform random sample from the open interval (0, 1).
    /// </summary>
    /// <returns>
    /// A uniformly distributed random value greater than 0 and less than 1.
    /// </returns>
    public static T GetUniform()
    {
        // 0 <= u < 2^32
        uint u = GetUint();
        // The magic number below is 1/(2^32 + 2).
        // The result is strictly between 0 and 1.
        return T.CreateTruncating((u + 1.0) * 2.328306435454494e-10);
    }

    /// <summary>
    /// Generates the next unsigned integer using Marsaglia's MWC algorithm.
    /// </summary>
    /// <returns>The next pseudo-random unsigned integer.</returns>
    /// <remarks>
    /// See http://www.bobwheeler.com/statistics/Password/MarsagliaPost.txt
    /// </remarks>
    private static uint GetUint()
    {
        m_z = 36969 * (m_z & 65535) + (m_z >> 16);
        m_w = 18000 * (m_w & 65535) + (m_w >> 16);
        return (m_z << 16) + m_w;
    }

    /// <summary>
    /// Returns a normally distributed random sample with mean 0 and standard deviation 1.
    /// </summary>
    /// <returns>A standard normal random sample.</returns>
    public static T GetNormal()
    {
        // Use Box-Muller algorithm
        T u1 = GetUniform();
        T u2 = GetUniform();
        var r = T.Sqrt(T.CreateTruncating(-2.0) * T.Log(u1));
        var theta = T.CreateTruncating(2.0) * T.Pi * u2;
        return r * T.Sin(theta);
    }

    // Get normal (Gaussian) random sample with specified mean and standard deviation
    /// <summary>
    /// Returns a normally distributed random sample with the specified mean and standard deviation.
    /// </summary>
    /// <param name="mean">The mean of the distribution.</param>
    /// <param name="standardDeviation">The standard deviation of the distribution.</param>
    /// <returns>A normally distributed random sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="standardDeviation"/> is less than or equal to 0.
    /// </exception>
    public static T GetNormal(T mean, T standardDeviation)
    {
        if (standardDeviation <= T.Zero)
        {
            string msg = string.Format("Shape must be positive. Received {0}.", standardDeviation);
            throw new ArgumentOutOfRangeException(msg);
        }
        return mean + standardDeviation * GetNormal();
    }

    /// <summary>
    /// Returns an exponentially distributed random sample with mean 1.
    /// </summary>
    /// <returns>An exponential random sample.</returns>
    public static T GetExponential()
    {
        return -T.Log(GetUniform());
    }

    /// <summary>
    /// Returns an exponentially distributed random sample with the specified mean.
    /// </summary>
    /// <param name="mean">The mean of the distribution.</param>
    /// <returns>An exponential random sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="mean"/> is less than or equal to 0.
    /// </exception>
    public static T GetExponential(T mean)
    {
        if (mean <= T.Zero)
        {
            string msg = string.Format("Mean must be positive. Received {0}.", mean);
            throw new ArgumentOutOfRangeException(msg);
        }
        return mean * GetExponential();
    }

    /// <summary>
    /// Returns a gamma-distributed random sample with the specified shape and scale.
    /// </summary>
    /// <param name="shape">The shape parameter of the gamma distribution.</param>
    /// <param name="scale">The scale parameter of the gamma distribution.</param>
    /// <returns>A gamma-distributed random sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="shape"/> is less than or equal to 0.
    /// </exception>
    /// <remarks>
    /// Implementation based on "A Simple Method for Generating Gamma Variables"
    /// by George Marsaglia and Wai Wan Tsang. ACM Transactions on Mathematical Software
    /// Vol 26, No 3, September 2000, pages 363-372.
    /// </remarks>
    public static T GetGamma(T shape, T scale)
    {
        // Implementation based on "A Simple Method for Generating Gamma Variables"
        // by George Marsaglia and Wai Wan Tsang.  ACM Transactions on Mathematical Software
        // Vol 26, No 3, September 2000, pages 363-372.

        T d, c, x, xsquared, v, u;

        if (shape >= T.One)
        {
            d = shape - T.CreateTruncating(1.0 / 3.0);
            c = T.One / T.Sqrt(T.CreateTruncating(9.0) * d);
            for (; ; )
            {
                do
                {
                    x = GetNormal();
                    v = T.One + c * x;
                }
                while (v <= T.One);
                v = v * v * v;
                u = GetUniform();
                xsquared = x * x;
                if (u < T.One - T.CreateTruncating(.0331) * xsquared * xsquared || T.Log(u) < T.CreateTruncating(0.5) * xsquared + d * (T.One - v + T.Log(v)))
                    return scale * d * v;
            }
        }
        else if (shape <= T.Zero)
        {
            string msg = string.Format("Shape must be positive. Received {0}.", shape);
            throw new ArgumentOutOfRangeException(msg);
        }
        else
        {
            T g = GetGamma(shape + T.One, T.One);
            T w = GetUniform();
            return scale * g * T.Pow(w, T.One / shape);
        }
    }

    /// <summary>
    /// Returns a chi-square distributed random sample with the specified degrees of freedom.
    /// </summary>
    /// <param name="degreesOfFreedom">The number of degrees of freedom.</param>
    /// <returns>A chi-square distributed random sample.</returns>
    public static T GetChiSquare(T degreesOfFreedom)
    {
        // A chi squared distribution with n degrees of freedom
        // is a gamma distribution with shape n/2 and scale 2.
        return GetGamma(T.CreateTruncating(0.5) * degreesOfFreedom, T.CreateTruncating(2.0));
    }

    /// <summary>
    /// Returns an inverse gamma-distributed random sample with the specified shape and scale.
    /// </summary>
    /// <param name="shape">The shape parameter.</param>
    /// <param name="scale">The scale parameter.</param>
    /// <returns>An inverse gamma-distributed random sample.</returns>
    public static T GetInverseGamma(T shape, T scale)
    {
        // If X is gamma(shape, scale) then
        // 1/Y is inverse gamma(shape, 1/scale)
        return T.One / GetGamma(shape, T.One / scale);
    }

    /// <summary>
    /// Returns a Weibull-distributed random sample with the specified shape and scale.
    /// </summary>
    /// <param name="shape">The shape parameter.</param>
    /// <param name="scale">The scale parameter.</param>
    /// <returns>A Weibull-distributed random sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="shape"/> or <paramref name="scale"/> is less than or equal to 0.
    /// </exception>
    public static T GetWeibull(T shape, T scale)
    {
        if (shape <= T.Zero || scale <= T.Zero)
        {
            string msg = string.Format("Shape and scale parameters must be positive. Recieved shape {0} and scale{1}.", shape, scale);
            throw new ArgumentOutOfRangeException(msg);
        }
        return scale * T.Pow(-T.Log(GetUniform()), T.One / shape);
    }

    /// <summary>
    /// Returns a Cauchy-distributed random sample with the specified median and scale.
    /// </summary>
    /// <param name="median">The median of the distribution.</param>
    /// <param name="scale">The scale parameter.</param>
    /// <returns>A Cauchy-distributed random sample.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="scale"/> is less than or equal to 0.
    /// </exception>
    public static T GetCauchy(T median, T scale)
    {
        if (scale <= T.Zero)
        {
            string msg = string.Format("Scale must be positive. Received {0}.", scale);
            throw new ArgumentException(msg);
        }

        T p = GetUniform();

        // Apply inverse of the Cauchy distribution function to a uniform
        return median + scale * T.Tan(T.Pi * (p - T.CreateTruncating(0.5)));
    }

    /// <summary>
    /// Returns a Student's t-distributed random sample with the specified degrees of freedom.
    /// </summary>
    /// <param name="degreesOfFreedom">The number of degrees of freedom.</param>
    /// <returns>A Student's t-distributed random sample.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="degreesOfFreedom"/> is less than or equal to 0.
    /// </exception>
    public static T GetStudentT(T degreesOfFreedom)
    {
        if (degreesOfFreedom <= T.Zero)
        {
            string msg = string.Format("Degrees of freedom must be positive. Received {0}.", degreesOfFreedom);
            throw new ArgumentException(msg);
        }

        // See Seminumerical Algorithms by Knuth
        T y1 = GetNormal();
        T y2 = GetChiSquare(degreesOfFreedom);
        return y1 / T.Sqrt(y2 / degreesOfFreedom);
    }

    /// <summary>
    /// Returns a Laplace-distributed random sample with the specified mean and scale.
    /// </summary>
    /// <param name="mean">The mean of the distribution.</param>
    /// <param name="scale">The scale parameter.</param>
    /// <returns>A Laplace-distributed random sample.</returns>
    public static T GetLaplace(T mean, T scale)
    {
        T u = GetUniform();
        return (u < T.CreateTruncating(0.5)) ?
            mean + scale * T.Log(T.CreateTruncating(2.0) * u) :
            mean - scale * T.Log(T.CreateTruncating(2) * (T.One - u));
    }

    /// <summary>
    /// Returns a log-normal distributed random sample with the specified parameters.
    /// </summary>
    /// <param name="mu">The mean of the underlying normal distribution.</param>
    /// <param name="sigma">The standard deviation of the underlying normal distribution.</param>
    /// <returns>A log-normal distributed random sample.</returns>
    public static T GetLogNormal(T mu, T sigma)
    {
        return T.Exp(GetNormal(mu, sigma));
    }

    /// <summary>
    /// Returns a beta-distributed random sample with the specified parameters.
    /// </summary>
    /// <param name="a">The first shape parameter.</param>
    /// <param name="b">The second shape parameter.</param>
    /// <returns>A beta-distributed random sample.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="a"/> or <paramref name="b"/> is invalid.
    /// </exception>
    public static T GetBeta(T a, T b)
    {
        if (a <= T.One || b <= T.One)
        {
            string msg = string.Format("Beta parameters must be positive. Received {0} and {1}.", a, b);
            throw new ArgumentOutOfRangeException(msg);
        }

        // There are more efficient methods for generating beta samples.
        // However such methods are a little more efficient and much more complicated.
        // For an explanation of why the following method works, see
        // http://www.johndcook.com/distribution_chart.html#gamma_beta

        var u = GetGamma(a, T.One);
        var v = GetGamma(b, T.One);
        return u / (u + v);
    }
}

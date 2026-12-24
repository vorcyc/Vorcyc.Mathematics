using System.Numerics;
using Vorcyc.Mathematics.Discrete;

namespace Vorcyc.Mathematics.Statistics;

public static partial class Distribution
{
    /// <summary>Computes the probability density of the Rayleigh distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="scale">Scale parameter. The value must be positive.</param>
    /// <returns>The density at <paramref name="x"/>.</returns>
    public static T RayleighPDF<T>(T x, T scale) where T : IFloatingPointIeee754<T>
    {
        if (scale <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (x < T.Zero)
            return T.Zero;
        T square = scale * scale;
        return (x / square) * T.Exp(-(x * x) / (T.CreateChecked(2) * square));
    }

    /// <summary>Computes the cumulative probability of the Rayleigh distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="scale">Scale parameter. The value must be positive.</param>
    /// <returns>The cumulative probability at <paramref name="x"/>.</returns>
    public static T RayleighCDF<T>(T x, T scale) where T : IFloatingPointIeee754<T>
    {
        if (scale <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (x < T.Zero)
            return T.Zero;
        return T.One - T.Exp(-(x * x) / (T.CreateChecked(2) * scale * scale));
    }

    /// <summary>Computes the probability of <paramref name="failures"/> failures before the first success.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="failures">Number of failures before the first success.</param>
    /// <param name="successProbability">Success probability of each trial.</param>
    /// <returns>The probability mass.</returns>
    public static T GeometricPMF<T>(int failures, T successProbability) where T : IFloatingPointIeee754<T>
    {
        if (failures < 0)
            return T.Zero;
        return T.Pow(T.One - successProbability, T.CreateChecked(failures)) * successProbability;
    }

    /// <summary>Computes the cumulative probability of the geometric distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="failures">Largest number of failures included in the cumulative probability.</param>
    /// <param name="successProbability">Success probability of each trial.</param>
    /// <returns>The cumulative probability.</returns>
    public static T GeometricCDF<T>(int failures, T successProbability) where T : IFloatingPointIeee754<T>
    {
        if (failures < 0)
            return T.Zero;
        return T.One - T.Pow(T.One - successProbability, T.CreateChecked(failures + 1));
    }

    /// <summary>Computes the probability of <paramref name="failures"/> failures before <paramref name="successes"/> successes.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="failures">Number of failures.</param>
    /// <param name="successes">Number of successes.</param>
    /// <param name="successProbability">Success probability of each trial.</param>
    /// <returns>The probability mass.</returns>
    public static T NegativeBinomialPMF<T>(int failures, int successes, T successProbability) where T : IFloatingPointIeee754<T>
    {
        if (failures < 0 || successes <= 0)
            return T.Zero;
        return Combinatorics.Combinations<T>(failures + successes - 1, failures)
            * T.Pow(successProbability, T.CreateChecked(successes))
            * T.Pow(T.One - successProbability, T.CreateChecked(failures));
    }

    /// <summary>Computes the cumulative probability of the negative binomial distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="failures">Largest number of failures included in the cumulative probability.</param>
    /// <param name="successes">Number of successes.</param>
    /// <param name="successProbability">Success probability of each trial.</param>
    /// <returns>The cumulative probability.</returns>
    public static T NegativeBinomialCDF<T>(int failures, int successes, T successProbability) where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i <= failures; i++)
            sum += NegativeBinomialPMF(i, successes, successProbability);
        return sum;
    }

    /// <summary>Computes the hypergeometric probability mass.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="drawnSuccesses">Number of successes in the draw.</param>
    /// <param name="population">Population size.</param>
    /// <param name="populationSuccesses">Number of successes in the population.</param>
    /// <param name="draws">Number of draws.</param>
    /// <returns>The probability mass.</returns>
    public static T HypergeometricPMF<T>(int drawnSuccesses, int population, int populationSuccesses, int draws)
        where T : IFloatingPointIeee754<T>
    {
        if (drawnSuccesses < 0 || drawnSuccesses > populationSuccesses || draws - drawnSuccesses > population - populationSuccesses)
            return T.Zero;
        return Combinatorics.Combinations<T>(populationSuccesses, drawnSuccesses)
            * Combinatorics.Combinations<T>(population - populationSuccesses, draws - drawnSuccesses)
            / Combinatorics.Combinations<T>(population, draws);
    }

    /// <summary>Computes the hypergeometric cumulative probability.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="drawnSuccesses">Largest number of drawn successes included in the cumulative probability.</param>
    /// <param name="population">Population size.</param>
    /// <param name="populationSuccesses">Number of successes in the population.</param>
    /// <param name="draws">Number of draws.</param>
    /// <returns>The cumulative probability.</returns>
    public static T HypergeometricCDF<T>(int drawnSuccesses, int population, int populationSuccesses, int draws)
        where T : IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        int start = Math.Max(0, draws - (population - populationSuccesses));
        for (int i = start; i <= drawnSuccesses; i++)
            sum += HypergeometricPMF<T>(i, population, populationSuccesses, draws);
        return sum;
    }

    /// <summary>Computes the probability mass of the discrete uniform distribution on the inclusive integer range.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="low">Inclusive lower bound.</param>
    /// <param name="high">Inclusive upper bound.</param>
    /// <returns>The probability mass.</returns>
    public static T DiscreteUniformPMF<T>(int x, int low, int high) where T : IFloatingPointIeee754<T>
    {
        if (high < low)
            throw new ArgumentOutOfRangeException(nameof(high));
        if (x < low || x > high)
            return T.Zero;
        return T.One / T.CreateChecked(high - low + 1);
    }

    /// <summary>Computes the cumulative probability of the discrete uniform distribution on the inclusive integer range.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="low">Inclusive lower bound.</param>
    /// <param name="high">Inclusive upper bound.</param>
    /// <returns>The cumulative probability.</returns>
    public static T DiscreteUniformCDF<T>(int x, int low, int high) where T : IFloatingPointIeee754<T>
    {
        if (high < low)
            throw new ArgumentOutOfRangeException(nameof(high));
        if (x < low)
            return T.Zero;
        if (x >= high)
            return T.One;
        return T.CreateChecked(x - low + 1) / T.CreateChecked(high - low + 1);
    }

    /// <summary>Computes the probability density of Student's t distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="t">Evaluation point.</param>
    /// <param name="degreesOfFreedom">Degrees of freedom. The value must be positive.</param>
    /// <returns>The density at <paramref name="t"/>.</returns>
    public static T StudentTPDF<T>(T t, T degreesOfFreedom) where T : IFloatingPointIeee754<T>
    {
        T half = degreesOfFreedom / T.CreateChecked(2);
        T coefficient = VMath.Gamma((degreesOfFreedom + T.One) / T.CreateChecked(2))
            / (T.Sqrt(degreesOfFreedom * T.Pi) * VMath.Gamma(half));
        return coefficient * T.Pow(T.One + t * t / degreesOfFreedom, -(degreesOfFreedom + T.One) / T.CreateChecked(2));
    }

    /// <summary>Computes the quantile of Student's t distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="probability">Cumulative probability in (0, 1).</param>
    /// <param name="degreesOfFreedom">Degrees of freedom. The value must be positive.</param>
    /// <returns>The quantile.</returns>
    public static T StudentTInverseCDF<T>(T probability, T degreesOfFreedom) where T : IFloatingPointIeee754<T>
    {
        if (probability <= T.Zero || probability >= T.One)
            throw new ArgumentOutOfRangeException(nameof(probability));
        double df = double.CreateChecked(degreesOfFreedom);
        double value = StatisticalMath.InverseByBisection(
            x => double.CreateChecked(StudentTCDF(T.CreateChecked(x), degreesOfFreedom)),
            double.CreateChecked(probability),
            -1e6,
            1e6);
        _ = df;
        return T.CreateChecked(value);
    }

    /// <summary>Computes the probability density of the chi-squared distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="degreesOfFreedom">Degrees of freedom. The value must be positive.</param>
    /// <returns>The density at <paramref name="x"/>.</returns>
    public static T ChiSquaredPDF<T>(T x, T degreesOfFreedom) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero)
            return T.Zero;
        T half = degreesOfFreedom / T.CreateChecked(2);
        return T.Pow(x, half - T.One) * T.Exp(-x / T.CreateChecked(2))
            / (T.Pow(T.CreateChecked(2), half) * VMath.Gamma(half));
    }

    /// <summary>Computes the quantile of the chi-squared distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="probability">Cumulative probability in (0, 1).</param>
    /// <param name="degreesOfFreedom">Degrees of freedom. The value must be positive.</param>
    /// <returns>The quantile.</returns>
    public static T ChiSquaredInverseCDF<T>(T probability, T degreesOfFreedom) where T : IFloatingPointIeee754<T>
    {
        if (probability <= T.Zero || probability >= T.One)
            throw new ArgumentOutOfRangeException(nameof(probability));
        double high = Math.Max(10, double.CreateChecked(degreesOfFreedom) * 20);
        double value = StatisticalMath.InverseByBisection(
            x => double.CreateChecked(ChiSquaredCDF(T.CreateChecked(x), degreesOfFreedom)),
            double.CreateChecked(probability),
            0,
            high);
        return T.CreateChecked(value);
    }

    /// <summary>Computes the probability density of the F distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="x">Evaluation point.</param>
    /// <param name="df1">Numerator degrees of freedom.</param>
    /// <param name="df2">Denominator degrees of freedom.</param>
    /// <returns>The density at <paramref name="x"/>.</returns>
    public static T FPDF<T>(T x, T df1, T df2) where T : IFloatingPointIeee754<T>
    {
        if (x < T.Zero)
            return T.Zero;
        T numerator = T.Pow(df1 * x, df1) * T.Pow(df2, df2);
        T denominator = T.Pow(df1 * x + df2, df1 + df2);
        return T.Sqrt(numerator / denominator) / (x * VMath.Beta(df1 / T.CreateChecked(2), df2 / T.CreateChecked(2)));
    }

    /// <summary>Computes the quantile of the F distribution.</summary>
    /// <typeparam name="T">Floating-point type of the distribution.</typeparam>
    /// <param name="probability">Cumulative probability in (0, 1).</param>
    /// <param name="df1">Numerator degrees of freedom.</param>
    /// <param name="df2">Denominator degrees of freedom.</param>
    /// <returns>The quantile.</returns>
    public static T FInverseCDF<T>(T probability, T df1, T df2) where T : IFloatingPointIeee754<T>
    {
        if (probability <= T.Zero || probability >= T.One)
            throw new ArgumentOutOfRangeException(nameof(probability));
        double value = StatisticalMath.InverseByBisection(
            x => double.CreateChecked(FCDF(T.CreateChecked(x), df1, df2)),
            double.CreateChecked(probability),
            0,
            1e6);
        return T.CreateChecked(value);
    }
}

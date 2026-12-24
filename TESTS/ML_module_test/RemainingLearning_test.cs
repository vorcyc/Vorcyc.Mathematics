using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.MachineLearning.Regression;
using Vorcyc.Mathematics.Statistics;

namespace ML_module_test;

internal static class RemainingLearning_test
{
    public static void Go()
    {
        var fit = LinearModel.Fit(new double[,] { { 1 }, { 2 }, { 3 }, { 4 } }, [2.0, 4.0, 6.0, 8.0]);
        if (fit.PValues.Length != 2 || fit.ConfidenceIntervals.GetLength(0) != 2 || Math.Abs(fit.AdjustedRSquared - 1) > 1e-8)
            throw new InvalidOperationException("linear model statistics");

        var density = StatisticsRemaining.KernelDensity(new double[] { 0, 0.1, -0.1, 0.2 }, [0.0]);
        if (density.Density[0] <= 0)
            throw new InvalidOperationException("kernel density");
        var filled = StatisticsRemaining.FillMissingMethod(new double[] { 1, double.NaN, 3 }, "linear");
        if (Math.Abs(filled[1] - 2) > 1e-12)
            throw new InvalidOperationException($"linear fill {filled[1]}");
        var previous = StatisticsRemaining.FillMissingMethod(new double[] { 1, double.NaN, 3 }, "previous");
        var next = StatisticsRemaining.FillMissingMethod(new double[] { 1, double.NaN, 3 }, "next");
        if (previous[1] != 1 || next[1] != 3)
            throw new InvalidOperationException("neighbor fill");

        var chi = StatisticsRemaining.ChiSquareGoodnessOfFit(new double[] { 10, 10, 10 }, new double[] { 10, 10, 10 });
        if (Math.Abs(chi.Statistic) > 1e-12)
            throw new InvalidOperationException("chi square");
        var survival = StatisticsRemaining.KaplanMeier(new double[] { 1, 2, 3 }, [true, true, false]);
        if (survival.Survival.Length != 2 || Math.Abs(survival.Survival[0] - 2.0 / 3.0) > 1e-12)
            throw new InvalidOperationException("kaplan meier");
        var fisher = StatisticsRemaining.FisherExact(1, 9, 11, 3);
        if (fisher.PValue >= 0.05)
            throw new InvalidOperationException($"fisher {fisher.PValue}");
        var bartlett = StatisticsRemaining.Bartlett([[1.0, 2.0, 3.0], [1.1, 2.1, 2.9]]);
        if (bartlett.PValue <= 0.5)
            throw new InvalidOperationException($"bartlett {bartlett.PValue}");

        var robust = LearningRemaining.RobustRegression(new double[,] { { 1 }, { 2 }, { 3 }, { 4 }, { 5 } }, [2.0, 4.0, 6.0, 8.0, 100.0]);
        if (Math.Abs(robust[1] - 2) > 0.5 || Math.Abs(robust[0]) > 0.5)
            throw new InvalidOperationException($"robust {robust[0]}, {robust[1]}");
        var quantile = LearningRemaining.QuantileRegression(new double[,] { { 1 }, { 2 }, { 3 }, { 4 } }, [1.0, 2.0, 3.0, 4.0], 0.5);
        if (Math.Abs(quantile[1] - 1) > 0.2 || Math.Abs(quantile[0]) > 0.2)
            throw new InvalidOperationException($"quantile {quantile[0]}, {quantile[1]}");
        var mixed = LearningRemaining.LinearMixedEffects(new double[,] { { 1 }, { 2 }, { 1 }, { 2 } }, [1.0, 2.0, 1.2, 2.2], [0, 0, 1, 1]);
        if (mixed.FixedEffects.Length != 2 || Math.Abs(mixed.FixedEffects[1] - 1) > 0.2)
            throw new InvalidOperationException($"mixed effects {mixed.FixedEffects[0]}, {mixed.FixedEffects[1]}");
        var stepwise = LearningRemaining.StepwiseRegression(new double[,] { { 1, 0 }, { 2, 1 }, { 3, 0 }, { 4, 1 }, { 5, 0 }, { 6, 1 } }, [2.0, 4.0, 6.0, 8.0, 10.0, 12.0]);
        if (!stepwise.Selected.Contains(0))
            throw new InvalidOperationException("stepwise");
        var boosted = LearningRemaining.LeastSquaresBoosting(new double[,] { { 0 }, { 1 }, { 2 }, { 3 } }, [0.0, 1.0, 2.0, 3.0], 20);
        if (Math.Abs(boosted.Predict([1.0]) - 1) > 0.5)
            throw new InvalidOperationException($"boosting {boosted.Predict([1.0])}");

        var factors = LearningRemaining.NonnegativeMatrixFactorization(new Matrix<double>(new double[,] { { 1, 2 }, { 2, 4 } }), 1, 40);
        if (Math.Abs(factors.W[0, 0] * factors.H[0, 0] - 1) > 0.2)
            throw new InvalidOperationException("nonnegative factorization");
        var coordinates = LearningRemaining.ClassicalMds(new Matrix<double>(new double[,] { { 0, 1, 2 }, { 1, 0, 1 }, { 2, 1, 0 } }), 1);
        if (Math.Abs(Math.Abs(coordinates[0, 0] - coordinates[1, 0]) - 1) > 0.15)
            throw new InvalidOperationException("classical mds");

        var gamma = new GeneralizedLinearModel<double>(GlmFamily.Gamma);
        gamma.Fit(new double[,] { { 0 }, { 1 }, { 2 }, { 3 } }, [1.0, 1.5, 2.0, 2.8]);
        if (gamma.Coefficients.Count != 2)
            throw new InvalidOperationException("gamma model");
        var linked = new GeneralizedLinearModel<double>(GlmFamily.Normal, GlmLink.Identity);
        linked.Fit(new double[,] { { 0 }, { 1 }, { 2 }, { 3 } }, [1.0, 2.0, 3.0, 4.0]);
        if (Math.Abs(linked.Coefficients[1] - 1) > 1e-6)
            throw new InvalidOperationException($"identity link {linked.Coefficients[1]}");
    }
}

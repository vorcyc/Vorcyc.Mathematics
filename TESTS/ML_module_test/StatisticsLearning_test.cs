using Vorcyc.Mathematics.MachineLearning.Regression;
using Vorcyc.Mathematics.Statistics;

namespace ML_module_test;

internal static class StatisticsLearning_test
{
    public static void Go()
    {
        if (Math.Abs(Distribution.RayleighCDF(1.0, 1.0) - (1 - Math.Exp(-0.5))) > 1e-9)
            throw new InvalidOperationException("rayleigh");
        if (Math.Abs(Distribution.GeometricPMF(0, 0.25) - 0.25) > 1e-12)
            throw new InvalidOperationException("geometric");
        if (Distribution.NegativeBinomialPMF(0, 2, 0.5) <= 0)
            throw new InvalidOperationException("negative binomial");
        if (Math.Abs(Distribution.HypergeometricPMF<double>(2, 10, 4, 3) - 0.3) > 1e-9)
            throw new InvalidOperationException("hypergeometric");
        if (Math.Abs(Distribution.DiscreteUniformPMF<double>(2, 1, 4) - 0.25) > 1e-12)
            throw new InvalidOperationException("discrete uniform");

        double tCdf = Distribution.StudentTCDF(0.0, 5.0);
        if (Math.Abs(tCdf - 0.5) > 1e-6)
            throw new InvalidOperationException($"t cdf {tCdf}");
        double tPdf = Distribution.StudentTPDF(0.0, 1.0);
        if (Math.Abs(tPdf - 1.0 / Math.PI) > 1e-6)
            throw new InvalidOperationException($"t pdf {tPdf}");
        double tQuantile = Distribution.StudentTInverseCDF(0.5, 8.0);
        if (Math.Abs(tQuantile) > 1e-4)
            throw new InvalidOperationException($"t quantile {tQuantile}");
        if (Math.Abs(Distribution.ChiSquaredCDF(0.0, 3.0)) > 1e-12)
            throw new InvalidOperationException("chi cdf");
        if (Distribution.ChiSquaredPDF(1.0, 2.0) <= 0)
            throw new InvalidOperationException("chi pdf");
        double chiQuantile = Distribution.ChiSquaredInverseCDF(0.5, 4.0);
        if (Math.Abs(Distribution.ChiSquaredCDF(chiQuantile, 4.0) - 0.5) > 1e-3)
            throw new InvalidOperationException("chi quantile");
        if (Distribution.FPDF(1.0, 5.0, 8.0) <= 0)
            throw new InvalidOperationException("f pdf");
        double fQuantile = Distribution.FInverseCDF(0.5, 5.0, 8.0);
        if (Math.Abs(Distribution.FCDF(fQuantile, 5.0, 8.0) - 0.5) > 1e-3)
            throw new InvalidOperationException("f quantile");

        double[] sample = [1.0, 1.2, 0.8, 1.1, 0.9, 1.05];
        var z = Advanced.ZTest(sample, 0.0, 1.0);
        if (z.Statistic <= 0)
            throw new InvalidOperationException("z test");
        double[] values = [1, 2, 3, 4, 2, 3, 5, 6];
        int[] factorA = [0, 0, 0, 0, 1, 1, 1, 1];
        int[] factorB = [0, 0, 1, 1, 0, 0, 1, 1];
        var anova = Advanced.TwoWayAnova(values, factorA, factorB);
        if (anova.FactorA <= 0)
            throw new InvalidOperationException("two-way anova");
        var ks = Advanced.KolmogorovSmirnovTest(sample, x => Distribution.NormalCDF(x, 1.0, 0.2));
        if (ks.Statistic < 0 || ks.Statistic > 1)
            throw new InvalidOperationException("ks");
        var ks2 = Advanced.KolmogorovSmirnovTest(sample, [0.2, 0.3, 0.1, 0.4]);
        if (ks2.Statistic <= 0)
            throw new InvalidOperationException("ks2");
        var lillie = Advanced.LillieforsTest(sample);
        if (lillie.PValue < 0 || lillie.PValue > 1)
            throw new InvalidOperationException("lilliefors");
        var ad = Advanced.AndersonDarlingTest(sample);
        if (ad.Statistic < 0)
            throw new InvalidOperationException("anderson");
        var sign = Advanced.SignTest(sample, 0.0);
        if (sign.Statistic != sample.Length)
            throw new InvalidOperationException("sign");

        var interval = Resampling.BootstrapConfidenceInterval(sample, values =>
        {
            double sum = 0;
            foreach (double value in values)
                sum += value;
            return sum / values.Length;
        }, replicates: 80, seed: 3);
        if (interval.Lower > interval.Upper)
            throw new InvalidOperationException("bootstrap");
        var jack = Resampling.Jackknife(sample, values =>
        {
            double sum = 0;
            foreach (double value in values)
                sum += value;
            return sum / values.Length;
        });
        if (Math.Abs(jack.Estimate - sample.Average()) > 1e-9)
            throw new InvalidOperationException("jackknife");

        double[] missing = [1, double.NaN, 3];
        if (Resampling.FindMissing(missing).Length != 1)
            throw new InvalidOperationException("missing index");
        if (Resampling.RemoveMissing(missing).Length != 2)
            throw new InvalidOperationException("missing remove");
        if (Math.Abs(Resampling.FillMissing(missing)[1] - 2) > 1e-12)
            throw new InvalidOperationException("missing fill");

        double[,] features =
        {
            { 1, 0 },
            { 2, 1 },
            { 3, 0 },
            { 4, 1 },
            { 5, 0 },
            { 6, 1 }
        };
        double[] response = [3, 6, 7, 10, 11, 14];
        var linear = LinearModel.Fit(features, response);
        if (linear.Coefficients.Length != 3 || linear.Residuals.Length != 6)
            throw new InvalidOperationException("linear model");
        if (Math.Abs(linear.Coefficients[0] - 1) > 1e-8 || Math.Abs(linear.Coefficients[1] - 2) > 1e-8 || Math.Abs(linear.Coefficients[2] - 1) > 1e-8)
            throw new InvalidOperationException($"linear coefficients {linear.Coefficients[0]}, {linear.Coefficients[1]}, {linear.Coefficients[2]}");
        if (Math.Abs(linear.RSquared - 1) > 1e-10)
            throw new InvalidOperationException($"linear r squared {linear.RSquared}");
        if (linear.Covariance.GetLength(0) != 3 || linear.TStatistics.Length != 3)
            throw new InvalidOperationException("linear statistics");
        if (Math.Abs(linear.TStatistics[1] - linear.Coefficients[1] / linear.StandardErrors[1]) > 1e-8)
            throw new InvalidOperationException("linear t statistic");
        float[,] floatFeatures =
        {
            { 1, 0 },
            { 2, 1 },
            { 3, 0 },
            { 4, 1 },
            { 5, 0 },
            { 6, 1 }
        };
        float[] floatResponse = [3, 6, 7, 10, 11, 14];
        var floatLinear = LinearModel.Fit(floatFeatures, floatResponse);
        var genericLinear = LinearModel.Fit<float>(floatFeatures, floatResponse);
        if (Math.Abs(floatLinear.RSquared - genericLinear.RSquared) > 1e-6f || Math.Abs(floatLinear.Coefficients[1] - genericLinear.Coefficients[1]) > 1e-5f)
            throw new InvalidOperationException("float linear dispatch");

        var glm = new GeneralizedLinearModel<double>(GlmFamily.Normal);
        glm.Fit(features, response);
        if (Math.Abs(glm.Predict([3, 0]) - 7) > 1e-6)
            throw new InvalidOperationException($"glm {glm.Predict([3, 0])}");
        if (!glm.Converged || glm.StandardErrors.Count != 3 || glm.Deviance > 1e-8)
            throw new InvalidOperationException($"glm statistics {glm.Converged} {glm.Deviance}");
        var poisson = new GeneralizedLinearModel<double>(GlmFamily.Poisson);
        poisson.Fit(features, [1, 2, 3, 4, 5, 6]);
        if (poisson.Predict([2, 1]) <= 0 || !poisson.Converged || poisson.StandardErrors.Count != 3 || poisson.Deviance < 0)
            throw new InvalidOperationException($"poisson {poisson.Converged} {poisson.Deviance}");
        var binomial = new GeneralizedLinearModel<double>(GlmFamily.Binomial);
        binomial.Fit(features, [0, 0, 0, 1, 1, 1]);
        double probability = binomial.Predict([6, 1]);
        if (probability < 0 || probability > 1)
            throw new InvalidOperationException("binomial");

        var lasso = new LassoRegression<double>(0.01);
        lasso.Fit(features, response);
        if (lasso.Predict([3, 0]) < 4)
            throw new InvalidOperationException($"lasso {lasso.Predict([3, 0])}");
        var elastic = new ElasticNetRegression<double>(0.01, 0.5);
        elastic.Fit(features, response);
        if (elastic.Coefficients.Count != 2)
            throw new InvalidOperationException("elastic net");

        var tree = new RegressionTree<double>(maxDepth: 4);
        tree.Fit(features, response);
        if (Math.Abs(tree.Predict([1, 0]) - 3) > 2)
            throw new InvalidOperationException($"tree {tree.Predict([1, 0])}");
        var forest = new RegressionRandomForest<double>(trees: 8, seed: 2);
        forest.Fit(features, response);
        if (forest.Predict([6, 1]) < 8)
            throw new InvalidOperationException($"forest {forest.Predict([6, 1])}");
        if (double.IsNaN(forest.OutOfBagError) || forest.OutOfBagError < 0)
            throw new InvalidOperationException($"forest oob {forest.OutOfBagError}");

        Console.WriteLine("StatisticsLearning_test: PASS");
    }
}

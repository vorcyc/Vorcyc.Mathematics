using System.Numerics;

namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;

/// <summary>
/// 表示曲线拟合的结果。
/// </summary>
internal class FitResultFp64(Func<double, double> predict, double[] parameters, double mse)
{
    /// <summary>
    /// 拟合后的预测函数。
    /// </summary>
    public Func<double, double> Predict { get; } = predict ?? throw new ArgumentNullException(nameof(predict));

    /// <summary>
    /// 拟合参数，例如斜率、截距或多项式系数。
    /// </summary>
    public double[] Parameters { get; } = parameters ?? throw new ArgumentNullException(nameof(parameters));

    /// <summary>
    /// 均方误差 (MSE)，衡量拟合精度。
    /// </summary>
    public double MeanSquaredError { get; } = mse;

    /// <summary>
    /// 转换为泛型 FitResult。
    /// </summary>
    internal FitResult<T> ToGeneric<T>() where T : struct, IFloatingPointIeee754<T>
    {
        //var genericPredict = new Func<T, T>(x => (T)(object)Predict((double)(object)x));
        var genericPredict = new Func<T, T>(x => T.CreateChecked(Predict((double)(object)x)));
        var genericParameters = Array.ConvertAll(Parameters, p => T.CreateChecked(p));
        var genericMse = T.CreateChecked(MeanSquaredError);
        return new FitResult<T>(genericPredict, genericParameters, genericMse);
    }
}

/// <summary>
/// 表示曲线拟合的结果。
/// </summary>
internal class FitResultFp32(Func<float, float> predict, float[] parameters, float mse)
{
    /// <summary>
    /// 拟合后的预测函数。
    /// </summary>
    public Func<float, float> Predict { get; } = predict ?? throw new ArgumentNullException(nameof(predict));

    /// <summary>
    /// 拟合参数，例如斜率、截距或多项式系数。
    /// </summary>
    public float[] Parameters { get; } = parameters ?? throw new ArgumentNullException(nameof(parameters));

    /// <summary>
    /// 均方误差 (MSE)，衡量拟合精度。
    /// </summary>
    public float MeanSquaredError { get; } = mse;

    /// <summary>
    /// 转换为泛型 FitResult。
    /// </summary>
    internal FitResult<T> ToGeneric<T>() where T : struct, IFloatingPointIeee754<T>
    {
        var genericPredict = new Func<T, T>(x => (T)(object)Predict((float)(object)x));
        var genericParameters = Array.ConvertAll(Parameters, p => (T)(object)p);
        var genericMse = (T)(object)MeanSquaredError;
        return new FitResult<T>(genericPredict, genericParameters, genericMse);
    }
}

/// <summary>
/// Result of a curve fit.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the fit.</typeparam>
/// <param name="predict">Function that predicts a response from one predictor.</param>
/// <param name="parameters">Fitted coefficients, such as a slope, an intercept, or polynomial coefficients.</param>
/// <param name="mse">Mean squared error of the fit.</param>
public class FitResult<T>(Func<T, T> predict, T[] parameters, T mse) where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Gets the function that predicts a response from one predictor.
    /// </summary>
    public Func<T, T> Predict { get; } = predict ?? throw new ArgumentNullException(nameof(predict));

    /// <summary>
    /// Gets the fitted coefficients, such as a slope, an intercept, or polynomial coefficients.
    /// </summary>
    public T[] Parameters { get; } = parameters ?? throw new ArgumentNullException(nameof(parameters));

    /// <summary>
    /// Gets the mean squared error of the fit.
    /// </summary>
    public T MeanSquaredError { get; } = mse;
}

/// <summary>
/// Gaussian-process fit: mean prediction plus predictive standard deviation and variance, reusing the training kernel inverse.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the fit.</typeparam>
public class GaussianProcessFitResult<T> : FitResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Gets the predictive mean, which is the same function as <see cref="FitResult{T}.Predict"/>.
    /// </summary>
    public Func<T, T> PredictMean => Predict;

    /// <summary>
    /// Gets the predictive standard deviation, the square root of the non-negative predictive variance.
    /// </summary>
    public Func<T, T> PredictStd { get; }

    /// <summary>
    /// Gets the predictive variance <c>k(x*, x*) - k*^T K^-1 k*</c>.
    /// </summary>
    public Func<T, T> PredictVariance { get; }

    /// <summary>
    /// Creates a Gaussian-process fit.
    /// </summary>
    /// <param name="predictMean">Predictive mean.</param>
    /// <param name="predictVariance">Predictive variance. Its non-negative square root is stored as <see cref="PredictStd"/>.</param>
    /// <param name="parameters">Kernel parameters used by the fit.</param>
    /// <param name="mse">Mean squared error of the predictive mean on the training samples.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predictMean"/>, <paramref name="predictVariance"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    public GaussianProcessFitResult(
        Func<T, T> predictMean,
        Func<T, T> predictVariance,
        T[] parameters,
        T mse)
        : base(predictMean, parameters, mse)
    {
        PredictVariance = predictVariance ?? throw new ArgumentNullException(nameof(predictVariance));
        PredictStd = x =>
        {
            T variance = PredictVariance(x);
            return variance <= T.Zero ? T.Zero : T.Sqrt(variance);
        };
    }
}

/// <summary>
/// Result of a curve fit that accepts multivariate rows.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the fit.</typeparam>
/// <param name="predict">Optional function that predicts a response from one row. Null when no predictor is stored.</param>
/// <param name="parameters">Fitted coefficients, such as weights and a bias.</param>
/// <param name="mse">Mean squared error of the fit.</param>
public class MultiColumnFitResult<T>(Func<CurveFitRow<T>, T>? predict, T[] parameters, T mse)
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Gets the fitted coefficients, such as weights and a bias.
    /// </summary>
    public T[] Parameters { get; } = parameters ?? throw new ArgumentNullException(nameof(parameters));

    /// <summary>
    /// Gets the mean squared error of the fit.
    /// </summary>
    public T MeanSquaredError { get; } = mse;

    /// <summary>
    /// Gets the optional function that predicts a response from one row.
    /// </summary>
    public Func<CurveFitRow<T>, T>? Predict { get; } = predict;
}

/// <summary>
/// Multivariate Gaussian-process fit: predictive mean, standard deviation, and variance.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the fit.</typeparam>
public class MultiColumnGaussianProcessFitResult<T> : MultiColumnFitResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Gets the predictive mean, which is the same function as <see cref="MultiColumnFitResult{T}.Predict"/>.
    /// </summary>
    public Func<CurveFitRow<T>, T>? PredictMean => Predict;

    /// <summary>
    /// Gets the predictive standard deviation.
    /// </summary>
    public Func<CurveFitRow<T>, T> PredictStd { get; }

    /// <summary>
    /// Gets the predictive variance.
    /// </summary>
    public Func<CurveFitRow<T>, T> PredictVariance { get; }

    /// <summary>
    /// Creates a multivariate Gaussian-process fit.
    /// </summary>
    /// <param name="predictMean">Predictive mean.</param>
    /// <param name="predictVariance">Predictive variance. Its non-negative square root is stored as <see cref="PredictStd"/>.</param>
    /// <param name="parameters">Kernel parameters used by the fit.</param>
    /// <param name="mse">Mean squared error of the predictive mean on the training rows.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predictMean"/>, <paramref name="predictVariance"/>, or <paramref name="parameters"/> is <see langword="null"/>.</exception>
    public MultiColumnGaussianProcessFitResult(
        Func<CurveFitRow<T>, T> predictMean,
        Func<CurveFitRow<T>, T> predictVariance,
        T[] parameters,
        T mse)
        : base(predictMean, parameters, mse)
    {
        PredictVariance = predictVariance ?? throw new ArgumentNullException(nameof(predictVariance));
        PredictStd = x =>
        {
            T variance = PredictVariance(x);
            return variance <= T.Zero ? T.Zero : T.Sqrt(variance);
        };
    }
}


/// <summary>
/// Result of a Bayesian linear fit, including predictors and parameter uncertainty.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the fit.</typeparam>
public class BayesianFitResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Gets the posterior mean predictor. The argument is a feature vector without a bias term.
    /// </summary>
    public Func<T[], T> PredictMean { get; }

    /// <summary>
    /// Gets the posterior variance predictor. The argument is a feature vector without a bias term.
    /// </summary>
    public Func<T[], T> PredictVariance { get; }

    /// <summary>
    /// Gets the posterior mean of the weights, with the bias coefficient last.
    /// </summary>
    public T[] MeanParameters { get; }

    /// <summary>
    /// Gets the posterior covariance of the weights.
    /// </summary>
    public T[][] CovarianceMatrix { get; }

    /// <summary>
    /// Gets the mean squared error of the posterior mean on the training rows.
    /// </summary>
    public T MeanSquaredError { get; }

    /// <summary>
    /// Creates a Bayesian linear fit result.
    /// </summary>
    /// <param name="predictMean">Posterior mean predictor.</param>
    /// <param name="predictVariance">Posterior variance predictor.</param>
    /// <param name="meanParameters">Posterior mean of the weights.</param>
    /// <param name="covarianceMatrix">Posterior covariance of the weights.</param>
    /// <param name="mse">Training mean squared error.</param>
    /// <exception cref="ArgumentNullException"><paramref name="predictMean"/>, <paramref name="predictVariance"/>, <paramref name="meanParameters"/>, or <paramref name="covarianceMatrix"/> is <see langword="null"/>.</exception>
    public BayesianFitResult(Func<T[], T> predictMean, Func<T[], T> predictVariance, T[] meanParameters, T[][] covarianceMatrix, T mse)
    {
        PredictMean = predictMean ?? throw new ArgumentNullException(nameof(predictMean));
        PredictVariance = predictVariance ?? throw new ArgumentNullException(nameof(predictVariance));
        MeanParameters = meanParameters ?? throw new ArgumentNullException(nameof(meanParameters));
        CovarianceMatrix = covarianceMatrix ?? throw new ArgumentNullException(nameof(covarianceMatrix));
        MeanSquaredError = mse;
    }
}
using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning.Regression;

/// <summary>Coefficients, fitted values, residuals, and standard errors of a linear model.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class LinearModelResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Creates a linear-model result.</summary>
    /// <param name="coefficients">Intercept followed by the feature coefficients.</param>
    /// <param name="fitted">Fitted values.</param>
    /// <param name="residuals">Residuals.</param>
    /// <param name="standardErrors">Standard errors of the coefficients.</param>
    /// <param name="covariance">Coefficient covariance matrix.</param>
    /// <param name="rSquared">Coefficient of determination.</param>
    /// <param name="tStatistics">Coefficient estimates divided by their standard errors.</param>
    public LinearModelResult(
        T[] coefficients,
        T[] fitted,
        T[] residuals,
        T[] standardErrors,
        T[,]? covariance = null,
        T rSquared = default,
        T[]? tStatistics = null,
        T[]? pValues = null,
        T[,]? confidenceIntervals = null,
        T adjustedRSquared = default,
        T fStatistic = default)
    {
        Coefficients = coefficients;
        Fitted = fitted;
        Residuals = residuals;
        StandardErrors = standardErrors;
        Covariance = covariance ?? new T[0, 0];
        RSquared = rSquared;
        TStatistics = tStatistics ?? [];
        PValues = pValues ?? [];
        ConfidenceIntervals = confidenceIntervals ?? new T[0, 0];
        AdjustedRSquared = adjustedRSquared;
        FStatistic = fStatistic;
    }

    /// <summary>Intercept followed by the feature coefficients.</summary>
    public T[] Coefficients { get; }

    /// <summary>Fitted values.</summary>
    public T[] Fitted { get; }

    /// <summary>Residuals.</summary>
    public T[] Residuals { get; }

    /// <summary>Standard errors of the coefficients.</summary>
    public T[] StandardErrors { get; }

    /// <summary>Covariance matrix of the coefficient estimates.</summary>
    public T[,] Covariance { get; }

    /// <summary>Coefficient of determination.</summary>
    public T RSquared { get; }

    /// <summary>Coefficient estimates divided by their standard errors.</summary>
    public T[] TStatistics { get; }

    /// <summary>Two-sided p-values of the coefficient t statistics.</summary>
    public T[] PValues { get; }

    /// <summary>Lower and upper 95 percent confidence bounds, one row per coefficient.</summary>
    public T[,] ConfidenceIntervals { get; }

    /// <summary>Coefficient of determination adjusted for the number of coefficients.</summary>
    public T AdjustedRSquared { get; }

    /// <summary>Overall F statistic of the fitted model.</summary>
    public T FStatistic { get; }
}

/// <summary>Fits linear models and returns coefficients with fitted values, residuals, and standard errors.</summary>
public static class LinearModel
{
    /// <summary>Fits an ordinary linear model with an intercept.</summary>
    /// <typeparam name="T">Floating-point type of the model.</typeparam>
    /// <param name="x">Feature matrix.</param>
    /// <param name="y">Response values.</param>
    /// <returns>The fitted linear model.</returns>
    public static LinearModelResult<T> Fit<T>(T[,] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        LinearRegressionModel.ValidateTrainingData(x, y);
        var design = RegressionMathHelper.BuildDesignMatrixWithIntercept(x, context);
        var coefficients = RegressionMathHelper.SolveLeastSquares(design, y, context);
        int rows = x.GetLength(0);
        var fitted = new T[rows];
        var residuals = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, i =>
        {
            T value = T.Zero;
            for (int j = 0; j < coefficients.Length; j++)
                value += coefficients[j] * design[i, j];
            fitted[i] = value;
            residuals[i] = y[i] - value;
        }, workPerItem: coefficients.Length);

        T residualSum = T.Zero;
        for (int i = 0; i < rows; i++)
            residualSum += residuals[i] * residuals[i];

        int parameters = coefficients.Length;
        int degrees = Math.Max(rows - parameters, 1);
        T sigma2 = residualSum / T.CreateChecked(degrees);
        var gram = new Matrix<T>(parameters, parameters);
        ComputingContextExecution.ForEach(context, 0, parameters, r =>
        {
            for (int c = 0; c < parameters; c++)
            {
                T sum = T.Zero;
                for (int i = 0; i < rows; i++)
                    sum += design[i, r] * design[i, c];
                gram[r, c] = sum;
            }
        }, workPerItem: (long)parameters * rows);

        var standardErrors = new T[parameters];
        var covariance = new T[parameters, parameters];
        try
        {
            var inverseColumns = new T[parameters][];
            for (int c = 0; c < parameters; c++)
            {
                var unit = new T[parameters];
                unit[c] = T.One;
                inverseColumns[c] = gram.Solve(unit);
            }

            for (int c = 0; c < parameters; c++)
            {
                standardErrors[c] = T.Sqrt(T.Max(T.Zero, sigma2 * inverseColumns[c][c]));
                for (int r = 0; r < parameters; r++)
                    covariance[r, c] = sigma2 * inverseColumns[c][r];
            }
        }
        catch (Exception)
        {
            for (int c = 0; c < parameters; c++)
            {
                standardErrors[c] = T.NaN;
                for (int r = 0; r < parameters; r++)
                    covariance[r, c] = T.NaN;
            }
        }

        var meanParts = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, i => meanParts[i] = y[i], workPerItem: 1);
        T mean = T.Zero;
        for (int i = 0; i < rows; i++)
            mean += meanParts[i];
        mean /= T.CreateChecked(rows);
        var totalParts = new T[rows];
        ComputingContextExecution.ForEach(context, 0, rows, i => totalParts[i] = (y[i] - mean) * (y[i] - mean), workPerItem: 1);
        T total = T.Zero;
        for (int i = 0; i < rows; i++)
            total += totalParts[i];
        T rSquared = total == T.Zero
            ? (residualSum == T.Zero ? T.One : T.Zero)
            : T.One - residualSum / total;
        var tStatistics = new T[parameters];
        ComputingContextExecution.ForEach(context, 0, parameters, c =>
            tStatistics[c] = standardErrors[c] == T.Zero ? T.NaN : coefficients[c] / standardErrors[c], workPerItem: 1);

        var pValues = new T[parameters];
        var intervals = new T[parameters, 2];
        T critical = T.CreateChecked(Vorcyc.Mathematics.Statistics.StatisticalMath.StudentTCriticalValue(0.95, degrees));
        ComputingContextExecution.ForEach(context, 0, parameters, c =>
        {
            pValues[c] = standardErrors[c] == T.Zero
                ? (coefficients[c] == T.Zero ? T.One : T.Zero)
                : T.CreateChecked(Vorcyc.Mathematics.Statistics.StatisticalMath.StudentTTwoTailP(double.CreateChecked(tStatistics[c]), degrees));
            intervals[c, 0] = coefficients[c] - critical * standardErrors[c];
            intervals[c, 1] = coefficients[c] + critical * standardErrors[c];
        }, workPerItem: 1);

        T adjusted = rows <= parameters
            ? rSquared
            : T.One - (T.One - rSquared) * T.CreateChecked(rows - 1) / T.CreateChecked(rows - parameters);
        T explained = total - residualSum;
        int modelDegrees = Math.Max(parameters - 1, 1);
        T fStatistic = residualSum == T.Zero
            ? T.PositiveInfinity
            : (explained / T.CreateChecked(modelDegrees)) / (residualSum / T.CreateChecked(degrees));
        return new LinearModelResult<T>(coefficients, fitted, residuals, standardErrors, covariance, rSquared, tStatistics, pValues, intervals, adjusted, fStatistic);
    }
}

/// <summary>Distribution family of a generalized linear model.</summary>
public enum GlmFamily
{
    /// <summary>Normal distribution with the identity link.</summary>
    Normal,

    /// <summary>Binomial distribution with the logit link.</summary>
    Binomial,

    /// <summary>Poisson distribution with the log link.</summary>
    Poisson,

    /// <summary>Gamma distribution with the log link.</summary>
    Gamma,

    /// <summary>Inverse Gaussian distribution with the log link.</summary>
    InverseGaussian
}

/// <summary>Link function of a generalized linear model.</summary>
public enum GlmLink
{
    /// <summary>Use the default link of the selected family.</summary>
    Default,

    /// <summary>Identity link.</summary>
    Identity,

    /// <summary>Log link.</summary>
    Log,

    /// <summary>Logit link.</summary>
    Logit,

    /// <summary>Reciprocal link.</summary>
    Inverse
}

/// <summary>Generalized linear model fitted by iteratively reweighted least squares.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class GeneralizedLinearModel<T> : IRegressor<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly GlmFamily _family;
    private readonly GlmLink _link;
    private T[] _coefficients = [];
    private T[] _standardErrors = [];
    private T _deviance;
    private bool _converged;
    private bool _fitted;

    /// <summary>Creates a generalized linear model.</summary>
    /// <param name="family">Response distribution and link.</param>
    public GeneralizedLinearModel(GlmFamily family = GlmFamily.Normal)
        : this(family, GlmLink.Default)
    {
    }

    /// <summary>Creates a generalized linear model with a specified link.</summary>
    /// <param name="family">Response distribution.</param>
    /// <param name="link">Link function. Default keeps the family default.</param>
    public GeneralizedLinearModel(GlmFamily family, GlmLink link)
    {
        _family = family;
        _link = link;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Regression;

    /// <summary>Intercept followed by the feature coefficients.</summary>
    public IReadOnlyList<T> Coefficients =>
        _fitted ? _coefficients : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <summary>Standard errors of the fitted coefficients.</summary>
    public IReadOnlyList<T> StandardErrors =>
        _fitted ? _standardErrors : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <summary>Residual deviance of the fitted model.</summary>
    public T Deviance =>
        _fitted ? _deviance : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <summary>True when the coefficient iteration stopped because the coefficients stabilized.</summary>
    public bool Converged =>
        _fitted ? _converged : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <inheritdoc />
    public void Fit(T[,] x, T[] y)
    {
        LinearRegressionModel.ValidateTrainingData(x, y);
        var design = RegressionMathHelper.BuildDesignMatrixWithIntercept(x, null);
        int rows = x.GetLength(0);
        int columns = design.Columns;
        var beta = new T[columns];
        if (_family == GlmFamily.Normal && _link == GlmLink.Default)
        {
            _coefficients = RegressionMathHelper.SolveLeastSquares(design, y, null);
            FinishNormal(design, y, _coefficients);
            _fitted = true;
            return;
        }

        if (_link != GlmLink.Default || _family is GlmFamily.Gamma or GlmFamily.InverseGaussian or GlmFamily.Normal)
        {
            FitLinked(design, y);
            return;
        }

        for (int i = 0; i < rows; i++)
            beta[0] += y[i];
        beta[0] /= T.CreateChecked(rows);
        beta[0] = _family == GlmFamily.Poisson
            ? T.Log(T.Max(beta[0], T.CreateChecked(1e-3)))
            : T.Log(T.Max(beta[0], T.CreateChecked(1e-3)) / T.Max(T.One - beta[0], T.CreateChecked(1e-3)));

        _converged = false;
        for (int iteration = 0; iteration < 100; iteration++)
        {
            var weighted = new Matrix<T>(rows, columns);
            var working = new T[rows];
            ComputingContextExecution.ForEach(null, 0, rows, i =>
            {
                T eta = T.Zero;
                for (int j = 0; j < columns; j++)
                    eta += design[i, j] * beta[j];
                T mu, derivative, variance;
                if (_family == GlmFamily.Binomial)
                {
                    mu = T.One / (T.One + T.Exp(-eta));
                    mu = T.Clamp(mu, T.CreateChecked(1e-6), T.One - T.CreateChecked(1e-6));
                    derivative = mu * (T.One - mu);
                    variance = derivative;
                }
                else
                {
                    mu = T.Exp(T.Clamp(eta, T.CreateChecked(-20), T.CreateChecked(20)));
                    derivative = mu;
                    variance = T.Max(mu, T.CreateChecked(1e-6));
                }

                T weight = derivative * derivative / variance;
                T z = eta + (y[i] - mu) / derivative;
                T scale = T.Sqrt(T.Max(weight, T.CreateChecked(1e-12)));
                working[i] = z * scale;
                for (int j = 0; j < columns; j++)
                    weighted[i, j] = design[i, j] * scale;
            }, workPerItem: columns);

            var next = weighted.SolveLeastSquares(working, null);
            T change = T.Zero;
            for (int j = 0; j < columns; j++)
                change = T.Max(change, T.Abs(next[j] - beta[j]));
            beta = next;
            if (change <= T.CreateChecked(1e-8))
            {
                _converged = true;
                break;
            }
        }

        _coefficients = beta;
        FinishGlm(design, y, beta);
        _fitted = true;
    }

    void FitLinked(Matrix<T> design, T[] y)
    {
        int rows = design.Rows;
        int columns = design.Columns;
        var beta = new T[columns];
        T mean = T.Zero;
        for (int i = 0; i < rows; i++)
            mean += y[i];
        mean /= T.CreateChecked(rows);
        beta[0] = mean;
        GlmLink link = _link == GlmLink.Default
            ? _family == GlmFamily.Normal ? GlmLink.Identity : GlmLink.Log
            : _link;
        _converged = false;
        for (int iteration = 0; iteration < 100; iteration++)
        {
            var weighted = new Matrix<T>(rows, columns);
            var working = new T[rows];
            ComputingContextExecution.ForEach(null, 0, rows, i =>
            {
                T eta = T.Zero;
                for (int j = 0; j < columns; j++)
                    eta += design[i, j] * beta[j];
                T mu, derivative;
                switch (link)
                {
                    case GlmLink.Log:
                        mu = T.Exp(T.Clamp(eta, T.CreateChecked(-20), T.CreateChecked(20)));
                        derivative = mu;
                        break;
                    case GlmLink.Logit:
                        mu = T.One / (T.One + T.Exp(-eta));
                        mu = T.Clamp(mu, T.CreateChecked(1e-6), T.One - T.CreateChecked(1e-6));
                        derivative = mu * (T.One - mu);
                        break;
                    case GlmLink.Inverse:
                        eta = eta == T.Zero ? T.CreateChecked(1e-6) : eta;
                        mu = T.One / eta;
                        derivative = -mu * mu;
                        break;
                    default:
                        mu = eta;
                        derivative = T.One;
                        break;
                }

                T variance = _family switch
                {
                    GlmFamily.Binomial => T.Max(mu * (T.One - mu), T.CreateChecked(1e-6)),
                    GlmFamily.Poisson => T.Max(mu, T.CreateChecked(1e-6)),
                    GlmFamily.Gamma => T.Max(mu * mu, T.CreateChecked(1e-6)),
                    GlmFamily.InverseGaussian => T.Max(mu * mu * mu, T.CreateChecked(1e-6)),
                    _ => T.One,
                };
                T weight = derivative * derivative / variance;
                T z = eta + (y[i] - mu) / (derivative == T.Zero ? T.CreateChecked(1e-6) : derivative);
                T scale = T.Sqrt(T.Max(weight, T.CreateChecked(1e-12)));
                working[i] = z * scale;
                for (int j = 0; j < columns; j++)
                    weighted[i, j] = design[i, j] * scale;
            }, workPerItem: columns);

            var next = weighted.SolveLeastSquares(working, null);
            T change = T.Zero;
            for (int j = 0; j < columns; j++)
                change = T.Max(change, T.Abs(next[j] - beta[j]));
            beta = next;
            if (change <= T.CreateChecked(1e-8))
            {
                _converged = true;
                break;
            }
        }

        _coefficients = beta;
        FinishGlm(design, y, beta);
        _fitted = true;
    }

    void FinishNormal(Matrix<T> design, T[] y, T[] beta)
    {
        int rows = design.Rows;
        int columns = design.Columns;
        var errors = new T[rows];
        ComputingContextExecution.ForEach(null, 0, rows, i =>
        {
            T fit = T.Zero;
            for (int j = 0; j < columns; j++)
                fit += design[i, j] * beta[j];
            errors[i] = y[i] - fit;
        }, workPerItem: columns);

        T residualSum = T.Zero;
        for (int i = 0; i < rows; i++)
            residualSum += errors[i] * errors[i];

        _deviance = residualSum;
        _converged = true;
        int degrees = Math.Max(rows - columns, 1);
        T dispersion = residualSum / T.CreateChecked(degrees);
        _standardErrors = CoefficientErrors(design, beta, dispersion, weighted: false);
    }

    void FinishGlm(Matrix<T> design, T[] y, T[] beta)
    {
        int rows = design.Rows;
        int columns = design.Columns;
        var parts = new T[rows];
        ComputingContextExecution.ForEach(null, 0, rows, i =>
        {
            T eta = T.Zero;
            for (int j = 0; j < columns; j++)
                eta += design[i, j] * beta[j];
            T part = T.Zero;
            if (_family == GlmFamily.Binomial)
            {
                T mu = T.Clamp(T.One / (T.One + T.Exp(-eta)), T.CreateChecked(1e-12), T.One - T.CreateChecked(1e-12));
                T yi = T.Clamp(y[i], T.Zero, T.One);
                if (yi > T.Zero)
                    part += yi * T.Log(yi / mu);
                if (yi < T.One)
                    part += (T.One - yi) * T.Log((T.One - yi) / (T.One - mu));
            }
            else
            {
                T mu = T.Max(T.Exp(T.Clamp(eta, T.CreateChecked(-20), T.CreateChecked(20))), T.CreateChecked(1e-12));
                T yi = T.Max(y[i], T.Zero);
                if (yi > T.Zero)
                    part += yi * T.Log(yi / mu) - (yi - mu);
                else
                    part += mu;
            }

            parts[i] = part;
        }, workPerItem: columns);

        T deviance = T.Zero;
        for (int i = 0; i < rows; i++)
            deviance += parts[i];

        _deviance = T.CreateChecked(2) * deviance;
        _standardErrors = CoefficientErrors(design, beta, T.One, weighted: true);
    }

    T[] CoefficientErrors(Matrix<T> design, T[] beta, T dispersion, bool weighted)
    {
        int rows = design.Rows;
        int columns = design.Columns;
        var gram = new Matrix<T>(columns, columns);
        ComputingContextExecution.ForEach(null, 0, columns, r =>
        {
            for (int c = 0; c < columns; c++)
            {
                T sum = T.Zero;
                for (int i = 0; i < rows; i++)
                {
                    T weight = T.One;
                    if (weighted)
                    {
                        T eta = T.Zero;
                        for (int j = 0; j < columns; j++)
                            eta += design[i, j] * beta[j];
                        if (_family == GlmFamily.Binomial)
                        {
                            T mu = T.Clamp(T.One / (T.One + T.Exp(-eta)), T.CreateChecked(1e-6), T.One - T.CreateChecked(1e-6));
                            weight = mu * (T.One - mu);
                        }
                        else
                        {
                            weight = T.Max(T.Exp(T.Clamp(eta, T.CreateChecked(-20), T.CreateChecked(20))), T.CreateChecked(1e-6));
                        }
                    }

                    sum += weight * design[i, r] * design[i, c];
                }

                gram[r, c] = sum;
            }
        }, workPerItem: (long)columns * rows);

        var errors = new T[columns];
        try
        {
            for (int c = 0; c < columns; c++)
            {
                var unit = new T[columns];
                unit[c] = T.One;
                var column = gram.Solve(unit);
                errors[c] = T.Sqrt(T.Max(T.Zero, dispersion * column[c]));
            }
        }
        catch (Exception)
        {
            for (int c = 0; c < columns; c++)
                errors[c] = T.NaN;
        }

        return errors;
    }

    /// <inheritdoc />
    public T Predict(T[] sample)
    {
        if (!_fitted)
            throw new InvalidOperationException("The model has not been fitted yet.");
        T eta = _coefficients[0];
        for (int j = 0; j < sample.Length; j++)
            eta += _coefficients[j + 1] * sample[j];
        return _family switch
        {
            GlmFamily.Binomial => T.One / (T.One + T.Exp(-eta)),
            GlmFamily.Poisson => T.Exp(eta),
            _ => eta
        };
    }
}

/// <summary>Lasso and elastic-net regression fitted by coordinate descent.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class ElasticNetRegression<T> : IRegressor<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly T _lambda;
    private readonly T _alpha;
    private T _intercept;
    private T[] _coefficients = [];
    private bool _fitted;

    /// <summary>Creates an elastic-net model. An alpha of 1 is the lasso.</summary>
    /// <param name="lambda">Regularization strength.</param>
    /// <param name="alpha">Mixing parameter. 1 is the lasso, and values between 0 and 1 mix the L1 and L2 penalties.</param>
    public ElasticNetRegression(T lambda, T? alpha = null)
    {
        if (lambda < T.Zero)
            throw new ArgumentOutOfRangeException(nameof(lambda));
        _lambda = lambda;
        _alpha = alpha ?? T.One;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Regression;

    /// <summary>Feature coefficients.</summary>
    public IReadOnlyList<T> Coefficients =>
        _fitted ? _coefficients : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <summary>Intercept.</summary>
    public T Intercept =>
        _fitted ? _intercept : throw new InvalidOperationException("The model has not been fitted yet.");

    /// <inheritdoc />
    public void Fit(T[,] x, T[] y)
    {
        LinearRegressionModel.ValidateTrainingData(x, y);
        int rows = x.GetLength(0);
        int columns = x.GetLength(1);
        var means = new T[columns];
        T yMean = T.Zero;
        for (int i = 0; i < rows; i++)
            yMean += y[i];
        yMean /= T.CreateChecked(rows);
        ComputingContextExecution.ForEach(null, 0, columns, j =>
        {
            T sum = T.Zero;
            for (int i = 0; i < rows; i++)
                sum += x[i, j];
            means[j] = sum / T.CreateChecked(rows);
        }, workPerItem: rows);

        var beta = new T[columns];
        T l1 = _lambda * _alpha;
        T l2 = _lambda * (T.One - _alpha);
        for (int iteration = 0; iteration < 200; iteration++)
        {
            for (int j = 0; j < columns; j++)
            {
                var rhoParts = new T[rows];
                var normParts = new T[rows];
                ComputingContextExecution.ForEach(null, 0, rows, i =>
                {
                    T residual = y[i] - yMean;
                    for (int k = 0; k < columns; k++)
                    {
                        if (k == j)
                            continue;
                        residual -= (x[i, k] - means[k]) * beta[k];
                    }

                    T centered = x[i, j] - means[j];
                    rhoParts[i] = centered * residual;
                    normParts[i] = centered * centered;
                }, workPerItem: columns);

                T rho = T.Zero;
                T norm = T.Zero;
                for (int i = 0; i < rows; i++)
                {
                    rho += rhoParts[i];
                    norm += normParts[i];
                }

                rho /= T.CreateChecked(rows);
                norm /= T.CreateChecked(rows);
                T shrunk = rho > l1 ? rho - l1 : rho < -l1 ? rho + l1 : T.Zero;
                beta[j] = shrunk / (norm + l2 + T.CreateChecked(1e-12));
            }
        }

        _coefficients = beta;
        _intercept = yMean;
        for (int j = 0; j < columns; j++)
            _intercept -= means[j] * beta[j];
        _fitted = true;
    }

    /// <inheritdoc />
    public T Predict(T[] sample)
    {
        if (!_fitted)
            throw new InvalidOperationException("The model has not been fitted yet.");
        T value = _intercept;
        for (int j = 0; j < _coefficients.Length; j++)
            value += _coefficients[j] * sample[j];
        return value;
    }
}

/// <summary>Lasso regression, equivalent to an elastic net with mixing parameter 1.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class LassoRegression<T> : IRegressor<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly ElasticNetRegression<T> _model;

    /// <summary>Creates a lasso model.</summary>
    /// <param name="lambda">L1 regularization strength.</param>
    public LassoRegression(T lambda)
    {
        _model = new ElasticNetRegression<T>(lambda, T.One);
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Regression;

    /// <summary>Feature coefficients.</summary>
    public IReadOnlyList<T> Coefficients => _model.Coefficients;

    /// <summary>Intercept.</summary>
    public T Intercept => _model.Intercept;

    /// <inheritdoc />
    public void Fit(T[,] x, T[] y) => _model.Fit(x, y);

    /// <inheritdoc />
    public T Predict(T[] sample) => _model.Predict(sample);
}

/// <summary>Regression tree that predicts the mean response of a leaf.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class RegressionTree<T> : IRegressor<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly int _maxDepth;
    private readonly int _minSamplesSplit;
    private RegressionTreeCore<T>? _tree;

    /// <summary>Creates a regression tree.</summary>
    /// <param name="maxDepth">Maximum tree depth.</param>
    /// <param name="minSamplesSplit">Minimum samples required to split a node.</param>
    public RegressionTree(int maxDepth = 8, int minSamplesSplit = 2)
    {
        _maxDepth = maxDepth;
        _minSamplesSplit = minSamplesSplit;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Regression;

    /// <inheritdoc />
    public void Fit(T[,] x, T[] y)
    {
        LinearRegressionModel.ValidateTrainingData(x, y);
        _tree = RegressionTreeCore<T>.Fit(x, y, _maxDepth, _minSamplesSplit, context: null);
    }

    internal void Fit(T[,] x, T[] y, int[] indices, HashSet<int>? features) =>
        _tree = RegressionTreeCore<T>.Fit(x, y, _maxDepth, _minSamplesSplit, indices, features, null);

    /// <inheritdoc />
    public T Predict(T[] sample)
    {
        if (_tree == null)
            throw new InvalidOperationException("The model has not been fitted yet.");
        return _tree.Predict(sample);
    }
}

/// <summary>Random forest of regression trees.</summary>
/// <typeparam name="T">Floating-point type of the model.</typeparam>
public sealed class RegressionRandomForest<T> : IRegressor<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly int _trees;
    private readonly int _maxDepth;
    private readonly int _minSamplesSplit;
    private readonly int _seed;
    private RegressionTree<T>[] _forest = [];
    private T _outOfBagError;

    /// <summary>Creates a regression random forest.</summary>
    /// <param name="trees">Number of trees.</param>
    /// <param name="maxDepth">Maximum depth of each tree.</param>
    /// <param name="minSamplesSplit">Minimum samples required to split a node.</param>
    /// <param name="seed">Seed of the bootstrap generator.</param>
    public RegressionRandomForest(int trees = 25, int maxDepth = 8, int minSamplesSplit = 2, int seed = 1)
    {
        _trees = trees;
        _maxDepth = maxDepth;
        _minSamplesSplit = minSamplesSplit;
        _seed = seed;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Regression;

    /// <summary>Mean squared out-of-bag prediction error from the last fit.</summary>
    public T OutOfBagError =>
        _forest.Length == 0 ? throw new InvalidOperationException("The model has not been fitted yet.") : _outOfBagError;

    /// <inheritdoc />
    public void Fit(T[,] x, T[] y)
    {
        LinearRegressionModel.ValidateTrainingData(x, y);
        int rows = x.GetLength(0);
        int columns = x.GetLength(1);
        int featureCount = Math.Max(1, (int)Math.Sqrt(columns));
        var random = new System.Random(_seed);
        var seeds = new int[_trees];
        for (int t = 0; t < _trees; t++)
            seeds[t] = random.Next();

        _forest = new RegressionTree<T>[_trees];
        var samples = new int[_trees][];
        ComputingContextExecution.ForEach(null, 0, _trees, t =>
        {
            var local = new System.Random(seeds[t]);
            int[] indices = EnsembleHelpers.CreateBootstrapIndices(rows, local);
            samples[t] = indices;
            var features = new HashSet<int>();
            while (features.Count < featureCount)
                features.Add(local.Next(columns));
            var tree = new RegressionTree<T>(_maxDepth, _minSamplesSplit);
            tree.Fit(x, y, indices, features);
            _forest[t] = tree;
        }, workPerItem: rows);

        var errors = new T[rows];
        var included = new bool[rows];
        ComputingContextExecution.ForEach(null, 0, rows, i =>
        {
            var sample = new T[columns];
            for (int j = 0; j < columns; j++)
                sample[j] = x[i, j];
            T prediction = T.Zero;
            int used = 0;
            for (int t = 0; t < _trees; t++)
            {
                bool heldOut = true;
                foreach (int index in samples[t])
                {
                    if (index == i)
                    {
                        heldOut = false;
                        break;
                    }
                }

                if (!heldOut)
                    continue;
                prediction += _forest[t].Predict(sample);
                used++;
            }

            if (used == 0)
                return;
            T error = y[i] - prediction / T.CreateChecked(used);
            errors[i] = error * error;
            included[i] = true;
        }, workPerItem: (long)_trees * rows);

        T errorSum = T.Zero;
        int counted = 0;
        for (int i = 0; i < rows; i++)
        {
            if (!included[i])
                continue;
            errorSum += errors[i];
            counted++;
        }

        _outOfBagError = counted == 0 ? T.NaN : errorSum / T.CreateChecked(counted);
    }

    /// <inheritdoc />
    public T Predict(T[] sample)
    {
        if (_forest.Length == 0)
            throw new InvalidOperationException("The model has not been fitted yet.");
        T sum = T.Zero;
        foreach (var tree in _forest)
            sum += tree.Predict(sample);
        return sum / T.CreateChecked(_forest.Length);
    }
}

namespace Vorcyc.Mathematics.MachineLearning.CurveFitting;
using System;
using System.Numerics;
/// <summary>
/// Fits curves to paired samples.
/// </summary>
/// <typeparam name="T">IEEE 754 floating-point type of the samples. Sinusoidal and cubic-spline fits support only <see cref="float"/> and <see cref="double"/>.</typeparam>
public static class CurveFitter<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    // 检查输入数据的有效性
    private static void ValidateInput(Span<T> xData, Span<T> yData)
    {
        if (xData.IsEmpty || yData.IsEmpty)
            throw new ArgumentException("Input data cannot be empty.");
        if (xData.Length != yData.Length || xData.Length == 0)
            throw new ArgumentException("xData and yData must have the same non-zero length.");
    }
    private static void ValidateInput(CurveFitRow<T>[] xData, Span<T> yData)
    {
        ArgumentNullException.ThrowIfNull(xData);
        if (xData.Length == 0 || yData.IsEmpty)
            throw new ArgumentException("Input data cannot be empty.");
        if (xData.Length != yData.Length || xData.Length == 0)
            throw new ArgumentException("xData and yData must have the same non-zero length.");
    }
    private static void ValidateType()
    {
        if (typeof(T) != typeof(float) && typeof(T) != typeof(double))
            throw new NotSupportedException("Only float and double are supported.");
    }
    /// <summary>
    /// Statistics / VectorSpan 式分发。Normal 走标量；Parallel 达阈值走 <c>Fit_Parallel</c>（分段 SIMD）；否则 SIMD（仅 float/double，低于阈值的 Parallel 也走 SIMD）。
    /// </summary>
    private static CurveFitDispatchKind ResolveDispatch(ComputingContext? context, int dataLength, string key)
        => CurveFittingExecution.ResolveDispatch<T>(context, dataLength, workPerItem: 1, key: key);

    /// <summary>
    /// Fits the line <c>y = ax + b</c>.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="context">Optional execution policy. Normal uses the scalar kernel. Parallel uses segmented SIMD when the input reaches the parallel threshold; otherwise SIMD is used for <see cref="float"/> and <see cref="double"/>. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted line, its slope and intercept, and the mean squared error.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, or the two sequences have different lengths.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Linear(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return ResolveDispatch(context, xData.Length, DispatchKeys.FitLinear) switch
        {
            CurveFitDispatchKind.Normal => LinearRegession.Fit_Normal(xData, yData, cancellationToken),
            CurveFitDispatchKind.Parallel => LinearRegession.Fit_Parallel(xData, yData, context, cancellationToken),
            _ => LinearRegession.Fit_Simd(xData, yData, cancellationToken)
        };
    }

    /// <summary>
    /// Fits <c>y = a0 + a1*x + a2*x^2 + ... + an*x^n</c>.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="degree">Degree of the polynomial.</param>
    /// <param name="context">Optional execution policy. Normal uses the scalar kernel. Parallel uses segmented SIMD when the input reaches the parallel threshold; otherwise SIMD is used for <see cref="float"/> and <see cref="double"/>. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted polynomial, its coefficients, and the mean squared error.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, the sequences have different lengths, <paramref name="degree"/> is negative, or <paramref name="degree"/> is not less than the number of points.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Polynomial(
        Span<T> xData, Span<T> yData, int degree, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return ResolveDispatch(context, xData.Length, DispatchKeys.FitPolynomial) switch
        {
            CurveFitDispatchKind.Normal => PolynomialRegression.Fit_Normal(xData, yData, degree, cancellationToken),
            CurveFitDispatchKind.Parallel => PolynomialRegression.Fit_Parallel(xData, yData, degree, context, cancellationToken),
            _ => PolynomialRegression.Fit_Simd(xData, yData, degree, cancellationToken)
        };
    }
    /// <summary>
    /// Fits <c>y = a * e^(bx)</c>.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples. Every value must be positive.</param>
    /// <param name="context">Optional execution policy. Normal uses the scalar kernel. Parallel uses segmented SIMD when the input reaches the parallel threshold; otherwise SIMD is used for <see cref="float"/> and <see cref="double"/>. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted exponential curve, its coefficients, and the mean squared error.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, the sequences have different lengths, or a response value is not positive.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Exponential(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return ResolveDispatch(context, xData.Length, DispatchKeys.FitExponential) switch
        {
            CurveFitDispatchKind.Normal => ExponentialRegression.Fit_Normal(xData, yData, cancellationToken),
            CurveFitDispatchKind.Parallel => ExponentialRegression.Fit_Parallel(xData, yData, context, cancellationToken),
            _ => ExponentialRegression.Fit_Simd(xData, yData, cancellationToken)
        };
    }
    /// <summary>
    /// Fits <c>y = a + b * ln(x)</c>.
    /// </summary>
    /// <param name="xData">Predictor samples. Every value must be positive.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="context">Optional execution policy. Normal uses the scalar kernel. Parallel uses segmented SIMD when the input reaches the parallel threshold; otherwise SIMD is used for <see cref="float"/> and <see cref="double"/>. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted logarithmic curve, its coefficients, and the mean squared error.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, the sequences have different lengths, or a predictor value is not positive.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Logarithmic(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return ResolveDispatch(context, xData.Length, DispatchKeys.FitLogarithmic) switch
        {
            CurveFitDispatchKind.Normal => LogarithmicRegression.Fit_Normal(xData, yData, cancellationToken),
            CurveFitDispatchKind.Parallel => LogarithmicRegression.Fit_Parallel(xData, yData, context, cancellationToken),
            _ => LogarithmicRegression.Fit_Simd(xData, yData, cancellationToken)
        };
    }
    /// <summary>
    /// Fits <c>y = a * x^b</c>.
    /// </summary>
    /// <param name="xData">Predictor samples. Every value must be positive.</param>
    /// <param name="yData">Response samples. Every value must be positive.</param>
    /// <param name="context">Optional execution policy. Normal uses the scalar kernel. Parallel uses segmented SIMD when the input reaches the parallel threshold; otherwise SIMD is used for <see cref="float"/> and <see cref="double"/>. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted power curve, its coefficients, and the mean squared error.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, the sequences have different lengths, or a sample is not positive.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Power(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return ResolveDispatch(context, xData.Length, DispatchKeys.FitPower) switch
        {
            CurveFitDispatchKind.Normal => PowerRegression.Fit_Normal(xData, yData, cancellationToken),
            CurveFitDispatchKind.Parallel => PowerRegression.Fit_Parallel(xData, yData, context, cancellationToken),
            _ => PowerRegression.Fit_Simd(xData, yData, cancellationToken)
        };
    }
    /// <summary>
    /// Fits <c>y = A * sin(Bx + C) + D</c>.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="maxIterations">Maximum number of optimizer iterations. The default is 100.</param>
    /// <param name="context">Optional execution policy. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted sinusoid, its amplitude, frequency, phase, and offset, and the mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, fewer than four points are supplied, <paramref name="maxIterations"/> is not positive, or the predictors have no span.</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not <see cref="float"/> or <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">The fit does not converge to finite parameters.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Sinusoidal(
        Span<T> xData, Span<T> yData, int maxIterations = 100, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        ValidateType();
        return SinusoidalRegression.Fit(xData, yData, maxIterations, context, cancellationToken);
    }
    /// <summary>
    /// Builds a cubic spline that passes through the samples.
    /// </summary>
    /// <param name="xData">Predictor samples. Values must be monotonically increasing.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="context">Optional execution policy. Spline coefficients are solved serially. The mean squared error may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The interpolating spline and its mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, fewer than two points are supplied, or <paramref name="xData"/> is not monotonically increasing.</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is not <see cref="float"/> or <see cref="double"/>.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> CubicSpline(
        Span<T> xData, Span<T> yData, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        ValidateType();
        return CubicSplineInterpolation<T>.Fit_CubicSpline(xData, yData, context, cancellationToken);
    }
    /// <summary>
    /// Fits a locally weighted regression (LOWESS) through the samples.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="bandwidth">Kernel bandwidth. Null uses 0.3 times the range of <paramref name="xData"/>.</param>
    /// <param name="context">Optional execution policy. Evaluation of the fitted points may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The local predictor and its mean squared error. The parameter array is empty.</returns>
    /// <exception cref="ArgumentException">The sequences have different lengths, fewer than two points are supplied, or <paramref name="bandwidth"/> is not positive.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> LocallyWeighted(
        Span<T> xData, Span<T> yData, T? bandwidth = null, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        if (xData.Length != yData.Length || xData.Length < 2)
            throw new ArgumentException("Data point counts must be equal and there must be at least 2 points.");
        return new LocallyWeightedRegression<T>(xData, yData, bandwidth).Fit(context, cancellationToken);
    }

    /// <summary>
    /// Smooths the series with a centered moving average.
    /// </summary>
    /// <param name="xData">Predictor samples. Values must be strictly increasing.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="windowSize">Odd, positive window length. It cannot exceed the number of points.</param>
    /// <param name="context">Optional execution policy. Each window may be smoothed in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The smoothed series and its mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, <paramref name="xData"/> is not strictly increasing, or <paramref name="windowSize"/> is not a positive odd length no greater than the sample count.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> MovingAverage(
        T[] xData, T[] yData, int windowSize, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return MovingAverageFitter.Fit(xData, yData, windowSize, context, cancellationToken);
    }
    /// <summary>
    /// Fits <paramref name="model"/> by damped nonlinear least squares, using the default optimizer settings.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="model">Model <c>f(x, parameters)</c>.</param>
    /// <param name="initialParams">Initial parameter guess.</param>
    /// <param name="context">Optional execution policy. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted parameters, a predictor, and the mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>, or <paramref name="initialParams"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Fit_Normal(Span<T> xData, Span<T> yData,
        Func<T, T[], T> model, T[] initialParams, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return NonlinearRegression.Fit_Normal(
            xData, yData, model, initialParams, context: context,
            cancellationToken: cancellationToken);
    }
    /// <summary>
    /// Fits <paramref name="model"/> by damped nonlinear least squares.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="model">Model <c>f(x, parameters)</c>.</param>
    /// <param name="initialParams">Initial parameter guess.</param>
    /// <param name="maxIterations">Maximum number of iterations. The default is 5000.</param>
    /// <param name="tolerance">Convergence tolerance. Null uses 1e-6.</param>
    /// <param name="initialLambda">Initial damping factor. Null uses 0.001.</param>
    /// <param name="lambdaIncreaseFactor">Factor used to increase the damping factor. Null uses 10.</param>
    /// <param name="lambdaDecreaseFactor">Factor used to decrease the damping factor. Null uses 10.</param>
    /// <param name="stepSize">Step used for numerical partial derivatives. Null uses 1e-6.</param>
    /// <param name="residualTolerance">Residual sum-of-squares threshold. Null disables that stop.</param>
    /// <param name="context">Optional execution policy. Residual and Jacobian assembly may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted parameters, a predictor, and the mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, or <paramref name="maxIterations"/> is not positive.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>, or <paramref name="initialParams"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="InvalidOperationException">A linear step cannot be solved because the normal matrix is singular.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static FitResult<T> Nonlinear(Span<T> xData, Span<T> yData,
        Func<T, T[], T> model, T[] initialParams,
        int maxIterations = 5000,
        T? tolerance = null,
        T? initialLambda = null,
        T? lambdaIncreaseFactor = null,
        T? lambdaDecreaseFactor = null,
        T? stepSize = null,
        T? residualTolerance = null,
        ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return NonlinearRegression.Fit_Normal(
            xData, yData, model, initialParams, maxIterations, tolerance, initialLambda,
            lambdaIncreaseFactor, lambdaDecreaseFactor, stepSize, residualTolerance, context,
            cancellationToken);
    }
    /// <summary>
    /// Fits a multivariate <paramref name="model"/> by damped nonlinear least squares.
    /// </summary>
    /// <param name="xData">Predictor rows. Each row is one observation.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="model">Model <c>f(x, parameters)</c>.</param>
    /// <param name="initialParams">Initial parameter guess.</param>
    /// <param name="maxIterations">Maximum number of iterations. The default is 5000.</param>
    /// <param name="tolerance">Convergence tolerance. Null uses 1e-6.</param>
    /// <param name="initialLambda">Initial damping factor. Null uses 0.001.</param>
    /// <param name="lambdaIncreaseFactor">Factor used to increase the damping factor. Null uses 10.</param>
    /// <param name="lambdaDecreaseFactor">Factor used to decrease the damping factor. Null uses 10.</param>
    /// <param name="stepSize">Step used for numerical partial derivatives. Null uses 1e-6.</param>
    /// <param name="residualTolerance">Residual sum-of-squares threshold. Null disables that stop.</param>
    /// <param name="context">Optional execution policy. Residual and Jacobian assembly may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The fitted parameters, a row predictor, and the mean squared error.</returns>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, <paramref name="maxIterations"/> is not positive, a row is empty, or the rows do not share one width.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> is <see langword="null"/>, or <paramref name="initialParams"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static MultiColumnFitResult<T> Nonlinear(CurveFitRow<T>[] xData, Span<T> yData,
        Func<CurveFitRow<T>, T[], T> model, T[] initialParams,
        int maxIterations = 5000,
        T? tolerance = null,
        T? initialLambda = null,
        T? lambdaIncreaseFactor = null,
        T? lambdaDecreaseFactor = null,
        T? stepSize = null,
        T? residualTolerance = null,
        ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return NonlinearRegression.Fit_MultiColumn_Normal(
            xData, yData, model, initialParams, maxIterations, tolerance, initialLambda,
            lambdaIncreaseFactor, lambdaDecreaseFactor, stepSize, residualTolerance, context,
            cancellationToken);
    }
    /// <summary>
    /// Fits a Gaussian process with an RBF kernel to one predictor column.
    /// </summary>
    /// <param name="xData">Predictor samples.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="lengthScale">RBF length scale. Zero selects 1.</param>
    /// <param name="signalVariance">Signal variance. Zero selects 1.</param>
    /// <param name="noiseVariance">Noise variance added to the kernel diagonal. Zero selects 0.01.</param>
    /// <param name="context">Optional execution policy. Kernel assembly and inversion may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel kernel assembly, inversion, and prediction.</param>
    /// <returns>A fit whose <see cref="GaussianProcessFitResult{T}.PredictStd"/> and <see cref="GaussianProcessFitResult{T}.PredictVariance"/> reuse the training kernel inverse.</returns>
    /// <exception cref="ArgumentException"><paramref name="xData"/> or <paramref name="yData"/> is empty, or the two sequences have different lengths.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static GaussianProcessFitResult<T> GaussianProcess(Span<T> xData, Span<T> yData,
        T lengthScale = default, T signalVariance = default, T noiseVariance = default,
        ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return GaussianProcessRegression.Fit(
            xData, yData, lengthScale, signalVariance, noiseVariance, context, cancellationToken);
    }
    /// <summary>
    /// Fits a Gaussian process with an RBF kernel to multivariate rows.
    /// </summary>
    /// <param name="xData">Predictor rows. Each row is one observation.</param>
    /// <param name="yData">Response samples.</param>
    /// <param name="lengthScale">RBF length scale. Zero selects 1.</param>
    /// <param name="signalVariance">Signal variance. Zero selects 1.</param>
    /// <param name="noiseVariance">Noise variance added to the kernel diagonal. Zero selects 0.01.</param>
    /// <param name="context">Optional execution policy. Kernel assembly and inversion may run in parallel.</param>
    /// <param name="cancellationToken">Token used to cancel kernel assembly, inversion, and prediction.</param>
    /// <returns>A fit that includes <see cref="MultiColumnGaussianProcessFitResult{T}.PredictStd"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xData"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The sequences are empty or have different lengths, a row is empty, or the rows do not share one width.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static MultiColumnGaussianProcessFitResult<T> GaussianProcess(CurveFitRow<T>[] xData, Span<T> yData,
        T lengthScale = default, T signalVariance = default, T noiseVariance = default,
        ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        ValidateInput(xData, yData);
        return GaussianProcessRegression.Fit(
            xData, yData, lengthScale, signalVariance, noiseVariance, context, cancellationToken);
    }
    /// <summary>
    /// Fits a Bayesian linear model and returns parameter uncertainty.
    /// </summary>
    /// <param name="xData">Predictor rows. Each row is one observation.</param>
    /// <param name="yData">Observed responses, one per row.</param>
    /// <param name="alpha">Precision of the isotropic Gaussian prior on the weights.</param>
    /// <param name="beta">Precision of the observation noise.</param>
    /// <param name="context">Optional execution policy. Null uses the ambient context.</param>
    /// <param name="cancellationToken">Token used to cancel the fit.</param>
    /// <returns>The posterior mean, predictive variance, and parameter covariance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xData"/> or <paramref name="yData"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xData"/> and <paramref name="yData"/> have different lengths, or the input is empty.</exception>
    /// <exception cref="OperationCanceledException">The fit was canceled.</exception>
    public static BayesianFitResult<T> BayesianLinear(
        CurveFitRow<T>[] xData, T[] yData, T alpha, T beta, ComputingContext? context = null,
        CancellationToken cancellationToken = default)
    {
        return BayesianLinearRegression<T>.Fit(xData, yData, alpha, beta, context, cancellationToken);
    }
}

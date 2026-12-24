namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Scalar unscented Kalman filter with three sigma points: the mean and the mean plus or minus the square root of the covariance. The points have equal weight.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <remarks>
/// A, B, and H are stored by the constructor and are not read by Predict or Update.
/// Predict pushes the three points through stateTransitionFunc, replaces the state with their mean, and adds Q to their variance.
/// Update does the same with measurementFunc, sets the gain to the cross-covariance divided by the measurement variance, and subtracts K * measurementVariance * K from the covariance.
/// </remarks>
//[Filter(design: FilterDesignMethod.UnscentedKalman, structure: FilterStructure.Kalman, description: "一维无迹卡尔曼滤波器")]
public class UnscentedKalmanFilter1D<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private T A; // 状态转移系数
    private T B; // 控制输入系数
    private T H; // 观测系数
    private T Q; // 过程噪声协方差
    private T R; // 测量噪声协方差
    private T P; // 估计误差协方差
    private T x; // 状态估计

    /// <summary>
    /// Stores the coefficients and the initial state. A, B, and H are retained but are not used by Predict or Update.
    /// </summary>
    /// <param name="A">Stored state-transition coefficient. Predict does not read it.</param>
    /// <param name="B">Stored control coefficient. Predict does not read it.</param>
    /// <param name="H">Stored observation coefficient. Update does not read it.</param>
    /// <param name="Q">Process-noise variance added after the sigma-point prediction.</param>
    /// <param name="R">Measurement-noise variance added to the predicted measurement variance.</param>
    /// <param name="initialState">Initial state estimate.</param>
    /// <param name="initialP">Initial error covariance.</param>
    public UnscentedKalmanFilter1D(T A, T B, T H, T Q, T R, T initialState, T initialP)
    {
        this.A = A;
        this.B = B;
        this.H = H;
        this.Q = Q;
        this.R = R;
        this.x = initialState;
        this.P = initialP;
    }

    /// <summary>
    /// Predicts with three equally weighted sigma points and returns their mean.
    /// </summary>
    /// <param name="u">Control input passed to the state map.</param>
    /// <param name="stateTransitionFunc">Nonlinear state map of a sigma point and the control input.</param>
    /// <returns>The predicted state.</returns>
    public T Predict(T u, Func<T, T, T> stateTransitionFunc)
    {
        // 生成 sigma 点
        var sigmaPoints = GenerateSigmaPoints(x, P);

        // 通过状态转移函数预测 sigma 点
        var predictedSigmaPoints = TransformSigmaPoints(sigmaPoints, stateTransitionFunc, u);

        // 计算预测状态和协方差
        x = CalculateMean(predictedSigmaPoints);
        P = CalculateCovariance(predictedSigmaPoints, x) + Q;

        return x;
    }

    /// <summary>
    /// Updates with three equally weighted measurement sigma points and returns the corrected state.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <param name="measurementFunc">Nonlinear measurement map of a sigma point.</param>
    /// <returns>The corrected state.</returns>
    public T Update(T z, Func<T, T> measurementFunc)
    {
        // 生成 sigma 点
        var sigmaPoints = GenerateSigmaPoints(x, P);

        // 通过观测函数预测 sigma 点
        var predictedMeasurementSigmaPoints = TransformSigmaPoints(sigmaPoints, measurementFunc);

        // 计算预测测量值和协方差
        var predictedMeasurement = CalculateMean(predictedMeasurementSigmaPoints);
        var measurementCovariance = CalculateCovariance(predictedMeasurementSigmaPoints, predictedMeasurement) + R;

        // 计算交叉协方差
        var crossCovariance = CalculateCrossCovariance(sigmaPoints, x, predictedMeasurementSigmaPoints, predictedMeasurement);

        // 计算卡尔曼增益
        var K = crossCovariance / measurementCovariance;

        // 更新状态和协方差
        x = x + K * (z - predictedMeasurement);
        P = P - K * measurementCovariance * K;

        return x;
    }

    private T[] GenerateSigmaPoints(T mean, T covariance)
    {
        // 生成 sigma 点的实现
        int n = 1; // 状态维度
        T[] sigmaPoints = new T[2 * n + 1];
        T sqrtCovariance = T.Sqrt(covariance);

        sigmaPoints[0] = mean;
        sigmaPoints[1] = mean + sqrtCovariance;
        sigmaPoints[2] = mean - sqrtCovariance;

        return sigmaPoints;
    }

    private T[] TransformSigmaPoints(T[] sigmaPoints, Func<T, T, T> transformFunc, T u)
    {
        // 通过状态转移函数预测 sigma 点的实现
        T[] transformedSigmaPoints = new T[sigmaPoints.Length];
        for (int i = 0; i < sigmaPoints.Length; i++)
        {
            transformedSigmaPoints[i] = transformFunc(sigmaPoints[i], u);
        }
        return transformedSigmaPoints;
    }

    private T[] TransformSigmaPoints(T[] sigmaPoints, Func<T, T> transformFunc)
    {
        // 通过观测函数预测 sigma 点的实现
        T[] transformedSigmaPoints = new T[sigmaPoints.Length];
        for (int i = 0; i < sigmaPoints.Length; i++)
        {
            transformedSigmaPoints[i] = transformFunc(sigmaPoints[i]);
        }
        return transformedSigmaPoints;
    }

    private T CalculateMean(T[] sigmaPoints)
    {
        // 计算 sigma 点的均值
        T mean = T.Zero;
        for (int i = 0; i < sigmaPoints.Length; i++)
        {
            mean += sigmaPoints[i];
        }
        return mean / T.CreateChecked(sigmaPoints.Length);
    }

    private T CalculateCovariance(T[] sigmaPoints, T mean)
    {
        // 计算 sigma 点的协方差
        T covariance = T.Zero;
        for (int i = 0; i < sigmaPoints.Length; i++)
        {
            T diff = sigmaPoints[i] - mean;
            covariance += diff * diff;
        }
        return covariance / T.CreateChecked(sigmaPoints.Length);
    }

    private T CalculateCrossCovariance(T[] sigmaPoints, T mean, T[] predictedMeasurementSigmaPoints, T predictedMeasurement)
    {
        // 计算交叉协方差
        T crossCovariance = T.Zero;
        for (int i = 0; i < sigmaPoints.Length; i++)
        {
            T diffState = sigmaPoints[i] - mean;
            T diffMeasurement = predictedMeasurementSigmaPoints[i] - predictedMeasurement;
            crossCovariance += diffState * diffMeasurement;
        }
        return crossCovariance / T.CreateChecked(sigmaPoints.Length);
    }
}

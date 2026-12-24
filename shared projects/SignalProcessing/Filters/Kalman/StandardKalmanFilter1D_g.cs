namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Scalar Kalman filter.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="INumber{T}"/>.</typeparam>
/// <remarks>
/// Predict sets the state to A * state + B * u and the covariance to A * P * A + Q.
/// Update uses the gain P * H / (H * P * H + R) and sets the covariance to (1 - K * H) * P.
/// </remarks>
//[Filter(design: FilterDesignMethod.StandardKalman, structure: .Kalman, description: "一维标准卡尔曼滤波器")]
public class StandardKalmanFilter1D<T>
    where T : struct, INumber<T>
{
    private T A; // 状态转移系数
    private T B; // 控制输入系数
    private T H; // 观测系数
    private T Q; // 过程噪声协方差
    private T R; // 测量噪声协方差
    private T P; // 估计误差协方差
    private T x; // 状态估计

    /// <summary>
    /// Stores the coefficients and the initial state.
    /// </summary>
    /// <param name="A">State-transition coefficient.</param>
    /// <param name="B">Control-input coefficient.</param>
    /// <param name="H">Observation coefficient.</param>
    /// <param name="Q">Process-noise variance.</param>
    /// <param name="R">Measurement-noise variance.</param>
    /// <param name="initialState">Initial state estimate.</param>
    /// <param name="initialP">Initial error covariance.</param>
    public StandardKalmanFilter1D(T A, T B, T H, T Q, T R, T initialState, T initialP)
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
    /// Runs the predict step and returns the predicted state.
    /// </summary>
    /// <param name="u">Control input.</param>
    /// <returns>The predicted state.</returns>
    public T Predict(T u)
    {
        // x = A * x + B * u
        x = A * x + B * u;

        // P = A * P * A + Q
        P = A * P * A + Q;

        return x;
    }

    /// <summary>
    /// Runs the update step and returns the corrected state.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <returns>The corrected state.</returns>
    public T Update(T z)
    {
        // K = P * H / (H * P * H + R)
        T K = P * H / (H * P * H + R);

        // x = x + K * (z - H * x)
        x = x + K * (z - H * x);

        // P = (T.One - K * H) * P
        P = (T.One - K * H) * P;

        return x;
    }
}

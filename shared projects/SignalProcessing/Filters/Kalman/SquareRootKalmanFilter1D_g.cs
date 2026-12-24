namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Scalar Kalman filter that stores the square root of the error covariance.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <remarks>
/// Predict sets the state to A * state + B * u and the square root to sqrt(A * S * S * A + Q).
/// Update uses the gain (S * H) / (H * S * H + R) and sets the square root to sqrt((1 - K * H) * S * S).
/// </remarks>
//[Filter(design: FilterDesignMethod.SquareRootKalman, structure: FilterStructure.Kalman, description: "一维平方根卡尔曼滤波器")]
public class SquareRootKalmanFilter1D<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private T A; // 状态转移系数
    private T B; // 控制输入系数
    private T H; // 观测系数
    private T Q; // 过程噪声协方差
    private T R; // 测量噪声协方差
    private T S; // 估计误差协方差的平方根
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
    /// <param name="initialS">Initial square root of the error covariance.</param>
    public SquareRootKalmanFilter1D(T A, T B, T H, T Q, T R, T initialState, T initialS)
    {
        this.A = A;
        this.B = B;
        this.H = H;
        this.Q = Q;
        this.R = R;
        this.x = initialState;
        this.S = initialS;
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

        // S = sqrt(A * S * S^T * A^T + Q)
        S = T.Sqrt(A * S * S * A + Q);

        return x;
    }

    /// <summary>
    /// Runs the update step and returns the corrected state.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <returns>The corrected state.</returns>
    public T Update(T z)
    {
        // K = S * H^T * (H * S * S^T * H^T + R)^-1
        T SHt = S * H;
        T K = SHt / (H * SHt + R);

        // x = x + K * (z - H * x)
        x = x + K * (z - H * x);

        // S = sqrt((I - K * H) * S * S^T)
        T I = T.One;
        S = T.Sqrt((I - K * H) * S * S);

        return x;
    }
}

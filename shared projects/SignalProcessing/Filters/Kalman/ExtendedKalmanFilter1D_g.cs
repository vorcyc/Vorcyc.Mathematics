namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Scalar extended Kalman filter. The caller supplies the nonlinear maps, and A and H are the linearization coefficients. This type does not form a Jacobian.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="INumber{T}"/>.</typeparam>
/// <remarks>
/// Predict sets the state to stateTransitionFunc(state, u) and the covariance to A * P * A + Q.
/// Update sets the gain to P * H / (H * P * H + R), adds the gain times z - measurementFunc(state), and sets the covariance to (1 - K * H) * P.
/// </remarks>
//[Filter(design: FilterDesignMethod.ExtendedKalman, structure: FilterStructure.Kalman, description: "一维扩展卡尔曼滤波器")]
public class ExtendedKalmanFilter1D<T>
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
    public ExtendedKalmanFilter1D(T A, T B, T H, T Q, T R, T initialState, T initialP)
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
    /// Runs the predict step. The state becomes stateTransitionFunc(state, u) and the covariance becomes A * P * A + Q.
    /// </summary>
    /// <param name="u">Control input.</param>
    /// <param name="stateTransitionFunc">Nonlinear state map of the current state and the control input.</param>
    /// <returns>The predicted state.</returns>
    public T Predict(T u, Func<T, T, T> stateTransitionFunc)
    {
        // x = f(x, u)
        x = stateTransitionFunc(x, u);

        // P = A * P * A + Q
        P = A * P * A + Q;

        return x;
    }

    /// <summary>
    /// Runs the update step. The gain is P * H / (H * P * H + R), the state adds the gain times the residual, and the covariance becomes (1 - K * H) * P.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <param name="measurementFunc">Nonlinear measurement map of the current state.</param>
    /// <returns>The corrected state.</returns>
    public T Update(T z, Func<T, T> measurementFunc)
    {
        // K = P * H / (H * P * H + R)
        T K = P * H / (H * P * H + R);

        // x = x + K * (z - h(x))
        x = x + K * (z - measurementFunc(x));

        // P = (T.One - K * H) * P
        P = (T.One - K * H) * P;

        return x;
    }
}

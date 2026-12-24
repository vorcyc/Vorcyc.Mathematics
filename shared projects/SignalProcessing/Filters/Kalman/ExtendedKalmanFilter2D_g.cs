namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;


/// <summary>
/// Matrix extended Kalman filter. The state dimension follows the supplied matrices and is not fixed at two.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <remarks>
/// Predict sets the state to stateTransitionFunc(state, u) and the covariance to A * P * A transpose + Q.
/// Update uses the gain P * H transpose * inverse(H * P * H transpose + R), then applies the residual z - measurementFunc(state). The covariance becomes (I - K * H) * P.
/// </remarks>
public class ExtendedKalmanFilter2D<T> where T : struct, IFloatingPointIeee754<T>
{
    private Matrix<T> A; // 状态转移矩阵
    private Matrix<T> B; // 控制输入矩阵
    private Matrix<T> H; // 观测矩阵
    private Matrix<T> Q; // 过程噪声协方差
    private Matrix<T> R; // 测量噪声协方差
    private Matrix<T> P; // 估计误差协方差
    private Matrix<T> x; // 状态估计

    /// <summary>
    /// Stores the matrices. The state dimension is whatever those matrices use, including a dimension other than two.
    /// </summary>
    /// <param name="A">State-transition matrix.</param>
    /// <param name="B">Control matrix.</param>
    /// <param name="H">Observation matrix.</param>
    /// <param name="Q">Process-noise covariance.</param>
    /// <param name="R">Measurement-noise covariance.</param>
    /// <param name="initialState">Initial state.</param>
    /// <param name="initialP">Initial error covariance.</param>
    public ExtendedKalmanFilter2D(Matrix<T> A, Matrix<T> B, Matrix<T> H, Matrix<T> Q, Matrix<T> R, Matrix<T> initialState, Matrix<T> initialP)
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
    /// Runs the predict step. The state becomes stateTransitionFunc(state, u) and the covariance becomes A * P * A transpose + Q.
    /// </summary>
    /// <param name="u">Control input.</param>
    /// <param name="stateTransitionFunc">Nonlinear state map of the current state and the control input.</param>
    /// <returns>The predicted state.</returns>
    public Matrix<T> Predict(Matrix<T> u, Func<Matrix<T>, Matrix<T>, Matrix<T>> stateTransitionFunc)
    {
        // x = f(x, u)
        x = stateTransitionFunc(x, u);

        // P = A * P * A^T + Q
        P = A * P * A.Transpose() + Q;

        return x;
    }

    /// <summary>
    /// Runs the update step with measurement z and measurementFunc(state). The covariance becomes (I - K * H) * P.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <param name="measurementFunc">Nonlinear measurement map of the current state.</param>
    /// <returns>The corrected state.</returns>
    public Matrix<T> Update(Matrix<T> z, Func<Matrix<T>, Matrix<T>> measurementFunc)
    {
        // Ht = H^T
        var Ht = H.Transpose();

        // S = H * P * H^T + R
        var S = H * P * Ht + R;

        // K = P * H^T * S^-1
        var K = P * Ht * S.Inverse();

        // x = x + K * (z - h(x))
        x = x + K * (z - measurementFunc(x));

        // P = (I - K * H) * P
        var I = Matrix<T>.Eye(P.Rows);
        P = (I - K * H) * P;

        return x;
    }
}

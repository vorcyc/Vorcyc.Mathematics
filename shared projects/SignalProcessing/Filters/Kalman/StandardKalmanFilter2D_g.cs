namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Standard Kalman filter. The state dimension follows the supplied matrices and is not fixed at two.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <remarks>
/// Predict sets the state to A * state + B * u and the covariance to A * P * A transpose + Q.
/// Update uses the gain P * H transpose * inverse(H * P * H transpose + R). The covariance becomes (I - K * H) * P.
/// </remarks>
//[Filter(design: FilterDesignMethod.StandardKalman, structure: FilterStructure.Kalman, description: "¶þÎ¬±ê×¼¿¨¶ûÂüÂË²¨Æ÷")]
public class StandardKalmanFilter2D<T> where T : struct, IFloatingPointIeee754<T>
{
    private Matrix<T> A; // ×´Ì¬×ªÒÆ¾ØÕó
    private Matrix<T> B; // ¿ØÖÆÊäÈë¾ØÕó
    private Matrix<T> H; // ¹Û²â¾ØÕó
    private Matrix<T> Q; // ¹ý³ÌÔëÉùÐ­·½²î
    private Matrix<T> R; // ²âÁ¿ÔëÉùÐ­·½²î
    private Matrix<T> P; // ¹À¼ÆÎó²îÐ­·½²î
    private Matrix<T> x; // ×´Ì¬¹À¼Æ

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
    public StandardKalmanFilter2D(Matrix<T> A, Matrix<T> B, Matrix<T> H, Matrix<T> Q, Matrix<T> R, Matrix<T> initialState, Matrix<T> initialP)
    {
        ArgumentNullException.ThrowIfNull(A);
        ArgumentNullException.ThrowIfNull(B);
        ArgumentNullException.ThrowIfNull(H);
        ArgumentNullException.ThrowIfNull(Q);
        ArgumentNullException.ThrowIfNull(R);
        ArgumentNullException.ThrowIfNull(initialState);
        ArgumentNullException.ThrowIfNull(initialP);
        int states = A.Rows;
        if (A.Columns != states)
            throw new ArgumentException("The state transition matrix must be square.", nameof(A));
        if (B.Rows != states)
            throw new ArgumentException("The control matrix row count must match the state dimension.", nameof(B));
        if (H.Columns != states)
            throw new ArgumentException("The observation matrix column count must match the state dimension.", nameof(H));
        if (Q.Rows != states || Q.Columns != states)
            throw new ArgumentException("The process covariance must match the state dimension.", nameof(Q));
        if (R.Rows != H.Rows || R.Columns != H.Rows)
            throw new ArgumentException("The measurement covariance must match the observation dimension.", nameof(R));
        if (initialState.Rows != states || initialState.Columns != 1)
            throw new ArgumentException("The initial state must be a column vector matching the state dimension.", nameof(initialState));
        if (initialP.Rows != states || initialP.Columns != states)
            throw new ArgumentException("The initial covariance must match the state dimension.", nameof(initialP));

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
    public Matrix<T> Predict(Matrix<T> u)
    {
        ArgumentNullException.ThrowIfNull(u);
        if (u.Rows != B.Columns)
            throw new ArgumentException("The control input dimension must match the control matrix.", nameof(u));

        // x = A * x + B * u
        x = A * x + B * u;

        // P = A * P * A^T + Q
        P = A * P * A.Transpose() + Q;

        return x;
    }

    /// <summary>
    /// Runs the update step and returns the corrected state.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <returns>The corrected state.</returns>
    public Matrix<T> Update(Matrix<T> z)
    {
        ArgumentNullException.ThrowIfNull(z);
        if (z.Rows != H.Rows)
            throw new ArgumentException("The measurement dimension must match the observation matrix.", nameof(z));

        // K = P * H^T * (H * P * H^T + R)^-1
        var Ht = H.Transpose();
        var S = H * P * Ht + R;
        var K = P * Ht * S.Inverse();

        // x = x + K * (z - H * x)
        x = x + K * (z - H * x);

        // P = (I - K * H) * P
        var I = Matrix<T>.Eye(P.Rows);
        P = (I - K * H) * P;

        return x;
    }
}

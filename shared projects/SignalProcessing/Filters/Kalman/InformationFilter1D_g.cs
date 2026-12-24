namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Scalar information filter. It stores the information vector y and the information value Y, and the state estimate is y / Y.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="INumber{T}"/>.</typeparam>
/// <remarks>
/// The constructor sets y to initialState * initialInformationMatrix and Y to that same value.
/// Predict sets y to A * y + B * u and Y to A * Y * A + 1 / Q.
/// Update adds H * (1 / R) * H to Y and H * (1 / R) * z to y.
/// </remarks>
//[Filter(design: FilterDesignMethod.InformationFilter, structure: FilterStructure.Kalman, description: "一维信息滤波器")]
public class InformationFilter1D<T>
    where T : struct, INumber<T>
{
    private T A; // 状态转移系数
    private T B; // 控制输入系数
    private T H; // 观测系数
    private T Q; // 过程噪声协方差
    private T R; // 测量噪声协方差
    private T Y; // 信息矩阵
    private T y; // 信息向量

    /// <summary>
    /// Stores the coefficients and initializes the information form.
    /// </summary>
    /// <param name="A">State-transition coefficient.</param>
    /// <param name="B">Control-input coefficient.</param>
    /// <param name="H">Observation coefficient.</param>
    /// <param name="Q">Process-noise variance.</param>
    /// <param name="R">Measurement-noise variance.</param>
    /// <param name="initialState">Initial state estimate.</param>
    /// <param name="initialInformationMatrix">Initial information value. The information vector starts at initialState times this value.</param>
    public InformationFilter1D(T A, T B, T H, T Q, T R, T initialState, T initialInformationMatrix)
    {
        this.A = A;
        this.B = B;
        this.H = H;
        this.Q = Q;
        this.R = R;
        this.y = initialState * initialInformationMatrix;
        this.Y = initialInformationMatrix;
    }

    /// <summary>
    /// Runs the predict step and returns y / Y.
    /// </summary>
    /// <param name="u">Control input.</param>
    /// <returns>The predicted state, y / Y.</returns>
    public T Predict(T u)
    {
        // y = A^T * y + B * u
        y = A * y + B * u;

        // Y = A^T * Y * A + Q^-1
        Y = A * Y * A + T.One / Q;

        return y / Y;
    }

    /// <summary>
    /// Runs the update step and returns y / Y.
    /// </summary>
    /// <param name="z">Measurement.</param>
    /// <returns>The corrected state, y / Y.</returns>
    public T Update(T z)
    {
        // Y = Y + H^T * R^-1 * H
        Y = Y + H * (T.One / R) * H;

        // y = y + H^T * R^-1 * z
        y = y + H * (T.One / R) * z;

        return y / Y;
    }
}

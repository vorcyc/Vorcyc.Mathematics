using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// Discrete state-space model <c>x(t+1) = A x(t) + B u(t)</c>, <c>y(t) = C x(t) + D u(t)</c>.
/// </summary>
public sealed class StateSpaceModelFp32 : IIdentifiedModelFp32
{
    /// <summary>
    /// Stores the four matrices as given. They are not copied and their shapes are not checked.
    /// </summary>
    /// <param name="a">State matrix of x(t+1) = A x + B u.</param>
    /// <param name="b">Input matrix.</param>
    /// <param name="c">Output matrix of y = C x + D u.</param>
    /// <param name="d">Feedthrough matrix.</param>
    public StateSpaceModelFp32(float[,] a, float[,] b, float[,] c, float[,] d)
    {
        A = a;
        B = b;
        C = c;
        D = d;
    }

    /// <summary>
    /// Gets the state matrix passed to the constructor.
    /// </summary>
    public float[,] A { get; }
    /// <summary>
    /// Gets the input matrix passed to the constructor.
    /// </summary>
    public float[,] B { get; }
    /// <summary>
    /// Gets the output matrix passed to the constructor.
    /// </summary>
    public float[,] C { get; }
    /// <summary>
    /// Gets the feedthrough matrix passed to the constructor.
    /// </summary>
    public float[,] D { get; }

    /// <summary>
    /// Gets the row count of A.
    /// </summary>
    public int Order => A.GetLength(0);

    /// <summary>
    /// Subspace estimate. The record must contain at least <c>4 * max(order + 1, 2 * order)</c> samples.
    /// A spectral radius above 0.98 scales <c>A</c> by <c>0.98 / ρ</c>.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModelFp32 N4Sid(IdDataFp32 data, int order, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return FromGeneric(StateSpaceModel<float>.N4Sid(data.ToGeneric(), order, context));
    }

    /// <summary>Simulates the input. The initial state is estimated from the measured output of this session.</summary>
    public float[] Simulate(IdDataFp32 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return ToGeneric().Simulate(data.ToGeneric());
    }

    internal static StateSpaceModelFp32 FromPlant(float[] numerator, float[] denominator, int delay)
        => FromGeneric(StateSpaceModel<float>.FromPlant(numerator, denominator, delay));

    internal static StateSpaceModelFp32 FromGeneric(StateSpaceModel<float> model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new StateSpaceModelFp32(
            (float[,])model.A.Clone(),
            (float[,])model.B.Clone(),
            (float[,])model.C.Clone(),
            (float[,])model.D.Clone());
    }

    internal StateSpaceModel<float> ToGeneric()
        => StateSpaceModel<float>.Adopt(A, B, C, D);
}

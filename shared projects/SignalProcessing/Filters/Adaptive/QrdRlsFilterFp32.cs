namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the QRD-RLS Adaptive filter (QR-decomposition based Recursive-Least-Squares algorithm): the Cholesky factor of the
/// correlation matrix is updated with Givens rotations and the weights are obtained by back substitution.
/// It solves the same problem as <see cref="RlsFilterFp32"/> but never forms the inverse correlation matrix, so it stays numerically stable
/// for ill-conditioned (strongly colored) inputs. The cost is O(order²) per sample. A regressor of zeros (digital silence) is skipped,
/// so a gap leaves the filter untouched.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class QrdRlsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="QrdRlsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="lambda">Lambda, forgetting factor in (0, 1]</param>
    /// <param name="initCorrMatrix">The correlation matrix is initialized with I / initCorrMatrix (the same meaning as for <see cref="RlsFilterFp32"/>)</param>
    public QrdRlsFilterFp32(int order, float lambda = 0.99f, float initCorrMatrix = 1e2f) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, 0f, 1f, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        Bind(new QrdRlsFilter<float>(order, lambda, initCorrMatrix));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents Adaptive RLS filter (Recursive-Least-Squares algorithm) with exponential forgetting.
/// The inverse correlation matrix is kept in <c>T</c> and updated in O(order²) per sample.
/// A regressor of zeros (digital silence) is skipped, so a gap leaves the filter untouched; the growth of the matrix is bounded,
/// so an input that never excites part of the input space (e.g. a constant or a pure tone) cannot overflow it.
/// For strongly colored inputs the numerically more robust <see cref="QrdRlsFilterFp32"/> is the better choice.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class RlsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="RlsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Order</param>
    /// <param name="lambda">Lambda, forgetting factor in (0, 1]</param>
    /// <param name="initCorrMatrix">Value to initialize inverse corr matrix</param>
    public RlsFilterFp32(int order, float lambda = 0.99f, float initCorrMatrix = 1e2f) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, 0f, 1f, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        Bind(new RlsFilter<float>(order, lambda, initCorrMatrix));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

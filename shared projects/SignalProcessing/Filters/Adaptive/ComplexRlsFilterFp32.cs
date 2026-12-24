namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>
/// Represents the complex RLS Adaptive filter (Recursive-Least-Squares algorithm with exponential forgetting for complex-valued signals).
/// The inverse correlation matrix is Hermitian; it is kept in <c>T</c> and updated in O(order²) per sample.
/// A regressor of zeros (digital silence) is skipped and the growth of the matrix is bounded, as in <see cref="RlsFilterFp32"/>.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexRlsFilterFp32 : ComplexAdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="ComplexRlsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order (number of complex taps)</param>
    /// <param name="lambda">Lambda, forgetting factor in (0, 1]</param>
    /// <param name="initCorrMatrix">Value to initialize the diagonal of the inverse corr matrix</param>
    public ComplexRlsFilterFp32(int order, float lambda = 0.99f, float initCorrMatrix = 1e2f) : base(order)
    {
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, 0f, 1f, nameof(lambda));
        AdaptiveArgument.Positive(initCorrMatrix, nameof(initCorrMatrix));
        Bind(new ComplexRlsFilter<float>(order, lambda, initCorrMatrix));
    }

    /// <inheritdoc />
    public override ComplexFp32 Process(ComplexFp32 input, ComplexFp32 desired) => Adapt(input, desired, null);
}

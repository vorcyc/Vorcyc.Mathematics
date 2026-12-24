namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents NLMF Adaptive filter (Normalized Least-Mean-Fourth algorithm + Epsilon).
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class NlmfFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="NlmfFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size (the update is proportional to the cube of the error, so keep it small: the filter diverges when 4 · mu · error² gets close to 2)</param>
    /// <param name="eps">Epsilon, regularizes the normalization (added to the regressor power); keep it small compared to the expected power of the input over <paramref name="order"/> samples</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public NlmfFilterFp32(int order, float mu = 0.05f, float eps = 1, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new NlmfFilter<float>(order, mu, eps, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

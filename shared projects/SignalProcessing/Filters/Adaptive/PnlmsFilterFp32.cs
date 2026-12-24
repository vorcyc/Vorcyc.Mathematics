namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the PNLMS Adaptive filter (Proportionate Normalized LMS, Duttweiler 2000).
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class PnlmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>Constructs <see cref="PnlmsFilterFp32"/>.</summary>
    public PnlmsFilterFp32(int order, float mu = 0.5f, float rho = 0.01f, float delta = 0.01f, float eps = 1e-3f) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(rho, nameof(rho));
        AdaptiveArgument.InRange(rho, 0f, 1f, nameof(rho));
        AdaptiveArgument.Positive(delta, nameof(delta));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        Bind(new PnlmsFilter<float>(order, mu, rho, delta, eps));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

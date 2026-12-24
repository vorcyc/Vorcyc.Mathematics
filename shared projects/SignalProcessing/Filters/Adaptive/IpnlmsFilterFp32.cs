namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the IPNLMS Adaptive filter (Improved Proportionate Normalized LMS, Benesty and Gay 2002).
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class IpnlmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>Constructs <see cref="IpnlmsFilterFp32"/>.</summary>
    public IpnlmsFilterFp32(int order, float mu = 0.5f, float alpha = 0, float eps = 1e-3f) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        if (!(alpha >= -1f && alpha < 1f))
            throw new ArgumentOutOfRangeException(nameof(alpha), "alpha must be in [-1, 1).");
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        Bind(new IpnlmsFilter<float>(order, mu, alpha, eps));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the generalized maximum correntropy criterion (GMCC) Adaptive filter:
/// w += mu · |e|^(alpha-1) · sign(e) · exp(-(|e| / beta)^alpha) · x.
/// Errors much larger than <c>beta</c> (outliers) get a vanishing weight, so the filter is robust against impulsive noise;
/// with <c>alpha = 2</c> it is the classic maximum correntropy criterion (MCC) algorithm.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GmccFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>Constructs <see cref="GmccFilterFp32"/>.</summary>
    public GmccFilterFp32(int order, float mu = 0.001f, float alpha = 2, float beta = 1, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(beta, nameof(beta));
        if (!(float.IsFinite(alpha) && alpha >= 1))
            throw new ArgumentOutOfRangeException(nameof(alpha), alpha, "alpha must be a finite number, at least 1.");
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new GmccFilter<float>(order, mu, alpha, beta, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

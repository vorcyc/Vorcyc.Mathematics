namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the normalized sign-sign LMS Adaptive filter: w += mu / (eps + ‖x‖²) · sign(e) · sign(x).
/// It is the sign-sign LMS (<see cref="SignLmsFilterFp32"/>) with a step size that is divided by the power of the regressor,
/// as defined in the padasip library.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class NssLmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>Constructs <see cref="NssLmsFilterFp32"/>.</summary>
    public NssLmsFilterFp32(int order, float mu = 0.1f, float eps = 1e-3f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new NssLmsFilter<float>(order, mu, eps, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

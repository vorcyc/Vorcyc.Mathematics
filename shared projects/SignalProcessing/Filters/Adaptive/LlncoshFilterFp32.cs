namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the least-lncosh Adaptive filter: w += mu · tanh(lambda · e) · x, the gradient step of the cost
/// ln(cosh(lambda · e)) / lambda. For small errors it behaves like <see cref="LmsFilterFp32"/> (with the step mu · lambda),
/// for large errors like <see cref="SignErrorLmsFilterFp32"/>, which makes it robust against impulsive noise.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class LlncoshFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>Constructs <see cref="LlncoshFilterFp32"/>.</summary>
    public LlncoshFilterFp32(int order, float mu = 0.001f, float lambda = 1, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new LlncoshFilter<float>(order, mu, lambda, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

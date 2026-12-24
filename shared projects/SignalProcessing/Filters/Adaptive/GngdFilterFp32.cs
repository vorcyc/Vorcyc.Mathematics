namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the GNGD Adaptive filter (Generalized Normalized Gradient Descent, Mandic 2004):
/// an NLMS whose regularization term epsilon(n) is itself adapted by a gradient descent,
/// w += mu / (epsilon(n) + ||x||²) · e · x, which keeps the algorithm stable for non-stationary and nonlinear inputs.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GngdFilterFp32 : AdaptiveFilterFp32
{
    private readonly GngdFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="GngdFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size, stable for 0 &lt; mu &lt; 2 regardless of the input scale</param>
    /// <param name="eps">Initial value of the regularization term epsilon(n)</param>
    /// <param name="rho">Step of the epsilon adaptation</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public GngdFilterFp32(int order, float mu = 0.75f, float eps = 1, float rho = 0.1f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Finite(rho, nameof(rho));
        AdaptiveArgument.Leakage(leakage, mu);
        _impl = new GngdFilter<float>(order, mu, eps, rho, leakage);
        Bind(_impl);
    }

    /// <summary>Gets the current regularization term epsilon(n).</summary>
    public float Epsilon => _impl.Epsilon;

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

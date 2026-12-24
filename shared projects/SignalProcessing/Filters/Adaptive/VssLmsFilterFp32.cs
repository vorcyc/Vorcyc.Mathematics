namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the variable step-size LMS Adaptive filter of Kwong and Johnston: the step size follows
/// the instantaneous error power, mu(n+1) = alpha · mu(n) + gamma · e(n)², and is kept within [muMin, muMax].
/// A large error gives a large step (fast convergence), a small error gives a small step (low misadjustment).
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VssLmsFilterFp32 : AdaptiveFilterFp32
{
    private readonly VssLmsFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="VssLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Initial step size; <paramref name="muMax"/> / 2 if omitted</param>
    /// <param name="alpha">Forgetting factor of the step size, in (0, 1]</param>
    /// <param name="gamma">Gain of the error power in the step size recursion</param>
    /// <param name="muMin">Lower bound of the step size; <paramref name="muMax"/> / 10 if omitted</param>
    /// <param name="muMax">Upper bound of the step size; it has to be small compared to 2 / (<paramref name="order"/> · input power), otherwise the filter diverges. 0.1 / <paramref name="order"/> (unit input power) if omitted</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="muMax"/> must not exceed 1</param>
    public VssLmsFilterFp32(int order, float? mu = null, float alpha = 0.97f, float gamma = 4.8e-4f, float? muMin = null, float? muMax = null, float leakage = 0) : base(order)
    {
        var max = muMax ?? 0.1f / order;
        var min = muMin ?? max / 10;
        AdaptiveArgument.Positive(max, nameof(muMax));
        AdaptiveArgument.Positive(min, nameof(muMin));
        AdaptiveArgument.Positive(alpha, nameof(alpha));
        AdaptiveArgument.InRange(alpha, 0f, 1f, nameof(alpha));
        AdaptiveArgument.Finite(gamma, nameof(gamma));
        if (mu is { } initial)
            AdaptiveArgument.Finite(initial, nameof(mu));
        Guard.AgainstExceedance(min, max, nameof(muMin), nameof(muMax));
        AdaptiveArgument.Leakage(leakage, max);
        var start = Math.Clamp(mu ?? max / 2, min, max);
        _impl = new VssLmsFilter<float>(order, start, alpha, gamma, min, max, leakage);
        Bind(_impl);
    }

    /// <summary>Gets the current step size.</summary>
    public float Mu => _impl.Mu;

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

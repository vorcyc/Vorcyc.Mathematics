namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents LMS Adaptive filter (Least-Mean-Squares algorithm).
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class LmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="LmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size. It must be small compared to 2 / (<paramref name="order"/> · input power), otherwise the filter diverges; use <see cref="NlmsFilterFp32"/> when the input scale is unknown</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public LmsFilterFp32(int order, float mu = 0.001f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new LmsFilter<float>(order, mu, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);

    /// <summary>Adapts one sample with an explicit <see cref="ComputingContext"/>.</summary>
    public override float Process(float input, float desired, ComputingContext? context = null) => Adapt(input, desired, context);
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents Sign-Error LMS Adaptive filter (Sign-Error Least-Mean-Squares algorithm): w += mu · sign(e) · x.
/// The update does not depend on the magnitude of the error, which makes the filter robust against
/// impulsive noise in the desired signal.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class SignErrorLmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="SignErrorLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size: every weight changes by up to mu · |x| per sample, so it has to be small compared to the weight magnitudes divided by the input amplitude</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public SignErrorLmsFilterFp32(int order, float mu = 0.001f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new SignErrorLmsFilter<float>(order, mu, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

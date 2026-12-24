namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>
/// Represents the complex LMS Adaptive filter (Widrow–Hoff algorithm for complex-valued signals):
/// h += μ · e · conj(x), where e = d − Σ h[k]·x(n−k).
/// </summary>
/// <remarks>
/// The algorithm is stable for 0 &lt; μ &lt; 2 / (order · σ²), where σ² is the power |x|² of the input; if the level of the input is not known,
/// use <see cref="ComplexNlmsFilterFp32"/>.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexLmsFilterFp32 : ComplexAdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="ComplexLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order (number of complex taps)</param>
    /// <param name="mu">Step size</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public ComplexLmsFilterFp32(int order, float mu = 0.001f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new ComplexLmsFilter<float>(order, mu, leakage));
    }

    /// <inheritdoc />
    public override ComplexFp32 Process(ComplexFp32 input, ComplexFp32 desired) => Adapt(input, desired, null);
}

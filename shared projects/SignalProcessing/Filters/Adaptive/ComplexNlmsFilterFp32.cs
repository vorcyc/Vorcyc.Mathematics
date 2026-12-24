namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>
/// Represents the complex NLMS Adaptive filter (Normalized Least-Mean-Squares algorithm for complex-valued signals):
/// h += μ · e · conj(x) / (ε + Σ|x|²), where e = d − Σ h[k]·x(n−k).
/// </summary>
/// <remarks>
/// The step is normalized by the power of the whole regressor, so the algorithm is stable for 0 &lt; μ &lt; 2 regardless of the level of the input.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexNlmsFilterFp32 : ComplexAdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="ComplexNlmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order (number of complex taps)</param>
    /// <param name="mu">Step size, stable for 0 &lt; mu &lt; 2</param>
    /// <param name="eps">Epsilon, regularizes the normalization (added to the regressor power); keep it small compared to the expected power of the input over <paramref name="order"/> samples</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> · <paramref name="mu"/> must not exceed 1</param>
    public ComplexNlmsFilterFp32(int order, float mu = 0.5f, float eps = 1e-3f, float leakage = 0) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        Bind(new ComplexNlmsFilter<float>(order, mu, eps, leakage));
    }

    /// <inheritdoc />
    public override ComplexFp32 Process(ComplexFp32 input, ComplexFp32 desired) => Adapt(input, desired, null);
}

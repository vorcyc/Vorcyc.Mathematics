namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents LMS Adaptive filter (Least-Mean-Squares) with an individual, fixed step size for every tap
/// (w[i] += mu[i] · e · x[i]). The steps do not change over time; for step sizes that adapt to the error
/// see <see cref="VssLmsFilterFp32"/> and <see cref="GassLmsFilterFp32"/>.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VariableStepLmsFilterFp32 : AdaptiveFilterFp32
{
    /// <summary>
    /// Constructs <see cref="VariableStepLmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="mu">Step size of every tap (<paramref name="order"/> values, each positive and finite); 0.001 for every tap if omitted. The values are copied</param>
    /// <param name="leakage">Leakage, not negative; <paramref name="leakage"/> times the largest step size must not exceed 1</param>
    public VariableStepLmsFilterFp32(int order, float[]? mu = null, float leakage = 0) : base(order)
    {
        var steps = mu is null ? Enumerable.Repeat(0.001f, order).ToArray() : (float[])mu.Clone();
        Guard.AgainstInequality(order, steps.Length, "Filter order", "Steps array size");
        var largest = 0f;
        foreach (var step in steps)
        {
            AdaptiveArgument.Positive(step, nameof(mu));
            largest = Math.Max(largest, step);
        }
        AdaptiveArgument.Leakage(leakage, largest);
        Bind(new VariableStepLmsFilter<float>(order, steps, leakage));
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

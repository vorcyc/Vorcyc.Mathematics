namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the Block LMS Adaptive filter: the gradient e · x is accumulated over a block of samples and the weights
/// are updated once per block with the average gradient, w += mu · (1 / blockSize) · sum(e · x).
/// The weights stay constant inside a block.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class BlockLmsFilterFp32 : AdaptiveFilterFp32
{
    private readonly BlockLmsFilter<float> _impl;

    /// <summary>Constructs <see cref="BlockLmsFilterFp32"/>.</summary>
    public BlockLmsFilterFp32(int order, int blockSize = 16, float mu = 0.005f, float leakage = 0) : base(order)
    {
        Guard.AgainstNonPositive(blockSize, nameof(blockSize));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        _impl = new BlockLmsFilter<float>(order, blockSize, mu, leakage);
        Bind(_impl);
    }

    /// <summary>Gets the number of samples per weight update.</summary>
    public int BlockSize => _impl.BlockSize;

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);
}

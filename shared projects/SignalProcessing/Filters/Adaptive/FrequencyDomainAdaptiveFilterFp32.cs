using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the partitioned block frequency-domain Adaptive filter (PBFDAF / multidelay filter, overlap-save).
/// </summary>
/// <remarks>
/// With <c>partitions = 1</c> it is the classic FDAF.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class FrequencyDomainAdaptiveFilterFp32
{
    private readonly FrequencyDomainAdaptiveFilter<float> _impl;

    /// <summary>Constructs <see cref="FrequencyDomainAdaptiveFilterFp32"/>.</summary>
    public FrequencyDomainAdaptiveFilterFp32(int blockSize, int partitions = 1, float mu = 0.5f, float forgetting = 0.9f, float eps = 1e-3f, bool constrained = true)
    {
        _impl = new FrequencyDomainAdaptiveFilter<float>(blockSize, partitions, mu, forgetting, eps, constrained);
    }

    /// <summary>Gets the number of samples per block.</summary>
    public int BlockSize => _impl.BlockSize;

    /// <summary>Gets the number of partitions.</summary>
    public int Partitions => _impl.Partitions;

    /// <summary>Gets the filter order: block size · partitions.</summary>
    public int Order => _impl.Order;

    /// <summary>Gets a copy of the time-domain weights.</summary>
    public float[] Kernel => _impl.Kernel;

    /// <summary>Inits the weights and clears the signal history.</summary>
    public void Init(ReadOnlySpan<float> weights) => _impl.Init(weights);

    /// <summary>Clears the signal history and the power estimates; the weights are preserved.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>Processes whole blocks. A tail shorter than a block is left untouched.</summary>
    public int ProcessAll(ReadOnlySpan<float> input, ReadOnlySpan<float> desired, Span<float> output)
        => _impl.ProcessAll(input, desired, output);

    /// <summary>Processes one block and adapts the weights.</summary>
    public void ProcessBlock(ReadOnlySpan<float> input, ReadOnlySpan<float> desired, Span<float> output)
        => _impl.ProcessBlock(input, desired, output);
}

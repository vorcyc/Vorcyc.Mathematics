namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the multichannel NLMS Adaptive filter: one desired signal is estimated from several input channels.
/// </summary>
/// <remarks>
/// The algorithm is stable for 0 &lt; μ &lt; 2 regardless of the level of the inputs.
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class MultichannelNlmsFilterFp32
{
    private readonly MultichannelNlmsFilter<float> _impl;

    /// <summary>Constructs <see cref="MultichannelNlmsFilterFp32"/>.</summary>
    public MultichannelNlmsFilterFp32(int channels, int order, float mu = 0.5f, float eps = 1e-3f)
    {
        _impl = new MultichannelNlmsFilter<float>(channels, order, mu, eps);
    }

    /// <summary>Gets the number of input channels.</summary>
    public int Channels => _impl.Channels;

    /// <summary>Gets the order of the filter of every channel.</summary>
    public int Order => _impl.Order;

    /// <summary>Gets a copy of the taps of the given <paramref name="channel"/>.</summary>
    public float[] GetWeights(int channel) => _impl.GetWeights(channel);

    /// <summary>Inits the taps of all channels. The signal history is kept.</summary>
    public void Init(ReadOnlySpan<float> weights) => _impl.Init(weights);

    /// <summary>Restarts the signal history. Current taps are preserved.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>Processes one sample of every channel without adapting.</summary>
    public float Process(ReadOnlySpan<float> inputs) => _impl.Process(inputs);

    /// <summary>Processes one frame and adapts the taps.</summary>
    public float Process(ReadOnlySpan<float> inputs, float desired) => _impl.Process(inputs, desired);

    /// <summary>Processes one frame and returns the a priori error.</summary>
    public float Process(ReadOnlySpan<float> inputs, float desired, out float error)
    {
        var y = Process(inputs, desired);
        error = desired - y;
        return y;
    }

    /// <summary>Adaptively processes whole buffers. The recursion is serial in time.</summary>
    public void ProcessAll(float[][] inputs, ReadOnlySpan<float> desired, Span<float> output, Span<float> error = default)
        => _impl.ProcessAll(inputs, desired, output, error);
}

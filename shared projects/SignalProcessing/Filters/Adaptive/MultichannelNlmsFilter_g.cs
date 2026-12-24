namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Multichannel NLMS in <typeparamref name="T"/>. The output and the regressor power stay in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class MultichannelNlmsFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _eps;
    private readonly T[] _weights;
    private readonly T[] _delayLines;
    private int _offset;

    /// <summary>Constructs a multichannel NLMS filter.</summary>
    public MultichannelNlmsFilter(int channels, int order, T mu, T eps)
    {
        Guard.AgainstNonPositive(channels, nameof(channels));
        Guard.AgainstNonPositive(order, nameof(order));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        var weightsLength = AdaptiveArgument.Count((long)channels * order, nameof(order));
        var delayLinesLength = AdaptiveArgument.Count((long)channels * 2 * order, nameof(order));
        Channels = channels;
        Order = order;
        _mu = mu;
        _eps = eps;
        _weights = new T[weightsLength];
        _delayLines = new T[delayLinesLength];
    }

    /// <summary>Gets the number of input channels.</summary>
    public int Channels { get; }

    /// <summary>Gets the order of every channel.</summary>
    public int Order { get; }

    /// <summary>Gets a copy of one channel's taps.</summary>
    public T[] GetWeights(int channel)
    {
        if ((uint)channel >= (uint)Channels)
            throw new ArgumentOutOfRangeException(nameof(channel));
        return _weights.AsSpan(channel * Order, Order).ToArray();
    }

    /// <summary>Inits every channel. The signal history is kept.</summary>
    public void Init(ReadOnlySpan<T> weights)
    {
        if (weights.Length != _weights.Length)
            throw new ArgumentException("The number of weights must be equal to the number of channels times the filter order.", nameof(weights));
        AdaptiveArgument.AllFinite(weights, nameof(weights));
        weights.CopyTo(_weights);
    }

    /// <summary>Restarts the signal history. Taps are preserved.</summary>
    public void Reset()
    {
        _offset = 0;
        Array.Clear(_delayLines);
    }

    private T Push(ReadOnlySpan<T> inputs, out int offset, ComputingContext? context)
    {
        if (inputs.Length != Channels)
            throw new ArgumentException("Exactly one sample per channel is expected.", nameof(inputs));

        _offset = _offset == 0 ? Order - 1 : _offset - 1;
        offset = _offset;
        var fast = AdaptiveArgument.Vectorized<T>(Order, context);
        var y = T.Zero;
        for (var c = 0; c < Channels; c++)
        {
            var line = c * 2 * Order;
            _delayLines[line + offset] = inputs[c];
            _delayLines[line + offset + Order] = inputs[c];
            var w = c * Order;
            y += fast
                ? SampleKernels.Dot(_weights, w, _delayLines, line + offset, Order, context)
                : ChannelDot(w, line + offset);
        }
        return y;
    }

    /// <summary>Processes one frame without adapting.</summary>
    public T Process(ReadOnlySpan<T> inputs) => Push(inputs, out _, null);

    /// <summary>Processes one frame and adapts the taps.</summary>
    public T Process(ReadOnlySpan<T> inputs, T desired, ComputingContext? context = null)
    {
        var y = Push(inputs, out var offset, context);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var fast = AdaptiveArgument.Vectorized<T>(Order, context);
        var power = T.Zero;
        for (var c = 0; c < Channels; c++)
        {
            var line = c * 2 * Order + offset;
            power += fast
                ? SampleKernels.SumOfSquares(_delayLines, line, Order, context)
                : ChannelPower(line);
        }

        var norm = _eps + power;
        if (!(norm > T.Zero))
            return y;

        var step = _mu * e / norm;
        for (var c = 0; c < Channels; c++)
        {
            var line = c * 2 * Order + offset;
            var w = c * Order;
            if (fast)
                SampleKernels.MultiplyAdd(_weights, w, _delayLines, line, Order, step, context);
            else
            {
                for (var k = 0; k < Order; k++)
                    _weights[w + k] += step * _delayLines[line + k];
            }
        }
        return y;
    }

    /// <summary>Processes one frame and returns the a priori error.</summary>
    public T Process(ReadOnlySpan<T> inputs, T desired, out T error, ComputingContext? context = null)
    {
        var y = Process(inputs, desired, context);
        error = desired - y;
        return y;
    }

    /// <summary>Adaptively processes whole buffers. The recursion is serial in time.</summary>
    public void ProcessAll(T[][] inputs, ReadOnlySpan<T> desired, Span<T> output, Span<T> error = default, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Length != Channels)
            throw new ArgumentException("Exactly one input signal per channel is expected.", nameof(inputs));
        foreach (var signal in inputs)
        {
            if (signal is null || signal.Length != desired.Length)
                throw new ArgumentException("Every input signal must have the same length as the desired signal.", nameof(inputs));
        }
        if (!output.IsEmpty && output.Length < desired.Length)
            throw new ArgumentException("Output buffer is too short.", nameof(output));
        if (!error.IsEmpty && error.Length < desired.Length)
            throw new ArgumentException("Error buffer is too short.", nameof(error));

        var frame = new T[Channels];
        for (var i = 0; i < desired.Length; i++)
        {
            for (var c = 0; c < Channels; c++)
                frame[c] = inputs[c][i];
            var y = Process(frame, desired[i], context);
            var residual = desired[i] - y;
            if (!output.IsEmpty) output[i] = y;
            if (!error.IsEmpty) error[i] = residual;
        }
    }

    private T ChannelDot(int weights, int delay)
    {
        var s = T.Zero;
        for (var k = 0; k < Order; k++)
            s += _weights[weights + k] * _delayLines[delay + k];
        return s;
    }

    private T ChannelPower(int delay)
    {
        var s = T.Zero;
        for (var k = 0; k < Order; k++)
        {
            var v = _delayLines[delay + k];
            s += v * v;
        }
        return s;
    }
}

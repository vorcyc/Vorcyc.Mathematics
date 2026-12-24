namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>Predictor used by <see cref="AdaptiveLineEnhancer{T}"/>. Implemented by <see cref="AdaptiveFilterFp32"/> and <see cref="AdaptiveFilter{T}"/>.</summary>
internal interface ILinePredictor<T>
{
    /// <summary>Predicts <paramref name="desired"/> from <paramref name="delayed"/> and returns the a priori output.</summary>
    T Predict(T delayed, T desired, out T error);

    /// <summary>Restarts the predictor history. Weights are preserved.</summary>
    void Reset();
}


/// <summary>Adaptive line enhancer in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class AdaptiveLineEnhancer<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly ILinePredictor<T> _filter;
    private readonly T[] _delayLine;
    private int _position;

    /// <summary>Constructs an enhancer around an NLMS predictor.</summary>
    public AdaptiveLineEnhancer(int order, int delay, T mu, T eps) : this(new NlmsFilter<T>(order, mu, eps), delay)
    {
    }

    /// <summary>Constructs an enhancer around <paramref name="filter"/>.</summary>
    public AdaptiveLineEnhancer(AdaptiveFilter<T> filter, int delay) : this((ILinePredictor<T>)filter, delay)
    {
        ArgumentNullException.ThrowIfNull(filter);
    }

    internal AdaptiveLineEnhancer(ILinePredictor<T> filter, int delay)
    {
        ArgumentNullException.ThrowIfNull(filter);
        Guard.AgainstNonPositive(delay, nameof(delay));
        _filter = filter;
        _delayLine = new T[delay];
    }

    /// <summary>Gets the decorrelation delay in samples.</summary>
    public int Delay => _delayLine.Length;

    /// <summary>Processes one sample and returns the enhanced signal.</summary>
    public T Process(T input) => Process(input, out _);

    /// <summary>Processes one sample and returns the enhanced signal and the residual.</summary>
    public T Process(T input, out T residual)
    {
        var delayed = _delayLine[_position];
        _delayLine[_position] = input;
        if (++_position == _delayLine.Length)
            _position = 0;
        return _filter.Predict(delayed, input, out residual);
    }

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<T> input, Span<T> enhanced, Span<T> residual = default)
    {
        if (enhanced.Length < input.Length)
            throw new ArgumentException("Output buffer is too short.", nameof(enhanced));
        if (!residual.IsEmpty && residual.Length < input.Length)
            throw new ArgumentException("Residual buffer is too short.", nameof(residual));

        for (var i = 0; i < input.Length; i++)
        {
            enhanced[i] = Process(input[i], out var r);
            if (!residual.IsEmpty)
                residual[i] = r;
        }
    }

    /// <summary>Restarts the delay and the predictor. Weights are preserved.</summary>
    public void Reset()
    {
        Array.Clear(_delayLine);
        _position = 0;
        _filter.Reset();
    }
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Quantized kernel LMS in <typeparamref name="T"/>. Distances, coefficients, and the exponential stay in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class KernelLmsFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _inverseTwoSigmaSquared;
    private readonly T _quantizationSquared;
    private readonly T[] _delayLine;
    private int _offset;
    private T[] _centers = [];
    private T[] _coefficients = [];
    private int _count;

    /// <summary>Constructs a quantized kernel LMS filter.</summary>
    public KernelLmsFilter(int order, T mu, T kernelWidth, T quantizationSize, int maxDictionarySize)
    {
        Guard.AgainstNonPositive(order, nameof(order));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(kernelWidth, nameof(kernelWidth));
        AdaptiveArgument.NonNegative(quantizationSize, nameof(quantizationSize));
        Guard.AgainstNonPositive(maxDictionarySize, nameof(maxDictionarySize));
        var delayLineLength = AdaptiveArgument.Count(2L * order, nameof(order));
        AdaptiveArgument.Count((long)maxDictionarySize * order, nameof(maxDictionarySize));
        Order = order;
        MaxDictionarySize = maxDictionarySize;
        _mu = mu;
        var two = T.CreateTruncating(2);
        _inverseTwoSigmaSquared = T.One / (two * kernelWidth * kernelWidth);
        _quantizationSquared = quantizationSize * quantizationSize;
        _delayLine = new T[delayLineLength];
    }

    /// <summary>Gets the embedding dimension.</summary>
    public int Order { get; }

    /// <summary>Gets the maximum number of the centers.</summary>
    public int MaxDictionarySize { get; }

    /// <summary>Gets the current number of the centers.</summary>
    public int DictionarySize => _count;

    /// <summary>Restarts the signal history. The dictionary is preserved.</summary>
    public void Reset()
    {
        _offset = 0;
        Array.Clear(_delayLine);
    }

    /// <summary>Removes all centers.</summary>
    public void ClearDictionary() => _count = 0;

    private int Push(T input)
    {
        _offset = _offset == 0 ? Order - 1 : _offset - 1;
        _delayLine[_offset] = input;
        _delayLine[_offset + Order] = input;
        return _offset;
    }

    private T Evaluate(int offset, out int nearest, out T nearestDistance, ComputingContext? context)
    {
        var y = T.Zero;
        nearest = -1;
        nearestDistance = T.PositiveInfinity;
        var fast = AdaptiveArgument.Vectorized<T>(Order, context);
        var diff = fast ? new T[Order] : null;
        for (var i = 0; i < _count; i++)
        {
            T distance;
            if (fast)
            {
                var center = i * Order;
                for (var k = 0; k < Order; k++)
                    diff![k] = _delayLine[offset + k] - _centers[center + k];
                distance = SampleKernels.SumOfSquares(diff!, 0, Order, context);
            }
            else
            {
                distance = T.Zero;
                var center = i * Order;
                for (var k = 0; k < Order; k++)
                {
                    var d = _delayLine[offset + k] - _centers[center + k];
                    distance += d * d;
                }
            }

            y += _coefficients[i] * T.Exp(-distance * _inverseTwoSigmaSquared);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearest = i;
            }
        }
        return y;
    }

    /// <summary>Processes one sample without adapting the dictionary.</summary>
    public T Process(T input) => Evaluate(Push(input), out _, out _, null);

    /// <summary>Processes one sample and adapts the dictionary.</summary>
    public T Process(T input, T desired, ComputingContext? context = null)
    {
        var offset = Push(input);
        var y = Evaluate(offset, out var nearest, out var nearestDistance, context);
        var step = _mu * (desired - y);
        if (!T.IsFinite(step) || !RegressorIsFinite(offset))
            return y;

        if ((nearest < 0 || nearestDistance > _quantizationSquared) && _count < MaxDictionarySize)
        {
            if ((_count + 1) * Order > _centers.Length)
            {
                var doubled = _count == 0 ? 16 : 2 * _count;
                if (doubled < 16)
                    doubled = 16;
                if (doubled > MaxDictionarySize)
                    doubled = MaxDictionarySize;
                Array.Resize(ref _centers, doubled * Order);
                Array.Resize(ref _coefficients, doubled);
            }

            Array.Copy(_delayLine, offset, _centers, _count * Order, Order);
            _coefficients[_count++] = step;
        }
        else if (nearest >= 0)
            _coefficients[nearest] += step;

        return y;
    }

    private bool RegressorIsFinite(int offset)
    {
        for (var k = 0; k < Order; k++)
        {
            if (!T.IsFinite(_delayLine[offset + k]))
                return false;
        }
        return true;
    }

    /// <summary>Processes one sample and returns the a priori error.</summary>
    public T Process(T input, T desired, out T error, ComputingContext? context = null)
    {
        var y = Process(input, desired, context);
        error = desired - y;
        return y;
    }

    /// <summary>Adaptively processes whole buffers. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<T> input, ReadOnlySpan<T> desired, Span<T> output, Span<T> error = default, ComputingContext? context = null)
    {
        if (desired.Length != input.Length)
            throw new ArgumentException("Desired signal must have the same length as the input signal.", nameof(desired));
        if (!output.IsEmpty && output.Length < input.Length)
            throw new ArgumentException("Output buffer is too short.", nameof(output));
        if (!error.IsEmpty && error.Length < input.Length)
            throw new ArgumentException("Error buffer is too short.", nameof(error));

        for (var i = 0; i < input.Length; i++)
        {
            var y = Process(input[i], desired[i], context);
            var e = desired[i] - y;
            if (!output.IsEmpty) output[i] = y;
            if (!error.IsEmpty) error[i] = e;
        }
    }
}

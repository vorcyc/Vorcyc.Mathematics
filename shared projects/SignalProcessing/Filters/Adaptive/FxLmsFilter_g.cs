namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Filtered-x LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class FxLmsFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _order;
    private readonly T _mu;
    private readonly T _eps;
    private readonly T _decay;
    private readonly bool _normalized;
    private readonly T[] _secondaryPath;
    private readonly T[] _weights;
    private readonly T[] _reference;
    private readonly T[] _secondaryInput;
    private readonly T[] _filtered;

    /// <summary>Constructs a filtered-x LMS controller.</summary>
    public FxLmsFilter(int order, ReadOnlySpan<T> secondaryPath, T mu, bool normalized, T eps, T leakage = default)
    {
        Guard.AgainstNonPositive(order, nameof(order));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        AdaptiveArgument.Leakage(leakage, mu);
        if (secondaryPath.IsEmpty)
            throw new ArgumentException("The secondary path estimate must not be empty.", nameof(secondaryPath));
        foreach (var tap in secondaryPath)
        {
            if (!T.IsFinite(tap))
                throw new ArgumentException("The secondary path estimate must be finite.", nameof(secondaryPath));
        }

        _order = order;
        _mu = mu;
        _normalized = normalized;
        _eps = eps;
        _decay = T.One - leakage * mu;
        _secondaryPath = secondaryPath.ToArray();
        _weights = new T[order];
        _reference = new T[order];
        _secondaryInput = new T[secondaryPath.Length];
        _filtered = new T[order];
    }

    /// <summary>Gets the order of the controller.</summary>
    public int Order => _order;

    /// <summary>Gets a copy of the controller weights.</summary>
    public T[] Kernel => (T[])_weights.Clone();

    /// <summary>Inits the controller weights.</summary>
    public void Init(ReadOnlySpan<T> weights)
    {
        if (weights.Length != _order)
            throw new ArgumentException("Weights array size must be equal to the filter order.", nameof(weights));
        AdaptiveArgument.AllFinite(weights, nameof(weights));
        weights.CopyTo(_weights);
    }

    /// <summary>Clears the signal history; the weights are preserved.</summary>
    public void Reset()
    {
        Array.Clear(_reference);
        Array.Clear(_secondaryInput);
        Array.Clear(_filtered);
    }

    /// <summary>Adapts with the error-sensor sample and returns the controller output.</summary>
    public T Process(T reference, T error, ComputingContext? context = null)
    {
        Array.Copy(_reference, 0, _reference, 1, _order - 1);
        _reference[0] = reference;
        Array.Copy(_secondaryInput, 0, _secondaryInput, 1, _secondaryInput.Length - 1);
        _secondaryInput[0] = reference;

        var fastPath = AdaptiveArgument.Vectorized<T>(_secondaryPath.Length, context);
        var filteredSample = fastPath
            ? SampleKernels.Dot(_secondaryPath, 0, _secondaryInput, 0, _secondaryPath.Length, context)
            : Dot(_secondaryPath, _secondaryInput, _secondaryPath.Length);

        Array.Copy(_filtered, 0, _filtered, 1, _order - 1);
        _filtered[0] = filteredSample;

        var step = _mu * error;
        var fast = AdaptiveArgument.Vectorized<T>(_order, context);
        var power = fast
            ? SampleKernels.SumOfSquares(_filtered, 0, _order, context)
            : SumSquares(_filtered, _order);
        var adapt = T.IsFinite(step) && T.IsFinite(power);
        if (_normalized)
        {
            var denominator = _eps + power;
            step = denominator > T.Zero ? step / denominator : T.Zero;
        }

        if (adapt && fast)
        {
            if (_decay != T.One)
            {
                for (var i = 0; i < _order; i++)
                    _weights[i] *= _decay;
            }
            if (step != T.Zero)
                SampleKernels.MultiplyAdd(_weights, 0, _filtered, 0, _order, step, context);
            return SampleKernels.Dot(_weights, 0, _reference, 0, _order, context);
        }

        var y = T.Zero;
        for (var i = 0; i < _order; i++)
        {
            if (adapt)
                _weights[i] = _decay * _weights[i] + step * _filtered[i];
            y += _weights[i] * _reference[i];
        }
        return y;
    }

    private static T Dot(T[] left, T[] right, int n)
    {
        var s = T.Zero;
        for (var i = 0; i < n; i++)
            s += left[i] * right[i];
        return s;
    }

    private static T SumSquares(T[] values, int n)
    {
        var s = T.Zero;
        for (var i = 0; i < n; i++)
            s += values[i] * values[i];
        return s;
    }
}

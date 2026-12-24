namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;


/// <summary>Online-centered NLMS in <typeparamref name="T"/>. Running means stay in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class OcNlmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _memory;
    private readonly T _mu;
    private readonly T _eps;
    private readonly T[] _inputs;
    private int _inputsPosition;
    private int _inputsCount;
    private T _inputsSum;
    private readonly T[] _sums;
    private int _sumsOffset;
    private readonly T[] _mean;
    private readonly T[] _targets;
    private int _targetsPosition;
    private int _targetsCount;
    private T _targetsSum;

    /// <summary>Constructs an online-centered NLMS filter.</summary>
    public OcNlmsFilter(int order, T mu, T eps, int memory) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        if (memory < 2)
            throw new ArgumentOutOfRangeException(nameof(memory), "memory must be at least 2.");
        _mu = mu;
        _eps = eps;
        _memory = memory;
        _inputs = new T[memory];
        _targets = new T[memory];
        _sums = new T[2 * _kernelSize];
        _sumsOffset = _kernelSize - 1;
        _mean = new T[_kernelSize];
    }

    /// <summary>Gets the centering memory in samples.</summary>
    public int Memory => _memory;

    /// <inheritdoc />
    protected override void ResetHistory()
    {
        Array.Clear(_inputs);
        _inputsPosition = 0;
        _inputsCount = 0;
        _inputsSum = T.Zero;
        Array.Clear(_sums);
        _sumsOffset = _kernelSize - 1;
        Array.Clear(_mean);
        Array.Clear(_targets);
        _targetsPosition = 0;
        _targetsCount = 0;
        _targetsSum = T.Zero;
    }

    /// <inheritdoc />
    public override T Process(T sample)
    {
        var uncentered = FilterCurrentSample(sample);
        var weighted = T.Zero;
        if (_inputsCount > 0)
        {
            var scale = T.One / T.CreateTruncating(_inputsCount);
            for (var i = 0; i < _kernelSize; i++)
            {
                var m = _sums[_sumsOffset + i] * scale;
                _mean[i] = m;
                weighted += _b[i] * m;
            }
        }

        var counted = T.IsFinite(sample)
            ? sample
            : _inputsCount > 0 ? _inputsSum / T.CreateTruncating(_inputsCount) : T.Zero;
        if (_inputsCount == _memory)
            _inputsSum -= _inputs[_inputsPosition];
        else
            _inputsCount++;
        _inputs[_inputsPosition] = counted;
        _inputsSum += counted;
        if (++_inputsPosition == _memory)
            _inputsPosition = 0;

        if (--_sumsOffset < 0)
            _sumsOffset = _kernelSize - 1;
        _sums[_sumsOffset] = _sums[_sumsOffset + _kernelSize] = _inputsSum;
        return uncentered - weighted + MeanTarget;
    }

    private T MeanTarget => _targetsCount == 0 ? T.Zero : _targetsSum / T.CreateTruncating(_targetsCount);

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (T.IsFinite(e))
        {
            var x = Regressor(offset);
            var n = x.Length;
            var fast = AdaptiveArgument.Vectorized<T>(n, context);
            T power;
            T[]? centered = null;
            if (fast)
            {
                centered = new T[n];
                for (var i = 0; i < n; i++)
                    centered[i] = x[i] - _mean[i];
                power = SampleKernels.SumOfSquares(centered, 0, n, context);
            }
            else
            {
                power = T.Zero;
                for (var i = 0; i < n; i++)
                {
                    var c = x[i] - _mean[i];
                    power += c * c;
                }
            }

            var denominator = _eps + power;
            if (denominator > T.Zero)
            {
                var step = _mu * e / denominator;
                if (fast)
                {
                    SampleKernels.MultiplyAdd(_b, 0, centered!, 0, n, step, context);
                    for (var i = 0; i < n; i++)
                        _b[n + i] = _b[i];
                }
                else
                {
                    for (var i = 0; i < n; i++)
                        SetWeight(i, _b[i] + step * (x[i] - _mean[i]));
                }
            }
        }

        if (!T.IsFinite(desired))
            return y;

        if (_targetsCount == _memory)
            _targetsSum -= _targets[_targetsPosition];
        else
            _targetsCount++;
        _targets[_targetsPosition] = desired;
        _targetsSum += desired;
        if (++_targetsPosition == _memory)
            _targetsPosition = 0;
        return y;
    }
}

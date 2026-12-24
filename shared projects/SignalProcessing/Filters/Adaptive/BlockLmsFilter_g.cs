namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Block LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class BlockLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _blockSize;
    private readonly T _mu;
    private readonly T _decay;
    private readonly T _stepScale;
    private readonly T[] _gradient;
    private int _count;

    /// <summary>Constructs a block LMS filter.</summary>
    public BlockLmsFilter(int order, int blockSize, T mu, T leakage = default) : base(order)
    {
        Guard.AgainstNonPositive(blockSize, nameof(blockSize));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        _blockSize = blockSize;
        _mu = mu;
        _decay = T.One - leakage * mu;
        _stepScale = mu / T.CreateTruncating(blockSize);
        _gradient = new T[_kernelSize];
    }

    /// <summary>Gets the number of samples per weight update.</summary>
    public int BlockSize => _blockSize;

    /// <inheritdoc />
    protected override void ResetState()
    {
        Array.Clear(_gradient);
        _count = 0;
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        if (AdaptiveArgument.Vectorized<T>(Order, context))
            SampleKernels.MultiplyAdd(_gradient, 0, CopyRegressor(offset), 0, Order, e, context);
        else
        {
            var x = Regressor(offset);
            for (var i = 0; i < x.Length; i++)
                _gradient[i] += e * x[i];
        }

        if (++_count == _blockSize)
        {
            if (AdaptiveArgument.Vectorized<T>(Order, context))
            {
                if (_decay != T.One)
                {
                    for (var i = 0; i < Order; i++)
                        _b[i] *= _decay;
                }
                SampleKernels.MultiplyAdd(_b, 0, _gradient, 0, Order, _stepScale, context);
                for (var i = 0; i < Order; i++)
                    _b[Order + i] = _b[i];
            }
            else
            {
                for (var i = 0; i < Order; i++)
                    SetWeight(i, _decay * _b[i] + _stepScale * _gradient[i]);
            }
            Array.Clear(_gradient);
            _count = 0;
        }
        return y;
    }

    private T[] CopyRegressor(int offset)
    {
        var copy = new T[Order];
        Regressor(offset).CopyTo(copy);
        return copy;
    }
}

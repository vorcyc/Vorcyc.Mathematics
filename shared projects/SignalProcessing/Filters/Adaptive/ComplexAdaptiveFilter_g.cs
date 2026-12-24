namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Numerics;


/// <summary>
/// Complex adaptive FIR filter in <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public abstract class ComplexAdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly Complex<T>[] _delayLine;
    private readonly T[] _reH;
    private readonly T[] _imH;
    private readonly T[] _reX;
    private readonly T[] _imX;
    private int _offset;

    /// <summary>Taps of the filter.</summary>
    protected readonly Complex<T>[] _h;

    /// <summary>Constructs a complex adaptive filter of the given order.</summary>
    protected ComplexAdaptiveFilter(int order)
    {
        Guard.AgainstNonPositive(order, nameof(order));
        var delayLineLength = AdaptiveArgument.Count(2L * order, nameof(order));
        Order = order;
        _h = new Complex<T>[order];
        _delayLine = new Complex<T>[delayLineLength];
        _reH = new T[order];
        _imH = new T[order];
        _reX = new T[order];
        _imX = new T[order];
    }

    /// <summary>Gets the filter order.</summary>
    public int Order { get; }

    /// <summary>Gets a copy of the taps.</summary>
    public Complex<T>[] Weights
    {
        get
        {
            var copy = new Complex<T>[Order];
            _h.AsSpan().CopyTo(copy);
            return copy;
        }
    }

    /// <summary>Inits the taps and restarts the adaptation state. The signal history is kept.</summary>
    public void Init(ReadOnlySpan<Complex<T>> weights)
    {
        if (weights.Length != Order)
            throw new ArgumentException("The number of weights must be equal to the filter order.", nameof(weights));
        AdaptiveArgument.AllFinite(weights, nameof(weights));
        weights.CopyTo(_h);
        ResetState();
    }

    /// <summary>Clears the signal history and restarts the adaptation state. Taps are preserved.</summary>
    public void Reset()
    {
        _offset = 0;
        Array.Clear(_delayLine);
        ResetState();
    }

    /// <summary>Restarts the adaptation state.</summary>
    protected virtual void ResetState()
    {
    }

    /// <summary>Pushes a sample and returns the regressor offset.</summary>
    protected int Push(Complex<T> input)
    {
        _offset = _offset == 0 ? Order - 1 : _offset - 1;
        _delayLine[_offset] = input;
        _delayLine[_offset + Order] = input;
        return _offset;
    }

    /// <summary>Contiguous regressor.</summary>
    protected ReadOnlySpan<Complex<T>> Regressor(int offset) => new(_delayLine, offset, Order);

    /// <summary>Output of the current taps. Accumulated in <typeparamref name="T"/>.</summary>
    protected Complex<T> Output(int offset, ComputingContext? context = null)
    {
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            Split(offset);
            var re = SampleKernels.Dot(_reH, 0, _reX, 0, Order, context) - SampleKernels.Dot(_imH, 0, _imX, 0, Order, context);
            var im = SampleKernels.Dot(_reH, 0, _imX, 0, Order, context) + SampleKernels.Dot(_imH, 0, _reX, 0, Order, context);
            return new Complex<T>(re, im);
        }

        var reSum = T.Zero;
        var imSum = T.Zero;
        for (var k = 0; k < Order; k++)
        {
            var x = _delayLine[offset + k];
            var h = _h[k];
            reSum += h.Real * x.Real - h.Imaginary * x.Imaginary;
            imSum += h.Real * x.Imaginary + h.Imaginary * x.Real;
        }
        return new Complex<T>(reSum, imSum);
    }

    /// <summary>Filters one sample without adapting.</summary>
    public Complex<T> Process(Complex<T> input) => Output(Push(input));

    /// <summary>Adapts on one pair of samples.</summary>
    public abstract Complex<T> Process(Complex<T> input, Complex<T> desired, ComputingContext? context = null);

    /// <summary>Adapts and returns the a priori error.</summary>
    public Complex<T> Process(Complex<T> input, Complex<T> desired, out Complex<T> error, ComputingContext? context = null)
    {
        var y = Process(input, desired, context);
        error = new Complex<T>(desired.Real - y.Real, desired.Imaginary - y.Imaginary);
        return y;
    }

    /// <summary>h += keep·h is applied first; then h += (scaleReal, scaleImag) · conj(x), with scale = μ · e.</summary>
    protected void AdaptTaps(int offset, T keep, T scaleReal, T scaleImag, ComputingContext? context)
    {
        var x = Regressor(offset);
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            Split(offset);
            if (keep != T.One)
            {
                for (var k = 0; k < Order; k++)
                {
                    _reH[k] *= keep;
                    _imH[k] *= keep;
                }
            }
            // (sr + i si) * conj(xr + i xi) = (sr xr + si xi) + i (si xr - sr xi)
            SampleKernels.MultiplyAdd(_reH, 0, _reX, 0, Order, scaleReal, context);
            SampleKernels.MultiplyAdd(_reH, 0, _imX, 0, Order, scaleImag, context);
            SampleKernels.MultiplyAdd(_imH, 0, _reX, 0, Order, scaleImag, context);
            SampleKernels.MultiplyAdd(_imH, 0, _imX, 0, Order, -scaleReal, context);
            for (var k = 0; k < Order; k++)
                _h[k] = new Complex<T>(_reH[k], _imH[k]);
            return;
        }

        for (var k = 0; k < x.Length; k++)
        {
            var xr = x[k].Real;
            var xi = x[k].Imaginary;
            _h[k].Real = keep * _h[k].Real + scaleReal * xr + scaleImag * xi;
            _h[k].Imaginary = keep * _h[k].Imaginary + scaleImag * xr - scaleReal * xi;
        }
    }

    /// <summary>Power Σ|x|² of the regressor.</summary>
    protected T Power(int offset, ComputingContext? context)
    {
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            Split(offset);
            return SampleKernels.SumOfSquares(_reX, 0, Order, context) + SampleKernels.SumOfSquares(_imX, 0, Order, context);
        }

        var power = T.Zero;
        for (var k = 0; k < Order; k++)
        {
            var x = _delayLine[offset + k];
            power += x.Real * x.Real + x.Imaginary * x.Imaginary;
        }
        return power;
    }

    private void Split(int offset)
    {
        for (var k = 0; k < Order; k++)
        {
            _reH[k] = _h[k].Real;
            _imH[k] = _h[k].Imaginary;
            var x = _delayLine[offset + k];
            _reX[k] = x.Real;
            _imX[k] = x.Imaginary;
        }
    }
}

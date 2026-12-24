using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Partitioned frequency-domain adaptive filter in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class FrequencyDomainAdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _blockSize;
    private readonly int _partitions;
    private readonly int _fftSize;
    private readonly T _mu;
    private readonly T _forgetting;
    private readonly T _eps;
    private readonly T _halfPartitions;
    private readonly bool _constrained;
    private readonly Fft<T> _fft;
    private readonly T[] _frame;
    private readonly T[][] _xRe;
    private readonly T[][] _xIm;
    private readonly T[][] _wRe;
    private readonly T[][] _wIm;
    private readonly T[] _power;
    private readonly T[] _yRe;
    private readonly T[] _yIm;
    private readonly T[] _eRe;
    private readonly T[] _eIm;
    private readonly T[] _gRe;
    private readonly T[] _gIm;
    private int _head;
    private bool _powerReady;

    /// <summary>Constructs a partitioned frequency-domain adaptive filter.</summary>
    public FrequencyDomainAdaptiveFilter(int blockSize, int partitions, T mu, T forgetting, T eps, bool constrained)
    {
        Guard.AgainstNotPowerOfTwo(blockSize, nameof(blockSize));
        Guard.AgainstNonPositive(partitions, nameof(partitions));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.InRange(forgetting, T.Zero, T.CreateTruncating(0.999999f), nameof(forgetting));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        _blockSize = blockSize;
        _partitions = partitions;
        _fftSize = 2 * blockSize;
        _mu = mu;
        _forgetting = forgetting;
        _eps = eps;
        _halfPartitions = T.CreateTruncating(0.5f) * T.CreateTruncating(partitions);
        _constrained = constrained;
        _fft = new Fft<T>(_fftSize);
        _frame = new T[_fftSize];
        _xRe = new T[partitions][];
        _xIm = new T[partitions][];
        _wRe = new T[partitions][];
        _wIm = new T[partitions][];
        for (var p = 0; p < partitions; p++)
        {
            _xRe[p] = new T[_fftSize];
            _xIm[p] = new T[_fftSize];
            _wRe[p] = new T[_fftSize];
            _wIm[p] = new T[_fftSize];
        }
        _power = new T[_fftSize];
        _yRe = new T[_fftSize];
        _yIm = new T[_fftSize];
        _eRe = new T[_fftSize];
        _eIm = new T[_fftSize];
        _gRe = new T[_fftSize];
        _gIm = new T[_fftSize];
    }

    /// <summary>Gets the number of samples per block.</summary>
    public int BlockSize => _blockSize;

    /// <summary>Gets the number of partitions.</summary>
    public int Partitions => _partitions;

    /// <summary>Gets the filter order.</summary>
    public int Order => _blockSize * _partitions;

    /// <summary>Gets a copy of the time-domain weights.</summary>
    public T[] Kernel
    {
        get
        {
            var kernel = new T[Order];
            var re = new T[_fftSize];
            var im = new T[_fftSize];
            for (var p = 0; p < _partitions; p++)
            {
                Array.Copy(_wRe[p], re, _fftSize);
                Array.Copy(_wIm[p], im, _fftSize);
                _fft.InverseNorm(re, im);
                Array.Copy(re, 0, kernel, p * _blockSize, _blockSize);
            }
            return kernel;
        }
    }

    /// <summary>Inits the weights and clears the signal history.</summary>
    public void Init(ReadOnlySpan<T> weights)
    {
        if (weights.Length != Order)
            throw new ArgumentException("Weights array size must be equal to the filter order.", nameof(weights));
        AdaptiveArgument.AllFinite(weights, nameof(weights));
        for (var p = 0; p < _partitions; p++)
        {
            Array.Clear(_wRe[p]);
            Array.Clear(_wIm[p]);
            weights.Slice(p * _blockSize, _blockSize).CopyTo(_wRe[p]);
            _fft.Direct(_wRe[p], _wIm[p]);
        }
        Reset();
    }

    /// <summary>Clears the signal history and the power estimates. Weights are preserved.</summary>
    public void Reset()
    {
        Array.Clear(_frame);
        Array.Clear(_power);
        for (var p = 0; p < _partitions; p++)
        {
            Array.Clear(_xRe[p]);
            Array.Clear(_xIm[p]);
        }
        _head = 0;
        _powerReady = false;
    }

    /// <summary>Processes whole blocks. The blocks themselves stay in order.</summary>
    public int ProcessAll(ReadOnlySpan<T> input, ReadOnlySpan<T> desired, Span<T> output)
    {
        if (desired.Length != input.Length)
            throw new ArgumentException("Desired signal must have the same length as the input signal.", nameof(desired));
        var processed = input.Length / _blockSize * _blockSize;
        if (output.Length < processed)
            throw new ArgumentException("Output buffer is too short.", nameof(output));
        for (var start = 0; start < processed; start += _blockSize)
            ProcessBlock(input.Slice(start, _blockSize), desired.Slice(start, _blockSize), output.Slice(start, _blockSize));
        return processed;
    }

    /// <summary>Processes one block and adapts the weights.</summary>
    public void ProcessBlock(ReadOnlySpan<T> input, ReadOnlySpan<T> desired, Span<T> output, ComputingContext? context = null)
    {
        var b = _blockSize;
        var m = _fftSize;
        if (input.Length != b)
            throw new ArgumentException("Input block must have BlockSize samples.", nameof(input));
        if (desired.Length != b)
            throw new ArgumentException("Desired block must have BlockSize samples.", nameof(desired));
        if (output.Length < b)
            throw new ArgumentException("Output buffer is too short.", nameof(output));

        Array.Copy(_frame, b, _frame, 0, b);
        input.CopyTo(_frame.AsSpan(b, b));
        _head = (_head + _partitions - 1) % _partitions;
        var newestRe = _xRe[_head];
        var newestIm = _xIm[_head];
        Array.Copy(_frame, newestRe, m);
        Array.Clear(newestIm);
        _fft.Direct(newestRe, newestIm);

        Array.Clear(_yRe);
        Array.Clear(_yIm);
        for (var p = 0; p < _partitions; p++)
        {
            var slot = (_head + p) % _partitions;
            var xr = _xRe[slot];
            var xi = _xIm[slot];
            var wr = _wRe[p];
            var wi = _wIm[p];
            for (var k = 0; k < m; k++)
            {
                _yRe[k] += wr[k] * xr[k] - wi[k] * xi[k];
                _yIm[k] += wr[k] * xi[k] + wi[k] * xr[k];
            }
        }

        _fft.InverseNorm(_yRe, _yIm);
        for (var i = 0; i < b; i++)
            output[i] = _yRe[b + i];

        Array.Clear(_eRe);
        Array.Clear(_eIm);
        var finiteError = true;
        for (var i = 0; i < b; i++)
        {
            _eRe[b + i] = desired[i] - output[i];
            finiteError &= T.IsFinite(_eRe[b + i]);
        }
        if (!finiteError)
            return;

        _fft.Direct(_eRe, _eIm);
        var oneMinus = T.One - _forgetting;
        for (var k = 0; k < m; k++)
        {
            var instantaneous = newestRe[k] * newestRe[k] + newestIm[k] * newestIm[k];
            _power[k] = _powerReady ? _forgetting * _power[k] + oneMinus * instantaneous : instantaneous;
        }
        _powerReady = true;

        var fast = AdaptiveArgument.Vectorized<T>(m, context);
        for (var p = 0; p < _partitions; p++)
        {
            var slot = (_head + p) % _partitions;
            var xr = _xRe[slot];
            var xi = _xIm[slot];
            for (var k = 0; k < m; k++)
            {
                var norm = _halfPartitions * _power[k] + _eps;
                if (norm > T.Zero)
                {
                    _gRe[k] = (xr[k] * _eRe[k] + xi[k] * _eIm[k]) / norm;
                    _gIm[k] = (xr[k] * _eIm[k] - xi[k] * _eRe[k]) / norm;
                }
                else
                {
                    _gRe[k] = T.Zero;
                    _gIm[k] = T.Zero;
                }
            }

            if (_constrained)
            {
                _fft.InverseNorm(_gRe, _gIm);
                Array.Clear(_gRe, b, b);
                Array.Clear(_gIm);
                _fft.Direct(_gRe, _gIm);
            }

            var wr = _wRe[p];
            var wi = _wIm[p];
            if (fast)
            {
                SampleKernels.MultiplyAdd(wr, 0, _gRe, 0, m, _mu, context);
                SampleKernels.MultiplyAdd(wi, 0, _gIm, 0, m, _mu, context);
            }
            else
            {
                for (var k = 0; k < m; k++)
                {
                    wr[k] += _mu * _gRe[k];
                    wi[k] += _mu * _gIm[k];
                }
            }
        }
    }
}

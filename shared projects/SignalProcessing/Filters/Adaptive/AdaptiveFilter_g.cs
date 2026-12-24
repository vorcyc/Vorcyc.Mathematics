namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;


/// <summary>
/// Adaptive FIR filter in <typeparamref name="T"/>.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public abstract class AdaptiveFilter<T> : FirFilter<T>, ILinePredictor<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T[] _samples;

    /// <summary>Constructs an adaptive filter of the given order.</summary>
    protected AdaptiveFilter(int order) : base(new T[ValidateOrder(order)])
    {
        _samples = new T[_kernelSize * 2];
        _delayLineOffset = _kernelSize - 1;
    }

    private static int ValidateOrder(int order)
    {
        Guard.AgainstNonPositive(order, nameof(order));
        AdaptiveArgument.Count(2L * order, nameof(order));
        return order;
    }

    /// <summary>Gets the filter order (number of adaptive taps).</summary>
    public int Order => _kernelSize;

    /// <summary>Samples that have gone through the delay line, adapted or not.</summary>
    protected long SampleCount { get; private set; }

    /// <summary>Inits the weights and restarts the adaptation state. The signal history is kept.</summary>
    public void Init(T[] weights)
    {
        Guard.AgainstInequality(_kernelSize, weights.Length, "Filter order", "Weights array size");
        AdaptiveArgument.AllFinite<T>(weights, nameof(weights));
        ChangeKernel(weights);
        ResetState();
    }

    /// <summary>Clears the signal history and restarts the adaptation state. Weights are preserved.</summary>
    public override void Reset()
    {
        _delayLineOffset = _kernelSize - 1;
        Array.Clear(_samples);
        Array.Clear(_delayLine);
        ResetHistory();
        ResetState();
    }

    /// <summary>Restarts the adaptation state. The current weights are already in the kernel.</summary>
    protected virtual void ResetState()
    {
    }

    /// <summary>Clears algorithm history beside the delay line. Called by <see cref="Reset"/> only.</summary>
    protected virtual void ResetHistory()
    {
    }

    ComputingContext? _pushContext;

    /// <summary>Filters one sample without adapting.</summary>
    public override T Process(T sample) => ProcessSample(sample, _pushContext);

    /// <summary>Filters one sample without adapting. The dot follows <paramref name="context"/>; the delay update stays serial.</summary>
    /// <param name="sample">Input sample</param>
    /// <param name="context">Execution policy for the kernel dot. Null follows the ambient scope. <see cref="Process(T)"/> is the call that omits this argument.</param>
    public new T Process(T sample, ComputingContext? context) => ProcessSample(sample, context);

    /// <summary>Runs the current-sample filter with the push context. Overrides of <see cref="Process(T)"/> call this.</summary>
    protected T FilterCurrentSample(T sample) => ProcessSample(sample, _pushContext);

    /// <summary>Pushes a sample and returns the a priori output. Overrides of <see cref="Process(T)"/> run.</summary>
    protected T Push(T input, out int offset, ComputingContext? context = null)
    {
        offset = _delayLineOffset;
        var saved = _pushContext;
        _pushContext = context;
        try
        {
            // Process(T, ComputingContext?) has a default argument, so a bare Process(input)
            // binds to that non-virtual method and skips overrides of Process(T).
            FirFilter<T> virtualFilter = this;
            return virtualFilter.Process(input);
        }
        finally
        {
            _pushContext = saved;
        }
    }

    T ProcessSample(T sample, ComputingContext? context)
    {
        SampleCount++;
        _samples[_delayLineOffset + _kernelSize] = sample;
        _samples[_delayLineOffset] = sample;
        _delayLine[_delayLineOffset] = sample;
        int j = _kernelSize - _delayLineOffset;
        // Null context resolves to Auto: scalar below order 1024, SIMD from there on.
        T output = SampleKernels.Dot(_samples.AsSpan(0, _kernelSize), _b.AsSpan(j, _kernelSize), context);
        output = OnSample(sample, output, context);
        if (--_delayLineOffset < 0)
            _delayLineOffset = _kernelSize - 1;
        return output;
    }

    /// <summary>
    /// Called after the sample is stored and the linear output is formed, before the delay index moves.
    /// <see cref="_delayLineOffset"/> is still the start of the regressor.
    /// </summary>
    protected virtual T OnSample(T sample, T output, ComputingContext? context) => output;

    /// <summary>Filters a buffer without adapting. Samples stay in order; only each kernel dot follows <paramref name="context"/>.</summary>
    public new T[] ProcessAllSamples(ReadOnlySpan<T> samples, ComputingContext? context = null)
    {
        var filtered = new T[samples.Length + _kernelSize - 1];
        var k = 0;
        while (k < samples.Length)
            filtered[k] = ProcessSample(samples[k++], context);
        while (k < filtered.Length)
            filtered[k++] = ProcessSample(T.Zero, context);
        return filtered;
    }

    /// <summary>Contiguous regressor [x(n), x(n-1), ...].</summary>
    protected ReadOnlySpan<T> Regressor(int offset) => new(_samples, offset, _kernelSize);

    /// <summary>Sample that the next push overwrites: x(n − order) before that push.</summary>
    protected T LeavingSample => _samples[_delayLineOffset];

    /// <summary>Sets one weight in both halves of the kernel.</summary>
    protected void SetWeight(int index, T value) => _b[index] = _b[_kernelSize + index] = value;

    /// <summary>Sign of a value; 0 for NaN, and it never throws.</summary>
    protected static T Sign(T value) => value > T.Zero ? T.One : value < T.Zero ? -T.One : T.Zero;

    /// <summary>Adapts on one pair of samples and also returns the a priori error.</summary>
    public T Process(T input, T desired, out T error)
    {
        var y = Process(input, desired);
        error = desired - y;
        return y;
    }

    /// <summary>Adapts over whole buffers. The recursion is serial in time.</summary>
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

    /// <summary>Adapts on one pair of samples.</summary>
    public abstract T Process(T input, T desired, ComputingContext? context = null);

    internal void ImportKernel(ReadOnlySpan<T> weights)
    {
        for (var i = 0; i < _kernelSize; i++)
            _b[i] = _b[_kernelSize + i] = weights[i];
        _tf = null;
    }

    internal void ExportKernel(Span<T> destination)
    {
        _b.AsSpan(0, _kernelSize).CopyTo(destination);
    }

    /// <summary>Power of the regressor that starts at <paramref name="offset"/>.</summary>
    protected T Power(int offset, ComputingContext? context)
    {
        if (AdaptiveArgument.Vectorized<T>(_kernelSize, context))
            return SampleKernels.SumOfSquares(_samples, offset, _kernelSize, context);

        var power = T.Zero;
        for (var i = 0; i < _kernelSize; i++)
        {
            var v = _samples[offset + i];
            power += v * v;
        }
        return power;
    }

    /// <summary>w = decay · w + step · x, scalar when the resolved mode is normal.</summary>
    protected void UpdateWeights(int offset, T decay, T step, ComputingContext? context)
    {
        if (AdaptiveArgument.Vectorized<T>(_kernelSize, context))
        {
            if (decay != T.One)
            {
                for (var i = 0; i < _kernelSize; i++)
                    _b[i] *= decay;
            }
            if (step != T.Zero)
                SampleKernels.MultiplyAdd(_b, 0, _samples, offset, _kernelSize, step, context);
            for (var i = 0; i < _kernelSize; i++)
                _b[_kernelSize + i] = _b[i];
            return;
        }

        for (int i = 0, j = offset; i < _kernelSize; i++, j++)
            _b[i] = _b[_kernelSize + i] = decay * _b[i] + step * _samples[j];
    }

    /// <summary>
    /// Predicts one sample by calling Process with the delayed and desired samples, and sets error to desired minus that prediction.
    /// </summary>
    /// <param name="delayed">Delayed input sample, as T.</param>
    /// <param name="desired">Desired sample.</param>
    /// <param name="error">Set to desired minus the predicted sample.</param>
    /// <returns>The predicted sample.</returns>
    T ILinePredictor<T>.Predict(T delayed, T desired, out T error)
    {
        var y = Process(delayed, desired);
        error = desired - y;
        return y;
    }

    /// <summary>
    /// Resets the predictor by calling the public Reset method.
    /// </summary>
    void ILinePredictor<T>.Reset() => Reset();
}

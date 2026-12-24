using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;
using Vorcyc.Mathematics.SignalProcessing.Signals;
namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;
/// <summary>
/// Represents Finite Impulse Response (FIR) filter.
/// </summary>
public class FirFilterFp32 : LtiFilterFp32
{
    /// <summary>
    /// Gets copy of the filter kernel (impulse response).
    /// </summary>
    public float[] Kernel => _b.Take(_kernelSize).ToArray();
    /// <summary>
    /// Numerator part coefficients in filter's transfer function 
    /// (non-recursive part in difference equations).
    /// </summary>
    protected readonly float[] _b;
    // 
    // Since the number of coefficients can be really big,
    // we store only float versions and they are used for filtering.
    // 
    // Note.
    // This array is created from duplicated filter kernel:
    // 
    //   kernel                _b
    // [1 2 3 4 5] -> [1 2 3 4 5 1 2 3 4 5]
    // 
    // Such memory layout leads to significant speed-up of online filtering.
    //
    /// <summary>
    /// Kernel length.
    /// </summary>
    protected int _kernelSize;
    /// <summary>
    /// Transfer function.
    /// </summary>
    protected TransferFunctionFp32 _tf;
    /// <summary>
    /// Gets transfer function.
    /// </summary>
    public override TransferFunctionFp32 Tf
    {
        // created lazily or set specifically if needed
        get => _tf ?? new TransferFunctionFp32(_b.Take(_kernelSize).ToArray());
        protected set => _tf = value;
    }
    /// <summary>
    /// Gets or sets the minimum kernel length for switching to OverlapSave algorithm in auto mode.
    /// </summary>
    public int KernelSizeForBlockConvolution { get; set; } = 64;
    /// <summary>
    /// Internal buffer for delay line.
    /// </summary>
    protected float[] _delayLine;
    /// <summary>
    /// Current offset in delay line.
    /// </summary>
    protected int _delayLineOffset;
    /// <summary>
    /// Constructs <see cref="FirFilterFp32"/> from <paramref name="kernel"/>.
    /// </summary>
    /// <param name="kernel">FIR filter kernel</param>
    public FirFilterFp32(IEnumerable<float> kernel)
    {
        _kernelSize = kernel.Count();
        _b = new float[_kernelSize * 2];
        for (var i = 0; i < _kernelSize; i++)
        {
            _b[i] = _b[_kernelSize + i] = kernel.ElementAt(i);
        }
        _delayLine = new float[_kernelSize];
        _delayLineOffset = _kernelSize - 1;
    }
    /// <summary>
    /// <para>Constructs <see cref="FirFilterFp32"/> from 64-bit <paramref name="kernel"/>.</para>
    /// <para>
    /// NOTE. 
    /// It will simply cast values to floats. 
    /// To filter in double precision, use <see cref="FirFilter{T}"/> / <see cref="FirFilterFp64"/>.
    /// </para>
    /// </summary>
    /// <param name="kernel"></param>
    public FirFilterFp32(IEnumerable<double> kernel) : this(kernel.ToFloats())
    {
    }
    /// <summary>
    /// <para>Constructs <see cref="FirFilterFp32"/> from transfer function <paramref name="tf"/>.</para>
    /// <para>
    /// Coefficients (used for filtering) will be cast to floats anyway, 
    /// but filter will store the reference to TransferFunctionFp32 object for FDA.
    /// </para>
    /// </summary>
    /// <param name="tf">Transfer function</param>
    public FirFilterFp32(TransferFunctionFp32 tf) : this(tf.Numerator)
    {
        Tf = tf;
    }
    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public override SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
    {
        if (_kernelSize >= KernelSizeForBlockConvolution && method == FilteringMethod.Auto)
        {
            method = FilteringMethod.OverlapSave;
        }
        switch (method)
        {
            case FilteringMethod.OverlapAdd:
                {
                    var fftSize = (4 * _kernelSize).NextPowerOf2;
                    var blockConvolver = OlaBlockConvolverFp32.FromFilter(this, fftSize);
                    return blockConvolver.ApplyTo(signal);
                }
            case FilteringMethod.OverlapSave:
                {
                    var fftSize = (4 * _kernelSize).NextPowerOf2;
                    var blockConvolver = OlsBlockConvolverFp32.FromFilter(this, fftSize);
                    return blockConvolver.ApplyTo(signal);
                }
            case FilteringMethod.DifferenceEquation:
                {
                    return ApplyFilterDirectly(signal);
                }
            default:
                {
                    return SignalFp32.FromCopy(ProcessAllSamples(signal.Samples), signal.SamplingRate);
                }
        }
    }
    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public override float Process(float sample) => Process(sample, null);

    /// <summary>Processes one sample. The dot product follows <paramref name="context"/> when the kernel reaches the SIMD threshold. The delay line stays serial.</summary>
    /// <param name="sample">Input sample</param>
    /// <param name="context">Execution policy for the kernel dot. Null follows the ambient scope. <see cref="Process(float)"/> is the call that omits this argument.</param>
    public float Process(float sample, ComputingContext? context)
    {
        _delayLine[_delayLineOffset] = sample;
        float output = KernelDot(context);
        if (--_delayLineOffset < 0)
            _delayLineOffset = _kernelSize - 1;
        return output;
    }

    float KernelDot(ComputingContext? context)
    {
        int j = _kernelSize - _delayLineOffset;
        return SampleKernels.Dot(_delayLine.AsSpan(0, _kernelSize), _b.AsSpan(j, _kernelSize), context);
    }
    /// <summary>
    /// Processes all <paramref name="samples"/> in loop.
    /// </summary>
    /// <param name="samples">Samples</param>
    public virtual float[] ProcessAllSamples(float[] samples) => ProcessAllSamples(samples.AsSpan());

    /// <summary>Processes all <paramref name="samples"/>. The kernel dot follows <paramref name="context"/>; the delay line stays serial.</summary>
    public virtual float[] ProcessAllSamples(Span<float> samples) => ProcessAllSamples(samples, null);

    /// <summary>
    /// Processes all <paramref name="samples"/> in loop.
    /// </summary>
    /// <param name="samples">Samples</param>
    /// <param name="context">Execution policy for the kernel dot product.</param>
    public virtual float[] ProcessAllSamples(Span<float> samples, ComputingContext? context = null)
    {
        // The time recursion stays in order. Only the kernel dot product reads the execution mode.
        var filtered = new float[samples.Length + _kernelSize - 1];
        var k = 0;
        while (k < samples.Length)
        {
            _delayLine[_delayLineOffset] = samples[k];
            float output = KernelDot(context);
            if (--_delayLineOffset < 0)
            {
                _delayLineOffset = _kernelSize - 1;
            }
            filtered[k++] = output;
        }
        while (k < filtered.Length)
        {
            filtered[k++] = Process(0);
        }
        return filtered;
    }

    /// <summary>
    /// The most straightforward implementation of the difference equation: 
    /// code the difference equation as it is (it's slower than ProcessAllSamples).
    /// </summary>
    /// <param name="signal">Input signal</param>
    protected SignalFp32 ApplyFilterDirectly(SignalFp32 signal)
    {
        var input = signal.Samples;
        var output = new float[input.Length + _kernelSize - 1];
        for (var n = 0; n < output.Length; n++)
        {
            for (var k = 0; k < _kernelSize; k++)
            {
                if (n >= k && n < input.Length + k)
                {
                    output[n] += _b[k] * input[n - k];
                }
            }
        }
        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }
    /// <summary>
    /// Changes filter kernel online.
    /// </summary>
    /// <param name="kernel">New kernel</param>
    public void ChangeKernel(float[] kernel)
    {
        if (kernel.Length != _kernelSize) return;
        for (var i = 0; i < _kernelSize; i++)
        {
            _b[i] = _b[_kernelSize + i] = kernel[i];
        }
        _tf = null;     // Tf is built from the kernel again
    }
    /// <summary>
    /// Resets filter.
    /// </summary>
    public override void Reset()
    {
        _delayLineOffset = _kernelSize - 1;
        Array.Clear(_delayLine, 0, _kernelSize);
    }
    /// <summary>
    /// Creates <see cref="FirFilterFp32"/> from sequential connection of two FIR filters <paramref name="filter1"/> and <paramref name="filter2"/>.
    /// </summary>
    /// <param name="filter1">First FIR filter</param>
    /// <param name="filter2">Second FIR filter</param>
    public static FirFilterFp32 operator *(FirFilterFp32 filter1, FirFilterFp32 filter2)
    {
        var tf = filter1.Tf * filter2.Tf;
        return new FirFilterFp32(tf.Numerator);
    }
    /// <summary>
    /// Creates <see cref="IirFilterFp32"/> from sequential connection of FIR <paramref name="filter1"/> and IIR <paramref name="filter2"/>.
    /// </summary>
    /// <param name="filter1">FIR filter</param>
    /// <param name="filter2">IIR filter</param>
    public static IirFilterFp32 operator *(FirFilterFp32 filter1, IirFilterFp32 filter2)
    {
        var tf = filter1.Tf * filter2.Tf;
        return new IirFilterFp32(tf.Numerator, tf.Denominator);
    }
    /// <summary>
    /// Creates <see cref="FirFilterFp32"/> from parallel connection of two FIR filters <paramref name="filter1"/> and <paramref name="filter2"/>.
    /// </summary>
    /// <param name="filter1">First FIR filter</param>
    /// <param name="filter2">Second FIR filter</param>
    public static FirFilterFp32 operator +(FirFilterFp32 filter1, FirFilterFp32 filter2)
    {
        var tf = filter1.Tf + filter2.Tf;
        return new FirFilterFp32(tf.Numerator);
    }
    /// <summary>
    /// Creates <see cref="IirFilterFp32"/> from parallel connection of FIR <paramref name="filter1"/> and IIR <paramref name="filter2"/>.
    /// </summary>
    /// <param name="filter1">FIR filter</param>
    /// <param name="filter2">IIR filter</param>
    public static IirFilterFp32 operator +(FirFilterFp32 filter1, IirFilterFp32 filter2)
    {
        var tf = filter1.Tf + filter2.Tf;
        return new IirFilterFp32(tf.Numerator, tf.Denominator);
    }
}

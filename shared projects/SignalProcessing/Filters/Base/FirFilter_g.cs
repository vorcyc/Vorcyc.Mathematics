using System.Numerics;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>
/// FIR filter in <typeparamref name="T"/>. <see cref="float"/> matches <see cref="FirFilterFp32"/>
/// numerically; <see cref="double"/> keeps kernel precision (the existing
/// <c>FirFilterFp32(IEnumerable&lt;double&gt;)</c> ctor still casts to float).
/// </summary>
public class FirFilter<T> : IOnlineFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    protected readonly T[] _b;
    protected int _kernelSize;
    protected TransferFunction<T>? _tf;
    protected readonly T[] _delayLine;
    protected int _delayLineOffset;

    /// <summary>Gets a copy of the filter kernel.</summary>
    public T[] Kernel
    {
        get
        {
            var k = new T[_kernelSize];
            _b.AsSpan(0, _kernelSize).CopyTo(k);
            return k;
        }
    }

    /// <summary>Gets the transfer function (FIR: denominator = 1).</summary>
    public TransferFunction<T> Tf
    {
        get
        {
            if (_tf is not null) return _tf;
            _tf = new TransferFunction<T>(Kernel);
            return _tf;
        }
        protected set => _tf = value;
    }

    /// <summary>Constructs from a kernel.</summary>
    public FirFilter(IEnumerable<T> kernel)
    {
        FilterSupport.EnsureFloatOrDouble<T>();
        ArgumentNullException.ThrowIfNull(kernel);
        var k = kernel as T[] ?? kernel.ToArray();
        if (k.Length == 0)
            throw new ArgumentException("FIR kernel must be non-empty.");

        _kernelSize = k.Length;
        _b = new T[_kernelSize * 2];
        for (var i = 0; i < _kernelSize; i++)
            _b[i] = _b[_kernelSize + i] = k[i];
        _delayLine = new T[_kernelSize];
        _delayLineOffset = _kernelSize - 1;
    }

    /// <summary>Constructs from a generic transfer function (uses the numerator).</summary>
    public FirFilter(TransferFunction<T> tf)
        : this(tf.Numerator)
    {
        Tf = tf;
    }

    /// <summary>Widens a float transfer function.</summary>
    public FirFilter(TransferFunctionFp32 tf)
        : this(TransferFunction<T>.From(tf))
    {
    }

    /// <inheritdoc />
    public virtual T Process(T sample) => Process(sample, null);

    /// <summary>Processes one sample. The kernel dot follows <paramref name="context"/>; the delay update stays serial.</summary>
    /// <param name="sample">Input sample</param>
    /// <param name="context">Execution policy for the kernel dot. Null follows the ambient scope. <see cref="Process(T)"/> is the call that omits this argument.</param>
    public virtual T Process(T sample, ComputingContext? context)
    {
        _delayLine[_delayLineOffset] = sample;
        T output = KernelDot(context);
        if (--_delayLineOffset < 0)
            _delayLineOffset = _kernelSize - 1;
        return output;
    }

    T KernelDot(ComputingContext? context)
    {
        int j = _kernelSize - _delayLineOffset;
        return SampleKernels.Dot(_delayLine.AsSpan(0, _kernelSize), _b.AsSpan(j, _kernelSize), context);
    }

    /// <summary>Filters a buffer (does not reset first). Output length is input + kernel − 1.</summary>
    public T[] ProcessAllSamples(ReadOnlySpan<T> samples, ComputingContext? context = null)
    {
        var filtered = new T[samples.Length + _kernelSize - 1];
        var k = 0;
        while (k < samples.Length)
        {
            _delayLine[_delayLineOffset] = samples[k];
            T output = KernelDot(context);
            if (--_delayLineOffset < 0)
                _delayLineOffset = _kernelSize - 1;
            filtered[k++] = output;
        }
        while (k < filtered.Length)
            filtered[k++] = Process(T.Zero, context);
        return filtered;
    }

    /// <summary>Filters an entire buffer without the FIR tail (same length as input).</summary>
    public T[] ApplyTo(ReadOnlySpan<T> samples)
    {
        var output = new T[samples.Length];
        for (int i = 0; i < samples.Length; i++)
            output[i] = Process(samples[i]);
        return output;
    }

    /// <summary>Direct convolution matching <see cref="FirFilterFp32"/>'s difference-equation path (includes tail).</summary>
    public T[] ApplyDifferenceEquation(ReadOnlySpan<T> samples)
    {
        var output = new T[samples.Length + _kernelSize - 1];
        for (var n = 0; n < output.Length; n++)
        {
            for (var k = 0; k < _kernelSize; k++)
            {
                if (n >= k && n < samples.Length + k)
                    output[n] += _b[k] * samples[n - k];
            }
        }
        return output;
    }

    /// <summary>Replaces the kernel online (same length required).</summary>
    public void ChangeKernel(ReadOnlySpan<T> kernel)
    {
        if (kernel.Length != _kernelSize) return;
        for (var i = 0; i < _kernelSize; i++)
            _b[i] = _b[_kernelSize + i] = kernel[i];
        _tf = null;     // Tf is built from the kernel again
    }

    /// <inheritdoc />
    public virtual void Reset()
    {
        _delayLineOffset = _kernelSize - 1;
        Array.Clear(_delayLine);
    }

    /// <summary>Series connection of two FIR filters.</summary>
    public static FirFilter<T> operator *(FirFilter<T> filter1, FirFilter<T> filter2)
        => new(filter1.Tf * filter2.Tf);

    /// <summary>Series connection of FIR and IIR.</summary>
    public static IirFilter<T> operator *(FirFilter<T> filter1, IirFilter<T> filter2)
        => new(filter1.Tf * filter2.Tf);

    /// <summary>Parallel connection of two FIR filters.</summary>
    public static FirFilter<T> operator +(FirFilter<T> filter1, FirFilter<T> filter2)
        => new(filter1.Tf + filter2.Tf);

    /// <summary>Parallel connection of FIR and IIR.</summary>
    public static IirFilter<T> operator +(FirFilter<T> filter1, IirFilter<T> filter2)
        => new(filter1.Tf + filter2.Tf);
}

/// <summary>Double-precision FIR filter (same as <see cref="FirFilter{T}"/> of <see cref="double"/>).</summary>
public sealed class FirFilterFp64 : FirFilter<double>
{
    /// <inheritdoc />
    public FirFilterFp64(IEnumerable<double> kernel) : base(kernel)
    {
    }

    /// <inheritdoc />
    public FirFilterFp64(TransferFunction<double> tf) : base(tf)
    {
    }

    /// <summary>Widens a float transfer function.</summary>
    public FirFilterFp64(TransferFunctionFp32 tf) : base(tf)
    {
    }
}

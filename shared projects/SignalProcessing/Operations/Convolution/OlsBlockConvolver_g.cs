using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;

/// <summary>
/// Overlap-Save block convolver in <typeparamref name="T"/>.
/// <see cref="float"/> matches <see cref="OlsBlockConvolverFp32"/>; <see cref="double"/> stays on
/// <see cref="RealFftFp64"/>. Existing <see cref="OlsBlockConvolverFp32"/> remains float-only
/// (its <c>IEnumerable&lt;double&gt;</c> ctor still casts).
/// </summary>
public class OlsBlockConvolver<T> : IOnlineFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T[] _kernel;
    private readonly int _fftSize;
    private readonly RealFft<T> _fft;
    private int _bufferOffset;
    private int _outputBufferOffset;
    private readonly T[] _kernelSpectrumRe;
    private readonly T[] _kernelSpectrumIm;
    private readonly T[] _blockRe;
    private readonly T[] _blockIm;
    private readonly T[] _convRe;
    private readonly T[] _convIm;
    private readonly T[] _lastSaved;

    /// <summary>Gets hop length: FFT size - kernel size + 1.</summary>
    public int HopSize => _fftSize - _kernel.Length + 1;

    /// <summary>Constructs an OLS convolver with <paramref name="kernel"/> and <paramref name="fftSize"/>.</summary>
    public OlsBlockConvolver(IEnumerable<T> kernel, int fftSize)
        : this(kernel is T[] array ? array.AsSpan() : kernel.ToArray().AsSpan(), fftSize)
    {
    }

    /// <summary>Constructs an OLS convolver from a kernel span.</summary>
    public OlsBlockConvolver(ReadOnlySpan<T> kernel, int fftSize, ComputingContext? context = null)
    {
        FilterSupport.EnsureFloatOrDouble<T>();
        _kernel = kernel.ToArray();
        _fftSize = fftSize.NextPowerOf2;
        Guard.AgainstExceedance(_kernel.Length, _fftSize, "Kernel length", "the size of FFT");

        _fft = new RealFft<T>(_fftSize);
        _kernelSpectrumRe = FilterSupport.PadTo(_kernel, _fftSize);
        _kernelSpectrumIm = new T[_fftSize];
        _convRe = new T[_fftSize];
        _convIm = new T[_fftSize];
        _blockRe = new T[_fftSize];
        _blockIm = new T[_fftSize];
        _lastSaved = new T[Math.Max(0, _kernel.Length - 1)];

        _fft.Direct(_kernelSpectrumRe, _kernelSpectrumRe, _kernelSpectrumIm, context);
        Reset();
    }

    /// <summary>Constructs from an FIR kernel.</summary>
    public static OlsBlockConvolver<T> FromFilter(FirFilter<T> filter, int fftSize)
        => new(filter.Kernel, fftSize);

    /// <summary>Replaces kernel coefficients in place (same length only).</summary>
    public void ChangeKernel(T[] kernel) => ChangeKernel(kernel, null);

    /// <summary>
    /// Copies kernel and transforms it again when its length equals the current kernel. A different length leaves the convolver unchanged.
    /// </summary>
    /// <param name="kernel">Replacement kernel. It is ignored when its length differs.</param>
    /// <param name="context">Context used for the kernel FFT.</param>
    public void ChangeKernel(T[] kernel, ComputingContext? context = null)
    {
        if (kernel.Length != _kernel.Length)
            return;

        Array.Clear(_kernelSpectrumRe, 0, _fftSize);
        kernel.AsSpan().CopyTo(_kernel);
        kernel.AsSpan().CopyTo(_kernelSpectrumRe.AsSpan(0, kernel.Length));
        _fft.Direct(_kernelSpectrumRe, _kernelSpectrumRe, _kernelSpectrumIm, context);
    }

    /// <inheritdoc />
    public T Process(T sample) => Process(sample, null);

    /// <summary>
    /// Writes sample into the overlap-save block at the current offset past the kernel tail. On a hop boundary the frame is transformed and the output is read after the discarded wrap-around.
    /// </summary>
    /// <param name="sample">Next input sample.</param>
    /// <param name="context">Context used when this sample completes a frame.</param>
    /// <returns>The next convolution sample, as T.</returns>
    public T Process(T sample, ComputingContext? context = null)
    {
        var offset = _bufferOffset + _kernel.Length - 1;
        _blockRe[offset] = sample;
        if (++_bufferOffset == HopSize)
            ProcessFrame(context);
        return _convRe[_outputBufferOffset++];
    }

    private void ProcessFrame(ComputingContext? context)
    {
        var m = _kernel.Length;
        var halfSize = _fftSize / 2;
        var scale = T.One / T.CreateChecked(_fftSize);

        _lastSaved.FastCopyTo(_blockRe, m - 1);
        _blockRe.FastCopyTo(_lastSaved, m - 1, HopSize);

        _fft.Direct(_blockRe, _blockRe, _blockIm, context);
        SampleKernels.ComplexMultiply(_blockRe, _blockIm, _kernelSpectrumRe, _kernelSpectrumIm, halfSize + 1, scale, context);
        Array.Copy(_blockRe, _convRe, halfSize + 1);
        Array.Copy(_blockIm, _convIm, halfSize + 1);
        _fft.Inverse(_convRe, _convIm, _convRe, context);

        _outputBufferOffset = m - 1;
        _bufferOffset = 0;
    }

    /// <summary>
    /// Processes an entire buffer. Result length is <c>signal.Length + kernel.Length - 1</c>.
    /// </summary>
    public T[] ApplyTo(ReadOnlySpan<T> signal) => ApplyTo(signal, null);

    /// <summary>
    /// Processes an entire buffer. The overlap recursion stays in order. <paramref name="context"/> is passed to each block FFT.
    /// </summary>
    public T[] ApplyTo(ReadOnlySpan<T> signal, ComputingContext? context = null)
    {
        if (context is not null)
        {
            using (ComputingScope.Enter(context))
                return ApplyTo(signal, null);
        }

        Reset();
        var firstCount = Math.Min(HopSize - 1, signal.Length);
        int i = 0, j = 0;
        for (; i < firstCount; i++)
            Process(signal[i]);

        var filtered = new T[signal.Length + _kernel.Length - 1];
        for (; i < signal.Length; i++, j++)
            filtered[j] = Process(signal[i]);

        var lastCount = firstCount + _kernel.Length - 1;
        for (i = 0; i < lastCount; i++, j++)
            filtered[j] = Process(T.Zero);
        return filtered;
    }

    /// <inheritdoc />
    public void Reset()
    {
        _bufferOffset = 0; // starting at kernel length - 1 overran the block buffer when kernel length > fftSize / 2
        _outputBufferOffset = 0;
        Array.Clear(_lastSaved);
        Array.Clear(_blockRe);
        Array.Clear(_blockIm);
        Array.Clear(_convRe);
        Array.Clear(_convIm);
    }
}

/// <summary>Double-precision OLS block convolver.</summary>
public sealed class OlsBlockConvolverFp64 : OlsBlockConvolver<double>
{
    /// <inheritdoc />
    public OlsBlockConvolverFp64(IEnumerable<double> kernel, int fftSize) : base(kernel, fftSize)
    {
    }

    /// <inheritdoc />
    public OlsBlockConvolverFp64(ReadOnlySpan<double> kernel, int fftSize) : base(kernel, fftSize)
    {
    }
}

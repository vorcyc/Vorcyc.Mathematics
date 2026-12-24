using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;

/// <summary>
/// Represents signal processor that implements Overlap-Save algorithm of block convolution.
/// </summary>
public class OlsBlockConvolverFp32 : IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// Filter kernel.
    /// </summary>
    private readonly float[] _kernel;

    /// <summary>
    /// FFT size.
    /// </summary>
    private readonly int _fftSize;

    /// <summary>
    /// Internal FFT transformer.
    /// </summary>
    private readonly RealFftFp32 _fft;

    /// <summary>
    /// Offset in the input delay line.
    /// </summary>
    private int _bufferOffset;

    /// <summary>
    /// Offset in the delay line.
    /// </summary>
    private int _outputBufferOffset;

    //
    // internal buffers
    //
    private readonly float[] _kernelSpectrumRe;
    private readonly float[] _kernelSpectrumIm;
    private readonly float[] _blockRe;
    private readonly float[] _blockIm;
    private readonly float[] _convRe;
    private readonly float[] _convIm;
    private readonly float[] _lastSaved;

    /// <summary>
    /// Gets hop length: FFT size - kernel size + 1.
    /// </summary>
    public int HopSize => _fftSize - _kernel.Length + 1;

    /// <summary>
    /// Constructs <see cref="OlsBlockConvolverFp32"/> with given <paramref name="kernel"/> and <paramref name="fftSize"/>.
    /// </summary>
    public OlsBlockConvolverFp32(IEnumerable<float> kernel, int fftSize)
        : this(kernel is float[] array ? array.AsSpan() : kernel.ToArray().AsSpan(), fftSize)
    {
    }

    /// <summary>
    /// Copies the kernel, rounds fftSize up to the next power of two, and transforms the kernel. The kernel must not be longer than that FFT size. This is the overlap-save convolver.
    /// </summary>
    /// <param name="kernel">Filter kernel.</param>
    /// <param name="fftSize">Requested FFT length. It is raised to the next power of two.</param>
    /// <param name="context">Context used to transform the kernel.</param>
    /// <exception cref="ArgumentException">The kernel is longer than the padded FFT size.</exception>
    public OlsBlockConvolverFp32(ReadOnlySpan<float> kernel, int fftSize, ComputingContext? context = null)
    {
        _kernel = kernel.ToArray();

        _fftSize = (fftSize).NextPowerOf2;

        Guard.AgainstExceedance(_kernel.Length, _fftSize, "Kernel length", "the size of FFT");

        _fft = new RealFftFp32(_fftSize);

        _kernelSpectrumRe = _kernel.PadZeros(_fftSize);
        _kernelSpectrumIm = new float[_fftSize];
        _convRe = new float[_fftSize];
        _convIm = new float[_fftSize];
        _blockRe = new float[_fftSize];
        _blockIm = new float[_fftSize];
        _lastSaved = new float[_kernel.Length - 1];

        _fft.Direct(_kernelSpectrumRe, _kernelSpectrumRe, _kernelSpectrumIm, context);

        Reset();
    }

    /// <summary>
    /// Constructs <see cref="OlsBlockConvolverFp32"/> with given <paramref name="kernel"/> and <paramref name="fftSize"/>.
    /// </summary>
    public OlsBlockConvolverFp32(IEnumerable<double> kernel, int fftSize) : this(kernel.ToFloats(), fftSize)
    {
    }

    /// <summary>
    /// Constructs <see cref="OlsBlockConvolverFp32"/> with given FIR <paramref name="filter"/> kernel and <paramref name="fftSize"/>.
    /// </summary>
    public static OlsBlockConvolverFp32 FromFilter(FirFilterFp32 filter, int fftSize)
    {
        fftSize = fftSize.NextPowerOf2;
        return new OlsBlockConvolverFp32(filter.Kernel, fftSize);
    }

    /// <summary>
    /// Changes <paramref name="kernel"/> coefficients online.
    /// </summary>
    public void ChangeKernel(float[] kernel)
        => ChangeKernel(kernel, null);

    /// <summary>
    /// Copies kernel and transforms it again when its length equals the current kernel. A different length leaves the convolver unchanged.
    /// </summary>
    /// <param name="kernel">Replacement kernel. It is ignored when its length differs.</param>
    /// <param name="context">Context used for the kernel FFT.</param>
    public void ChangeKernel(float[] kernel, ComputingContext? context = null)
    {
        if (kernel.Length != _kernel.Length) return;

        Array.Clear(_kernelSpectrumRe, 0, _fftSize);
        kernel.FastCopyTo(_kernel, kernel.Length);
        kernel.FastCopyTo(_kernelSpectrumRe, kernel.Length);

        _fft.Direct(_kernelSpectrumRe, _kernelSpectrumRe, _kernelSpectrumIm, context);
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample) => Process(sample, null);

    /// <summary>
    /// Writes sample into the overlap-save block at the current offset past the kernel tail. On a hop boundary the frame is transformed and the output is read after the discarded wrap-around.
    /// </summary>
    /// <param name="sample">Next input sample.</param>
    /// <param name="context">Context used when this sample completes a frame.</param>
    /// <returns>The next convolution sample, as float.</returns>
    public float Process(float sample, ComputingContext? context = null)
    {
        var offset = _bufferOffset + _kernel.Length - 1;

        _blockRe[offset] = sample;

        if (++_bufferOffset == HopSize)
        {
            ProcessFrame(context);
        }

        return _convRe[_outputBufferOffset++];
    }

    /// <summary>
    /// Process one frame (block).
    /// </summary>
    protected void ProcessFrame(ComputingContext? context)
    {
        var M = _kernel.Length;

        var halfSize = _fftSize / 2;

        _lastSaved.FastCopyTo(_blockRe, M - 1);
        _blockRe.FastCopyTo(_lastSaved, M - 1, HopSize);

        _fft.Direct(_blockRe, _blockRe, _blockIm, context);
        SpectralProduct.HermitianDivideFloat(_blockRe, _blockIm, _kernelSpectrumRe, _kernelSpectrumIm, _convRe, _convIm, halfSize, _fftSize, context);
        _fft.Inverse(_convRe, _convIm, _convRe, context);

        _outputBufferOffset = M - 1;
        _bufferOffset = 0;
    }

    /// <summary>
    /// Processes entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Convolves the signal with the stored kernel by overlap-save. A non-null context becomes the ambient scope. method is not used. The result length is signal.Length + kernel.Length - 1.
    /// </summary>
    /// <param name="signal">Signal to convolve.</param>
    /// <param name="method">Accepted for the filter interface. This method does not branch on it.</param>
    /// <param name="context">When set, the convolution runs inside this scope.</param>
    /// <returns>The convolved signal.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        if (context is not null)
        {
            using (ComputingScope.Enter(context))
                return ApplyTo(signal, method, null);
        }

        var firstCount = Math.Min(HopSize - 1, signal.Length);

        int i = 0, j = 0;

        for (; i < firstCount; i++)    // first HopSize-1 samples are just placed in the delay line
        {
            Process(signal[i]);
        }

        var filtered = new float[signal.Length + _kernel.Length - 1];

        for (; i < signal.Length; i++, j++)    // process
        {
            filtered[j] = Process(signal[i]);
        }

        var lastCount = firstCount + _kernel.Length - 1;

        for (i = 0; i < lastCount; i++, j++)    // get last 'late' samples
        {
            filtered[j] = Process(0.0f);
        }

        return SignalFp32.FromCopy(filtered, signal.SamplingRate);
    }

    /// <summary>
    /// Resets Overlap-Save convolver.
    /// </summary>
    public void Reset()
    {
        _bufferOffset = 0; // starting at kernel length - 1 overran the block buffer when kernel length > fftSize / 2
        _outputBufferOffset = 0;

        Array.Clear(_lastSaved, 0, _lastSaved.Length);
        Array.Clear(_blockRe, 0, _blockRe.Length);
        Array.Clear(_blockIm, 0, _blockIm.Length);
        Array.Clear(_convRe, 0, _convRe.Length);
        Array.Clear(_convIm, 0, _convIm.Length);
    }
}

using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Effects.Base;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

// OverlapAddFilterFp32 is the base class for all filters working by the STFT overlap-add scheme.
//
// Subclasses must implement ProcessSpectrum() method that corresponds to the second stage.
// 
// Also, it inherits from WetDryMixerFp32 implementing IMixable interface,
// since audio effects with wet-dry mixing functionality can be built based on this class.
//

/// <summary>
/// Abstract class for all filters working by the STFT overlap-add scheme:
/// <list type="number">
///     <item>short-time frame analysis</item>
///     <item>short-time frame processing</item>
///     <item>short-time frame synthesis (overlap-add)</item>
/// </list>
/// </summary>
public abstract class OverlapAddFilterFp32 : WetDryMixerFp32, IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// STFT hop length.
    /// </summary>
    protected readonly int _hopSize;

    /// <summary>
    /// Size of FFT for analysis and synthesis.
    /// </summary>
    protected readonly int _fftSize;

    /// <summary>
    /// ISTFT normalization gain.
    /// </summary>
    protected float _gain;

    /// <summary>
    /// Size of frame overlap.
    /// </summary>
    protected readonly int _overlapSize;

    /// <summary>
    /// Internal FFT transformer.
    /// </summary>
    protected readonly RealFftFp32 _fft;

    /// <summary>
    /// Window coefficients.
    /// </summary>
    protected readonly float[] _window;

    /// <summary>
    /// Delay line.
    /// </summary>
    private readonly float[] _dl;

    /// <summary>
    /// Offset in the input delay line.
    /// </summary>
    private int _inOffset;

    /// <summary>
    /// Offset in the output buffer.
    /// </summary>
    private int _outOffset;

    // Internal buffers

    private readonly float[] _re;
    private readonly float[] _im;
    private readonly float[] _filteredRe;
    private readonly float[] _filteredIm;
    private readonly float[] _lastSaved;

    /// <summary>Execution policy for the current block FFT. Null resolves inside the FFT.</summary>
    protected ComputingContext? ExecutionContext { get; private set; }

    /// <summary>
    /// Constructs <see cref="OverlapAddFilterFp32"/>.
    /// </summary>
    /// <param name="hopSize">Hop size (hop length, number of samples)</param>
    /// <param name="fftSize">FFT size</param>
    public OverlapAddFilterFp32(int hopSize, int fftSize = 0)
    {
        _hopSize = hopSize;
        _fftSize = (fftSize > 0) ? fftSize : 8 * hopSize;
        _overlapSize = _fftSize - _hopSize;

        Guard.AgainstInvalidRange(_hopSize, _fftSize, "Hop size", "FFT size");

        _fft = new RealFftFp32(_fftSize);

        _window = WindowBuilder.OfType(WindowType.Hann, _fftSize);

        _gain = 1 / (_fftSize * _window.Select(w => w * w).Sum() / _hopSize);

        _dl = new float[_fftSize];
        _re = new float[_fftSize];
        _im = new float[_fftSize];
        _filteredRe = new float[_fftSize];
        _filteredIm = new float[_fftSize];
        _lastSaved = new float[_overlapSize];

        _inOffset = _overlapSize;
    }

    /// <summary>
    /// Processes one sample. A call with no context follows the current scope and does not reuse a previous explicit context.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public virtual float Process(float sample) => Process(sample, null);

    /// <summary>
    /// Pushes sample into the overlap-add delay line. When a frame is full, processes that frame under context and then clears the context.
    /// </summary>
    /// <param name="sample">Next input sample.</param>
    /// <param name="context">Context used for the frame that this sample completes. Null follows the ambient scope.</param>
    /// <returns>The next filtered sample from the output delay line.</returns>
    public virtual float Process(float sample, ComputingContext? context = null)
    {
        _dl[_inOffset++] = sample;

        if (_inOffset == _fftSize)
        {
            ExecutionContext = context;
            try
            {
                ProcessFrame();
            }
            finally
            {
                ExecutionContext = null;
            }
        }

        return _filteredRe[_outOffset++];
    }

    /// <summary>
    /// Processes one frame (FFT block).
    /// </summary>
    protected virtual void ProcessFrame()
    {
        // analysis =========================================================

        _dl.FastCopyTo(_re, _fftSize);
        _re.ApplyWindow(_window);
        _fft.Direct(_re, _re, _im, ExecutionContext);

        // processing =======================================================

        ProcessSpectrum(_re, _im, _filteredRe, _filteredIm);

        // synthesis ========================================================

        _fft.Inverse(_filteredRe, _filteredIm, _filteredRe, ExecutionContext);
        _filteredRe.ApplyWindow(_window);

        for (var j = 0; j < _overlapSize; j++)
        {
            _filteredRe[j] += _lastSaved[j];
        }

        _filteredRe.FastCopyTo(_lastSaved, _overlapSize, _hopSize);

        for (var i = 0; i < _filteredRe.Length; i++)  // Wet/Dry mix
        {
            _filteredRe[i] *= Wet * _gain;
            _filteredRe[i] += _dl[i] * Dry;
        }

        _dl.FastCopyTo(_dl, _overlapSize, _hopSize);

        _inOffset = _overlapSize;
        _outOffset = 0;
    }

    /// <summary>
    /// Processes one spectrum at each Overlap-Add STFT step.
    /// </summary>
    /// <param name="re">Real parts of input spectrum</param>
    /// <param name="im">Imaginary parts of input spectrum</param>
    /// <param name="filteredRe">Real parts of output spectrum</param>
    /// <param name="filteredIm">Imaginary parts of output spectrum</param>
    protected abstract void ProcessSpectrum(float[] re,
                                            float[] im,
                                            float[] filteredRe,
                                            float[] filteredIm);

    /// <summary>
    /// Resets filter internals.
    /// </summary>
    public virtual void Reset()
    {
        _inOffset = _overlapSize;
        _outOffset = 0;

        Array.Clear(_dl, 0, _dl.Length);
        Array.Clear(_re, 0, _re.Length);
        Array.Clear(_im, 0, _im.Length);
        Array.Clear(_filteredRe, 0, _filteredRe.Length);
        Array.Clear(_filteredIm, 0, _filteredIm.Length);
        Array.Clear(_lastSaved, 0, _lastSaved.Length);
    }

    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Filters the whole signal. A non-null context becomes the ambient scope for the online filter. method is not used.
    /// </summary>
    /// <param name="signal">Signal to filter.</param>
    /// <param name="method">Accepted for the filter interface. This method does not branch on it.</param>
    /// <param name="context">When set, the filter runs inside this scope.</param>
    /// <returns>The filtered signal.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        if (context is null)
            return this.FilterOnline(signal);

        using (ComputingScope.Enter(context))
            return this.FilterOnline(signal);
    }
}

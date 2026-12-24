using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Tsm;

/// <summary>
/// Represents Phase Vocoder.
/// </summary>
public class PhaseVocoderFp32 : IFilterFp32
{
    /// <summary>
    /// Hop size at analysis stage (STFT decomposition).
    /// </summary>
    protected readonly int _hopAnalysis;

    /// <summary>
    /// Hop size at synthesis stage (STFT merging).
    /// </summary>
    protected readonly int _hopSynthesis;

    /// <summary>
    /// Size of FFT for analysis and synthesis.
    /// </summary>
    protected readonly int _fftSize;

    /// <summary>
    /// Stretch ratio.
    /// </summary>
    protected readonly double _stretch;

    /// <summary>
    /// Internal FFT transformer.
    /// </summary>
    protected readonly RealFftFp32 _fft;

    /// <summary>
    /// Window coefficients.
    /// </summary>
    protected readonly float[] _window;

    /// <summary>
    /// ISTFT normalization gain
    /// </summary>
    protected readonly float _gain;

    /// <summary>
    /// Linearly spaced frequencies.
    /// </summary>
    protected readonly double[] _omega;

    /// <summary>
    /// Internal buffer for real parts of analyzed block.
    /// </summary>
    protected readonly float[] _re;

    /// <summary>
    /// Internal buffer for imaginary parts of analyzed block.
    /// </summary>
    protected readonly float[] _im;

    /// <summary>
    /// Array of phases computed at previous step.
    /// </summary>
    protected readonly double[] _prevPhase;

    /// <summary>
    /// Array of new synthesized phases.
    /// </summary>
    protected readonly double[] _phaseTotal;

    /// <summary>Policy for this STFT step. Frame phase state stays serial.</summary>
    protected ComputingContext? ExecutionContext { get; private set; }

    /// <summary>
    /// Constructs <see cref="PhaseVocoderFp32"/>.
    /// </summary>
    /// <param name="stretch">Stretch ratio</param>
    /// <param name="hopAnalysis">Hop length at analysis stage</param>
    /// <param name="fftSize">FFT size</param>
    public PhaseVocoderFp32(double stretch, int hopAnalysis, int fftSize = 0)
    {
        _stretch = stretch;
        _hopAnalysis = hopAnalysis;
        _hopSynthesis = (int)(hopAnalysis * stretch);
        _fftSize = (fftSize > 0) ? fftSize : 8 * Math.Max(_hopAnalysis, _hopSynthesis);
        
        _fft = new RealFftFp32(_fftSize);

        _window = WindowBuilder.OfType(WindowType.Hann, _fftSize);

        _gain = 1 / (_fftSize * _window.Select(w => w * w).Sum() / _hopSynthesis);

        _omega = Enumerable.Range(0, _fftSize / 2 + 1)
                           .Select(f => 2 * Math.PI * f / _fftSize)
                           .ToArray();

        _re = new float[_fftSize];
        _im = new float[_fftSize];

        _prevPhase = new double[_fftSize / 2 + 1];
        _phaseTotal = new double[_fftSize / 2 + 1];
    }

    /// <summary>
    /// Processes entire <paramref name="signal"/> and returns new time-stretched signal.
    /// </summary>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Time-stretches signal with this phase vocoder and returns a new signal. A non-null context becomes the ambient scope. method is not used.
    /// </summary>
    /// <param name="signal">Signal to stretch.</param>
    /// <param name="method">Accepted for the operation interface. This method does not branch on it.</param>
    /// <param name="context">When set, the stretch runs inside this scope.</param>
    /// <returns>The time-stretched signal.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        if (context is not null)
        {
            using (ComputingScope.Enter(context))
                return ApplyTo(signal, method, null);
        }

        ExecutionContext = null;
        try
        {
            return Stretch(signal);
        }
        finally
        {
            ExecutionContext = null;
        }
    }

    private SignalFp32 Stretch(SignalFp32 signal)
    {
        var input = signal.Samples;
        var output = new float[(int)(input.Length * _stretch) + _fftSize];

        var posSynthesis = 0;
        for (var posAnalysis = 0; posAnalysis + _fftSize < input.Length; posAnalysis += _hopAnalysis)
        {
            input.Slice(posAnalysis, _fftSize).CopyTo(_re);

            // analysis ==================================================

            _re.ApplyWindow(_window);
            var fftContext = SampleKernels.Nested(ExecutionContext, false);
            _fft.Direct(_re, _re, _im, fftContext);

            // processing ================================================

            ProcessSpectrum();

            // synthesis =================================================

            _fft.Inverse(_re, _im, _re, fftContext);

            for (var j = 0; j < _re.Length; j++)
            {
                output[posSynthesis + j] += _re[j] * _window[j];
            }

            for (var j = 0; j < _hopSynthesis; j++)
            {
                output[posSynthesis + j] *= _gain;
            }

            posSynthesis += _hopSynthesis;
        }

        for (; posSynthesis < output.Length; posSynthesis++)
        {
            output[posSynthesis] *= _gain;
        }

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Processes one spectrum at each STFT step. 
    /// This routine is different for different PV-based techniques.
    /// </summary>
    protected virtual void ProcessSpectrum()
    {
        ComputingContextExecution.ForEach(ExecutionContext, 1, _fftSize / 2 + 1, j =>
        {
            var mag = Math.Sqrt(_re[j] * _re[j] + _im[j] * _im[j]);
            var phase = Math.Atan2(_im[j], _re[j]);

            var delta = phase - _prevPhase[j];

            var deltaUnwrapped = delta - _hopAnalysis * _omega[j];
            var deltaWrapped = VMath.Mod(deltaUnwrapped + Math.PI, 2 * Math.PI) - Math.PI;

            var freq = _omega[j] + deltaWrapped / _hopAnalysis;

            _phaseTotal[j] += _hopSynthesis * freq;
            _prevPhase[j] = phase;

            _re[j] = (float)(mag * Math.Cos(_phaseTotal[j]));
            _im[j] = (float)(mag * Math.Sin(_phaseTotal[j]));
        }, 16);
    }

    /// <summary>
    /// Resets phase vocoder.
    /// </summary>
    public virtual void Reset()
    {
        Array.Clear(_phaseTotal, 0, _phaseTotal.Length);
        Array.Clear(_prevPhase, 0, _prevPhase.Length);
    }
}

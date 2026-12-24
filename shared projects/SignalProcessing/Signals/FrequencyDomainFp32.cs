using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Represents a frequency-domain signal derived from a time-domain signal using a Fourier transform.
/// </summary>
public readonly struct FrequencyDomainFp32 : IFrequencyDomainFp32
{
    private readonly float _resolution;
    private readonly int _offset, _transformLength, _actualLength;
    private readonly ComplexFp32[] _fftResult;
    private readonly ITimeDomainSignalFp32 _signal;
    private readonly WindowType? _windowType;

    internal FrequencyDomainFp32(
        int offset,
        int transformLength,
        int actualLength,
        ComplexFp32[] frequencySignal,
        ITimeDomainSignalFp32 timeDomainSignal,
        WindowType? window = null)
    {
        _offset = offset;
        _transformLength = transformLength;
        _actualLength = actualLength;
        _fftResult = frequencySignal;
        _signal = timeDomainSignal;
        _windowType = window;
        _resolution = (float)timeDomainSignal.SamplingRate / transformLength;
    }

    /// <summary>
    /// Gets the start index, in the time signal, of the segment that was transformed.
    /// </summary>
    public int Offset => _offset;

    /// <summary>
    /// Gets the number of unpadded time samples represented by this spectrum.
    /// </summary>
    public int ActualLength => _actualLength;

    /// <summary>
    /// Gets the FFT length.
    /// </summary>
    public int TransformLength => _transformLength;

    /// <summary>
    /// Gets the frequency spacing in hertz, equal to the sampling rate divided by the FFT length.
    /// </summary>
    public float Resolution => _resolution;

    /// <summary>
    /// Gets the window applied before the transform, or null when none was applied.
    /// </summary>
    public WindowType? WindowApplied => _windowType;

    /// <summary>
    /// Gets the complex FFT bins.
    /// </summary>
    public ComplexFp32[] Result => _fftResult;

    /// <summary>
    /// Gets the time-domain signal this spectrum was built from.
    /// </summary>
    public ITimeDomainSignalFp32 SignalFp32 => _signal;

    /// <summary>
    /// Gets one-sided magnitudes for bins 0 through N/2. DC is not forced to zero.
    /// </summary>
    public float[] Magnitudes => IFrequencyDomainCharacteristicsFp32.GetMagnitudes(_fftResult, (_transformLength >> 1) + 1);

    /// <summary>
    /// Gets the magnitude-weighted mean frequency in hertz, or 0 when the magnitude sum is at most 1e-30.
    /// </summary>
    public float Centroid => IFrequencyDomainCharacteristicsFp32.GetCentroid(Magnitudes, _signal.SamplingRate, _transformLength);

    /// <summary>
    /// Gets the frequency of the peak magnitude, skipping DC when more than one bin exists, folded into 0 through Nyquist.
    /// </summary>
    public float Frequency => IFrequencyDomainCharacteristicsFp32.GetFrequency(Magnitudes, _signal.SamplingRate, _resolution);

    /// <summary>
    /// Gets one-sided phases for bins 0 through N/2.
    /// </summary>
    public float[] Phases => IFrequencyDomainCharacteristicsFp32.GetPhases(_fftResult, (_transformLength >> 1) + 1);

    /// <summary>
    /// Gets successive phase differences multiplied by the sampling rate. The array is empty when fewer than two phases exist.
    /// </summary>
    public float[] AngularVelocities => IFrequencyDomainCharacteristicsFp32.GetAngularVelocities(Phases, _signal.SamplingRate);

    /// <summary>
    /// Gets the one-sided power spectral density, magnitude squared over sampling rate times N, with interior bins doubled.
    /// </summary>
    public float[] PowerSpectralDensity =>
        IFrequencyDomainCharacteristicsFp32.GetPowerSpectralDensity(Magnitudes, _signal.SamplingRate, _transformLength);

    /// <summary>
    /// Maps a full-length FFT bin index to frequency (Hz).
    /// Indices <c>0…N/2</c> are non-negative; <c>N/2+1…N</c> map to the negative side
    /// (<c>N = <paramref name="fftLen"/></c>). Onesided spectra only use <c>0…N/2</c>.
    /// </summary>
    public static float IndexToFrequency(int index, float samplingRate, int fftLen)
    {
        if (index < 0 || index > fftLen)
        {
            return 0.0f;
        }

        if (index <= fftLen / 2)
        {
            return index * samplingRate / fftLen;
        }

        return -(fftLen - index) / (float)fftLen * samplingRate;
    }

    /// <summary>
    /// Maps a bin index on this spectrum to frequency (Hz).
    /// Uses <see cref="TransformLength"/> (FFT size), not <see cref="ActualLength"/> (unpadded samples).
    /// </summary>
    public float IndexToFrequency(int index)
    {
        if (index < 0 || index > TransformLength)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return IndexToFrequency(index, (float)_signal.SamplingRate, TransformLength);
    }

    /// <summary>
    /// Returns frequency divided by the bin spacing, truncated toward zero.
    /// </summary>
    /// <param name="frequency">Frequency in hertz.</param>
    /// <returns>The bin index.</returns>
    public int FrequencyToIndex(float frequency) => (int)(frequency / _resolution);

    /// <summary>
    /// Inverse-FFTs the bins in place and writes each recovered bin's magnitude into the time signal, from Offset for ActualLength samples.
    /// </summary>
    public void Inverse()
    {
        Vorcyc.Mathematics.SignalProcessing.Fourier.FastFourierTransform.Inverse(_fftResult);

        for (int signalIndex = _offset, freqIndex = 0;
             signalIndex < (_offset + _actualLength);
             signalIndex++, freqIndex++)
        {
            if (_signal is ISingleThreadTimeDomainSignalFp32 singleThreadSignal)
            {
                singleThreadSignal.Samples[signalIndex] = _fftResult[freqIndex].Magnitude;
            }
            else if (_signal is IModifiableTimeDomainSignalFp32 modifiableSignal)
            {
                using var lockedSamples = modifiableSignal.Samples;
                lockedSamples.Span[signalIndex] = _fftResult[freqIndex].Magnitude;
            }
        }
    }
}

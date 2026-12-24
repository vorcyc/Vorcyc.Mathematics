using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

// Spectral subtraction algorithm:
// 
// [1979] M. Berouti, R. Schwartz, J. Makhoul
// "Enhancement of Speech Corrupted by Acoustic Noise".
//

/// <summary>
/// Represents spectral subtraction filter.
/// </summary>
public class SpectralSubtractorFp32 : OverlapAddFilterFp32
{
    /// <summary>
    /// Gets or sets spectral floor (beta coefficient).
    /// </summary>
    public float Beta { get; set; } = 0.009f;

    /// <summary>
    /// Gets or sets min threshold for subtraction factor (alpha).
    /// </summary>
    public float AlphaMin { get; set; } = 2f;

    /// <summary>
    /// Gets or sets max threshold for subtraction factor (alpha).
    /// </summary>
    public float AlphaMax { get; set; } = 5f;

    /// <summary>
    /// Gets or sets min SNR value (in dB).
    /// </summary>
    public float SnrMin { get; set; } = -5f;

    /// <summary>
    /// Gets or sets max SNR value (in dB).
    /// </summary>
    public float SnrMax { get; set; } = 20f;

    /// <summary>
    /// Noise estimate.
    /// </summary>
    private readonly float[] _noiseEstimate;

    // Internal buffers for noise estimation

    private readonly float[] _noiseBuf;
    private readonly float[] _noiseSpectrum;
    private readonly float[] _noiseAcc;

    /// <summary>
    /// Constructs <see cref="SpectralSubtractorFp32"/>.
    /// </summary>
    /// <param name="noise">Array of noise samples</param>
    /// <param name="fftSize">FFT size</param>
    /// <param name="hopSize">Hop length (number of samples)</param>
    public SpectralSubtractorFp32(float[] noise, int fftSize = 1024, int hopSize = 128) : base(hopSize, fftSize)
    {
        _noiseEstimate = new float[_fftSize / 2 + 1];
        _noiseBuf = new float[_fftSize];
        _noiseSpectrum = new float[_fftSize / 2 + 1];
        _noiseAcc = new float[_fftSize / 2 + 2];

        EstimateNoise(noise);
    }

    /// <summary>
    /// Constructs <see cref="SpectralSubtractorFp32"/> from noise <see cref="SignalFp32"/>.
    /// </summary>
    public SpectralSubtractorFp32(SignalFp32 noise, int fftSize = 1024, int hopSize = 128) : base(hopSize, fftSize)
    {
        _noiseEstimate = new float[_fftSize / 2 + 1];
        _noiseBuf = new float[_fftSize];
        _noiseSpectrum = new float[_fftSize / 2 + 1];
        _noiseAcc = new float[_fftSize / 2 + 2];

        EstimateNoise(noise.Samples);
    }

    /// <summary>
    /// Processes one spectrum at each STFT step.
    /// </summary>
    /// <param name="re">Real parts of input spectrum</param>
    /// <param name="im">Imaginary parts of input spectrum</param>
    /// <param name="filteredRe">Real parts of output spectrum</param>
    /// <param name="filteredIm">Imaginary parts of output spectrum</param>
    protected override void ProcessSpectrum(float[] re,
                                            float[] im,
                                            float[] filteredRe,
                                            float[] filteredIm)
    {
        float k = (AlphaMin - AlphaMax) / (SnrMax - SnrMin);
        float b = AlphaMax - k * SnrMin;

        ComputingContextExecution.ForEach(ExecutionContext, 1, _fftSize / 2 + 1, j =>
        {
            var power = re[j] * re[j] + im[j] * im[j];
            var phase = Math.Atan2(im[j], re[j]);

            var noisePower = _noiseEstimate[j];

            var snr = 10 * Math.Log10(power / noisePower);
            var alpha = Math.Max(Math.Min(k * snr + b, AlphaMax), AlphaMin);

            var diff = power - alpha * noisePower;

            var mag = Math.Sqrt(Math.Max(diff, Beta * noisePower));

            filteredRe[j] = (float)(mag * Math.Cos(phase));
            filteredIm[j] = (float)(mag * Math.Sin(phase));
        }, 12);
    }

    /// <summary>
    /// Estimates power spectrum of <paramref name="noise"/>.
    /// </summary>
    /// <param name="noise">Array of noise samples</param>
    /// <param name="startPos">Index of the first sample in array for processing</param>
    /// <param name="endPos">Index of the last sample in array for processing</param>
    public void EstimateNoise(float[] noise, int startPos = 0, int endPos = -1)
        => EstimateNoise(noise.AsSpan(), startPos, endPos);

    /// <summary>
    /// Estimates power spectrum of <paramref name="noise"/> samples.
    /// </summary>
    public void EstimateNoise(ReadOnlySpan<float> noise, int startPos = 0, int endPos = -1)
        => EstimateNoise(noise, startPos, endPos, null);

    /// <summary>
    /// Averages power spectra of frames that fit in [startPos, endPos). A negative endPos counts back from the end as length + endPos + 1. Each stored bin is a three-bin smooth divided by the frame count. The range should contain at least one full FFT frame.
    /// </summary>
    /// <param name="noise">Noise samples.</param>
    /// <param name="startPos">First sample of the noise estimate.</param>
    /// <param name="endPos">Exclusive end, or a negative index counted from the end.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void EstimateNoise(ReadOnlySpan<float> noise, int startPos, int endPos, ComputingContext? context = null)
    {
        if (endPos < 0)
        {
            endPos = noise.Length + endPos + 1;
        }

        var numFrames = 0;

        for (var pos = startPos; pos + _fftSize < endPos; pos += _hopSize, numFrames++)
        {
            noise.Slice(pos, _fftSize).CopyTo(_noiseBuf);

            _fft.PowerSpectrum(_noiseBuf, _noiseSpectrum, false, context);

            for (var j = 1; j <= _fftSize / 2; j++)
            {
                _noiseAcc[j] += _noiseSpectrum[j];
            }
        }

        // (including smoothing)

        for (var j = 1; j <= _fftSize / 2; j++)
        {
            _noiseEstimate[j] = (_noiseAcc[j - 1] + _noiseAcc[j] + _noiseAcc[j + 1]) / (3 * numFrames);
        }
    }

    /// <summary>
    /// Estimates power spectrum of <paramref name="noise"/> signal.
    /// </summary>
    public void EstimateNoise(SignalFp32 noise, int startPos = 0, int endPos = -1)
    {
        EstimateNoise(noise.Samples, startPos, endPos);
    }
}

using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

// D.Fitzgerald. Harmonic/percussive separation using median filtering.
// 13th International Conference on Digital Audio Effects (DAFX10), Graz, Austria, 2010.

/// <summary>
/// Represents harmonic/percussive separator based on median filtering.
/// </summary>
public class HarmonicPercussiveSeparatorFp32
{
    /// <summary>
    /// Internal STFT transformer.
    /// </summary>
    private readonly StftFp32 _stft;

    /// <summary>
    /// Masking function.
    /// </summary>
    private readonly Func<float, float, float> _mask;

    /// <summary>
    /// Median filter along time axis.
    /// </summary>
    private readonly MedianFilterFp32 _medianHarmonic;

    /// <summary>
    /// Median filter along frequency axis.
    /// </summary>
    private readonly MedianFilterFp32 _medianPercussive;

    /// <summary>
    /// Constructs <see cref="HarmonicPercussiveSeparatorFp32"/>.
    /// </summary>
    /// <param name="fftSize">FFT size</param>
    /// <param name="hopSize">Hop length (number of samples)</param>
    /// <param name="harmonicWinSize">Size of median filter along time axis</param>
    /// <param name="percussiveWinSize">Size of median filter along frequency axis</param>
    /// <param name="masking">Masking mode</param>
    public HarmonicPercussiveSeparatorFp32(int fftSize = 2048,
                                       int hopSize = 512,
                                       int harmonicWinSize = 17,
                                       int percussiveWinSize = 17,
                                       HpsMasking masking = HpsMasking.WienerOrder2)
    {
        _stft = new StftFp32(fftSize, hopSize);

        _medianHarmonic = new MedianFilterFp32(harmonicWinSize);
        _medianPercussive = new MedianFilterFp32(percussiveWinSize);

        switch (masking)
        {
            case HpsMasking.Binary:
                _mask = BinaryMask;
                break;
            case HpsMasking.WienerOrder1:
                _mask = WienerMask1;
                break;
            default:
                _mask = WienerMask2;
                break;
        }
    }

    /// <summary>
    /// Evaluates harmonic and percussive mag-phase spectrograms from given <paramref name="signal"/>. 
    /// Both spectrogram objects share the same phase array.
    /// </summary>
    public (MagnitudePhaseList, MagnitudePhaseList) EvaluateSpectrograms(SignalFp32 signal)
        => EvaluateSpectrograms(signal, null);

    /// <summary>
    /// Median-filters the magnitude spectrogram along frequency for the percussive part and along time for the harmonic part. Both results share the original phase. An empty input returns empty magnitude lists.
    /// </summary>
    /// <param name="signal">Signal to separate.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The harmonic spectrogram and the percussive spectrogram.</returns>
    public (MagnitudePhaseList, MagnitudePhaseList) EvaluateSpectrograms(SignalFp32 signal, ComputingContext? context = null)
    {
        var harmonicSpectrogram = _stft.MagnitudePhaseSpectrogram(signal, context);
        var harmonicMagnitudes = harmonicSpectrogram.Magnitudes;
        if (harmonicMagnitudes.Count == 0)
        {
            return (harmonicSpectrogram, new MagnitudePhaseList
            {
                Magnitudes = new List<float[]>(),
                Phases = harmonicSpectrogram.Phases
            });
        }

        // median filtering along frequency axis:

        var percussiveMagnitudes = new float[harmonicMagnitudes.Count][];
        bool freqParallel = ComputingContextExecution.UseParallelIndexed(context, harmonicMagnitudes.Count, harmonicMagnitudes[0].Length);
        var freqContext = SampleKernels.Nested(context, freqParallel);
        int medianSize = _medianPercussive.Size;
        ComputingContextExecution.ForEach(context, 0, harmonicMagnitudes.Count, i =>
        {
            var row = new float[harmonicMagnitudes[i].Length];
            new MedianFilterFp32(medianSize).Filter(harmonicMagnitudes[i], row, freqContext);
            percussiveMagnitudes[i] = row;
        }, harmonicMagnitudes[0].Length);

        // median filtering along time axis:

        int timeBins = _stft.Size / 2 + 1;
        int harmonicSize = _medianHarmonic.Size;
        ComputingContextExecution.ForEach(context, 0, timeBins, j =>
        {
            var median = new MedianFilterFp32(harmonicSize);
            int i = 0, k = 0;

            for (; k < harmonicSize / 2; k++)
                median.Process(harmonicMagnitudes[k][j]);

            for (; i < harmonicMagnitudes.Count - harmonicSize / 2; i++, k++)
            {
                var h = median.Process(harmonicMagnitudes[k][j]);
                harmonicMagnitudes[i][j] *= _mask(h, percussiveMagnitudes[k][j]);
                percussiveMagnitudes[i][j] *= _mask(percussiveMagnitudes[k][j], h);
            }

            for (k = 0; k < harmonicSize / 2; i++, k++)
            {
                var h = median.Process(0);
                harmonicMagnitudes[i][j] *= _mask(h, percussiveMagnitudes[i][j]);
                percussiveMagnitudes[i][j] *= _mask(percussiveMagnitudes[i][j], h);
            }
        }, harmonicMagnitudes.Count);

        var percussiveSpectrogram = new MagnitudePhaseList
        {
            Magnitudes = percussiveMagnitudes.ToList(),
            Phases = harmonicSpectrogram.Phases
        };

        return (harmonicSpectrogram, percussiveSpectrogram);
    }

    /// <summary>
    /// Extracts harmonic and percussive signals from given <paramref name="signal"/>.
    /// </summary>
    public (SignalFp32, SignalFp32) EvaluateSignals(SignalFp32 signal)
        => EvaluateSignals(signal, null);

    /// <summary>
    /// Separates the spectrogram and reconstructs both parts as signals at the original sampling rate.
    /// </summary>
    /// <param name="signal">Signal to separate.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The harmonic signal and the percussive signal.</returns>
    public (SignalFp32, SignalFp32) EvaluateSignals(SignalFp32 signal, ComputingContext? context = null)
    {
        var (harmonicSpectrogram, percussiveSpectrogram) = EvaluateSpectrograms(signal, context);

        var harmonic = SignalFp32.FromCopy(_stft.ReconstructMagnitudePhase(harmonicSpectrogram, true, context), signal.SamplingRate);
        var percussive = SignalFp32.FromCopy(_stft.ReconstructMagnitudePhase(percussiveSpectrogram, true, context), signal.SamplingRate);

        return (harmonic, percussive);
    }

    private float BinaryMask(float h, float p) => h > p ? 1 : 0;

    private float WienerMask1(float h, float p) => h + p > 1e-10 ? h / (h + p) : 0;

    private float WienerMask2(float h, float p) => h + p > 1e-10 ? h * h / (h * h + p * p) : 0;
}

/// <summary>
/// Masking modes for HPS algorithm.
/// </summary>
public enum HpsMasking
{
    /// <summary>
    /// The mask is 1 when the harmonic magnitude is greater than the percussive magnitude, otherwise 0.
    /// </summary>
    Binary,
    /// <summary>
    /// The mask is h / (h + p), or 0 when h + p is below 1e-10.
    /// </summary>
    WienerOrder1,
    /// <summary>
    /// The mask is h squared over h squared plus p squared, or 0 when h + p is below 1e-10.
    /// </summary>
    WienerOrder2
}

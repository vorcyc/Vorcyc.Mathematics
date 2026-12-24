using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// Reconstructs signal from a power (or magnitude) spectrogram using Griffin-Lim iterative algorithm.
/// </summary>
public class GriffinLimReconstructorFp32
{
    /// <summary>
    /// STFT transformer.
    /// </summary>
    private readonly StftFp32 _stft;

    /// <summary>
    /// Magnitude part of the spectrogram.
    /// </summary>
    private readonly List<float[]> _magnitudes;

    /// <summary>
    /// Get or sets magnitude gain factor.
    /// </summary>
    public float Gain { get; set; } = 16;

    /// <summary>
    /// Constructs <see cref="GriffinLimReconstructorFp32"/> for iterative signal reconstruction from <paramref name="spectrogram"/>.
    /// </summary>
    /// <param name="spectrogram">Spectrogram (list of spectra)</param>
    /// <param name="windowSize">Window size fro STFT</param>
    /// <param name="hopSize">Hop size for STFT</param>
    /// <param name="window">Window for STFT</param>
    /// <param name="power">Power (2 - Power spectra, otherwise - Magnitude spectra)</param>
    public GriffinLimReconstructorFp32(List<float[]> spectrogram, int windowSize = 1024, int hopSize = 256, WindowType window = WindowType.Hann, int power = 2)
        : this(spectrogram, new StftFp32(windowSize, hopSize, window), power)
    {
    }

    /// <summary>
    /// Constructs <see cref="GriffinLimReconstructorFp32"/> for iterative signal reconstruction from <paramref name="spectrogram"/>.
    /// </summary>
    /// <param name="spectrogram">Spectrogram (list of spectra)</param>
    /// <param name="stft">STFT transformer</param>
    /// <param name="power">Power (2 - Power spectra, otherwise - Magnitude spectra)</param>
    public GriffinLimReconstructorFp32(List<float[]> spectrogram, StftFp32 stft, int power = 2)
    {
        _stft = stft;

        _magnitudes = spectrogram;

        if (power == 2)
        {
            for (var i = 0; i < _magnitudes.Count; i++)
            {
                for (var j = 0; j < _magnitudes[i].Length; j++)
                {
                    _magnitudes[i][j] = (float)Math.Sqrt(_magnitudes[i][j]);
                }
            }
        }

        for (var i = 0; i < _magnitudes.Count; i++)
        {
            for (var j = 0; j < _magnitudes[i].Length; j++)
            {
                _magnitudes[i][j] *= Gain;
            }
        }
    }

    /// <summary>
    /// Does one iteration of reconstruction and returns reconstructed signal at current step.
    /// </summary>
    /// <param name="signal">SignalFp32 reconstructed at previous iteration</param>
    public float[] Iterate(float[] signal = null) => Iterate(signal, null);

    /// <summary>
    /// Reconstructs the stored magnitudes. A null signal uses random phases in [0, 2 pi). Otherwise the phases come from a short-time transform of signal.
    /// </summary>
    /// <param name="signal">Signal whose phases are reused. Null draws random phases.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The reconstructed time samples.</returns>
    public float[] Iterate(float[] signal, ComputingContext? context = null)
    {
        var magPhase = new MagnitudePhaseList() { Magnitudes = _magnitudes };

        if (signal is null)
        {
            var spectrumSize = _magnitudes[0].Length;

            var r = new System.Random();
            var randomPhases = new List<float[]>();

            for (var i = 0; i < _magnitudes.Count; i++)
            {
                var phases = new float[spectrumSize];
                for (var j = 0; j < spectrumSize; j++)
                {
                    phases[j] = (float)(2 * Math.PI * r.NextDouble());
                }

                randomPhases.Add(phases);
            }

            magPhase.Phases = randomPhases;
        }
        else
        {
            magPhase.Phases = _stft.MagnitudePhaseSpectrogram(signal, context).Phases;
        }

        return _stft.ReconstructMagnitudePhase(magPhase, true, context);
    }

    /// <summary>
    /// Reconstructs signal from spectrogram iteratively.
    /// </summary>
    /// <param name="iterations">Number of iterations in Griffin-Lim algorithm</param>
    public float[] Reconstruct(int iterations = 20) => Reconstruct(iterations, null);

    /// <summary>
    /// Builds one reconstruction with random phases, then repeats the iteration iterations - 1 more times. The stored magnitudes are kept at every step.
    /// </summary>
    /// <param name="iterations">Total number of reconstructions, counting the random-phase start.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The reconstructed time samples.</returns>
    public float[] Reconstruct(int iterations, ComputingContext? context = null)
    {
        var reconstructed = Iterate(null, context);

        for (var i = 0; i < iterations - 1; i++)
        {
            reconstructed = Iterate(reconstructed, context);
        }

        return reconstructed;
    }
}

using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Effects;

/// <summary>
/// <para>Represents audio effect of speech whisperization.</para>
/// <para>
/// Hint. Choose relatively small FFT and hop sizes (e.g., 256 and 40).
/// </para>
/// </summary>
public class WhisperEffectFp32 : OverlapAddFilterFp32
{
    ///// <summary>
    ///// Phase randomizer.
    ///// </summary>
    //private readonly Random _rand = new Random();

    /// <summary>
    /// Constructs <see cref="WhisperEffectFp32"/>.
    /// </summary>
    /// <param name="hopSize">Hop size (hop length, number of samples)</param>
    /// <param name="fftSize">FFT size</param>
    public WhisperEffectFp32(int hopSize, int fftSize = 0) : base(hopSize, fftSize)
    {
        _gain = 1f / _fftSize;  // slightly correct the ISTFT gain
    }

    /// <summary>
    /// Processes one spectrum at each Overlap-Add STFT step.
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
        for (var j = 1; j <= _fftSize / 2; j++)
        {
            var mag = MathF.Sqrt(re[j] * re[j] + im[j] * im[j]);
            var phase = 2 * ConstantsFp32.Pi * System.Random.Shared.NextSingle();

            filteredRe[j] = mag * MathF.Cos(phase);
            filteredIm[j] = mag * MathF.Sin(phase);
        }
    }
}

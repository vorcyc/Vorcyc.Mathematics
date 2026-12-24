using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Effects;

/// <summary>
/// <para>Represents audio effect of speech robotization.</para>
/// <para>Usual settings: 
/// <list type="bullet">
///     <item>fftSize = 512, hopSize = 70 .. 270</item>
///     <item>fftSize = 1024, hopSize = 140 .. 540</item>
///     <item>fftSize = 2048, hopSize = 280 .. 1080</item>
///     <item>etc.</item>
/// </list>
/// </para>
/// </summary>
public class RobotEffectFp32 : OverlapAddFilterFp32
{
    /// <summary>
    /// Constructs <see cref="RobotEffectFp32"/>.
    /// </summary>
    /// <param name="hopSize">Hop size (hop length, number of samples)</param>
    /// <param name="fftSize">FFT size</param>
    public RobotEffectFp32(int hopSize, int fftSize = 0) : base(hopSize, fftSize)
    {
        _gain *= ConstantsFp32.Pi;
    }

    /// <summary>
    /// Processes one spectrum at each Overlap-Add STFT step (simply set phases to 0).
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
        for (var j = 0; j <= _fftSize / 2; j++)
        {
            filteredRe[j] = MathF.Sqrt(re[j] * re[j] + im[j] * im[j]);
            filteredIm[j] = 0;
        }
    }
}

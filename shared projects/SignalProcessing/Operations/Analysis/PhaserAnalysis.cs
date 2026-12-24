using System.Numerics;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Steady-state phasor of the strongest non-DC bin.</summary>
/// <typeparam name="T">Floating-point type of the phasor components.</typeparam>
/// <param name="Real">Real part of the phasor.</param>
/// <param name="Imaginary">Imaginary part of the phasor.</param>
/// <param name="Magnitude">Magnitude of the phasor.</param>
/// <param name="Phase">Phase of the phasor, in radians.</param>
/// <param name="FrequencyHz">Frequency of the selected bin, in hertz.</param>
public readonly record struct PhaserResult<T>(T Real, T Imaginary, T Magnitude, T Phase, T FrequencyHz)
    where T : unmanaged, IFloatingPointIeee754<T>;

/// <summary>Estimates the steady-state complex amplitude of a tone.</summary>
public static class PhaserAnalysis
{
    /// <summary>
    /// Estimates the steady-state complex amplitude of the strongest non-DC tone.
    /// </summary>
    /// <param name="samples">Input samples.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="fftSize">FFT length. Zero, or a value smaller than the sample count, uses the next power of two of the sample count.</param>
    /// <param name="context">Execution policy for the spectrum. Null uses the ambient context.</param>
    /// <returns>Phasor of the strongest non-DC bin. Too few samples or a nonpositive rate returns the default value.</returns>
    public static PhaserResult<float> Estimate(ReadOnlySpan<float> samples, float sampleRate, int fftSize = 0, ComputingContext? context = null)
        => Estimate<float>(samples, sampleRate, fftSize, context);

    /// <summary>
    /// Estimates the steady-state complex amplitude of the strongest non-DC tone.
    /// The samples are Hann-windowed, and the peak bin is scaled by 2 divided by the number of samples used.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples and the phasor.</typeparam>
    /// <param name="samples">Input samples. Fewer than four samples returns the default value.</param>
    /// <param name="sampleRate">Sample rate in hertz. A nonpositive value returns the default value.</param>
    /// <param name="fftSize">FFT length. Zero, or a value smaller than the sample count, uses the next power of two of the sample count. A length that is not a power of two is raised to the next power of two.</param>
    /// <param name="context">Execution policy for the spectrum. Null uses the ambient context.</param>
    /// <returns>Phasor of the strongest non-DC bin.</returns>
    public static PhaserResult<T> Estimate<T>(ReadOnlySpan<T> samples, T sampleRate, int fftSize = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (samples.Length < 4 || sampleRate <= T.Zero)
            return default;

        AnalysisSupport.RequireFft<T>();
        int use = samples.Length;
        int size = FftSize.RoundUp(fftSize, use, minimum: 1);
        var frame = new T[size];
        int copy = Math.Min(use, size);
        samples.Slice(0, copy).CopyTo(frame);
        AnalysisSupport.ApplyWindow(frame.AsSpan(0, copy), WindowType.Hann);

        int bins = size / 2 + 1;
        var re = new T[bins];
        var im = new T[bins];
        AnalysisSupport.RealDirect(frame, re, im, context);

        int peak = 1;
        T best = T.Zero;
        for (int k = 1; k < bins; k++)
        {
            T power = re[k] * re[k] + im[k] * im[k];
            if (power > best)
            {
                best = power;
                peak = k;
            }
        }

        T scale = AnalysisSupport.Num<T>(2) / AnalysisSupport.Num<T>(copy);
        T real = re[peak] * scale;
        T imag = im[peak] * scale;
        T magnitude = T.Sqrt(real * real + imag * imag);
        T phase = T.Atan2(imag, real);
        T frequency = sampleRate * AnalysisSupport.Num<T>(peak) / AnalysisSupport.Num<T>(size);
        return new PhaserResult<T>(real, imag, magnitude, phase, frequency);
    }
}

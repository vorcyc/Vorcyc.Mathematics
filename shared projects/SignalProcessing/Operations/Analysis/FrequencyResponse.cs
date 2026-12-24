using System.Numerics;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

public static partial class Operation
{
    /// <summary>
    /// Estimates the H2 frequency response Syy / Syx.
    /// Syy is the Welch power spectrum of the output, and Syx is the cross spectrum of the output and the input.
    /// A bin whose cross spectrum is zero is left at zero.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Output samples.</param>
    /// <param name="windowSize">Welch window length.</param>
    /// <param name="hopSize">Welch hop length.</param>
    /// <param name="window">Window applied to each frame.</param>
    /// <param name="fftSize">FFT length. Zero selects the default length used by the spectrum estimates.</param>
    /// <param name="samplingRate">Sample rate in hertz. Zero leaves the spectrum estimates unscaled by rate.</param>
    /// <param name="context">Execution policy for the spectrum estimates. Null uses the ambient context.</param>
    /// <returns>Complex H2 response, one value per frequency bin.</returns>
    public static Complex<T>[] TfEstimateH2<T>(
        ReadOnlySpan<T> input,
        ReadOnlySpan<T> output,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T[] syy = Welch(output, windowSize, hopSize, window, fftSize, samplingRate, context);
        Complex<T>[] syx = Cpsd(output, input, windowSize, hopSize, window, fftSize, samplingRate, context);
        var response = new Complex<T>[Math.Min(syy.Length, syx.Length)];
        for (int k = 0; k < response.Length; k++)
        {
            T power = syx[k].Real * syx[k].Real + syx[k].Imaginary * syx[k].Imaginary;
            if (power <= T.Zero)
                continue;
            response[k] = new Complex<T>(syy[k], T.Zero) / syx[k];
        }

        return response;
    }

    /// <summary>
    /// Estimates the H2 frequency response Syy / Syx.
    /// Syy is the Welch power spectrum of the output, and Syx is the cross spectrum of the output and the input.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Output samples.</param>
    /// <param name="windowSize">Welch window length.</param>
    /// <param name="hopSize">Welch hop length.</param>
    /// <param name="window">Window applied to each frame.</param>
    /// <param name="fftSize">FFT length. Zero selects the default length used by the spectrum estimates.</param>
    /// <param name="samplingRate">Sample rate in hertz. Zero leaves the spectrum estimates unscaled by rate.</param>
    /// <param name="context">Execution policy for the spectrum estimates. Null uses the ambient context.</param>
    /// <returns>Complex H2 response, one value per frequency bin.</returns>
    public static Complex<float>[] TfEstimateH2(
        ReadOnlySpan<float> input,
        ReadOnlySpan<float> output,
        int windowSize = 1024,
        int hopSize = 256,
        WindowType window = WindowType.Hann,
        int fftSize = 0,
        int samplingRate = 0,
        ComputingContext? context = null)
        => TfEstimateH2<float>(input, output, windowSize, hopSize, window, fftSize, samplingRate, context);
}

/// <summary>H2 frequency-response estimate.</summary>
public static class FrequencyResponse
{
    /// <summary>
    /// Estimates the H2 frequency response Syy / Syx with a Hann window.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Output samples.</param>
    /// <param name="windowSize">Welch window length.</param>
    /// <param name="hopSize">Welch hop length.</param>
    /// <param name="context">Execution policy for the spectrum estimates. Null uses the ambient context.</param>
    /// <returns>Complex H2 response, one value per frequency bin.</returns>
    public static Complex<float>[] H2(
        ReadOnlySpan<float> input,
        ReadOnlySpan<float> output,
        int windowSize = 1024,
        int hopSize = 256,
        ComputingContext? context = null)
        => Operation.TfEstimateH2(input, output, windowSize, hopSize, WindowType.Hann, 0, 0, context);

    /// <summary>
    /// Estimates the H2 frequency response Syy / Syx with a Hann window.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="input">Input samples.</param>
    /// <param name="output">Output samples.</param>
    /// <param name="windowSize">Welch window length.</param>
    /// <param name="hopSize">Welch hop length.</param>
    /// <param name="context">Execution policy for the spectrum estimates. Null uses the ambient context.</param>
    /// <returns>Complex H2 response, one value per frequency bin.</returns>
    public static Complex<T>[] H2<T>(
        ReadOnlySpan<T> input,
        ReadOnlySpan<T> output,
        int windowSize = 1024,
        int hopSize = 256,
        ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => Operation.TfEstimateH2(input, output, windowSize, hopSize, WindowType.Hann, 0, 0, context);
}

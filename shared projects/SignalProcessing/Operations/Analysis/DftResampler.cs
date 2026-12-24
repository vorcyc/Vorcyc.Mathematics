using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Resamples by truncating or zero-padding the DFT.</summary>
public static class DftResampler
{
    /// <summary>
    /// Resamples a sequence by truncating or zero-padding its discrete Fourier transform.
    /// </summary>
    /// <param name="input">Input samples.</param>
    /// <param name="outputLength">Desired output length. The value must be positive.</param>
    /// <param name="context">Execution policy for the transforms. Null uses the ambient context.</param>
    /// <returns>Resampled sequence of length <paramref name="outputLength"/>.</returns>
    public static float[] Resample(ReadOnlySpan<float> input, int outputLength, ComputingContext? context = null)
        => Resample<float>(input, outputLength, context);

    /// <summary>
    /// Resamples a sequence by truncating or zero-padding its discrete Fourier transform, then transforming back.
    /// The result is scaled by the output length divided by the input length.
    /// Float and double use the library FFT when both lengths are powers of two and at least 2. Other cases use a direct transform.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="input">Input samples. An empty input returns zeros of the requested length.</param>
    /// <param name="outputLength">Desired output length. The value must be positive.</param>
    /// <param name="context">Execution policy for the transforms. Null uses the ambient context.</param>
    /// <returns>Resampled sequence of length <paramref name="outputLength"/>. An equal length returns a copy of the input.</returns>
    public static T[] Resample<T>(ReadOnlySpan<T> input, int outputLength, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (outputLength <= 0)
            throw new ArgumentOutOfRangeException(nameof(outputLength));
        if (input.Length == 0)
            return new T[outputLength];
        if (input.Length == outputLength)
            return input.ToArray();

        AnalysisSupport.RequireFft<T>();
        int sizeIn = input.Length;
        int sizeOut = outputLength;
        int binsIn = sizeIn / 2 + 1;
        int binsOut = sizeOut / 2 + 1;
        var reIn = new T[binsIn];
        var imIn = new T[binsIn];

        bool fftIn = sizeIn.IsPowerOf2 && sizeIn >= 2 && (typeof(T) == typeof(float) || typeof(T) == typeof(double));
        if (fftIn)
        {
            var buffer = new T[sizeIn];
            input.CopyTo(buffer);
            AnalysisSupport.RealDirect(buffer, reIn, imIn, context);
        }
        else
        {
            AnalysisSupport.RealDft(input, reIn, imIn, context);
        }

        var reOut = new T[binsOut];
        var imOut = new T[binsOut];
        int copy = Math.Min(binsIn, binsOut);
        for (int k = 0; k < copy; k++)
        {
            reOut[k] = reIn[k];
            imOut[k] = imIn[k];
        }

        if (sizeOut > sizeIn && (sizeIn & 1) == 0 && binsIn > 0)
        {
            // The input Nyquist bin is split only when the output grid still contains that frequency.
        }

        var output = new T[sizeOut];
        bool fftOut = sizeOut.IsPowerOf2 && sizeOut >= 2 && fftIn && (typeof(T) == typeof(float) || typeof(T) == typeof(double));
        if (fftOut)
        {
            AnalysisSupport.RealInverseNorm(reOut, imOut, output, context);
            T scale = AnalysisSupport.Num<T>(sizeOut) / AnalysisSupport.Num<T>(sizeIn);
            for (int i = 0; i < sizeOut; i++)
                output[i] *= scale;
        }
        else
        {
            AnalysisSupport.InverseRealDft(reOut, imOut, output, context);
            // InverseRealDft divides by sizeOut. Direct DFT is unnormalized, so restore the input length.
            T scale = AnalysisSupport.Num<T>(sizeOut) / AnalysisSupport.Num<T>(sizeIn);
            if (fftIn)
            {
                // RealFftFp32 forward is unnormalized, matching RealDft.
            }

            for (int i = 0; i < sizeOut; i++)
                output[i] *= scale;
        }

        return output;
    }
}

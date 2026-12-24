using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;

/// <summary>
/// <para>
/// Represents fast (FFT) convolver for complex-valued inputs/outputs.
/// </para>
/// <para>
/// <see cref="ComplexConvolverFp32"/> does not participate in heavy calculations, 
/// so it does not contain internal buffers. Memory is allocated for each operation ad-hoc.
/// </para>
/// </summary>
public class ComplexConvolverFp32
{
    /// <summary>
    /// Does fast convolution of <paramref name="signal"/> with <paramref name="kernel"/> via FFT. 
    /// </summary>
    public ComplexDiscreteSignalFp32 Convolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize = 0)
        => Convolve(signal, kernel, fftSize, null);

    /// <summary>Fast convolution via FFT. A null <paramref name="context"/> resolves to the ambient scope, then the default.</summary>
    public ComplexDiscreteSignalFp32 Convolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize, ComputingContext? context = null)
    {
        var length = signal.Length + kernel.Length - 1;

        if (fftSize == 0)
        {
            fftSize = length.NextPowerOf2;
        }

        var fft = new FftFp32(fftSize);

        signal = signal.ZeroPadded(fftSize);
        kernel = kernel.ZeroPadded(fftSize);

        // 1) do FFT of both signals

        fft.Direct(signal.Real, signal.Imag, context);
        fft.Direct(kernel.Real, kernel.Imag, context);

        // 2) do complex multiplication of spectra

        var spectrum = new ComplexDiscreteSignalFp32(signal.SamplingRate, new float[fftSize], new float[fftSize]);
        SpectralProduct.ComplexMultiplyFloat(signal.Real, signal.Imag, kernel.Real, kernel.Imag, spectrum.Real, spectrum.Imag, context);

        // 3) do inverse FFT of resulting spectrum

        fft.Inverse(spectrum.Real, spectrum.Imag, context);

        // 3a) normalize

        SpectralProduct.DivideFloat(spectrum.Real, spectrum.Imag, fftSize, context);

        // 4) return resulting meaningful part of the signal (truncate size to N + M - 1)

        return new ComplexDiscreteSignalFp32(signal.SamplingRate, spectrum.Real, spectrum.Imag).First(length);
    }

    /// <summary>
    /// Does fast cross-correlation between <paramref name="signal"/> and <paramref name="kernel"/> via FFT. 
    /// </summary>
    public ComplexDiscreteSignalFp32 CrossCorrelate(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize = 0)
        => CrossCorrelate(signal, kernel, fftSize, null);

    /// <summary>
    /// Reverses a copy of the kernel and convolves it with the signal. The caller's kernel is not modified.
    /// </summary>
    /// <param name="signal">Signal to correlate.</param>
    /// <param name="kernel">Kernel that is reversed in a copy.</param>
    /// <param name="fftSize">FFT length passed to the convolution.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The cross-correlation at the signal sampling rate.</returns>
    public ComplexDiscreteSignalFp32 CrossCorrelate(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize, ComputingContext? context = null)
    {
        var reversedReal = new float[kernel.Length];
        var reversedImag = new float[kernel.Length];
        for (var i = 0; i < kernel.Length; i++)
        {
            reversedReal[i] = kernel.Real[kernel.Length - 1 - i];
            reversedImag[i] = kernel.Imag[kernel.Length - 1 - i];
        }

        return Convolve(signal, new ComplexDiscreteSignalFp32(kernel.SamplingRate, reversedReal, reversedImag), fftSize, context);
    }

    /// <summary>
    /// Does fast deconvolution of <paramref name="signal"/> from <paramref name="kernel"/> via polynomial division and FFT.
    /// </summary>
    public ComplexDiscreteSignalFp32 Deconvolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize = 0)
        => Deconvolve(signal, kernel, fftSize, null);

    /// <summary>
    /// Divides the signal polynomial by the kernel. When every remainder component is below 1e-10 in both real and imaginary parts, the quotient is returned. Otherwise the spectra are divided by FFT, with fftSize 0 meaning the next power of two of the signal length.
    /// </summary>
    /// <param name="signal">Signal to deconvolve.</param>
    /// <param name="kernel">Kernel polynomial.</param>
    /// <param name="fftSize">FFT length used when the remainder is not negligible. Zero selects the next power of two of the signal length.</param>
    /// <param name="context">Context used by the FFT path.</param>
    /// <returns>The deconvolved complex signal.</returns>
    public ComplexDiscreteSignalFp32 Deconvolve(ComplexDiscreteSignalFp32 signal, ComplexDiscreteSignalFp32 kernel, int fftSize, ComputingContext? context = null)
    {
        // first, try to divide polynomials

        var div = VMath.DividePolynomial(ToComplex32Array(signal.Real, signal.Imag),
                                         ToComplex32Array(kernel.Real, kernel.Imag));

        var quotient = div[0];
        var remainder = div[1];
        if (remainder.All(d => MathF.Abs(d.Real) < 1e-10f) &&
            remainder.All(d => MathF.Abs(d.Imaginary) < 1e-10f))
        {
            return new ComplexDiscreteSignalFp32(signal.SamplingRate,
                                             quotient.Select(q => q.Real),
                                             quotient.Select(q => q.Imaginary));
        }

        // ... deconvolve via FFT

        var length = signal.Length - kernel.Length + 1;

        if (fftSize == 0)
        {
            fftSize = signal.Length.NextPowerOf2;
        }

        var fft = new FftFp32(fftSize);

        signal = signal.ZeroPadded(fftSize);
        kernel = kernel.ZeroPadded(fftSize);

        // 1) do FFT of both signals

        fft.Direct(signal.Real, signal.Imag, context);
        fft.Direct(kernel.Real, kernel.Imag, context);

        SpectralProduct.AddEpsilon(signal.Real, signal.Imag, 1e-10f, context);
        SpectralProduct.AddEpsilon(kernel.Real, kernel.Imag, 1e-10f, context);

        // 2) do complex division of spectra

        var spectrum = new ComplexDiscreteSignalFp32(signal.SamplingRate, new float[fftSize], new float[fftSize]);
        SpectralProduct.ComplexDivideFloat(signal.Real, signal.Imag, kernel.Real, kernel.Imag, spectrum.Real, spectrum.Imag, context);

        // 3) do inverse FFT of resulting spectrum

        fft.Inverse(spectrum.Real, spectrum.Imag, context);

        // 4) return resulting meaningful part of the signal (truncate to N - M + 1)

        return new ComplexDiscreteSignalFp32(signal.SamplingRate,
                                         spectrum.Real.FastCopyFragment(length),
                                         spectrum.Imag.FastCopyFragment(length));
    }

    private static ComplexFp32[] ToComplex32Array(float[] real, float[] imag)
    {
        var result = new ComplexFp32[real.Length];
        for (var i = 0; i < real.Length; i++)
        {
            result[i] = new ComplexFp32(real[i], imag[i]);
        }

        return result;
    }
}

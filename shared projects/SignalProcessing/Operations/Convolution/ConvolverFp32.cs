using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Transforms;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;

/// <summary>
/// Represents fast (FFT) convolver.
/// </summary>
public class ConvolverFp32
{
    private int _fftSize;
    private RealFftFp32 _fft;
    private float[] _real1;
    private float[] _imag1;
    private float[] _real2;
    private float[] _imag2;

    /// <summary>
    /// Prepares an FFT of fftSize when fftSize is greater than 0. Zero leaves the FFT to be sized later from the signal and kernel lengths.
    /// </summary>
    /// <param name="fftSize">FFT length, or 0 to allocate it on the first convolution.</param>
    public ConvolverFp32(int fftSize = 0)
    {
        if (fftSize > 0)
        {
            PrepareMemory(fftSize);
        }
    }

    private void PrepareMemory(int fftSize)
    {
        _fftSize = fftSize;
        _fft = new RealFftFp32(_fftSize);

        _real1 = new float[_fftSize];
        _imag1 = new float[_fftSize];
        _real2 = new float[_fftSize];
        _imag2 = new float[_fftSize];
    }

    /// <summary>
    /// Does fast convolution via FFT. Returns length signal.Length + kernel.Length - 1.
    /// </summary>
    public SignalFp32 Convolve(SignalFp32 signal, SignalFp32 kernel)
        => Convolve(signal, kernel, null);

    /// <summary>Fast convolution via FFT. <paramref name="context"/> null resolves to the ambient scope, then <see cref="ComputingContext.Auto"/>.</summary>
    public SignalFp32 Convolve(SignalFp32 signal, SignalFp32 kernel, ComputingContext? context = null)
    {
        var length = signal.Length + kernel.Length - 1;

        if (_fft is null)
        {
            PrepareMemory(length.NextPowerOf2);
        }

        var output = new float[_fftSize];
        Convolve(signal.Samples, kernel.Samples, output, context);

        return SignalFp32.FromCopy(output.AsSpan(0, length), signal.SamplingRate);
    }

    /// <summary>
    /// Convolves input with kernel into output by calling the context overload with a null context.
    /// </summary>
    /// <param name="input">First sequence.</param>
    /// <param name="kernel">Second sequence.</param>
    /// <param name="output">Destination for the inverse FFT. It must be long enough for the transform.</param>
    public void Convolve(float[] input, float[] kernel, float[] output)
        => Convolve(input.AsSpan(), kernel.AsSpan(), output, null);

    /// <summary>
    /// Zero-pads both sequences, multiplies their FFTs with scale 1 / fftSize, and writes the inverse FFT into output.
    /// </summary>
    /// <param name="input">First sequence.</param>
    /// <param name="kernel">Second sequence.</param>
    /// <param name="output">Destination for the inverse FFT.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void Convolve(float[] input, float[] kernel, float[] output, ComputingContext? context = null)
        => Convolve(input.AsSpan(), kernel.AsSpan(), output, context);

    /// <summary>
    /// Does fast convolution via FFT from sample spans.
    /// </summary>
    public void Convolve(ReadOnlySpan<float> input, ReadOnlySpan<float> kernel, float[] output)
        => Convolve(input, kernel, output, null);

    /// <summary>Fast convolution from sample spans. The spectral product follows <paramref name="context"/>.</summary>
    public void Convolve(ReadOnlySpan<float> input, ReadOnlySpan<float> kernel, float[] output, ComputingContext? context = null)
    {
        Array.Clear(_real1, 0, _fftSize);
        Array.Clear(_imag1, 0, _fftSize);
        Array.Clear(_real2, 0, _fftSize);
        Array.Clear(_imag2, 0, _fftSize);

        input.Slice(0, input.Length).CopyTo(_real1.AsSpan(0, input.Length));
        kernel.Slice(0, kernel.Length).CopyTo(_real2.AsSpan(0, kernel.Length));

        _fft.Direct(_real1, _real1, _imag1, context);
        _fft.Direct(_real2, _real2, _imag2, context);

        SampleKernels.ComplexMultiply(_real1, _imag1, _real2, _imag2, _fftSize / 2 + 1, 1f / _fftSize, context);

        _fft.Inverse(_real1, _imag1, output, context);
    }

    /// <summary>
    /// Cross-correlates the two signals by calling the context overload with a null context.
    /// </summary>
    /// <param name="signal1">First signal. Its sampling rate is copied to the result.</param>
    /// <param name="signal2">Second signal.</param>
    /// <returns>A signal of length signal1.Length + signal2.Length - 1.</returns>
    public SignalFp32 CrossCorrelate(SignalFp32 signal1, SignalFp32 signal2)
        => CrossCorrelate(signal1, signal2, null);

    /// <summary>
    /// Cross-correlates the two signals. The returned length is signal1.Length + signal2.Length - 1, and the sampling rate comes from signal1.
    /// </summary>
    /// <param name="signal1">First signal. Its sampling rate is copied to the result.</param>
    /// <param name="signal2">Second signal.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The cross-correlation.</returns>
    public SignalFp32 CrossCorrelate(SignalFp32 signal1, SignalFp32 signal2, ComputingContext? context = null)
    {
        var length = signal1.Length + signal2.Length - 1;

        if (_fft is null)
        {
            PrepareMemory(length.NextPowerOf2);
        }

        var output = new float[_fftSize];
        CrossCorrelate(signal1.Samples, signal2.Samples, output, context);

        return SignalFp32.FromCopy(output.AsSpan(0, length), signal1.SamplingRate);
    }

    /// <summary>
    /// Reverses input2 in place and then convolves it with input1. The reversal swaps the first half of input2 with its mirrored tail.
    /// </summary>
    /// <param name="input1">First sequence. It is not reversed.</param>
    /// <param name="input2">Second sequence. This method reverses it in place.</param>
    /// <param name="output">Destination of the convolution.</param>
    public void CrossCorrelate(float[] input1, float[] input2, float[] output)
        => CrossCorrelate(input1, input2, output, null);

    /// <summary>
    /// Reverses input2 in place and then convolves it with input1.
    /// </summary>
    /// <param name="input1">First sequence. It is not reversed.</param>
    /// <param name="input2">Second sequence. This method reverses it in place.</param>
    /// <param name="output">Destination of the convolution.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    public void CrossCorrelate(float[] input1, float[] input2, float[] output, ComputingContext? context = null)
    {
        var kernelLength = input2.Length - 1;

        for (var i = 0; i < kernelLength / 2; i++)
        {
            var tmp = input2[i];
            input2[i] = input2[kernelLength - i];
            input2[kernelLength - i] = tmp;
        }

        Convolve(input1, input2, output, context);
    }

    /// <summary>
    /// Cross-correlates sample spans without mutating the inputs.
    /// </summary>
    public void CrossCorrelate(ReadOnlySpan<float> input1, ReadOnlySpan<float> input2, float[] output)
        => CrossCorrelate(input1, input2, output, null);

    /// <summary>Cross-correlates sample spans without mutating the inputs.</summary>
    public void CrossCorrelate(ReadOnlySpan<float> input1, ReadOnlySpan<float> input2, float[] output, ComputingContext? context = null)
    {
        var reversed = new float[input2.Length];
        for (var i = 0; i < input2.Length; i++)
        {
            reversed[i] = input2[input2.Length - 1 - i];
        }

        Convolve(input1, reversed, output, context);
    }
}

/// <summary>
/// Frequency-domain complex products. SIMD when the resolved mode is not <see cref="CpuExecutionMode.Normal"/>;
/// <see cref="ComputingContextExecution.ForEach"/> when that mode is parallel. A null context is resolved, not forced scalar.
/// </summary>
internal static partial class SpectralProduct
{
    static void ForChunks(ComputingContext? context, int count, Action<int, int> range)
    {
        int workers = ComputingContextExecution.ParallelWorkerCount(context);
        int chunk = Math.Max(1, (count + workers - 1) / workers);
        ComputingContextExecution.RunWorkers(workers, worker =>
        {
            int start = worker * chunk;
            if (start >= count)
                return;
            range(start, Math.Min(start + chunk, count));
        });
    }

    static bool ChunkSimd(int length)
        => ComputingContextExecution.SimdFits(length, DispatchKeys.Reduction, DispatchCut.Reduction);

    public static void HermitianDivideFloat(
        float[] aRe, float[] aIm, float[] bRe, float[] bIm,
        float[] oRe, float[] oIm, int lastBin, int fftSize, ComputingContext? context = null)
    {
        int count = lastBin + 1;
        if (count <= 0)
            return;

        if (ComputingContextExecution.UseParallelIndexed(context, count, 6))
        {
            ForChunks(context, count, (start, end) => HermitianDivideFloatRange(aRe, aIm, bRe, bIm, oRe, oIm, start, end, fftSize));
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<float>.Count;
            var denom = new Vector<float>(fftSize);
            int j = 0;
            for (; j + width <= count; j += width)
            {
                var ar = new Vector<float>(aRe, j);
                var ai = new Vector<float>(aIm, j);
                var br = new Vector<float>(bRe, j);
                var bi = new Vector<float>(bIm, j);
                var productRe = (ar * br - ai * bi) / denom;
                var productIm = (ar * bi + ai * br) / denom;
                productRe.CopyTo(oRe, j);
                productIm.CopyTo(oIm, j);
            }

            for (; j < count; j++)
            {
                float re = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
                float im = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
                oRe[j] = re;
                oIm[j] = im;
            }

            return;
        }

        for (int j = 0; j < count; j++)
        {
            float re = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
            float im = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
            oRe[j] = re;
            oIm[j] = im;
        }
    }

    public static void HermitianScale<T>(
        T[] aRe, T[] aIm, T[] bRe, T[] bIm, T[] oRe, T[] oIm,
        int lastBin, T scale, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int count = lastBin + 1;
        if (count <= 0)
            return;

        if (ComputingContextExecution.UseParallelIndexed(context, count, 6))
        {
            ForChunks(context, count, (start, end) =>
            {
                if (typeof(T) == typeof(float) && ChunkSimd(end - start))
                {
                    HermitianScaleFloat(
                        (float[])(object)aRe, (float[])(object)aIm,
                        (float[])(object)bRe, (float[])(object)bIm,
                        (float[])(object)oRe, (float[])(object)oIm,
                        start, end, (float)(object)scale);
                    return;
                }

                if (typeof(T) == typeof(double) && ChunkSimd(end - start))
                {
                    HermitianScaleDouble(
                        (double[])(object)aRe, (double[])(object)aIm,
                        (double[])(object)bRe, (double[])(object)bIm,
                        (double[])(object)oRe, (double[])(object)oIm,
                        start, end, (double)(object)scale);
                    return;
                }

                for (int j = start; j < end; j++)
                {
                    var re = aRe[j] * bRe[j] - aIm[j] * bIm[j];
                    var im = aRe[j] * bIm[j] + aIm[j] * bRe[j];
                    oRe[j] = re * scale;
                    oIm[j] = im * scale;
                }
            });
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(float))
        {
            HermitianScaleFloat(
                (float[])(object)aRe, (float[])(object)aIm,
                (float[])(object)bRe, (float[])(object)bIm,
                (float[])(object)oRe, (float[])(object)oIm,
                0, count, (float)(object)scale);
            return;
        }

        if (mode != CpuExecutionMode.Normal && typeof(T) == typeof(double))
        {
            HermitianScaleDouble(
                (double[])(object)aRe, (double[])(object)aIm,
                (double[])(object)bRe, (double[])(object)bIm,
                (double[])(object)oRe, (double[])(object)oIm,
                0, count, (double)(object)scale);
            return;
        }

        for (int j = 0; j < count; j++)
        {
            var re = aRe[j] * bRe[j] - aIm[j] * bIm[j];
            var im = aRe[j] * bIm[j] + aIm[j] * bRe[j];
            oRe[j] = re * scale;
            oIm[j] = im * scale;
        }
    }

    public static void ComplexMultiplyFloat(
        float[] aRe, float[] aIm, float[] bRe, float[] bIm,
        float[] oRe, float[] oIm, ComputingContext? context = null)
    {
        int count = aRe.Length;
        if (ComputingContextExecution.UseParallelIndexed(context, count, 6))
        {
            ForChunks(context, count, (start, end) => ComplexMultiplyFloatRange(aRe, aIm, bRe, bIm, oRe, oIm, start, end));
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<float>.Count;
            int i = 0;
            for (; i + width <= count; i += width)
            {
                var ar = new Vector<float>(aRe, i);
                var ai = new Vector<float>(aIm, i);
                var br = new Vector<float>(bRe, i);
                var bi = new Vector<float>(bIm, i);
                (ar * br - ai * bi).CopyTo(oRe, i);
                (ar * bi + ai * br).CopyTo(oIm, i);
            }

            for (; i < count; i++)
            {
                oRe[i] = aRe[i] * bRe[i] - aIm[i] * bIm[i];
                oIm[i] = aRe[i] * bIm[i] + aIm[i] * bRe[i];
            }

            return;
        }

        for (int i = 0; i < count; i++)
        {
            oRe[i] = aRe[i] * bRe[i] - aIm[i] * bIm[i];
            oIm[i] = aRe[i] * bIm[i] + aIm[i] * bRe[i];
        }
    }

    public static void ComplexDivideFloat(
        float[] aRe, float[] aIm, float[] bRe, float[] bIm,
        float[] oRe, float[] oIm, ComputingContext? context = null)
    {
        int count = aRe.Length;
        if (ComputingContextExecution.UseParallelIndexed(context, count, 8))
        {
            ForChunks(context, count, (start, end) => ComplexDivideFloatRange(aRe, aIm, bRe, bIm, oRe, oIm, start, end));
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<float>.Count;
            int i = 0;
            for (; i + width <= count; i += width)
            {
                var ar = new Vector<float>(aRe, i);
                var ai = new Vector<float>(aIm, i);
                var br = new Vector<float>(bRe, i);
                var bi = new Vector<float>(bIm, i);
                var den = ai * ai + bi * bi;
                ((ar * br + ai * bi) / den).CopyTo(oRe, i);
                ((br * ai - bi * ar) / den).CopyTo(oIm, i);
            }

            for (; i < count; i++)
            {
                float den = aIm[i] * aIm[i] + bIm[i] * bIm[i];
                oRe[i] = (aRe[i] * bRe[i] + aIm[i] * bIm[i]) / den;
                oIm[i] = (bRe[i] * aIm[i] - bIm[i] * aRe[i]) / den;
            }

            return;
        }

        for (int i = 0; i < count; i++)
        {
            float den = aIm[i] * aIm[i] + bIm[i] * bIm[i];
            oRe[i] = (aRe[i] * bRe[i] + aIm[i] * bIm[i]) / den;
            oIm[i] = (bRe[i] * aIm[i] - bIm[i] * aRe[i]) / den;
        }
    }

    public static void DivideFloat(float[] real, float[] imag, int fftSize, ComputingContext? context = null)
    {
        int count = Math.Min(real.Length, imag.Length);
        if (ComputingContextExecution.UseParallelIndexed(context, count, 2))
        {
            ForChunks(context, count, (start, end) => DivideFloatRange(real, imag, fftSize, start, end));
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<float>.Count;
            var denom = new Vector<float>(fftSize);
            int i = 0;
            for (; i + width <= count; i += width)
            {
                (new Vector<float>(real, i) / denom).CopyTo(real, i);
                (new Vector<float>(imag, i) / denom).CopyTo(imag, i);
            }

            for (; i < count; i++)
            {
                real[i] /= fftSize;
                imag[i] /= fftSize;
            }

            return;
        }

        for (int i = 0; i < count; i++)
        {
            real[i] /= fftSize;
            imag[i] /= fftSize;
        }
    }

    public static void AddEpsilon(float[] real, float[] imag, float eps, ComputingContext? context = null)
    {
        int count = Math.Min(real.Length, imag.Length);
        if (ComputingContextExecution.UseParallelIndexed(context, count, 2))
        {
            ForChunks(context, count, (start, end) => AddEpsilonRange(real, imag, eps, start, end));
            return;
        }

        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true);
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<float>.Count;
            var v = new Vector<float>(eps);
            int i = 0;
            for (; i + width <= count; i += width)
            {
                (new Vector<float>(real, i) + v).CopyTo(real, i);
                (new Vector<float>(imag, i) + v).CopyTo(imag, i);
            }

            for (; i < count; i++)
            {
                real[i] += eps;
                imag[i] += eps;
            }

            return;
        }

        for (int i = 0; i < count; i++)
        {
            real[i] += eps;
            imag[i] += eps;
        }
    }

    static void HermitianDivideFloatRange(
        float[] aRe, float[] aIm, float[] bRe, float[] bIm, float[] oRe, float[] oIm, int start, int end, int fftSize)
    {
        int j = start;
        if (!ChunkSimd(end - start))
        {
            for (; j < end; j++)
            {
                float re = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
                float im = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
                oRe[j] = re;
                oIm[j] = im;
            }

            return;
        }

        int width = Vector<float>.Count;
        var denom = new Vector<float>(fftSize);
        for (; j + width <= end; j += width)
        {
            var ar = new Vector<float>(aRe, j);
            var ai = new Vector<float>(aIm, j);
            var br = new Vector<float>(bRe, j);
            var bi = new Vector<float>(bIm, j);
            ((ar * br - ai * bi) / denom).CopyTo(oRe, j);
            ((ar * bi + ai * br) / denom).CopyTo(oIm, j);
        }

        for (; j < end; j++)
        {
            float re = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
            float im = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
            oRe[j] = re;
            oIm[j] = im;
        }
    }

    static void ComplexMultiplyFloatRange(float[] aRe, float[] aIm, float[] bRe, float[] bIm, float[] oRe, float[] oIm, int start, int end)
    {
        int i = start;
        if (!ChunkSimd(end - start))
        {
            for (; i < end; i++)
            {
                oRe[i] = aRe[i] * bRe[i] - aIm[i] * bIm[i];
                oIm[i] = aRe[i] * bIm[i] + aIm[i] * bRe[i];
            }

            return;
        }

        int width = Vector<float>.Count;
        for (; i + width <= end; i += width)
        {
            var ar = new Vector<float>(aRe, i);
            var ai = new Vector<float>(aIm, i);
            var br = new Vector<float>(bRe, i);
            var bi = new Vector<float>(bIm, i);
            (ar * br - ai * bi).CopyTo(oRe, i);
            (ar * bi + ai * br).CopyTo(oIm, i);
        }

        for (; i < end; i++)
        {
            oRe[i] = aRe[i] * bRe[i] - aIm[i] * bIm[i];
            oIm[i] = aRe[i] * bIm[i] + aIm[i] * bRe[i];
        }
    }

    static void ComplexDivideFloatRange(float[] aRe, float[] aIm, float[] bRe, float[] bIm, float[] oRe, float[] oIm, int start, int end)
    {
        int i = start;
        if (!ChunkSimd(end - start))
        {
            for (; i < end; i++)
            {
                float den = aIm[i] * aIm[i] + bIm[i] * bIm[i];
                oRe[i] = (aRe[i] * bRe[i] + aIm[i] * bIm[i]) / den;
                oIm[i] = (bRe[i] * aIm[i] - bIm[i] * aRe[i]) / den;
            }

            return;
        }

        int width = Vector<float>.Count;
        for (; i + width <= end; i += width)
        {
            var ar = new Vector<float>(aRe, i);
            var ai = new Vector<float>(aIm, i);
            var br = new Vector<float>(bRe, i);
            var bi = new Vector<float>(bIm, i);
            var den = ai * ai + bi * bi;
            ((ar * br + ai * bi) / den).CopyTo(oRe, i);
            ((br * ai - bi * ar) / den).CopyTo(oIm, i);
        }

        for (; i < end; i++)
        {
            float den = aIm[i] * aIm[i] + bIm[i] * bIm[i];
            oRe[i] = (aRe[i] * bRe[i] + aIm[i] * bIm[i]) / den;
            oIm[i] = (bRe[i] * aIm[i] - bIm[i] * aRe[i]) / den;
        }
    }

    static void DivideFloatRange(float[] real, float[] imag, int fftSize, int start, int end)
    {
        int i = start;
        if (!ChunkSimd(end - start))
        {
            for (; i < end; i++)
            {
                real[i] /= fftSize;
                imag[i] /= fftSize;
            }

            return;
        }

        int width = Vector<float>.Count;
        var denom = new Vector<float>(fftSize);
        for (; i + width <= end; i += width)
        {
            (new Vector<float>(real, i) / denom).CopyTo(real, i);
            (new Vector<float>(imag, i) / denom).CopyTo(imag, i);
        }

        for (; i < end; i++)
        {
            real[i] /= fftSize;
            imag[i] /= fftSize;
        }
    }

    static void AddEpsilonRange(float[] real, float[] imag, float eps, int start, int end)
    {
        int i = start;
        if (!ChunkSimd(end - start))
        {
            for (; i < end; i++)
            {
                real[i] += eps;
                imag[i] += eps;
            }

            return;
        }

        int width = Vector<float>.Count;
        var v = new Vector<float>(eps);
        for (; i + width <= end; i += width)
        {
            (new Vector<float>(real, i) + v).CopyTo(real, i);
            (new Vector<float>(imag, i) + v).CopyTo(imag, i);
        }

        for (; i < end; i++)
        {
            real[i] += eps;
            imag[i] += eps;
        }
    }

    static void HermitianScaleFloat(float[] aRe, float[] aIm, float[] bRe, float[] bIm, float[] oRe, float[] oIm, int start, int end, float scale)
    {
        int width = Vector<float>.Count;
        var scaleV = new Vector<float>(scale);
        int j = start;
        for (; j + width <= end; j += width)
        {
            var ar = new Vector<float>(aRe, j);
            var ai = new Vector<float>(aIm, j);
            var br = new Vector<float>(bRe, j);
            var bi = new Vector<float>(bIm, j);
            ((ar * br - ai * bi) * scaleV).CopyTo(oRe, j);
            ((ar * bi + ai * br) * scaleV).CopyTo(oIm, j);
        }

        for (; j < end; j++)
        {
            float re = aRe[j] * bRe[j] - aIm[j] * bIm[j];
            float im = aRe[j] * bIm[j] + aIm[j] * bRe[j];
            oRe[j] = re * scale;
            oIm[j] = im * scale;
        }
    }

    static void HermitianScaleDouble(double[] aRe, double[] aIm, double[] bRe, double[] bIm, double[] oRe, double[] oIm, int start, int end, double scale)
    {
        int width = Vector<double>.Count;
        var scaleV = new Vector<double>(scale);
        int j = start;
        for (; j + width <= end; j += width)
        {
            var ar = new Vector<double>(aRe, j);
            var ai = new Vector<double>(aIm, j);
            var br = new Vector<double>(bRe, j);
            var bi = new Vector<double>(bIm, j);
            ((ar * br - ai * bi) * scaleV).CopyTo(oRe, j);
            ((ar * bi + ai * br) * scaleV).CopyTo(oIm, j);
        }

        for (; j < end; j++)
        {
            double re = aRe[j] * bRe[j] - aIm[j] * bIm[j];
            double im = aRe[j] * bIm[j] + aIm[j] * bRe[j];
            oRe[j] = re * scale;
            oIm[j] = im * scale;
        }
    }
}

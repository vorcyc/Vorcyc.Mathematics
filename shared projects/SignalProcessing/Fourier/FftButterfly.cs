using System.Buffers;
using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Shared radix-2 butterfly used by the single- and double-precision FFT kernels.
/// </summary>
internal static class FftButterfly<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    public static bool WillAccelerate(CpuExecutionMode mode, int size)
    {
        if (size < 2)
            return false;
        if (mode == CpuExecutionMode.Parallel)
            return true;
        return mode == CpuExecutionMode.Simd && Vector.IsHardwareAccelerated;
    }

    public static void Transform(
        T[] re,
        T[] im,
        int size,
        bool inverse,
        CpuExecutionMode mode,
        ComputingContext? context = null)
    {
        if (size < 2)
            return;

        bool hardware = Vector.IsHardwareAccelerated;
        switch (mode)
        {
            case CpuExecutionMode.Parallel:
                Stages(re, im, size, inverse, useSimd: hardware, useParallel: true, context);
                break;
            case CpuExecutionMode.Simd when hardware:
                Stages(re, im, size, inverse, useSimd: true, useParallel: false, context);
                break;
            default:
                Stages(re, im, size, inverse, useSimd: false, useParallel: false, context);
                break;
        }

        BitReverse(re, im, size);
    }

    private static void Stages(
        T[] re,
        T[] im,
        int size,
        bool inverse,
        bool useSimd,
        bool useParallel,
        ComputingContext? context)
    {
        int half = size >> 1;
        T[] wReBuf = ArrayPool<T>.Shared.Rent(half);
        T[] wImBuf = ArrayPool<T>.Shared.Rent(half);
        try
        {
            for (int length = size; length >= 2; length >>= 1)
            {
                int halfLength = length >> 1;
                BuildStageTwiddles(wReBuf, wImBuf, halfLength, inverse);
                if (useParallel && (size / length) > 1)
                {
                    int blockCount = size / length;
                    int stageLength = length;
                    int stageHalf = halfLength;
                    bool stageSimd = useSimd;
                    var options = new ParallelOptions
                    {
                        MaxDegreeOfParallelism = ComputingContextExecution.ParallelWorkerCount(context)
                    };
                    ComputingContextExecution.RunParallel(
                        0,
                        blockCount,
                        options,
                        block =>
                        {
                            int baseIndex = block * stageLength;
                            Butterfly(re, im, wReBuf, wImBuf, baseIndex, stageHalf, stageSimd);
                        });
                }
                else
                {
                    for (int baseIndex = 0; baseIndex < size; baseIndex += length)
                        Butterfly(re, im, wReBuf, wImBuf, baseIndex, halfLength, useSimd);
                }
            }
        }
        finally
        {
            ArrayPool<T>.Shared.Return(wReBuf);
            ArrayPool<T>.Shared.Return(wImBuf);
        }
    }

    private static void BuildStageTwiddles(T[] wRe, T[] wIm, int halfLength, bool inverse)
    {
        double phi = Math.PI / halfLength;
        T cosine = T.CreateTruncating(Math.Cos(phi));
        T sine = T.CreateTruncating(inverse ? Math.Sin(phi) : -Math.Sin(phi));
        T real = T.One;
        T imag = T.Zero;
        for (int index = 0; index < halfLength; index++)
        {
            wRe[index] = real;
            wIm[index] = imag;
            T next = real * cosine - imag * sine;
            imag = imag * cosine + real * sine;
            real = next;
        }
    }

    private static void Butterfly(
        Span<T> re,
        Span<T> im,
        T[] wRe,
        T[] wIm,
        int baseIndex,
        int halfLength,
        bool useSimd)
    {
        int index = 0;
        if (useSimd && halfLength >= Vector<T>.Count)
        {
            int width = Vector<T>.Count;
            int simdEnd = halfLength - (halfLength % width);
            for (; index < simdEnd; index += width)
            {
                int even = baseIndex + index;
                int odd = even + halfLength;
                var evenRe = new Vector<T>(re.Slice(even, width));
                var evenIm = new Vector<T>(im.Slice(even, width));
                var oddRe = new Vector<T>(re.Slice(odd, width));
                var oddIm = new Vector<T>(im.Slice(odd, width));
                var twiddleRe = new Vector<T>(wRe.AsSpan(index, width));
                var twiddleIm = new Vector<T>(wIm.AsSpan(index, width));
                var sumRe = evenRe + oddRe;
                var sumIm = evenIm + oddIm;
                var diffRe = evenRe - oddRe;
                var diffIm = evenIm - oddIm;
                (diffRe * twiddleRe - diffIm * twiddleIm).CopyTo(re.Slice(odd, width));
                (diffIm * twiddleRe + diffRe * twiddleIm).CopyTo(im.Slice(odd, width));
                sumRe.CopyTo(re.Slice(even, width));
                sumIm.CopyTo(im.Slice(even, width));
            }
        }

        for (; index < halfLength; index++)
        {
            int even = baseIndex + index;
            int odd = even + halfLength;
            T twiddleRe = wRe[index];
            T twiddleIm = wIm[index];
            T sumRe = re[even] + re[odd];
            T sumIm = im[even] + im[odd];
            T diffRe = re[even] - re[odd];
            T diffIm = im[even] - im[odd];
            re[odd] = diffRe * twiddleRe - diffIm * twiddleIm;
            im[odd] = diffIm * twiddleRe + diffRe * twiddleIm;
            re[even] = sumRe;
            im[even] = sumIm;
        }
    }

    private static void BitReverse(Span<T> re, Span<T> im, int size)
    {
        int half = size >> 1;
        int last = size - 1;
        for (int i = 0, j = 0; i < last; i++)
        {
            if (i > j)
            {
                (re[j], re[i]) = (re[i], re[j]);
                (im[j], im[i]) = (im[i], im[j]);
            }

            int bit = half;
            while (j >= bit)
            {
                j -= bit;
                bit >>= 1;
            }

            j += bit;
        }
    }
}

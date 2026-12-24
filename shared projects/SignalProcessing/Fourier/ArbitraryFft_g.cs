using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Generic facade for arbitrary-length transforms. <see cref="float"/> dispatches to the single-precision kernels,
/// <see cref="double"/> to the double-precision kernels, and other types are rejected.
/// </summary>
public static class ArbitraryFft<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Transforms the complex sequence in place.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="context">Execution policy for the inner transform. Null uses the ambient context.</param>
    public static void Direct(T[] re, T[] im, ComputingContext? context = null)
    {
        if (re is float[] rf && im is float[] fi)
        {
            ArbitraryFftFp32.Direct(rf, fi, context);
            return;
        }

        if (re is double[] rd && im is double[] di)
        {
            ArbitraryFftFp64.Direct(rd, di, context);
            return;
        }

        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Inverse-transforms the complex sequence in place.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="context">Execution policy for the inner transform. Null uses the ambient context.</param>
    public static void Inverse(T[] re, T[] im, ComputingContext? context = null)
    {
        if (re is float[] rf && im is float[] fi)
        {
            ArbitraryFftFp32.Inverse(rf, fi, context);
            return;
        }

        if (re is double[] rd && im is double[] di)
        {
            ArbitraryFftFp64.Inverse(rd, di, context);
            return;
        }

        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Transforms a rectangular complex array.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="inverse">When true, applies the inverse transform.</param>
    /// <param name="context">Execution policy for independent rows and columns. Null uses the ambient context.</param>
    public static void Transform2(T[,] re, T[,] im, bool inverse = false, ComputingContext? context = null)
    {
        if (re is float[,] rf && im is float[,] fi)
        {
            ArbitraryFftFp32.Transform2(rf, fi, inverse, context);
            return;
        }

        if (re is double[,] rd && im is double[,] di)
        {
            ArbitraryFftFp64.Transform2(rd, di, inverse, context);
            return;
        }

        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Transforms a multidimensional complex array.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="inverse">When true, applies the inverse transform.</param>
    /// <param name="context">Execution policy for independent lines. Null uses the ambient context.</param>
    public static void TransformN(Array re, Array im, bool inverse = false, ComputingContext? context = null)
    {
        if (re is float[] or float[,] || re.GetType().GetElementType() == typeof(float))
        {
            ArbitraryFftFp32.TransformN(re, im, inverse, context);
            return;
        }

        if (re.GetType().GetElementType() == typeof(double))
        {
            ArbitraryFftFp64.TransformN(re, im, inverse, context);
            return;
        }

        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Computes the discrete sine transform.</summary>
    /// <param name="input">Input samples.</param>
    /// <param name="context">Execution policy for the inner transform. Null uses the ambient context.</param>
    /// <returns>Transform coefficients.</returns>
    public static T[] Dst(T[] input, ComputingContext? context = null)
    {
        if (input is float[] single)
            return (T[])(object)Transforms.Dct.SineCosineTransformsFp32.Dst(single, context);
        if (input is double[] wide)
            return (T[])(object)Transforms.Dct.SineCosineTransformsFp64.Dst(wide, context);
        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Computes the inverse discrete sine transform.</summary>
    /// <param name="input">Transform coefficients.</param>
    /// <param name="context">Execution policy for the inner transform. Null uses the ambient context.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] Idst(T[] input, ComputingContext? context = null)
    {
        if (input is float[] single)
            return (T[])(object)Transforms.Dct.SineCosineTransformsFp32.Idst(single, context);
        if (input is double[] wide)
            return (T[])(object)Transforms.Dct.SineCosineTransformsFp64.Idst(wide, context);
        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }

    /// <summary>Computes the two-dimensional discrete cosine transform.</summary>
    /// <param name="input">Input matrix.</param>
    /// <param name="context">Execution policy for independent rows and columns. Null uses the ambient context.</param>
    /// <returns>Transform coefficients.</returns>
    public static T[,] Dct2(T[,] input, ComputingContext? context = null)
    {
        if (input is float[,] single)
            return (T[,])(object)Transforms.Dct.SineCosineTransformsFp32.Dct2(single, context);
        if (input is double[,] wide)
            return (T[,])(object)Transforms.Dct.SineCosineTransformsFp64.Dct2(wide, context);
        throw new NotSupportedException($"ArbitraryFft<T> supports float and double only. The type is {typeof(T).Name}.");
    }
}

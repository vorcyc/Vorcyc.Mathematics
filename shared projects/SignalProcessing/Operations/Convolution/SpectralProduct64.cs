using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Convolution;

internal static partial class SpectralProduct
{
    public static void ComplexMultiplyDouble(
        double[] aRe, double[] aIm, double[] bRe, double[] bIm,
        double[] oRe, double[] oIm, ComputingContext? context = null)
    {
        int count = aRe.Length;
        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true, precision: "double");
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<double>.Count;
            int i = 0;
            for (; i + width <= count; i += width)
            {
                var ar = new Vector<double>(aRe, i);
                var ai = new Vector<double>(aIm, i);
                var br = new Vector<double>(bRe, i);
                var bi = new Vector<double>(bIm, i);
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

    public static void HermitianDivideDouble(
        double[] aRe, double[] aIm, double[] bRe, double[] bIm,
        double[] oRe, double[] oIm, int lastBin, int fftSize, ComputingContext? context = null)
    {
        int count = lastBin + 1;
        var mode = ComputingContextExecution.ResolveKernelMode(context, count, true, precision: "double");
        if (mode != CpuExecutionMode.Normal)
        {
            int width = Vector<double>.Count;
            var denom = new Vector<double>(fftSize);
            int j = 0;
            for (; j + width <= count; j += width)
            {
                var ar = new Vector<double>(aRe, j);
                var ai = new Vector<double>(aIm, j);
                var br = new Vector<double>(bRe, j);
                var bi = new Vector<double>(bIm, j);
                ((ar * br - ai * bi) / denom).CopyTo(oRe, j);
                ((ar * bi + ai * br) / denom).CopyTo(oIm, j);
            }

            for (; j < count; j++)
            {
                oRe[j] = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
                oIm[j] = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
            }

            return;
        }

        for (int j = 0; j < count; j++)
        {
            oRe[j] = (aRe[j] * bRe[j] - aIm[j] * bIm[j]) / fftSize;
            oIm[j] = (aRe[j] * bIm[j] + aIm[j] * bRe[j]) / fftSize;
        }
    }
}

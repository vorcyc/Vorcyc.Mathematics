using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

/// <summary>Interleave and phase-scale helpers for the FFT-based DCT kernels.</summary>
internal static class FastDctKernels
{
    public static void Interleave(float[] input, float[] temp)
    {
        int half = temp.Length / 2;
        for (int m = 0; m < half; m++)
        {
            temp[m] = input[2 * m];
            temp[temp.Length - 1 - m] = input[2 * m + 1];
        }
    }

    public static void Interleave(double[] input, double[] temp)
    {
        int half = temp.Length / 2;
        for (int m = 0; m < half; m++)
        {
            temp[m] = input[2 * m];
            temp[temp.Length - 1 - m] = input[2 * m + 1];
        }
    }

    public static void PhaseScale(float[] real, float[] imag, float[] output, int n)
    {
        int width = Vector<float>.Count;
        int i = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<float> cBuf = stackalloc float[width];
            Span<float> sBuf = stackalloc float[width];
            for (; i + width <= n; i += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    float angle = 0.5f * MathF.PI * (i + lane) / n;
                    cBuf[lane] = MathF.Cos(angle);
                    sBuf[lane] = MathF.Sin(angle);
                }

                var re = new Vector<float>(real.AsSpan(i, width));
                var im = new Vector<float>(imag.AsSpan(i, width));
                var c = new Vector<float>(cBuf);
                var s = new Vector<float>(sBuf);
                (2f * (re * c + im * s)).CopyTo(output.AsSpan(i, width));
            }
        }

        for (; i < n; i++)
        {
            float angle = 0.5f * MathF.PI * i / n;
            output[i] = 2f * (real[i] * MathF.Cos(angle) + imag[i] * MathF.Sin(angle));
        }
    }

    public static void PhaseScale(double[] real, double[] imag, double[] output, int n)
    {
        int width = Vector<double>.Count;
        int i = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<double> cBuf = stackalloc double[width];
            Span<double> sBuf = stackalloc double[width];
            for (; i + width <= n; i += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    double angle = 0.5 * Math.PI * (i + lane) / n;
                    cBuf[lane] = Math.Cos(angle);
                    sBuf[lane] = Math.Sin(angle);
                }

                var re = new Vector<double>(real.AsSpan(i, width));
                var im = new Vector<double>(imag.AsSpan(i, width));
                var c = new Vector<double>(cBuf);
                var s = new Vector<double>(sBuf);
                (2d * (re * c + im * s)).CopyTo(output.AsSpan(i, width));
            }
        }

        for (; i < n; i++)
        {
            double angle = 0.5 * Math.PI * i / n;
            output[i] = 2d * (real[i] * Math.Cos(angle) + imag[i] * Math.Sin(angle));
        }
    }

    public static void DctLineScale(float[] re, float[] im, float[] output, int n)
    {
        int width = Vector<float>.Count;
        int k = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<float> cBuf = stackalloc float[width];
            Span<float> sBuf = stackalloc float[width];
            for (; k + width <= n; k += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    float angle = MathF.PI * (k + lane) / (2f * n);
                    cBuf[lane] = MathF.Cos(angle);
                    sBuf[lane] = MathF.Sin(angle);
                }

                var real = new Vector<float>(re.AsSpan(k, width));
                var imag = new Vector<float>(im.AsSpan(k, width));
                (real * new Vector<float>(cBuf) + imag * new Vector<float>(sBuf)).CopyTo(output.AsSpan(k, width));
            }
        }

        for (; k < n; k++)
        {
            float angle = MathF.PI * k / (2f * n);
            output[k] = re[k] * MathF.Cos(angle) + im[k] * MathF.Sin(angle);
        }
    }

    public static void InversePhase(float[] input, float[] real, float[] imag, int n)
    {
        int width = Vector<float>.Count;
        int i = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<float> cBuf = stackalloc float[width];
            Span<float> sBuf = stackalloc float[width];
            for (; i + width <= n; i += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    float angle = 0.5f * MathF.PI * (i + lane) / n;
                    cBuf[lane] = MathF.Cos(angle);
                    sBuf[lane] = MathF.Sin(angle);
                }

                var x = new Vector<float>(input.AsSpan(i, width));
                (x * new Vector<float>(cBuf)).CopyTo(real.AsSpan(i, width));
                (x * new Vector<float>(sBuf)).CopyTo(imag.AsSpan(i, width));
            }
        }

        for (; i < n; i++)
        {
            float angle = 0.5f * MathF.PI * i / n;
            real[i] = input[i] * MathF.Cos(angle);
            imag[i] = input[i] * MathF.Sin(angle);
        }

        real[0] *= 0.5f;
        imag[0] *= 0.5f;
    }

    public static void InversePhase(double[] input, double[] real, double[] imag, int n)
    {
        int width = Vector<double>.Count;
        int i = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<double> cBuf = stackalloc double[width];
            Span<double> sBuf = stackalloc double[width];
            for (; i + width <= n; i += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    double angle = 0.5 * Math.PI * (i + lane) / n;
                    cBuf[lane] = Math.Cos(angle);
                    sBuf[lane] = Math.Sin(angle);
                }

                var x = new Vector<double>(input.AsSpan(i, width));
                (x * new Vector<double>(cBuf)).CopyTo(real.AsSpan(i, width));
                (x * new Vector<double>(sBuf)).CopyTo(imag.AsSpan(i, width));
            }
        }

        for (; i < n; i++)
        {
            double angle = 0.5 * Math.PI * i / n;
            real[i] = input[i] * Math.Cos(angle);
            imag[i] = input[i] * Math.Sin(angle);
        }

        real[0] *= 0.5;
        imag[0] *= 0.5;
    }

    public static void Deinterleave(float[] temp, float[] output, int n)
    {
        int half = temp.Length / 2;
        for (int m = 0; m < half; m++)
        {
            output[2 * m] = 2f * temp[m];
            output[2 * m + 1] = 2f * temp[n - 1 - m];
        }
    }

    public static void Deinterleave(double[] temp, double[] output, int n)
    {
        int half = temp.Length / 2;
        for (int m = 0; m < half; m++)
        {
            output[2 * m] = 2d * temp[m];
            output[2 * m + 1] = 2d * temp[n - 1 - m];
        }
    }

    public static void Dct4PreRotate(float[] input, float[] real, float[] imag, int n)
    {
        int half = real.Length;
        for (int m = 0; m < half; m++)
        {
            float re = input[2 * m];
            float im = input[n - 1 - 2 * m];
            float angle = MathF.PI * m / n;
            float cos = MathF.Cos(angle);
            float sin = MathF.Sin(-angle);
            real[m] = 2f * (re * cos - im * sin);
            imag[m] = 2f * (re * sin + im * cos);
        }
    }

    public static void Dct4PreRotate(double[] input, double[] real, double[] imag, int n)
    {
        int half = real.Length;
        for (int m = 0; m < half; m++)
        {
            double re = input[2 * m];
            double im = input[n - 1 - 2 * m];
            double angle = Math.PI * m / n;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(-angle);
            real[m] = 2d * (re * cos - im * sin);
            imag[m] = 2d * (re * sin + im * cos);
        }
    }

    public static void Dct4PostRotate(float[] real, float[] imag, float[] outRe, float[] outIm, int n)
    {
        int half = real.Length;
        for (int m = 0; m < half; m++)
        {
            float angle = 0.5f * MathF.PI * (2 * m + 0.5f) / n;
            float cos = MathF.Cos(angle);
            float sin = MathF.Sin(-angle);
            outRe[m] = real[m] * cos - imag[m] * sin;
            outIm[m] = real[m] * sin + imag[m] * cos;
        }
    }

    public static void Dct4PostRotate(double[] real, double[] imag, double[] outRe, double[] outIm, int n)
    {
        int half = real.Length;
        for (int m = 0; m < half; m++)
        {
            double angle = 0.5 * Math.PI * (2 * m + 0.5) / n;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(-angle);
            outRe[m] = real[m] * cos - imag[m] * sin;
            outIm[m] = real[m] * sin + imag[m] * cos;
        }
    }

    public static void DctLineScale(double[] re, double[] im, double[] output, int n)
    {
        int width = Vector<double>.Count;
        int k = 0;
        if (Vector.IsHardwareAccelerated && n >= width)
        {
            Span<double> cBuf = stackalloc double[width];
            Span<double> sBuf = stackalloc double[width];
            for (; k + width <= n; k += width)
            {
                for (int lane = 0; lane < width; lane++)
                {
                    double angle = Math.PI * (k + lane) / (2.0 * n);
                    cBuf[lane] = Math.Cos(angle);
                    sBuf[lane] = Math.Sin(angle);
                }

                var real = new Vector<double>(re.AsSpan(k, width));
                var imag = new Vector<double>(im.AsSpan(k, width));
                (real * new Vector<double>(cBuf) + imag * new Vector<double>(sBuf)).CopyTo(output.AsSpan(k, width));
            }
        }

        for (; k < n; k++)
        {
            double angle = Math.PI * k / (2.0 * n);
            output[k] = re[k] * Math.Cos(angle) + im[k] * Math.Sin(angle);
        }
    }
}

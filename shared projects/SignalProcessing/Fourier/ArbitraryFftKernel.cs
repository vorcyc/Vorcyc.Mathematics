using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>Bluestein transform shared by the single- and double-precision arbitrary-length FFTs.</summary>
internal static class ArbitraryFftKernel
{
    public static void Bluestein<T>(T[] re, T[] im, bool inverse, ComputingContext? context)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = re.Length;
        int m = 1;
        while (m < 2 * n - 1)
            m <<= 1;

        var chirpRe = new T[m];
        var chirpIm = new T[m];
        var kernelRe = new T[m];
        var kernelIm = new T[m];
        ComputingContextExecution.ForEach(context, 0, n, k =>
        {
            double angle = Math.PI * ((long)k * k % (2L * n)) / n;
            T cosine = T.CreateTruncating(Math.Cos(angle));
            T sine = T.CreateTruncating(Math.Sin(angle));
            T sign = inverse ? sine : -sine;
            chirpRe[k] = re[k] * cosine - im[k] * sign;
            chirpIm[k] = re[k] * sign + im[k] * cosine;
            T kernelSign = inverse ? -sine : sine;
            kernelRe[k] = cosine;
            kernelIm[k] = kernelSign;
            if (k > 0)
            {
                kernelRe[m - k] = cosine;
                kernelIm[m - k] = kernelSign;
            }
        });

        var fft = new Fft<T>(m);
        fft.Direct(chirpRe, chirpIm, context);
        fft.Direct(kernelRe, kernelIm, context);
        ComputingContextExecution.ForEach(context, 0, m, i =>
        {
            T productRe = chirpRe[i] * kernelRe[i] - chirpIm[i] * kernelIm[i];
            T productIm = chirpRe[i] * kernelIm[i] + chirpIm[i] * kernelRe[i];
            chirpRe[i] = productRe;
            chirpIm[i] = productIm;
        });

        fft.InverseNorm(chirpRe, chirpIm, context);
        T scale = T.CreateTruncating(n);
        ComputingContextExecution.ForEach(context, 0, n, k =>
        {
            double angle = Math.PI * ((long)k * k % (2L * n)) / n;
            T cosine = T.CreateTruncating(Math.Cos(angle));
            T sine = T.CreateTruncating(Math.Sin(angle));
            T sign = inverse ? sine : -sine;
            T outRe = chirpRe[k] * cosine - chirpIm[k] * sign;
            T outIm = chirpRe[k] * sign + chirpIm[k] * cosine;
            if (inverse)
            {
                outRe /= scale;
                outIm /= scale;
            }

            re[k] = outRe;
            im[k] = outIm;
        });
    }
}

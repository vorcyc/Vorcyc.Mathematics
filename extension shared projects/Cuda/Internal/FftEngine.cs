namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>
/// Shared-memory radix-4 Stockham, with one radix-2 stage when the length is not a power of four.
/// Lengths above the shared-memory tile use a four-step factorization.
/// </summary>
/// <remarks>
/// Float runs through 2^24 and double through 2^22. A real transform packs even and odd samples into a half-length complex FFT.
/// </remarks>
internal static class FftEngine
{
    internal static int Tile(int width) => width == 8 ? 2048 : 4096;

    internal static void RequireFactorable(int width, int n)
    {
        int tile = Tile(width);
        if ((long)n > (long)tile * tile)
            throw new ArgumentOutOfRangeException(nameof(n), "Length exceeds " + ((long)tile * tile).ToString() + " for this precision.");
    }

    internal static void Complex(int width, ulong real, ulong imag, int n, int batch, bool inverse, bool normalize = true)
    {
        int count = n * batch;
        if (n == 1)
            return;
        if (!inverse)
        {
            Forward(width, real, imag, n, batch);
            return;
        }

        Ptx.Scale(width, imag, imag, -1, count);
        Forward(width, real, imag, n, batch);
        Ptx.Scale(width, imag, imag, -1, count);
        if (!normalize)
            return;
        double norm = 1.0 / n;
        Ptx.Scale(width, real, real, norm, count);
        Ptx.Scale(width, imag, imag, norm, count);
    }

    internal static void RealForward(int width, ulong input, ulong real, ulong imag, int n, int batch)
    {
        int full = n * batch;
        if (n == 1)
        {
            DriverSession.CopyDevice(real, input, (ulong)full * (ulong)width);
            DriverSession.Memset(imag, (ulong)full * (ulong)width, 0);
            return;
        }

        int half = n / 2;
        DriverSession.Scratch(width, full, out ulong dataReal, out ulong dataImag, out _, out _);
        Ptx.PackPairs(width, input, dataReal, dataImag, n, half * batch);
        Forward(width, dataReal, dataImag, half, batch);
        Ptx.RealPost(width, dataReal, dataImag, real, imag, half, half + 1, half * batch);
    }

    internal static void RealInverse(int width, ulong real, ulong imag, ulong output, int n, int batch)
    {
        int full = n * batch;
        if (n == 1)
        {
            DriverSession.CopyDevice(output, real, (ulong)full * (ulong)width);
            return;
        }

        int half = n / 2;
        DriverSession.Scratch(width, full, out ulong dataReal, out ulong dataImag, out _, out _);
        Ptx.RealPre(width, real, imag, dataReal, dataImag, half, half + 1, half * batch);
        Complex(width, dataReal, dataImag, half, batch, inverse: true);
        Ptx.UnpackPairs(width, dataReal, dataImag, output, n, half * batch);
    }

    static void Forward(int width, ulong real, ulong imag, int n, int batch)
    {
        int tile = Tile(width);
        if (n <= tile)
        {
            Ptx.Stockham(width, real, imag, n, stride: 1, span: n, innerPitch: 0, group: 1, grid: batch);
            return;
        }

        int log = int.TrailingZeroCount(n);
        int cap = width == 8 ? 11 : 12;
        int log1 = Math.Min(cap, log / 2);
        if (log - log1 > cap)
            log1 = log - cap;
        int n1 = 1 << log1;
        int n2 = n / n1;
        Ptx.Stockham(width, real, imag, n1, stride: n2, span: n, innerPitch: 1, group: n2, grid: batch * n2);
        Ptx.FourTwiddle(width, real, imag, n2, n, batch * n);
        Ptx.Stockham(width, real, imag, n2, stride: 1, span: n, innerPitch: n2, group: n1, grid: batch * n1);
        DriverSession.Scratch(width, batch * n, out _, out _, out ulong swapReal, out ulong swapImag);
        Ptx.Transpose(width, real, swapReal, n1, n2, batch * n);
        Ptx.Transpose(width, imag, swapImag, n1, n2, batch * n);
        ulong bytes = (ulong)(batch * n) * (ulong)width;
        DriverSession.CopyDevice(real, swapReal, bytes);
        DriverSession.CopyDevice(imag, swapImag, bytes);
    }
}

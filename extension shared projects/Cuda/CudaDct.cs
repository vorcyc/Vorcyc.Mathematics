using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// DCT-II, DCT-III, DCT-IV, and MDCT kept in device memory.
/// </summary>
/// <remarks>
/// <para>
/// Power-of-two lengths above 1 use the FFT. Every other length up to 512 uses the cosine matrix.
/// DCT-III is DCT-II with the forward and inverse swapped. DCT-IV is its own unnormalized inverse.
/// An MDCT of length <c>n</c> reads <c>2n</c> samples and writes <c>n</c>.
/// </para>
/// <para>
/// Half and bfloat16 are widened to float and rounded back on write, ties to even. Bfloat16 requires compute capability 8.0.
/// A length that is not a power of two and is above 512 throws <see cref="ArgumentException"/>.
/// </para>
/// </remarks>
public static class CudaDct
{
    const int MatrixLimit = 512;

    /// <summary>Unnormalized DCT-II. <paramref name="input"/> length must be a multiple of <paramref name="n"/>.</summary>
    public static void Dct2<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform2<T>(input, output, n, inverse: false, normalize: false);

    /// <summary>Normalized DCT-II. The direct-current bin is scaled by an extra <c>sqrt(1/2)</c>.</summary>
    public static void Dct2Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform2<T>(input, output, n, inverse: false, normalize: true);

    /// <summary>Unnormalized inverse DCT-II.</summary>
    public static void Idct2<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform2<T>(input, output, n, inverse: true, normalize: false);

    /// <summary>Normalized inverse DCT-II.</summary>
    public static void Idct2Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform2<T>(input, output, n, inverse: true, normalize: true);

    /// <summary>Unnormalized DCT-III. This is the unnormalized inverse DCT-II.</summary>
    public static void Dct3<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Idct2<T>(input, output, n);

    /// <summary>Normalized DCT-III.</summary>
    public static void Dct3Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Idct2Norm<T>(input, output, n);

    /// <summary>Unnormalized inverse DCT-III. This is the unnormalized DCT-II.</summary>
    public static void Idct3<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Dct2<T>(input, output, n);

    /// <summary>Normalized inverse DCT-III.</summary>
    public static void Idct3Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Dct2Norm<T>(input, output, n);

    /// <summary>Unnormalized DCT-IV. The unnormalized inverse is the same transform.</summary>
    public static void Dct4<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform4<T>(input, output, n, normalize: false);

    /// <summary>Normalized DCT-IV.</summary>
    public static void Dct4Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform4<T>(input, output, n, normalize: true);

    /// <summary>Unnormalized inverse DCT-IV.</summary>
    public static void Idct4<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Dct4<T>(input, output, n);

    /// <summary>Normalized inverse DCT-IV.</summary>
    public static void Idct4Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Dct4Norm<T>(input, output, n);

    /// <summary>Unnormalized DCT-I. <paramref name="n"/> must be at least 2 and at most 512.</summary>
    public static void Dct1<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform1<T>(input, output, n, normalize: false);

    /// <summary>Normalized DCT-I.</summary>
    public static void Dct1Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform1<T>(input, output, n, normalize: true);

    /// <summary>Unnormalized inverse DCT-I. The inverse equals the forward transform.</summary>
    public static void Idct1<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform1<T>(input, output, n, normalize: false);

    /// <summary>Normalized inverse DCT-I.</summary>
    public static void Idct1Norm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => Transform1<T>(input, output, n, normalize: true);

    static void Transform1<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        ElementKind.Check<T>();
        if (n < 2)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be at least 2.");
        if (n > MatrixLimit)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be at most 512.");
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");
        if (input.Length < n || input.Length % n != 0)
            throw new ArgumentException("Length must be a whole number of rows.", nameof(input));
        if (output.Length < input.Length)
            throw new ArgumentException("Need " + input.Length.ToString() + " output samples.", nameof(output));
        int rows = input.Length / n;

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wideIn = Narrow.Load(input);
            using var wideOut = new CudaBuffer<float>(input.Length);
            DspLaunch.Dct1(4, wideIn.DevicePointer, wideOut.DevicePointer, n, rows, normalize);
            Narrow.Store(wideOut, output, input.Length);
            return;
        }

        DspLaunch.Dct1(ElementKind.ComputeWidth<T>(), input.DevicePointer, output.DevicePointer, n, rows, normalize);
    }

    /// <summary>Unnormalized MDCT. <paramref name="input"/> holds <c>2n</c> samples per row and <paramref name="output"/> receives <c>n</c>.</summary>
    public static void Mdct<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => TransformMdct<T>(input, output, n, inverse: false, normalize: false);

    /// <summary>Normalized MDCT.</summary>
    public static void MdctNorm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => TransformMdct<T>(input, output, n, inverse: false, normalize: true);

    /// <summary>Unnormalized inverse MDCT. <paramref name="output"/> receives <c>2n</c> samples per row.</summary>
    public static void Imdct<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => TransformMdct<T>(input, output, n, inverse: true, normalize: false);

    /// <summary>Normalized inverse MDCT.</summary>
    public static void ImdctNorm<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
        => TransformMdct<T>(input, output, n, inverse: true, normalize: true);

    static void Transform2<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n, bool inverse, bool normalize) where T : unmanaged
    {
        int rows = RequireSquare<T>(input, output, n);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wideIn = Narrow.Load(input);
            using var wideOut = new CudaBuffer<float>(input.Length);
            RunDct2(4, wideIn.DevicePointer, wideOut.DevicePointer, n, rows, inverse, normalize);
            Narrow.Store(wideOut, output, input.Length);
            return;
        }

        RunDct2(ElementKind.ComputeWidth<T>(), input.DevicePointer, output.DevicePointer, n, rows, inverse, normalize);
    }

    static void Transform4<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        int rows = RequireSquare<T>(input, output, n);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wideIn = Narrow.Load(input);
            using var wideOut = new CudaBuffer<float>(input.Length);
            RunDct4(4, wideIn.DevicePointer, wideOut.DevicePointer, n, rows, normalize);
            Narrow.Store(wideOut, output, input.Length);
            return;
        }

        RunDct4(ElementKind.ComputeWidth<T>(), input.DevicePointer, output.DevicePointer, n, rows, normalize);
    }

    static void TransformMdct<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n, bool inverse, bool normalize) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireLength(n);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");
        int span = checked(n * 2);
        if (input.Length % (inverse ? n : span) != 0)
            throw new ArgumentException("Length must be a whole number of rows.", nameof(input));
        int rows = inverse ? input.Length / n : input.Length / span;
        int inCount = inverse ? rows * n : rows * span;
        int outCount = inverse ? rows * span : rows * n;
        if (input.Length < inCount || output.Length < outCount)
            throw new ArgumentException("Buffer is shorter than the transform.", nameof(output));

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var wideIn = Narrow.Load(input);
            using var wideOut = new CudaBuffer<float>(outCount);
            RunMdct(4, wideIn.DevicePointer, wideOut.DevicePointer, n, rows, inverse, normalize);
            Narrow.Store(wideOut, output, outCount);
            return;
        }

        RunMdct(ElementKind.ComputeWidth<T>(), input.DevicePointer, output.DevicePointer, n, rows, inverse, normalize);
    }

    static void RunDct2(int width, ulong input, ulong output, int n, int rows, bool inverse, bool normalize)
    {
        if (UseMatrix(n))
            DspLaunch.Gemv(width, Matrix(width, n, inverse ? 11 : 10), input, output, n, rows);
        else if (!inverse)
        {
            int count = rows * n;
            ulong real = DriverSession.Alloc((ulong)count * (ulong)width);
            ulong imag = DriverSession.Alloc((ulong)count * (ulong)width);
            try
            {
                DspLaunch.PackDct2(width, input, real, n, rows);
                DriverSession.Memset(imag, (ulong)count * (ulong)width, 0);
                FftEngine.Complex(width, real, imag, n, rows, inverse: false);
                ulong cosine = Trig(width, n, 1, sine: false);
                ulong sine = Trig(width, n, 1, sine: true);
                DspLaunch.TwiddleDct2(width, real, imag, cosine, sine, output, n, rows);
            }
            finally
            {
                DriverSession.Free(real);
                DriverSession.Free(imag);
            }
        }
        else
        {
            int count = rows * n;
            ulong real = DriverSession.Alloc((ulong)count * (ulong)width);
            ulong imag = DriverSession.Alloc((ulong)count * (ulong)width);
            try
            {
                ulong cosine = Trig(width, n, 1, sine: false);
                ulong sine = Trig(width, n, 1, sine: true);
                DspLaunch.InverseDct2Pre(width, input, real, imag, cosine, sine, n, rows);
                FftEngine.Complex(width, real, imag, n, rows, inverse: true, normalize: false);
                DspLaunch.InverseDct2Unpack(width, real, output, n, rows);
            }
            finally
            {
                DriverSession.Free(real);
                DriverSession.Free(imag);
            }
        }

        if (!normalize)
            return;
        if (!inverse)
            DspLaunch.Dct2Norm(width, output, n, rows, Math.Sqrt(0.5 / n), Math.Sqrt(0.5));
        else
            DspLaunch.InverseDct2Norm(width, output, input, n, rows, Math.Sqrt(0.5 / n), 1.0 / Math.Sqrt(n));
    }

    static void RunDct4(int width, ulong input, ulong output, int n, int rows, bool normalize)
    {
        if (UseMatrix(n))
            DspLaunch.Gemv(width, Matrix(width, n, 12), input, output, n, rows);
        else
        {
            int halfCount = rows * (n / 2);
            ulong real = DriverSession.Alloc((ulong)halfCount * (ulong)width);
            ulong imag = DriverSession.Alloc((ulong)halfCount * (ulong)width);
            try
            {
                ulong preCos = Trig(width, n, 2, sine: false);
                ulong preSin = Trig(width, n, 2, sine: true);
                ulong postCos = Trig(width, n, 3, sine: false);
                ulong postSin = Trig(width, n, 3, sine: true);
                DspLaunch.Dct4Pre(width, input, real, imag, preCos, preSin, n, rows);
                FftEngine.Complex(width, real, imag, n / 2, rows, inverse: false);
                DspLaunch.Dct4Post(width, real, imag, postCos, postSin, output, n, rows);
            }
            finally
            {
                DriverSession.Free(real);
                DriverSession.Free(imag);
            }
        }

        if (normalize)
            Ptx.Scale(width, output, output, 0.5 * Math.Sqrt(2.0 / n), rows * n);
    }

    static void RunMdct(int width, ulong input, ulong output, int n, int rows, bool inverse, bool normalize)
    {
        int count = rows * n;
        if (inverse && n == 1)
        {
            // MdctFp32 inverse loops stop at n/2, so n = 1 stores nothing.
            DriverSession.Memset(output, (ulong)(count * 2) * (ulong)width, 0);
            return;
        }

        ulong temp = DriverSession.Alloc((ulong)count * (ulong)width);
        try
        {
            if (!inverse)
            {
                DspLaunch.MdctPre(width, input, temp, n, rows);
                RunDct4(width, temp, output, n, rows, normalize: false);
                if (normalize)
                    Ptx.Scale(width, output, output, 1.0 / (2.0 * Math.Sqrt(2.0 * n)), count);
            }
            else
            {
                RunDct4(width, input, temp, n, rows, normalize: false);
                DspLaunch.MdctPost(width, temp, output, n, rows);
                if (normalize)
                    Ptx.Scale(width, output, output, 1.0 / Math.Sqrt(2.0 * n), count * 2);
            }
        }
        finally
        {
            DriverSession.Free(temp);
        }
    }

    static bool UseMatrix(int n) => n == 1 || (n > 1 && !n.IsPowerOf2);

    static int RequireSquare<T>(CudaBuffer<T> input, CudaBuffer<T> output, int n) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireLength(n);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(input, output))
            throw new ArgumentException("Input and output must be distinct.");
        if (input.Length < n || input.Length % n != 0)
            throw new ArgumentException("Length must be a whole number of rows.", nameof(input));
        if (output.Length < input.Length)
            throw new ArgumentException("Need " + input.Length.ToString() + " output samples.", nameof(output));
        return input.Length / n;
    }

    static void RequireLength(int n)
    {
        if (n < 1)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be positive.");
        if (n > MatrixLimit && !n.IsPowerOf2)
            throw new ArgumentException("A length above 512 must be a power of two.", nameof(n));
    }

    static readonly Dictionary<(int Width, int N, int Kind), CudaBuffer<float>> FloatCache = new();
    static readonly Dictionary<(int Width, int N, int Kind), CudaBuffer<double>> DoubleCache = new();

    static ulong Matrix(int width, int n, int kind)
    {
        var key = (width, n, kind);
        if (Cached(width, key, out ulong cached))
            return cached;
        var host = new double[n * n];
        if (kind == 12)
        {
            for (int row = 0; row < n; row++)
            {
                for (int col = 0; col < n; col++)
                    host[row * n + col] = 2.0 * Math.Cos(Math.PI * (2 * row + 1) * (2 * col + 1) / (4.0 * n));
            }
        }
        else
        {
            bool inverse = kind == 11;
            for (int row = 0; row < n; row++)
            {
                for (int col = 0; col < n; col++)
                {
                    host[row * n + col] = inverse && col == 0
                        ? 1.0
                        : inverse
                            ? 2.0 * Math.Cos(Math.PI * (2 * row + 1) * col / (2.0 * n))
                            : 2.0 * Math.Cos(Math.PI * (2 * col + 1) * row / (2.0 * n));
                }
            }
        }

        return Upload(width, key, host);
    }

    static ulong Trig(int width, int n, int kind, bool sine)
    {
        var key = (width, n, 100 * kind + (sine ? 1 : 0));
        if (Cached(width, key, out ulong cached))
            return cached;
        int length = kind == 1 ? n : n / 2;
        var host = new double[length];
        for (int i = 0; i < length; i++)
        {
            double angle = kind switch
            {
                1 => Math.PI * i / (2.0 * n),
                2 => Math.PI * i / n,
                _ => Math.PI * (i + 0.25) / n
            };
            host[i] = sine ? Math.Sin(angle) : Math.Cos(angle);
        }

        return Upload(width, key, host);
    }

    static bool Cached(int width, (int Width, int N, int Kind) key, out ulong pointer)
    {
        if (width == 8 && DoubleCache.TryGetValue(key, out CudaBuffer<double>? wide))
        {
            pointer = wide.DevicePointer;
            return true;
        }

        if (width != 8 && FloatCache.TryGetValue(key, out CudaBuffer<float>? narrow))
        {
            pointer = narrow.DevicePointer;
            return true;
        }

        pointer = 0;
        return false;
    }

    static ulong Upload(int width, (int Width, int N, int Kind) key, double[] host)
    {
        if (width == 8)
        {
            if (DoubleCache.TryGetValue(key, out CudaBuffer<double>? cached))
                return cached.DevicePointer;
            var buffer = new CudaBuffer<double>(host.Length);
            buffer.Upload(host);
            DoubleCache.Add(key, buffer);
            return buffer.DevicePointer;
        }

        if (FloatCache.TryGetValue(key, out CudaBuffer<float>? narrowCached))
            return narrowCached.DevicePointer;
        var narrowHost = new float[host.Length];
        for (int i = 0; i < host.Length; i++)
            narrowHost[i] = (float)host[i];
        var narrow = new CudaBuffer<float>(narrowHost.Length);
        narrow.Upload(narrowHost);
        FloatCache.Add(key, narrow);
        return narrow.DevicePointer;
    }
}

using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>
/// DCT-I, DCT-II, DCT-III, DCT-IV, and MDCT kept in device memory.
/// </summary>
/// <remarks>
/// <para>
/// The element type is <see cref="float"/> or <see cref="double"/>. Power-of-two lengths above 1 use the FFT.
/// Every other length up to 512 uses the cosine matrix. DCT-III is DCT-II with the forward and inverse swapped.
/// DCT-IV is its own unnormalized inverse. An MDCT of length <c>n</c> reads <c>2n</c> samples and writes <c>n</c>.
/// </para>
/// <para>
/// A length that is not a power of two and is above 512 throws <see cref="ArgumentException"/>.
/// DCT-I accepts lengths from 2 through 512. Double requires <c>shaderFloat64</c>.
/// </para>
/// </remarks>
public static class VulkanDct
{
    const int MatrixLimit = 512;
    const int KindDct2 = 10;
    const int KindIdct2 = 11;
    const int KindDct4 = 12;
    const int KindDct1 = 13;
    const int KindDct1Norm = 14;

    static readonly Dictionary<(int Width, int N, int Kind), VulkanBuffer<float>> FloatCache = new();
    static readonly Dictionary<(int Width, int N, int Kind), VulkanBuffer<double>> DoubleCache = new();

    /// <summary>Unnormalized DCT-II. <paramref name="input"/> length must be a multiple of <paramref name="n"/>.</summary>
    public static void Dct2<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform2(input, output, n, inverse: false, normalize: false);

    /// <summary>Normalized DCT-II. The direct-current bin is scaled by an extra <c>sqrt(1/2)</c>.</summary>
    public static void Dct2Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform2(input, output, n, inverse: false, normalize: true);

    /// <summary>Unnormalized inverse DCT-II.</summary>
    public static void Idct2<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform2(input, output, n, inverse: true, normalize: false);

    /// <summary>Normalized inverse DCT-II.</summary>
    public static void Idct2Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform2(input, output, n, inverse: true, normalize: true);

    /// <summary>Unnormalized DCT-III. This is the unnormalized inverse DCT-II.</summary>
    public static void Dct3<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Idct2(input, output, n);

    /// <summary>Normalized DCT-III.</summary>
    public static void Dct3Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Idct2Norm(input, output, n);

    /// <summary>Unnormalized inverse DCT-III. This is the unnormalized DCT-II.</summary>
    public static void Idct3<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Dct2(input, output, n);

    /// <summary>Normalized inverse DCT-III.</summary>
    public static void Idct3Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Dct2Norm(input, output, n);

    /// <summary>Unnormalized DCT-IV. The unnormalized inverse is the same transform.</summary>
    public static void Dct4<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform4(input, output, n, normalize: false);

    /// <summary>Normalized DCT-IV.</summary>
    public static void Dct4Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform4(input, output, n, normalize: true);

    /// <summary>Unnormalized inverse DCT-IV.</summary>
    public static void Idct4<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Dct4(input, output, n);

    /// <summary>Normalized inverse DCT-IV.</summary>
    public static void Idct4Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Dct4Norm(input, output, n);

    /// <summary>Unnormalized DCT-I. <paramref name="n"/> must be at least 2 and at most 512.</summary>
    public static void Dct1<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform1(input, output, n, normalize: false);

    /// <summary>Normalized DCT-I.</summary>
    public static void Dct1Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform1(input, output, n, normalize: true);

    /// <summary>Unnormalized inverse DCT-I. The inverse equals the forward transform.</summary>
    public static void Idct1<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform1(input, output, n, normalize: false);

    /// <summary>Normalized inverse DCT-I.</summary>
    public static void Idct1Norm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => Transform1(input, output, n, normalize: true);

    /// <summary>Unnormalized MDCT. <paramref name="input"/> holds <c>2n</c> samples per row and <paramref name="output"/> receives <c>n</c>.</summary>
    public static void Mdct<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => TransformMdct(input, output, n, inverse: false, normalize: false);

    /// <summary>Normalized MDCT.</summary>
    public static void MdctNorm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => TransformMdct(input, output, n, inverse: false, normalize: true);

    /// <summary>Unnormalized inverse MDCT. <paramref name="output"/> receives <c>2n</c> samples per row.</summary>
    public static void Imdct<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => TransformMdct(input, output, n, inverse: true, normalize: false);

    /// <summary>Normalized inverse MDCT.</summary>
    public static void ImdctNorm<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n) where T : unmanaged
        => TransformMdct(input, output, n, inverse: true, normalize: true);

    static void Transform1<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        Element.Width<T>();
        if (n < 2)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be at least 2.");
        if (n > MatrixLimit)
            throw new ArgumentOutOfRangeException(nameof(n), "Length must be at most 512.");
        int rows = RequireSquare(input, output, n, checkedPower: false);
        using var lease = Session.Lease.Open();
        Gemv(Table(input.Handle.Width, n, normalize ? KindDct1Norm : KindDct1), input.Handle, output.Handle, n, rows * n);
    }

    static void Transform2<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool inverse, bool normalize) where T : unmanaged
    {
        int rows = RequireSquare(input, output, n, checkedPower: true);
        using var lease = Session.Lease.Open();
        RunDct2(input.Handle, output.Handle, n, rows, inverse, normalize);
    }

    static void Transform4<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool normalize) where T : unmanaged
    {
        int rows = RequireSquare(input, output, n, checkedPower: true);
        using var lease = Session.Lease.Open();
        RunDct4(input.Handle, output.Handle, n, rows, normalize);
    }

    static void TransformMdct<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool inverse, bool normalize) where T : unmanaged
    {
        Element.Width<T>();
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

        using var lease = Session.Lease.Open();
        if (inverse && n == 1)
        {
            Session.Clear(output.Handle, 0, outCount);
            return;
        }

        using var temp = new VulkanBuffer<T>(rows * n);
        if (!inverse)
        {
            Dispatch(input.Handle.Width, "mdct_pre", rows * n, new PushConstants { A = (uint)n, B = (uint)(rows * n) }, input.Handle, temp.Handle);
            RunDct4(temp.Handle, output.Handle, n, rows, normalize: false);
            if (normalize)
                Session.Scale(output.Handle, output.Handle, 1.0 / (2.0 * Math.Sqrt(2.0 * n)), rows * n);
        }
        else
        {
            RunDct4(input.Handle, temp.Handle, n, rows, normalize: false);
            Dispatch(temp.Handle.Width, "mdct_post", outCount, new PushConstants { A = (uint)n, B = (uint)outCount }, temp.Handle, output.Handle);
            if (normalize)
                Session.Scale(output.Handle, output.Handle, 1.0 / Math.Sqrt(2.0 * n), outCount);
        }
    }

    static void RunDct2(GpuBuffer input, GpuBuffer output, int n, int rows, bool inverse, bool normalize)
    {
        int width = input.Width;
        int count = rows * n;
        if (UseMatrix(n))
            Gemv(Table(width, n, inverse ? KindIdct2 : KindDct2), input, output, n, count);
        else if (!inverse)
        {
            FftPlan.Require(n, width);
            using var real = new Scratch(width, count);
            using var imag = new Scratch(width, count);
            int packed = rows * (n / 2);
            Dispatch(width, "dct2_pack", packed, new PushConstants { A = (uint)n, B = (uint)packed }, input, real.Handle);
            Session.Clear(imag.Handle, 0, count);
            FftPlan.Complex(real.Handle, imag.Handle, n, rows, inverse: false);
            Dispatch(
                width,
                "dct2_twiddle",
                count,
                new PushConstants { A = (uint)n, B = (uint)count },
                real.Handle,
                imag.Handle,
                Trig(width, n, 1, sine: false),
                Trig(width, n, 1, sine: true),
                output);
        }
        else
        {
            FftPlan.Require(n, width);
            using var real = new Scratch(width, count);
            using var imag = new Scratch(width, count);
            Dispatch(
                width,
                "dct2_inv_pre",
                count,
                new PushConstants { A = (uint)n, B = (uint)count },
                input,
                real.Handle,
                imag.Handle,
                Trig(width, n, 1, sine: false),
                Trig(width, n, 1, sine: true));
            FftPlan.Complex(real.Handle, imag.Handle, n, rows, inverse: true, normalize: false);
            int packed = rows * (n / 2);
            Dispatch(width, "dct2_inv_unpack", packed, new PushConstants { A = (uint)n, B = (uint)packed }, real.Handle, output);
        }

        if (!normalize)
            return;
        if (!inverse)
            Dct2Norm(output, n, count, Math.Sqrt(0.5 / n), Math.Sqrt(0.5));
        else
            InverseDct2Norm(output, input, n, count, Math.Sqrt(0.5 / n), 1.0 / Math.Sqrt(n));
    }

    static void RunDct4(GpuBuffer input, GpuBuffer output, int n, int rows, bool normalize)
    {
        int width = input.Width;
        int count = rows * n;
        if (UseMatrix(n))
            Gemv(Table(width, n, KindDct4), input, output, n, count);
        else
        {
            int half = n / 2;
            if (half > 1)
                FftPlan.Require(half, width);
            int halfCount = rows * half;
            using var real = new Scratch(width, halfCount);
            using var imag = new Scratch(width, halfCount);
            Dispatch(
                width,
                "dct4_pre",
                halfCount,
                new PushConstants { A = (uint)n, B = (uint)halfCount },
                input,
                real.Handle,
                imag.Handle,
                Trig(width, n, 2, sine: false),
                Trig(width, n, 2, sine: true));
            FftPlan.Complex(real.Handle, imag.Handle, half, rows, inverse: false);
            Dispatch(
                width,
                "dct4_post",
                count,
                new PushConstants { A = (uint)n, B = (uint)count },
                real.Handle,
                imag.Handle,
                Trig(width, n, 3, sine: false),
                Trig(width, n, 3, sine: true),
                output);
        }

        if (normalize)
            Session.Scale(output, output, 0.5 * Math.Sqrt(2.0 / n), count);
    }

    static void Dct2Norm(GpuBuffer data, int n, int count, double scale, double dc)
    {
        PushConstants push = data.Width == 8
            ? Wide(n, count, scale, dc)
            : new PushConstants
            {
                A = (uint)n,
                B = (uint)count,
                C = BitConverter.SingleToUInt32Bits((float)scale),
                D = BitConverter.SingleToUInt32Bits((float)dc)
            };
        Dispatch(data.Width, "dct2_norm", count, push, data);
    }

    static void InverseDct2Norm(GpuBuffer data, GpuBuffer source, int n, int count, double norm, double norm0)
    {
        PushConstants push = data.Width == 8
            ? Wide(n, count, norm, norm0)
            : new PushConstants
            {
                A = (uint)n,
                B = (uint)count,
                C = BitConverter.SingleToUInt32Bits((float)norm),
                D = BitConverter.SingleToUInt32Bits((float)norm0)
            };
        Dispatch(data.Width, "dct_inv_norm", count, push, data, source);
    }

    static PushConstants Wide(int n, int count, double first, double second)
    {
        Session.Split(first, out uint flo, out uint fhi);
        Session.Split(second, out uint slo, out uint shi);
        return new PushConstants { A = (uint)n, B = (uint)count, C = flo, D = fhi, E = slo, F = shi };
    }

    static void Gemv(GpuBuffer matrix, GpuBuffer source, GpuBuffer destination, int n, int count)
        => Dispatch(source.Width, "dct_rows", count, new PushConstants { A = (uint)n, B = (uint)count }, matrix, source, destination);

    static void Dispatch(int width, string shader, int count, PushConstants push, params GpuBuffer[] buffers)
        => Session.Dispatch(Session.Named(width, shader), Session.Groups(count), push, buffers);

    sealed class Scratch : IDisposable
    {
        readonly IDisposable _owner;

        internal Scratch(int width, int length)
        {
            if (width == 8)
            {
                var buffer = new VulkanBuffer<double>(length);
                _owner = buffer;
                Handle = buffer.Handle;
            }
            else
            {
                var buffer = new VulkanBuffer<float>(length);
                _owner = buffer;
                Handle = buffer.Handle;
            }
        }

        internal GpuBuffer Handle { get; }

        public void Dispose() => _owner.Dispose();
    }

    static bool UseMatrix(int n) => n == 1 || (n > 1 && !n.IsPowerOf2);

    static int RequireSquare<T>(VulkanBuffer<T> input, VulkanBuffer<T> output, int n, bool checkedPower) where T : unmanaged
    {
        Element.Width<T>();
        if (checkedPower)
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

    static GpuBuffer Table(int width, int n, int kind)
    {
        var key = (width, n, kind);
        if (width == 8 && DoubleCache.TryGetValue(key, out VulkanBuffer<double>? wide))
            return wide.Handle;
        if (width != 8 && FloatCache.TryGetValue(key, out VulkanBuffer<float>? narrow))
            return narrow.Handle;

        double[] host = kind is KindDct1 or KindDct1Norm ? Dct1Matrix(n, kind == KindDct1Norm) : CosineMatrix(n, kind);
        return Upload(width, key, host);
    }

    static GpuBuffer Trig(int width, int n, int kind, bool sine)
    {
        int code = 100 * kind + (sine ? 1 : 0);
        var key = (width, n, code);
        if (width == 8 && DoubleCache.TryGetValue(key, out VulkanBuffer<double>? wide))
            return wide.Handle;
        if (width != 8 && FloatCache.TryGetValue(key, out VulkanBuffer<float>? narrow))
            return narrow.Handle;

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

    static double[] CosineMatrix(int n, int kind)
    {
        var host = new double[n * n];
        if (kind == KindDct4)
        {
            for (int row = 0; row < n; row++)
            {
                for (int col = 0; col < n; col++)
                    host[row * n + col] = 2.0 * Math.Cos(Math.PI * (2 * row + 1) * (2 * col + 1) / (4.0 * n));
            }

            return host;
        }

        bool inverse = kind == KindIdct2;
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

        return host;
    }

    static double[] Dct1Matrix(int n, bool normalize)
    {
        double norm0 = 0.5 * Math.Sqrt(1.0 / (n - 1));
        double norm = norm0 * Math.Sqrt(2.0);
        double root = Math.Sqrt(2.0);
        var host = new double[n * n];
        for (int row = 0; row < n; row++)
        {
            bool outer = row == 0 || row == n - 1;
            double rowScale = outer ? norm0 : norm;
            double edge = normalize ? root * rowScale : 1.0;
            double sign = (row & 1) == 0 ? 1.0 : -1.0;
            host[row * n] = edge;
            host[row * n + n - 1] = sign * edge;
            double middle = normalize ? rowScale : 1.0;
            for (int col = 1; col < n - 1; col++)
                host[row * n + col] = 2.0 * Math.Cos(Math.PI * col * row / (n - 1)) * middle;
        }

        return host;
    }

    static GpuBuffer Upload(int width, (int Width, int N, int Kind) key, double[] host)
    {
        if (width == 8)
        {
            var buffer = new VulkanBuffer<double>(host.Length);
            buffer.Upload(host);
            DoubleCache.Add(key, buffer);
            return buffer.Handle;
        }

        var narrowHost = new float[host.Length];
        for (int i = 0; i < host.Length; i++)
            narrowHost[i] = (float)host[i];
        var narrow = new VulkanBuffer<float>(narrowHost.Length);
        narrow.Upload(narrowHost);
        FloatCache.Add(key, narrow);
        return narrow.Handle;
    }
}

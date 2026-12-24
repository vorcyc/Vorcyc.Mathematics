using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Power-of-two FFTs kept in device memory.
/// </summary>
/// <remarks>
/// <para>
/// The element type is <see cref="float"/>, <see cref="double"/>, <see cref="Half"/>, or <see cref="BFloat16"/>.
/// Float and double are computed at that width. Half and bfloat16 are stored at 16 bits, computed in float, and rounded back, ties to even.
/// Bfloat16 requires compute capability 8.0.
/// </para>
/// <para>
/// Complex forward is unnormalized with a negative exponent. Complex inverse divides by <c>n</c>.
/// Real forward writes <c>n/2+1</c> bins through a half-length complex transform. Real inverse divides by <c>n</c>.
/// Lengths that fit in shared memory use a radix-4 Stockham transform. Longer lengths use a four-step factorization,
/// through 2^24 in float and 2^22 in double.
/// </para>
/// <para>
/// <c>n == 1</c> is the identity. Batch layout is row-major. Calls are serialized on one driver context and do not read <c>ComputingContext</c>.
/// </para>
/// </remarks>
public static class CudaFft
{
    /// <summary>In-place unnormalized complex forward transform of one row. <c>n == 1</c> is the identity.</summary>
    public static void ComplexForward<T>(CudaBuffer<T> real, CudaBuffer<T> imag, int n) where T : unmanaged
        => ComplexForward(real, imag, n, batch: 1);

    /// <summary>In-place unnormalized complex forward transform. Each row has length <paramref name="n"/>, stored contiguously. <c>n == 1</c> is the identity.</summary>
    public static void ComplexForward<T>(CudaBuffer<T> real, CudaBuffer<T> imag, int n, int batch) where T : unmanaged
        => ExecuteComplex(real, imag, n, batch, inverse: false);

    /// <summary>In-place complex inverse of one row, divided by <paramref name="n"/>. <c>n == 1</c> is the identity.</summary>
    public static void ComplexInverse<T>(CudaBuffer<T> real, CudaBuffer<T> imag, int n) where T : unmanaged
        => ComplexInverse(real, imag, n, batch: 1);

    /// <summary>In-place complex inverse of contiguous rows, each divided by <paramref name="n"/>. <c>n == 1</c> is the identity.</summary>
    public static void ComplexInverse<T>(CudaBuffer<T> real, CudaBuffer<T> imag, int n, int batch) where T : unmanaged
        => ExecuteComplex(real, imag, n, batch, inverse: true);

    /// <summary>
    /// Unnormalized real forward transform. Rows are contiguous. <paramref name="input"/> has <c>n * batch</c> samples and is not written.
    /// <paramref name="real"/> and <paramref name="imag"/> receive <c>(n/2+1) * batch</c> bins. <c>n == 1</c> is the identity.
    /// </summary>
    public static void RealForward<T>(CudaBuffer<T> input, CudaBuffer<T> real, CudaBuffer<T> imag, int n, int batch) where T : unmanaged
    {
        ElementKind.Check<T>();
        PowerOfTwo.Require(n, nameof(n));
        FftEngine.RequireFactorable(ElementKind.ComputeWidth<T>(), Math.Max(n / 2, 1));
        int full = Product(n, batch, nameof(batch));
        int spectrum = Product(n / 2 + 1, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (ReferenceEquals(real, imag) || ReferenceEquals(input, real) || ReferenceEquals(input, imag))
            throw new ArgumentException("Input, real, and imaginary buffers must be distinct.");
        RequireLength(input, full, nameof(input));
        RequireLength(real, spectrum, nameof(real));
        RequireLength(imag, spectrum, nameof(imag));

        using var session = DriverSession.Open();
        Gate<T>();
        if (!ElementKind.IsNarrow<T>())
        {
            FftEngine.RealForward(ElementKind.ComputeWidth<T>(), input.DevicePointer, real.DevicePointer, imag.DevicePointer, n, batch);
            return;
        }

        using var inputWide = new CudaBuffer<float>(full);
        using var realWide = new CudaBuffer<float>(spectrum);
        using var imagWide = new CudaBuffer<float>(spectrum);
        Widen<T>(input.DevicePointer, inputWide.DevicePointer, full);
        FftEngine.RealForward(4, inputWide.DevicePointer, realWide.DevicePointer, imagWide.DevicePointer, n, batch);
        Narrow<T>(realWide.DevicePointer, real.DevicePointer, spectrum);
        Narrow<T>(imagWide.DevicePointer, imag.DevicePointer, spectrum);
    }

    /// <summary>
    /// Real inverse of contiguous rows, divided by <paramref name="n"/>. <paramref name="real"/> and <paramref name="imag"/> hold <c>(n/2+1) * batch</c> bins and are not written.
    /// <paramref name="output"/> receives <c>n * batch</c> samples. <c>n == 1</c> is the identity.
    /// </summary>
    public static void RealInverse<T>(CudaBuffer<T> real, CudaBuffer<T> imag, CudaBuffer<T> output, int n, int batch) where T : unmanaged
    {
        ElementKind.Check<T>();
        PowerOfTwo.Require(n, nameof(n));
        FftEngine.RequireFactorable(ElementKind.ComputeWidth<T>(), Math.Max(n / 2, 1));
        int full = Product(n, batch, nameof(batch));
        int spectrum = Product(n / 2 + 1, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(real, imag) || ReferenceEquals(output, real) || ReferenceEquals(output, imag))
            throw new ArgumentException("Output, real, and imaginary buffers must be distinct.");
        RequireLength(real, spectrum, nameof(real));
        RequireLength(imag, spectrum, nameof(imag));
        RequireLength(output, full, nameof(output));

        using var session = DriverSession.Open();
        Gate<T>();
        if (!ElementKind.IsNarrow<T>())
        {
            FftEngine.RealInverse(ElementKind.ComputeWidth<T>(), real.DevicePointer, imag.DevicePointer, output.DevicePointer, n, batch);
            return;
        }

        using var realWide = new CudaBuffer<float>(spectrum);
        using var imagWide = new CudaBuffer<float>(spectrum);
        using var outputWide = new CudaBuffer<float>(full);
        Widen<T>(real.DevicePointer, realWide.DevicePointer, spectrum);
        Widen<T>(imag.DevicePointer, imagWide.DevicePointer, spectrum);
        FftEngine.RealInverse(4, realWide.DevicePointer, imagWide.DevicePointer, outputWide.DevicePointer, n, batch);
        Narrow<T>(outputWide.DevicePointer, output.DevicePointer, full);
    }

    static void ExecuteComplex<T>(CudaBuffer<T> real, CudaBuffer<T> imag, int n, int batch, bool inverse) where T : unmanaged
    {
        ElementKind.Check<T>();
        PowerOfTwo.Require(n, nameof(n));
        FftEngine.RequireFactorable(ElementKind.ComputeWidth<T>(), n);
        int count = Product(n, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (ReferenceEquals(real, imag))
            throw new ArgumentException("Real and imaginary buffers must be distinct.", nameof(imag));
        RequireLength(real, count, nameof(real));
        RequireLength(imag, count, nameof(imag));

        using var session = DriverSession.Open();
        Gate<T>();
        if (!ElementKind.IsNarrow<T>())
        {
            FftEngine.Complex(ElementKind.ComputeWidth<T>(), real.DevicePointer, imag.DevicePointer, n, batch, inverse);
            return;
        }

        using var realWide = new CudaBuffer<float>(count);
        using var imagWide = new CudaBuffer<float>(count);
        Widen<T>(real.DevicePointer, realWide.DevicePointer, count);
        Widen<T>(imag.DevicePointer, imagWide.DevicePointer, count);
        FftEngine.Complex(4, realWide.DevicePointer, imagWide.DevicePointer, n, batch, inverse);
        Narrow<T>(realWide.DevicePointer, real.DevicePointer, count);
        Narrow<T>(imagWide.DevicePointer, imag.DevicePointer, count);
    }

    static void Gate<T>() where T : unmanaged
    {
        if (ElementKind.IsBFloat<T>())
            DriverSession.EnsureBf16();
    }

    static void Widen<T>(ulong source, ulong destination, int count) where T : unmanaged
    {
        if (typeof(T) == typeof(BFloat16))
            Ptx.WidenBFloat(source, destination, count);
        else
            Ptx.WidenHalf(source, destination, count);
    }

    static void Narrow<T>(ulong source, ulong destination, int count) where T : unmanaged
    {
        if (typeof(T) == typeof(BFloat16))
            Ptx.NarrowBFloat(source, destination, count);
        else
            Ptx.NarrowHalf(source, destination, count);
    }

    static int Product(int length, int batch, string name)
    {
        if (batch < 1)
            throw new ArgumentOutOfRangeException(name, "Batch must be positive.");
        if (length > int.MaxValue / batch)
            throw new ArgumentOutOfRangeException(name, "Count exceeds the addressable range.");
        return length * batch;
    }

    static void RequireLength<T>(CudaBuffer<T> buffer, int needed, string name) where T : unmanaged
    {
        if (buffer.Length < needed)
            throw new ArgumentException("Need " + needed.ToString() + " elements.", name);
    }
}

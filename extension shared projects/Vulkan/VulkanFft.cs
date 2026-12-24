using Vorcyc.Mathematics.Extensions.Vulkan.Internal;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Power-of-two FFTs kept in device memory.</summary>
/// <remarks>
/// <para>
/// The element type is <see cref="float"/> or <see cref="double"/>. Complex forward is unnormalized with a negative exponent.
/// Complex inverse divides by <c>n</c>. Real forward writes <c>n/2+1</c> bins through a half-length complex transform. Real inverse divides by <c>n</c>.
/// Lengths that fit in the device tile use a radix-4 Stockham transform. Longer lengths use a four-step factorization, through <c>tile * tile</c>.
/// Float tiles are 512, 1024, 2048, or 4096. Double tiles are half of that for the same shared-memory budget, and the largest double cap is 2^22.
/// Double requires <c>shaderFloat64</c>. Without it, float transforms still run and a double buffer throws <see cref="VulkanException"/>.
/// </para>
/// <para>
/// <c>n == 1</c> is the identity. Batch layout is row-major. Calls are serialized on one compute queue and do not read <c>ComputingContext</c>.
/// </para>
/// </remarks>
public static class VulkanFft
{
    /// <summary>In-place unnormalized complex forward transform of one row. <c>n == 1</c> is the identity.</summary>
    public static void ComplexForward<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, int n) where T : unmanaged
        => ComplexForward(real, imag, n, batch: 1);

    /// <summary>In-place unnormalized complex forward transform. Each row has length <paramref name="n"/>. <c>n == 1</c> is the identity.</summary>
    public static void ComplexForward<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, int n, int batch) where T : unmanaged
        => Complex(real, imag, n, batch, inverse: false);

    /// <summary>In-place complex inverse of one row, divided by <paramref name="n"/>. <c>n == 1</c> is the identity.</summary>
    public static void ComplexInverse<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, int n) where T : unmanaged
        => ComplexInverse(real, imag, n, batch: 1);

    /// <summary>In-place complex inverse of contiguous rows, each divided by <paramref name="n"/>. <c>n == 1</c> is the identity.</summary>
    public static void ComplexInverse<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, int n, int batch) where T : unmanaged
        => Complex(real, imag, n, batch, inverse: true);

    /// <summary>
    /// Unnormalized real forward transform. <paramref name="input"/> has <c>n * batch</c> samples and is not written.
    /// <paramref name="real"/> and <paramref name="imag"/> receive <c>(n/2+1) * batch</c> bins.
    /// </summary>
    public static void RealForward<T>(VulkanBuffer<T> input, VulkanBuffer<T> real, VulkanBuffer<T> imag, int n, int batch) where T : unmanaged
    {
        RequirePowerOfTwo(n, nameof(n));
        int full = Product(n, batch, nameof(batch));
        int spectrum = n == 1 ? full : Product(n / 2 + 1, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (ReferenceEquals(real, imag) || ReferenceEquals(input, real) || ReferenceEquals(input, imag))
            throw new ArgumentException("Input, real, and imaginary buffers must be distinct.");
        RequireLength(input, full, nameof(input));
        RequireLength(real, spectrum, nameof(real));
        RequireLength(imag, spectrum, nameof(imag));

        using var lease = Session.Lease.Open();
        if (n > 1)
            FftPlan.Require(Math.Max(n / 2, 1), Element.Width<T>());
        FftPlan.RealForward(input.Handle, real.Handle, imag.Handle, n, batch);
    }

    /// <summary>
    /// Real inverse of contiguous rows, divided by <paramref name="n"/>.
    /// <paramref name="real"/> and <paramref name="imag"/> are not written.
    /// </summary>
    public static void RealInverse<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, VulkanBuffer<T> output, int n, int batch) where T : unmanaged
    {
        RequirePowerOfTwo(n, nameof(n));
        int full = Product(n, batch, nameof(batch));
        int spectrum = n == 1 ? full : Product(n / 2 + 1, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(real, imag) || ReferenceEquals(output, real) || ReferenceEquals(output, imag))
            throw new ArgumentException("Real, imaginary, and output buffers must be distinct.");
        RequireLength(real, spectrum, nameof(real));
        RequireLength(imag, spectrum, nameof(imag));
        RequireLength(output, full, nameof(output));

        using var lease = Session.Lease.Open();
        if (n > 1)
            FftPlan.Require(Math.Max(n / 2, 1), Element.Width<T>());
        FftPlan.RealInverse(real.Handle, imag.Handle, output.Handle, n, batch);
    }

    static void Complex<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, int n, int batch, bool inverse) where T : unmanaged
    {
        RequirePowerOfTwo(n, nameof(n));
        int count = Product(n, batch, nameof(batch));
        ArgumentNullException.ThrowIfNull(real);
        ArgumentNullException.ThrowIfNull(imag);
        if (ReferenceEquals(real, imag))
            throw new ArgumentException("Real and imaginary buffers must be distinct.");
        RequireLength(real, count, nameof(real));
        RequireLength(imag, count, nameof(imag));

        using var lease = Session.Lease.Open();
        FftPlan.Require(n, Element.Width<T>());
        FftPlan.Complex(real.Handle, imag.Handle, n, batch, inverse);
    }

    internal static void RequirePowerOfTwo(int n, string name)
    {
        if (n < 1 || (n & (n - 1)) != 0)
            throw new ArgumentOutOfRangeException(name, "Length must be a positive power of two.");
    }

    internal static int Product(int n, int batch, string name)
    {
        if (batch < 1)
            throw new ArgumentOutOfRangeException(name, "Batch must be positive.");
        try
        {
            return checked(n * batch);
        }
        catch (OverflowException)
        {
            throw new ArgumentOutOfRangeException(name, "Batch is too large.");
        }
    }

    static void RequireLength<T>(VulkanBuffer<T> buffer, int length, string name) where T : unmanaged
    {
        if (buffer.Length < length)
            throw new ArgumentException("Need " + length.ToString() + " elements.", name);
    }
}

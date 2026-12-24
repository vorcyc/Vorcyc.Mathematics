using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Elementwise and reduction kernels on device buffers of <see cref="float"/> or <see cref="double"/>.</summary>
/// <remarks>
/// Reductions combine values in workgroup shared memory. Overlap-add writes each output from the frames that cover it.
/// Float trigonometry and logarithms use the GLSL builtin. Double uses the same builtin on the value rounded to float, because SPIR-V has no float64 transcendental.
/// Calls are serialized and do not read <c>ComputingContext</c>.
/// </remarks>
public static class VulkanOps
{
    /// <summary>Writes <c>factor * source</c>.</summary>
    public static void Scale<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination, double factor) where T : unmanaged
    {
        RequirePair(source, destination);
        using var lease = Session.Lease.Open();
        Session.Scale(source.Handle, destination.Handle, factor, source.Length);
    }

    /// <summary>Writes the elementwise product.</summary>
    public static void Multiply<T>(VulkanBuffer<T> a, VulkanBuffer<T> b, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequireTriple(a, b, destination);
        using var lease = Session.Lease.Open();
        Dispatch("mul", a, a.Handle, b.Handle, destination.Handle);
    }

    /// <summary>Writes the elementwise complex product. A destination may alias an input.</summary>
    public static void ComplexMultiply<T>(
        VulkanBuffer<T> aReal, VulkanBuffer<T> aImag,
        VulkanBuffer<T> bReal, VulkanBuffer<T> bImag,
        VulkanBuffer<T> destinationReal, VulkanBuffer<T> destinationImag) where T : unmanaged
    {
        RequireSameLength(aReal, aImag, bReal, bImag, destinationReal, destinationImag);
        using var lease = Session.Lease.Open();
        Dispatch("complex_mul", aReal, aReal.Handle, aImag.Handle, bReal.Handle, bImag.Handle, destinationReal.Handle, destinationImag.Handle);
    }

    /// <summary>Writes the complex magnitude.</summary>
    public static void Magnitude<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequireTriple(real, imag, destination);
        using var lease = Session.Lease.Open();
        Dispatch("magnitude", real, real.Handle, imag.Handle, destination.Handle);
    }

    /// <summary>Writes <c>real² + imag²</c>.</summary>
    public static void Power<T>(VulkanBuffer<T> real, VulkanBuffer<T> imag, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequireTriple(real, imag, destination);
        using var lease = Session.Lease.Open();
        Dispatch("power", real, real.Handle, imag.Handle, destination.Handle);
    }

    /// <summary>Writes <c>ln(max(source, floor))</c>. <paramref name="floor"/> must be finite and positive.</summary>
    public static void Log<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination, T floor) where T : unmanaged
    {
        RequirePair(source, destination);
        double floorValue = Element.ToDouble(floor);
        if (!double.IsFinite(floorValue) || floorValue <= 0)
            throw new ArgumentOutOfRangeException(nameof(floor), "Floor must be a finite positive number.");
        using var lease = Session.Lease.Open();
        Dispatch("log", source, FloorPush(source, floorValue), source.Handle, destination.Handle);
    }

    /// <summary>Writes <c>atan2(y, x)</c>.</summary>
    public static void Atan2<T>(VulkanBuffer<T> y, VulkanBuffer<T> x, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequireTriple(y, x, destination);
        using var lease = Session.Lease.Open();
        Dispatch("atan2", y, y.Handle, x.Handle, destination.Handle);
    }

    /// <summary>Writes <c>sin(source)</c>.</summary>
    public static void Sin<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequirePair(source, destination);
        using var lease = Session.Lease.Open();
        Dispatch("sin", source, source.Handle, destination.Handle);
    }

    /// <summary>Writes <c>cos(source)</c>.</summary>
    public static void Cos<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequirePair(source, destination);
        using var lease = Session.Lease.Open();
        Dispatch("cos", source, source.Handle, destination.Handle);
    }

    /// <summary>Writes <c>magnitude * (cos(phase) + i sin(phase))</c>.</summary>
    public static void Polar<T>(VulkanBuffer<T> magnitude, VulkanBuffer<T> phase, VulkanBuffer<T> real, VulkanBuffer<T> imag) where T : unmanaged
    {
        RequireSameLength(magnitude, phase, real, imag);
        using var lease = Session.Lease.Open();
        Dispatch("polar", magnitude, magnitude.Handle, phase.Handle, real.Handle, imag.Handle);
    }

    /// <summary>Multiplies both parts of a complex buffer by one real mask.</summary>
    public static void MultiplyReal<T>(
        VulkanBuffer<T> real, VulkanBuffer<T> imag, VulkanBuffer<T> mask,
        VulkanBuffer<T> destinationReal, VulkanBuffer<T> destinationImag) where T : unmanaged
    {
        RequireSameLength(real, imag, mask, destinationReal, destinationImag);
        using var lease = Session.Lease.Open();
        Dispatch("mul_real", real, real.Handle, imag.Handle, mask.Handle, destinationReal.Handle, destinationImag.Handle);
    }

    /// <summary>Writes a phase in <c>[0, 2π)</c> from the CUDA integer hash. The same seed and index match <c>random_phase</c>.</summary>
    public static void RandomPhase<T>(VulkanBuffer<T> destination, int seed) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(destination);
        using var lease = Session.Lease.Open();
        var push = new PushConstants { A = (uint)destination.Length, B = unchecked((uint)seed) };
        Dispatch("random_phase", destination, push, destination.Handle);
    }

    /// <summary>Returns the sum of every element.</summary>
    public static T Sum<T>(VulkanBuffer<T> source) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(source);
        using var lease = Session.Lease.Open();
        return Element.FromDouble<T>(Session.Reduce(source.Handle, source.Length, maximum: false));
    }

    /// <summary>Counts elements strictly greater than <paramref name="threshold"/>.</summary>
    public static int CountAbove<T>(VulkanBuffer<T> source, T threshold) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(source);
        using var lease = Session.Lease.Open();
        int count = source.Length;
        int groups = Session.Groups(count);
        using var partial = new VulkanBuffer<T>(groups);
        int width = source.Handle.Width;
        double limit = Element.ToDouble(threshold);
        PushConstants push;
        if (width == 8)
        {
            Session.Split(limit, out uint lo, out uint hi);
            push = new PushConstants { A = (uint)count, B = lo, C = hi };
        }
        else
            push = new PushConstants { A = (uint)count, B = BitConverter.SingleToUInt32Bits((float)limit) };

        Session.Dispatch(Session.Named(width, "count_above"), groups, push, source.Handle, partial.Handle);
        long total = 0;
        if (typeof(T) == typeof(double))
        {
            var values = new double[groups];
            ((VulkanBuffer<double>)(object)partial).Download(values);
            for (int i = 0; i < groups; i++)
                total += (long)Math.Round(values[i]);
        }
        else
        {
            var values = new float[groups];
            ((VulkanBuffer<float>)(object)partial).Download(values);
            for (int i = 0; i < groups; i++)
                total += (long)Math.Round(values[i]);
        }

        return checked((int)total);
    }

    /// <summary>Returns the largest element.</summary>
    public static T Max<T>(VulkanBuffer<T> source) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(source);
        using var lease = Session.Lease.Open();
        return Element.FromDouble<T>(Session.Reduce(source.Handle, source.Length, maximum: true));
    }

    /// <summary>Writes one sum per column of a row-major matrix.</summary>
    public static void SumColumns<T>(VulkanBuffer<T> matrix, VulkanBuffer<T> destination, int rows, int columns) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(destination);
        if (rows < 1)
            throw new ArgumentOutOfRangeException(nameof(rows));
        if (columns < 1)
            throw new ArgumentOutOfRangeException(nameof(columns));
        int cells;
        try
        {
            cells = checked(rows * columns);
        }
        catch (OverflowException)
        {
            throw new ArgumentOutOfRangeException(nameof(columns), "The matrix is too large.");
        }

        if (matrix.Length < cells)
            throw new ArgumentException("Need " + cells.ToString() + " matrix elements.", nameof(matrix));
        if (destination.Length < columns)
            throw new ArgumentException("Need " + columns.ToString() + " column sums.", nameof(destination));

        using var lease = Session.Lease.Open();
        for (int done = 0; done < columns;)
        {
            int chunk = Math.Min(columns - done, Session.MaxGroups);
            Session.Dispatch(
                Session.Named(matrix.Handle.Width, "sum_columns"),
                chunk,
                new PushConstants { A = (uint)rows, B = (uint)columns, C = (uint)done },
                matrix.Handle,
                destination.Handle);
            done += chunk;
        }
    }

    /// <summary>
    /// Copies framed samples into <paramref name="frames"/> and multiplies each frame by <paramref name="window"/>.
    /// Frame <c>f</c> sample <c>s</c> reads <c>input[f * hop + s]</c>.
    /// </summary>
    public static void Unfold<T>(VulkanBuffer<T> input, VulkanBuffer<T> frames, VulkanBuffer<T> window, int frameLength, int hop, int frameCount) where T : unmanaged
    {
        int span = FrameSpan(frameLength, hop, frameCount);
        int total = checked(frameCount * frameLength);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(window);
        if (ReferenceEquals(input, frames) || ReferenceEquals(window, frames))
            throw new ArgumentException("Frames must not alias the input or the window.");
        if (input.Length < span)
            throw new ArgumentException("Need " + span.ToString() + " input elements.", nameof(input));
        if (frames.Length < total)
            throw new ArgumentException("Need " + total.ToString() + " frame elements.", nameof(frames));
        if (window.Length < frameLength)
            throw new ArgumentException("Window is shorter than the frame.", nameof(window));

        using var lease = Session.Lease.Open();
        Session.Dispatch(
            Session.Named(input.Handle.Width, "unfold"),
            Session.Groups(total),
            new PushConstants { A = (uint)frameLength, B = (uint)hop, C = (uint)total },
            input.Handle, window.Handle, frames.Handle);
    }

    /// <summary>
    /// Adds frames into <paramref name="output"/> with the given hop.
    /// Each output sample is the sum of the frame samples that land on it.
    /// Samples past that prefix are left unchanged.
    /// </summary>
    public static void OverlapAdd<T>(VulkanBuffer<T> frames, VulkanBuffer<T> output, int frameLength, int hop, int frameCount) where T : unmanaged
    {
        int span = FrameSpan(frameLength, hop, frameCount);
        int total = checked(frameCount * frameLength);
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(output);
        if (ReferenceEquals(frames, output))
            throw new ArgumentException("Frames and output must be distinct.", nameof(output));
        if (frames.Length < total)
            throw new ArgumentException("Need " + total.ToString() + " frame elements.", nameof(frames));
        if (output.Length < span)
            throw new ArgumentException("Need " + span.ToString() + " output elements.", nameof(output));

        using var lease = Session.Lease.Open();
        Session.Dispatch(
            Session.Named(frames.Handle.Width, "overlap_add"),
            Session.Groups(span),
            new PushConstants { A = (uint)frameLength, B = (uint)hop, C = (uint)frameCount, D = (uint)span },
            frames.Handle, output.Handle);
    }

    internal static void SquareRoot<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequirePair(source, destination);
        Dispatch("sqrt", source, source.Handle, destination.Handle);
    }

    static int FrameSpan(int frameLength, int hop, int frameCount)
    {
        if (frameLength < 1)
            throw new ArgumentOutOfRangeException(nameof(frameLength));
        if (hop < 1)
            throw new ArgumentOutOfRangeException(nameof(hop));
        if (frameCount < 1)
            throw new ArgumentOutOfRangeException(nameof(frameCount));
        long span = (long)(frameCount - 1) * hop + frameLength;
        if (span > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(frameCount), "The frame span is too large.");
        return (int)span;
    }

    static PushConstants FloorPush<T>(VulkanBuffer<T> source, double floor) where T : unmanaged
    {
        if (source.Handle.Width == 8)
        {
            Session.Split(floor, out uint lo, out uint hi);
            return new PushConstants { A = (uint)source.Length, B = lo, C = hi };
        }

        return new PushConstants { A = (uint)source.Length, B = BitConverter.SingleToUInt32Bits((float)floor) };
    }

    static void Dispatch<T>(string shader, VulkanBuffer<T> sized, params GpuBuffer[] buffers) where T : unmanaged
        => Dispatch(shader, sized, new PushConstants { A = (uint)sized.Length }, buffers);

    static void Dispatch<T>(string shader, VulkanBuffer<T> sized, PushConstants push, params GpuBuffer[] buffers) where T : unmanaged
        => Session.Dispatch(Session.Named(sized.Handle.Width, shader), Session.Groups(sized.Length), push, buffers);

    static void RequirePair<T>(VulkanBuffer<T> source, VulkanBuffer<T> destination) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (source.Length != destination.Length)
            throw new ArgumentException("Buffers must have the same length.");
    }

    static void RequireTriple<T>(VulkanBuffer<T> a, VulkanBuffer<T> b, VulkanBuffer<T> destination) where T : unmanaged
    {
        RequirePair(a, b);
        ArgumentNullException.ThrowIfNull(destination);
        if (a.Length != destination.Length)
            throw new ArgumentException("Buffers must have the same length.");
    }

    static void RequireSameLength<T>(params VulkanBuffer<T>[] buffers) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(buffers[0]);
        int length = buffers[0].Length;
        for (int i = 1; i < buffers.Length; i++)
        {
            ArgumentNullException.ThrowIfNull(buffers[i]);
            if (buffers[i].Length != length)
                throw new ArgumentException("Buffers must have the same length.");
        }
    }
}

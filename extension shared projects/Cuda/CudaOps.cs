using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Elementwise, reduction, framing, and overlap-add kernels on device buffers.
/// </summary>
/// <remarks>
/// The element type is <see cref="float"/>, <see cref="double"/>, <see cref="Half"/>, or <see cref="BFloat16"/>.
/// Half and bfloat16 are widened to float for the arithmetic and rounded back, ties to even. Bfloat16 requires compute capability 8.0.
/// Each call uses the whole buffer, and the buffers in one call must have the same length unless a method says otherwise.
/// <see cref="Unfold{T}"/>, <see cref="OverlapAdd{T}"/>, and <see cref="SumColumns{T}"/> use the frame layout named on the method.
/// <see cref="RandomPhase{T}"/> fills <c>[0, 2π)</c> from the seed: the same seed and index always produce the same value.
/// Calls are serialized and do not read <c>ComputingContext</c>.
/// </remarks>
public static class CudaOps
{
    /// <summary>Writes <c>factor * source</c>.</summary>
    public static void Scale<T>(CudaBuffer<T> source, CudaBuffer<T> destination, T factor) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequirePair(source, destination);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            using var output = new CudaBuffer<float>(destination.Length);
            Scale(input, output, (float)ElementKind.ToDouble(factor));
            Narrow.Store(output, destination, destination.Length);
            return;
        }

        if (typeof(T) == typeof(double))
            Ptx.Scale(8, source.DevicePointer, destination.DevicePointer, (double)(object)factor, source.Length);
        else
            Ptx.Scale(source.DevicePointer, destination.DevicePointer, (float)(object)factor, source.Length);
    }

    /// <summary>Writes the elementwise product.</summary>
    public static void Multiply<T>(CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> destination) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireTriple(a, b, destination);
        using var session = DriverSession.Open();
        if (Forward<T>(a, b, destination, out CudaBuffer<float> wideA, out CudaBuffer<float> wideB, out CudaBuffer<float> wideD))
        {
            using (wideA)
            using (wideB)
            using (wideD)
            {
                Multiply(wideA, wideB, wideD);
                Narrow.Store(wideD, destination, destination.Length);
            }
            return;
        }

        Kernels.Multiply<T>(a.DevicePointer, b.DevicePointer, destination.DevicePointer, a.Length);
    }

    /// <summary>Writes the elementwise complex product. Each index is independent, so a destination may alias an input.</summary>
    public static void ComplexMultiply<T>(
        CudaBuffer<T> aReal, CudaBuffer<T> aImag,
        CudaBuffer<T> bReal, CudaBuffer<T> bImag,
        CudaBuffer<T> destinationReal, CudaBuffer<T> destinationImag) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireSameLength(aReal, aImag, bReal, bImag, destinationReal, destinationImag);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var ar = Narrow.Load(aReal);
            using var ai = Narrow.Load(aImag);
            using var br = Narrow.Load(bReal);
            using var bi = Narrow.Load(bImag);
            using var dr = new CudaBuffer<float>(destinationReal.Length);
            using var di = new CudaBuffer<float>(destinationImag.Length);
            ComplexMultiply(ar, ai, br, bi, dr, di);
            Narrow.Store(dr, destinationReal, destinationReal.Length);
            Narrow.Store(di, destinationImag, destinationImag.Length);
            return;
        }

        Kernels.ComplexMultiply<T>(
            aReal.DevicePointer, aImag.DevicePointer,
            bReal.DevicePointer, bImag.DevicePointer,
            destinationReal.DevicePointer, destinationImag.DevicePointer,
            aReal.Length);
    }

    /// <summary>Multiplies both parts of a complex buffer by a real mask, in place.</summary>
    public static void MultiplyReal<T>(CudaBuffer<T> real, CudaBuffer<T> imag, CudaBuffer<T> mask) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireTriple(real, imag, mask);
        using var session = DriverSession.Open();
        if (Forward(real, imag, mask, out CudaBuffer<float> wideReal, out CudaBuffer<float> wideImag, out CudaBuffer<float> wideMask))
        {
            using (wideReal)
            using (wideImag)
            using (wideMask)
            {
                MultiplyReal(wideReal, wideImag, wideMask);
                Narrow.Store(wideReal, real, real.Length);
                Narrow.Store(wideImag, imag, imag.Length);
            }
            return;
        }

        Kernels.MultiplyReal<T>(real.DevicePointer, imag.DevicePointer, mask.DevicePointer, real.Length);
    }

    /// <summary>Writes <c>sqrt(re² + im²)</c>.</summary>
    public static void Magnitude<T>(CudaBuffer<T> real, CudaBuffer<T> imag, CudaBuffer<T> destination) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireTriple(real, imag, destination);
        using var session = DriverSession.Open();
        if (Forward(real, imag, destination, out CudaBuffer<float> wideReal, out CudaBuffer<float> wideImag, out CudaBuffer<float> wideD))
        {
            using (wideReal)
            using (wideImag)
            using (wideD)
            {
                Magnitude(wideReal, wideImag, wideD);
                Narrow.Store(wideD, destination, destination.Length);
            }
            return;
        }

        Kernels.Magnitude<T>(real.DevicePointer, imag.DevicePointer, destination.DevicePointer, real.Length);
    }

    /// <summary>Writes <c>ln(max(source, floor))</c>.</summary>
    public static void Log<T>(CudaBuffer<T> source, CudaBuffer<T> destination, T floor) where T : unmanaged
    {
        ElementKind.Check<T>();
        double floorValue = ElementKind.ToDouble(floor);
        if (!double.IsFinite(floorValue) || floorValue <= 0)
            throw new ArgumentOutOfRangeException(nameof(floor), "Floor must be finite and positive.");
        RequirePair(source, destination);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            using var output = new CudaBuffer<float>(destination.Length);
            Log(input, output, (float)floorValue);
            Narrow.Store(output, destination, destination.Length);
            return;
        }

        Kernels.Log<T>(source.DevicePointer, destination.DevicePointer, floorValue, source.Length);
    }

    /// <summary>Writes <c>atan2(y, x)</c>.</summary>
    public static void Atan2<T>(CudaBuffer<T> y, CudaBuffer<T> x, CudaBuffer<T> destination) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireTriple(y, x, destination);
        using var session = DriverSession.Open();
        if (Forward(y, x, destination, out CudaBuffer<float> wideY, out CudaBuffer<float> wideX, out CudaBuffer<float> wideD))
        {
            using (wideY)
            using (wideX)
            using (wideD)
            {
                Atan2(wideY, wideX, wideD);
                Narrow.Store(wideD, destination, destination.Length);
            }
            return;
        }

        Kernels.Atan2<T>(y.DevicePointer, x.DevicePointer, destination.DevicePointer, y.Length);
    }

    /// <summary>Writes the sine of each element.</summary>
    public static void Sin<T>(CudaBuffer<T> source, CudaBuffer<T> destination) where T : unmanaged
        => Unary(source, destination, static (sourcePointer, destinationPointer, count) => Kernels.Sin<float>(sourcePointer, destinationPointer, count), Kernels.Sin<double>);

    /// <summary>Writes the cosine of each element.</summary>
    public static void Cos<T>(CudaBuffer<T> source, CudaBuffer<T> destination) where T : unmanaged
        => Unary(source, destination, static (sourcePointer, destinationPointer, count) => Kernels.Cos<float>(sourcePointer, destinationPointer, count), Kernels.Cos<double>);

    /// <summary>Writes <c>magnitude * cos(phase)</c> and <c>magnitude * sin(phase)</c>.</summary>
    public static void Polar<T>(CudaBuffer<T> magnitude, CudaBuffer<T> phase, CudaBuffer<T> real, CudaBuffer<T> imag) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireSameLength(magnitude, phase, real, imag);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var mag = Narrow.Load(magnitude);
            using var ang = Narrow.Load(phase);
            using var re = new CudaBuffer<float>(real.Length);
            using var im = new CudaBuffer<float>(imag.Length);
            Polar(mag, ang, re, im);
            Narrow.Store(re, real, real.Length);
            Narrow.Store(im, imag, imag.Length);
            return;
        }

        Kernels.Polar<T>(magnitude.DevicePointer, phase.DevicePointer, real.DevicePointer, imag.DevicePointer, magnitude.Length);
    }

    /// <summary>Sum of every element.</summary>
    public static T Sum<T>(CudaBuffer<T> source) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(source);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            return ElementKind.FromDouble<T>(Sum(input));
        }

        if (typeof(T) == typeof(float))
            return (T)(object)Ptx.ReduceFloat(source.DevicePointer, source.Length, 0);
        return (T)(object)Kernels.Reduce<T>(source.DevicePointer, source.Length, 0);
    }

    /// <summary>Maximum element. A buffer of negative values does not report zero.</summary>
    public static T Max<T>(CudaBuffer<T> source) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(source);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            return ElementKind.FromDouble<T>(Max(input));
        }

        if (typeof(T) == typeof(float))
            return (T)(object)Ptx.ReduceFloat(source.DevicePointer, source.Length, 1);
        return (T)(object)Kernels.Reduce<T>(source.DevicePointer, source.Length, 1);
    }

    /// <summary>Writes <c>real² + imag²</c>.</summary>
    public static void SquaredMagnitude<T>(CudaBuffer<T> real, CudaBuffer<T> imag, CudaBuffer<T> destination) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequireTriple(real, imag, destination);
        using var session = DriverSession.Open();
        if (Forward(real, imag, destination, out CudaBuffer<float> wideReal, out CudaBuffer<float> wideImag, out CudaBuffer<float> wideD))
        {
            using (wideReal)
            using (wideImag)
            using (wideD)
            {
                SquaredMagnitude(wideReal, wideImag, wideD);
                Narrow.Store(wideD, destination, destination.Length);
            }
            return;
        }

        Kernels.Power<T>(real.DevicePointer, imag.DevicePointer, destination.DevicePointer, real.Length);
    }

    /// <summary>
    /// Sums a row-major matrix down its columns.
    /// <paramref name="destination"/>[c] is the sum of <paramref name="source"/>[row * columns + c].
    /// </summary>
    public static void SumColumns<T>(CudaBuffer<T> source, CudaBuffer<T> destination, int columns) where T : unmanaged
    {
        ElementKind.Check<T>();
        if (columns < 1)
            throw new ArgumentOutOfRangeException(nameof(columns));
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (source.Length % columns != 0)
            throw new ArgumentException("Source length must be a multiple of the column count.", nameof(source));
        if (destination.Length < columns)
            throw new ArgumentException("Destination is shorter than one row.", nameof(destination));

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            using var output = new CudaBuffer<float>(destination.Length);
            SumColumns(input, output, columns);
            Narrow.Store(output, destination, columns);
            return;
        }

        Kernels.SumColumns<T>(source.DevicePointer, destination.DevicePointer, columns, source.Length / columns);
    }

    /// <summary>
    /// Fills <paramref name="destination"/> with deterministic phases in <c>[0, 2π)</c>.
    /// The same seed and index always produce the same value.
    /// </summary>
    public static void RandomPhase<T>(CudaBuffer<T> destination, int seed) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(destination);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var output = new CudaBuffer<float>(destination.Length);
            RandomPhase(output, seed);
            Narrow.Store(output, destination, destination.Length);
            return;
        }

        Kernels.RandomPhase<T>(destination.DevicePointer, destination.Length, seed);
    }

    /// <summary>Number of elements strictly greater than <paramref name="threshold"/>.</summary>
    public static int CountAbove<T>(CudaBuffer<T> source, T threshold) where T : unmanaged
    {
        ElementKind.Check<T>();
        ArgumentNullException.ThrowIfNull(source);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            return CountAbove(input, (float)ElementKind.ToDouble(threshold));
        }

        return Kernels.CountAbove<T>(source.DevicePointer, ElementKind.ToDouble(threshold), source.Length);
    }

    /// <summary>
    /// Copies framed samples into <paramref name="frames"/> and multiplies each frame by <paramref name="window"/>.
    /// Frame <c>f</c> sample <c>s</c> reads <c>input[f * hop + s]</c>.
    /// </summary>
    public static void Unfold<T>(
        CudaBuffer<T> input,
        CudaBuffer<T> frames,
        CudaBuffer<T> window,
        int frameLength,
        int hop,
        int frameCount) where T : unmanaged
    {
        ElementKind.Check<T>();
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

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var signal = Narrow.Load(input);
            using var weights = Narrow.Load(window);
            using var framed = new CudaBuffer<float>(frames.Length);
            Unfold(signal, framed, weights, frameLength, hop, frameCount);
            Narrow.Store(framed, frames, total);
            return;
        }

        Kernels.Unfold<T>(input.DevicePointer, window.DevicePointer, frames.DevicePointer, frameLength, hop, total);
    }

    /// <summary>
    /// Adds frames into <paramref name="output"/> with the given hop. The used prefix of <paramref name="output"/> is cleared first.
    /// Samples past that prefix are left unchanged.
    /// </summary>
    public static void OverlapAdd<T>(
        CudaBuffer<T> frames,
        CudaBuffer<T> output,
        int frameLength,
        int hop,
        int frameCount) where T : unmanaged
    {
        ElementKind.Check<T>();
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

        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var framed = Narrow.Load(frames);
            using var mixed = new CudaBuffer<float>(output.Length);
            OverlapAdd(framed, mixed, frameLength, hop, frameCount);
            Narrow.Store(mixed, output, span);
            return;
        }

        int width = typeof(T) == typeof(double) ? 8 : 4;
        DriverSession.Memset(output.DevicePointer, (ulong)span * (ulong)width, 0);
        Kernels.OverlapAdd<T>(frames.DevicePointer, output.DevicePointer, frameLength, hop, total);
    }

    static void Unary<T>(
        CudaBuffer<T> source,
        CudaBuffer<T> destination,
        Action<ulong, ulong, int> floatLaunch,
        Action<ulong, ulong, int> doubleLaunch) where T : unmanaged
    {
        ElementKind.Check<T>();
        RequirePair(source, destination);
        using var session = DriverSession.Open();
        if (ElementKind.IsNarrow<T>())
        {
            Narrow.Gate<T>();
            using var input = Narrow.Load(source);
            using var output = new CudaBuffer<float>(destination.Length);
            floatLaunch(input.DevicePointer, output.DevicePointer, source.Length);
            Narrow.Store(output, destination, destination.Length);
            return;
        }

        Action<ulong, ulong, int> launch = typeof(T) == typeof(double) ? doubleLaunch : floatLaunch;
        launch(source.DevicePointer, destination.DevicePointer, source.Length);
    }

    static bool Forward<T>(
        CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> destination,
        out CudaBuffer<float> wideA, out CudaBuffer<float> wideB, out CudaBuffer<float> wideD) where T : unmanaged
    {
        if (!ElementKind.IsNarrow<T>())
        {
            wideA = null!;
            wideB = null!;
            wideD = null!;
            return false;
        }

        Narrow.Gate<T>();
        wideA = Narrow.Load(a);
        wideB = Narrow.Load(b);
        wideD = new CudaBuffer<float>(destination.Length);
        return true;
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
            throw new ArgumentOutOfRangeException(nameof(frameCount), "Frame span exceeds the addressable range.");
        return (int)span;
    }

    static void RequirePair<T>(CudaBuffer<T> source, CudaBuffer<T> destination) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        if (source.Length != destination.Length)
            throw new ArgumentException("Buffers must have the same length.", nameof(destination));
    }

    static void RequireTriple<T>(CudaBuffer<T> a, CudaBuffer<T> b, CudaBuffer<T> destination) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(destination);
        if (a.Length != b.Length || a.Length != destination.Length)
            throw new ArgumentException("Buffers must have the same length.");
    }

    static void RequireSameLength<T>(params CudaBuffer<T>[] buffers) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(buffers);
        if (buffers.Length == 0 || buffers[0] is null)
            throw new ArgumentNullException(nameof(buffers));
        int length = buffers[0].Length;
        foreach (CudaBuffer<T> buffer in buffers)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            if (buffer.Length != length)
                throw new ArgumentException("Buffers must have the same length.");
        }
    }
}

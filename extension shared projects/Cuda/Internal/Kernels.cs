namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>Float and double launches for the structural kernels. Narrow formats are widened before they get here.</summary>
/// <remarks>
/// These names are the elementwise, reduction, and frame kernels: multiply, complex multiply, magnitude, log, unfold, overlap-add, and column sums.
/// </remarks>
internal static unsafe class Kernels
{
    internal static void Multiply<T>(ulong a, ulong b, ulong destination, int n) where T : unmanaged
        => Binary<T>("mul_f32", "mul_f64", a, b, destination, n);

    internal static void ComplexMultiply<T>(ulong aReal, ulong aImag, ulong bReal, ulong bImag, ulong dReal, ulong dImag, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "complex_mul_f64" : "complex_mul";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&aReal), (IntPtr)(&aImag), (IntPtr)(&bReal), (IntPtr)(&bImag),
            (IntPtr)(&dReal), (IntPtr)(&dImag), (IntPtr)(&count));
    }

    internal static void MultiplyReal<T>(ulong real, ulong imag, ulong mask, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "complex_mul_real_f64" : "complex_mul_real";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&mask), (IntPtr)(&count));
    }

    internal static void Magnitude<T>(ulong real, ulong imag, ulong destination, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "magnitude_f64" : "magnitude";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void Log<T>(ulong source, ulong destination, double floor, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        if (typeof(T) == typeof(double))
        {
            DriverSession.Launch("log_floor_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&floor), (IntPtr)(&count));
            return;
        }

        float narrow = (float)floor;
        DriverSession.Launch("log_floor", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&narrow), (IntPtr)(&count));
    }

    internal static void Atan2<T>(ulong y, ulong x, ulong destination, int n) where T : unmanaged
        => Binary<T>("atan2_f32", "atan2_f64", y, x, destination, n);

    internal static void Sin<T>(ulong source, ulong destination, int n) where T : unmanaged
        => Unary<T>("sin_f32", "sin_f64", source, destination, n);

    internal static void Cos<T>(ulong source, ulong destination, int n) where T : unmanaged
        => Unary<T>("cos_f32", "cos_f64", source, destination, n);

    internal static void Polar<T>(ulong magnitude, ulong phase, ulong real, ulong imag, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "polar_f64" : "polar_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&magnitude), (IntPtr)(&phase), (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&count));
    }

    internal static void Power<T>(ulong real, ulong imag, ulong destination, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "power_f64" : "power_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void SquareRoot<T>(ulong source, ulong destination, int n) where T : unmanaged
        => Unary<T>("sqrt_f32", "sqrt_f64", source, destination, n);

    internal static void ApplyWindow<T>(ulong frames, ulong window, int frameLength, int total) where T : unmanaged
    {
        uint length = (uint)frameLength;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = typeof(T) == typeof(double) ? "apply_window_f64" : "apply_window";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&window), (IntPtr)(&length), (IntPtr)(&count));
    }

    internal static void Reverse<T>(ulong source, ulong destination, int n) where T : unmanaged
        => Unary<T>("reverse_f32", "reverse_f64", source, destination, n);

    internal static void Unfold<T>(ulong input, ulong window, ulong frames, int frameLength, int hop, int total) where T : unmanaged
    {
        uint length = (uint)frameLength;
        uint hopBits = (uint)hop;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = typeof(T) == typeof(double) ? "unfold_f64" : "unfold";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&input), (IntPtr)(&window), (IntPtr)(&frames),
            (IntPtr)(&length), (IntPtr)(&hopBits), (IntPtr)(&count));
    }

    internal static void OverlapAdd<T>(ulong frames, ulong output, int frameLength, int hop, int total) where T : unmanaged
    {
        uint length = (uint)frameLength;
        uint hopBits = (uint)hop;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = typeof(T) == typeof(double) ? "overlap_add_f64" : "overlap_add";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&output), (IntPtr)(&length), (IntPtr)(&hopBits), (IntPtr)(&count));
    }

    internal static void SumColumns<T>(ulong source, ulong destination, int columns, int rows) where T : unmanaged
    {
        uint width = (uint)columns;
        uint height = (uint)rows;
        var shape = DriverSession.LaunchShape.For(columns);
        string name = typeof(T) == typeof(double) ? "sum_columns_f64" : "sum_columns";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&width), (IntPtr)(&height));
    }

    internal static void RandomPhase<T>(ulong destination, int n, int seed) where T : unmanaged
    {
        uint count = (uint)n;
        uint bits = unchecked((uint)seed);
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "random_phase_f64" : "random_phase";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&destination), (IntPtr)(&count), (IntPtr)(&bits));
    }

    internal static void WelchScale<T>(ulong source, ulong destination, int n, double factor) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        if (typeof(T) == typeof(double))
        {
            DriverSession.Launch("welch_scale_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count), (IntPtr)(&factor));
            return;
        }

        float narrow = (float)factor;
        DriverSession.Launch("welch_scale", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count), (IntPtr)(&narrow));
    }

    internal static void HilbertMask<T>(ulong real, ulong imag, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? "hilbert_mask_f64" : "hilbert_mask";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&count));
    }

    internal static void IstftNormalize<T>(ulong data, ulong windowSum, int length, int windowSize, int hop, double gain, bool perfect) where T : unmanaged
    {
        uint count = (uint)length;
        uint window = (uint)windowSize;
        uint hopBits = (uint)hop;
        uint flag = perfect ? 1u : 0u;
        var shape = DriverSession.LaunchShape.For(length);
        if (typeof(T) == typeof(double))
        {
            DriverSession.Launch("istft_normalize_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&windowSum), (IntPtr)(&count), (IntPtr)(&window),
                (IntPtr)(&hopBits), (IntPtr)(&gain), (IntPtr)(&flag));
            return;
        }

        float narrow = (float)gain;
        DriverSession.Launch("istft_normalize", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&windowSum), (IntPtr)(&count), (IntPtr)(&window),
            (IntPtr)(&hopBits), (IntPtr)(&narrow), (IntPtr)(&flag));
    }

    internal static double Reduce<T>(ulong source, int n, int mode) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
            return ReduceDouble(source, n, mode);
        return Ptx.ReduceFloat(source, n, mode);
    }

    internal static int CountAbove<T>(ulong source, double threshold, int n) where T : unmanaged
    {
        var shape = DriverSession.LaunchShape.For(n);
        int parts = shape.Blocks * 8;
        if (parts > 8192)
            throw new CudaException("Reduction grid exceeds the partial buffer.");
        DriverSession.EnsurePartials();
        uint count = (uint)n;
        uint trips = (uint)shape.Trips;
        ulong partial = DriverSession.PartialInt;
        ulong result = DriverSession.ResultInt;
        if (typeof(T) == typeof(double))
        {
            DriverSession.Launch("reduce_count_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&partial), (IntPtr)(&threshold), (IntPtr)(&count), (IntPtr)(&trips));
        }
        else
        {
            float narrow = (float)threshold;
            DriverSession.Launch("reduce_count", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&partial), (IntPtr)(&narrow), (IntPtr)(&count), (IntPtr)(&trips));
        }

        uint partCount = (uint)parts;
        DriverSession.Launch("serial_u32", 1, 1,
            (IntPtr)(&partial), (IntPtr)(&result), (IntPtr)(&partCount));
        DriverSession.Sync();
        return DriverSession.ReadInt(result);
    }

    static double ReduceDouble(ulong source, int n, int mode)
    {
        var shape = DriverSession.LaunchShape.For(n);
        int parts = shape.Blocks * 8;
        if (parts > 8192)
            throw new CudaException("Reduction grid exceeds the partial buffer.");
        DriverSession.EnsureDoublePartials();
        uint count = (uint)n;
        uint trips = (uint)shape.Trips;
        uint modeBits = (uint)mode;
        ulong partial = DriverSession.PartialDouble;
        ulong result = DriverSession.ResultDouble;
        DriverSession.Launch("reduce_f64", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&partial), (IntPtr)(&count), (IntPtr)(&trips), (IntPtr)(&modeBits));
        uint partCount = (uint)parts;
        DriverSession.Launch("serial_f64", 1, 1,
            (IntPtr)(&partial), (IntPtr)(&result), (IntPtr)(&partCount), (IntPtr)(&modeBits));
        DriverSession.Sync();
        return DriverSession.ReadDouble(result);
    }

    static void Unary<T>(string floatName, string doubleName, ulong source, ulong destination, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? doubleName : floatName;
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    static void Binary<T>(string floatName, string doubleName, ulong a, ulong b, ulong destination, int n) where T : unmanaged
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        string name = typeof(T) == typeof(double) ? doubleName : floatName;
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&a), (IntPtr)(&b), (IntPtr)(&destination), (IntPtr)(&count));
    }
}

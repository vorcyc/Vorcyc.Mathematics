namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>Launches for the main image.</summary>
/// <remarks>
/// Elementwise and reduction names are <c>scale</c>, <c>mul</c>, <c>complex_mul</c>, <c>magnitude</c>, <c>log_floor</c>, the trig kernels, and <c>reduce</c>.
/// FFT names are <c>stockham</c>, <c>transpose</c>, <c>four_twiddle</c>, the real pack and post kernels.
/// Frame names are <c>unfold</c>, <c>overlap_add</c>, <c>sum_columns</c>, and <c>apply_window</c>.
/// Half conversion names are <c>widen_f16</c> and <c>narrow_f16</c>. Bfloat16 conversion is a separate image.
/// </remarks>
internal static unsafe class Ptx
{
    internal static readonly string[] KernelNames =
    [
        "scale_f32",
        "mul_f32",
        "complex_mul",
        "complex_mul_real",
        "magnitude",
        "log_floor",
        "sin_f32",
        "cos_f32",
        "polar_f32",
        "atan2_f32",
        "reduce_f32",
        "serial_f32",
        "reduce_count",
        "serial_u32",
        "bitreverse",
        "fft_stage",
        "hermitian_expand",
        "pack_onesided",
        "unfold",
        "overlap_add",
        "random_phase",
        "sum_columns",
        "power_f32",
        "sqrt_f32",
        "apply_window",
        "reverse_f32",
        "welch_scale",
        "hilbert_mask",
        "istft_normalize",
        "stockham_f32",
        "stockham_f64",
        "transpose_f32",
        "transpose_f64",
        "four_twiddle_f32",
        "four_twiddle_f64",
        "pack_pairs_f32",
        "pack_pairs_f64",
        "unpack_pairs_f32",
        "unpack_pairs_f64",
        "real_post_f32",
        "real_post_f64",
        "real_pre_f32",
        "real_pre_f64",
        "widen_f16",
        "narrow_f16",
        "sin_f64",
        "cos_f64",
        "polar_f64",
        "log_floor_f64",
        "atan2_f64",
        "random_phase_f64",
        "reduce_f64",
        "serial_f64",
        "scale_f64",
        "mul_f64",
        "complex_mul_f64",
        "complex_mul_real_f64",
        "magnitude_f64",
        "power_f64",
        "sqrt_f64",
        "apply_window_f64",
        "reverse_f64",
        "unfold_f64",
        "overlap_add_f64",
        "sum_columns_f64",
        "hilbert_mask_f64",
        "welch_scale_f64",
        "istft_normalize_f64",
        "reduce_count_f64",
        "direct_fir_f32",
        "direct_fir_f64",
        "add_range_f32",
        "add_range_f64",
        "complex_mul_broadcast_f32",
        "complex_mul_broadcast_f64",
        "dct2_pack_f32",
        "dct2_pack_f64",
        "dct2_twiddle_f32",
        "dct2_twiddle_f64",
        "dct2_inv_pre_f32",
        "dct2_inv_pre_f64",
        "dct2_inv_unpack_f32",
        "dct2_inv_unpack_f64",
        "dct4_pre_f32",
        "dct4_pre_f64",
        "dct4_post_f32",
        "dct4_post_f64",
        "mdct_pre_f32",
        "mdct_pre_f64",
        "mdct_post_f32",
        "mdct_post_f64",
        "gemv_f32",
        "gemv_f64",
        "filterbank_f32",
        "filterbank_f64",
        "take_prefix_f32",
        "take_prefix_f64",
        "dct2_norm_f32",
        "dct2_norm_f64",
        "dct_inv_norm_f32",
        "dct_inv_norm_f64",
        "frame_window_f32",
        "frame_window_f64",
        "pack_ola_f32",
        "pack_ola_f64",
        "pack_ols_f32",
        "pack_ols_f64",
        "cross_bins_f32",
        "cross_bins_f64",
        "coherence_f32",
        "coherence_f64",
        "transfer_f32",
        "transfer_f64",
        "upsample_f32",
        "upsample_f64",
        "decimate_f32",
        "decimate_f64",
        "sinc_resample_f32",
        "sinc_resample_f64",
        "lomb_scargle_f32",
        "lomb_scargle_f64",
        "ar_spectrum_f32",
        "ar_spectrum_f64",
        "mt_combine_f32",
        "mt_combine_f64",
        "lag_corr_f32",
        "lag_corr_f64",
        "yule_levinson_f32",
        "yule_levinson_f64",
        "burg_f32",
        "burg_f64",
        "covar_solve_f32",
        "covar_solve_f64",
        "phase_unwrap_f32",
        "phase_unwrap_f64",
        "hartley_diff_f32",
        "hartley_diff_f64",
        "goertzel_f32",
        "goertzel_f64",
        "dct1_f32",
        "dct1_f64",
        "preemphasis_f32",
        "preemphasis_f64",
        "lpc_corr_f32",
        "lpc_corr_f64",
        "lpc_pack_f32",
        "lpc_pack_f64",
        "lpc_product_f32",
        "lpc_product_f64",
        "lpc_lags_f32",
        "lpc_lags_f64",
        "lpc_levinson_f32",
        "lpc_levinson_f64",
        "lifter_f32",
        "lifter_f64",
        "lpcc_cepstrum_f32",
        "lpcc_cepstrum_f64",
        "demean_f32",
        "demean_f64",
        "frame_variance_f32",
        "frame_variance_f64",
        "scale_power_f32",
        "scale_power_f64",
        "add_into_f32",
        "add_into_f64",
        "finish_spectrum_f32",
        "finish_spectrum_f64",
        "frame_gather_f32",
        "frame_gather_f64",
        "frame_pack_f32",
        "frame_pack_f64",
        "complex_exp_f32",
        "complex_exp_f64",
        "square_scale_f32",
        "square_scale_f64",
        "phase_diff_f32",
        "phase_diff_f64",
        "spectrum_map_f32",
        "spectrum_map_f64",
        "nonlinearity_f32",
        "nonlinearity_f64",
        "sum_squares_f32",
        "sum_squares_f64",
        "scale_norm_f32",
        "scale_norm_f64",
        "add_epsilon_f32",
        "add_epsilon_f64",
        "gemm_f32",
        "gemm_f64",
        "pack_f32",
        "pack_f64",
        "sub_block_f32",
        "sub_block_f64",
        "diag_add_f32",
        "diag_add_f64",
        "max_abs_f32",
        "max_abs_f64",
        "chol_panel_f32",
        "chol_panel_f64",
        "chol_solve_f32",
        "chol_solve_f64",
        "lu_panel_f32",
        "lu_panel_f64",
        "lu_solve_f32",
        "lu_solve_f64"
    ];

    internal static void Scale(ulong source, ulong destination, float factor, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("scale_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&factor), (IntPtr)(&count));
    }

    internal static void Multiply(ulong a, ulong b, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("mul_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&a), (IntPtr)(&b), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void ComplexMultiply(ulong aReal, ulong aImag, ulong bReal, ulong bImag, ulong dReal, ulong dImag, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("complex_mul", shape.Blocks, shape.Threads,
            (IntPtr)(&aReal), (IntPtr)(&aImag), (IntPtr)(&bReal), (IntPtr)(&bImag),
            (IntPtr)(&dReal), (IntPtr)(&dImag), (IntPtr)(&count));
    }

    internal static void MultiplyReal(ulong real, ulong imag, ulong mask, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("complex_mul_real", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&mask), (IntPtr)(&count));
    }

    internal static void Magnitude(ulong real, ulong imag, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("magnitude", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void LogFloor(ulong source, ulong destination, float floor, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("log_floor", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&floor), (IntPtr)(&count));
    }

    internal static void Sin(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("sin_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void Cos(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("cos_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void Polar(ulong magnitude, ulong phase, ulong real, ulong imag, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("polar_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&magnitude), (IntPtr)(&phase), (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&count));
    }

    internal static void Atan2(ulong y, ulong x, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("atan2_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&y), (IntPtr)(&x), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static float ReduceFloat(ulong source, int n, int mode)
    {
        var shape = DriverSession.LaunchShape.For(n);
        int parts = shape.Blocks * 8;
        if (parts > 8192)
            throw new CudaException("Reduction grid exceeds the partial buffer.");
        DriverSession.EnsurePartials();
        uint count = (uint)n;
        uint trips = (uint)shape.Trips;
        uint modeBits = (uint)mode;
        ulong partial = DriverSession.PartialFloat;
        ulong result = DriverSession.ResultFloat;
        DriverSession.Launch("reduce_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&partial), (IntPtr)(&count), (IntPtr)(&trips), (IntPtr)(&modeBits));
        uint partCount = (uint)parts;
        DriverSession.Launch("serial_f32", 1, 1,
            (IntPtr)(&partial), (IntPtr)(&result), (IntPtr)(&partCount), (IntPtr)(&modeBits));
        DriverSession.Sync();
        return DriverSession.ReadFloat(result);
    }

    internal static int CountAbove(ulong source, float threshold, int n)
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
        DriverSession.Launch("reduce_count", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&partial), (IntPtr)(&threshold), (IntPtr)(&count), (IntPtr)(&trips));
        uint partCount = (uint)parts;
        DriverSession.Launch("serial_u32", 1, 1,
            (IntPtr)(&partial), (IntPtr)(&result), (IntPtr)(&partCount));
        DriverSession.Sync();
        return DriverSession.ReadInt(result);
    }

    internal static void BitReverse(ulong sourceReal, ulong sourceImag, ulong destinationReal, ulong destinationImag, int n, int batch)
    {
        int logn = int.TrailingZeroCount(n);
        uint length = (uint)n;
        uint mask = (uint)(n - 1);
        uint shift = (uint)(32 - logn);
        uint log = (uint)logn;
        uint count = (uint)(n * batch);
        var shape = DriverSession.LaunchShape.For(n * batch);
        DriverSession.Launch("bitreverse", shape.Blocks, shape.Threads,
            (IntPtr)(&sourceReal), (IntPtr)(&sourceImag), (IntPtr)(&destinationReal), (IntPtr)(&destinationImag),
            (IntPtr)(&length), (IntPtr)(&mask), (IntPtr)(&log), (IntPtr)(&shift), (IntPtr)(&count));
    }

    internal static void Stage(
        ulong real, ulong imag, ulong twiddleReal, ulong twiddleImag,
        int n, int step, int logStep, int logHalf, int halfMask, int stepMask, int batch)
    {
        uint length = (uint)n;
        uint stepBits = (uint)step;
        uint logStepBits = (uint)logStep;
        uint logHalfBits = (uint)logHalf;
        uint halfMaskBits = (uint)halfMask;
        uint stepMaskBits = (uint)stepMask;
        uint count = (uint)(batch * (n / 2));
        var shape = DriverSession.LaunchShape.For(batch * (n / 2));
        DriverSession.Launch("fft_stage", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&twiddleReal), (IntPtr)(&twiddleImag),
            (IntPtr)(&length), (IntPtr)(&stepBits), (IntPtr)(&logStepBits), (IntPtr)(&logHalfBits),
            (IntPtr)(&halfMaskBits), (IntPtr)(&stepMaskBits), (IntPtr)(&count));
    }

    internal static void Hermitian(ulong sourceReal, ulong sourceImag, ulong destinationReal, ulong destinationImag, int n, int batch)
    {
        int logn = int.TrailingZeroCount(n);
        uint length = (uint)n;
        uint mask = (uint)(n - 1);
        uint log = (uint)logn;
        uint stride = (uint)(n / 2 + 1);
        uint count = (uint)(n * batch);
        var shape = DriverSession.LaunchShape.For(n * batch);
        DriverSession.Launch("hermitian_expand", shape.Blocks, shape.Threads,
            (IntPtr)(&sourceReal), (IntPtr)(&sourceImag), (IntPtr)(&destinationReal), (IntPtr)(&destinationImag),
            (IntPtr)(&length), (IntPtr)(&mask), (IntPtr)(&log), (IntPtr)(&stride), (IntPtr)(&count));
    }

    internal static void Pack(ulong sourceReal, ulong sourceImag, ulong destinationReal, ulong destinationImag, int n, int batch)
    {
        uint length = (uint)n;
        uint half = (uint)(n / 2);
        uint stride = (uint)(n / 2 + 1);
        uint count = (uint)((n / 2 + 1) * batch);
        var shape = DriverSession.LaunchShape.For((n / 2 + 1) * batch);
        DriverSession.Launch("pack_onesided", shape.Blocks, shape.Threads,
            (IntPtr)(&sourceReal), (IntPtr)(&sourceImag), (IntPtr)(&destinationReal), (IntPtr)(&destinationImag),
            (IntPtr)(&length), (IntPtr)(&half), (IntPtr)(&stride), (IntPtr)(&count));
    }

    internal static void Unfold(ulong input, ulong window, ulong frames, int frameLength, int hop, int total)
    {
        uint length = (uint)frameLength;
        uint hopBits = (uint)hop;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        DriverSession.Launch("unfold", shape.Blocks, shape.Threads,
            (IntPtr)(&input), (IntPtr)(&window), (IntPtr)(&frames),
            (IntPtr)(&length), (IntPtr)(&hopBits), (IntPtr)(&count));
    }

    internal static void OverlapAdd(ulong frames, ulong output, int frameLength, int hop, int total)
    {
        uint length = (uint)frameLength;
        uint hopBits = (uint)hop;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        DriverSession.Launch("overlap_add", shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&output),
            (IntPtr)(&length), (IntPtr)(&hopBits), (IntPtr)(&count));
    }

    internal static void RandomPhase(ulong destination, int n, int seed)
    {
        uint count = (uint)n;
        uint bits = unchecked((uint)seed);
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("random_phase", shape.Blocks, shape.Threads,
            (IntPtr)(&destination), (IntPtr)(&count), (IntPtr)(&bits));
    }

    internal static void SumColumns(ulong source, ulong destination, int columns, int rows)
    {
        uint width = (uint)columns;
        uint height = (uint)rows;
        var shape = DriverSession.LaunchShape.For(columns);
        DriverSession.Launch("sum_columns", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&width), (IntPtr)(&height));
    }

    internal static void Power(ulong real, ulong imag, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("power_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void SquareRoot(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("sqrt_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void ApplyWindow(ulong frames, ulong window, int frameLength, int total)
    {
        uint length = (uint)frameLength;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        DriverSession.Launch("apply_window", shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&window), (IntPtr)(&length), (IntPtr)(&count));
    }

    internal static void Reverse(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("reverse_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void WelchScale(ulong source, ulong destination, int n, float factor)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("welch_scale", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count), (IntPtr)(&factor));
    }

    internal static void HilbertMask(ulong real, ulong imag, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("hilbert_mask", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&count));
    }

    internal static void IstftNormalize(ulong data, ulong windowSum, int length, int windowSize, int hop, float gain, bool perfect)
    {
        uint count = (uint)length;
        uint window = (uint)windowSize;
        uint hopBits = (uint)hop;
        uint flag = perfect ? 1u : 0u;
        var shape = DriverSession.LaunchShape.For(length);
        DriverSession.Launch("istft_normalize", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&windowSum), (IntPtr)(&count), (IntPtr)(&window),
            (IntPtr)(&hopBits), (IntPtr)(&gain), (IntPtr)(&flag));
    }

    internal static void Scale(int width, ulong source, ulong destination, double factor, int n)
    {
        if (width == 8)
        {
            uint count = (uint)n;
            var shape = DriverSession.LaunchShape.For(n);
            DriverSession.Launch("scale_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&factor), (IntPtr)(&count));
            return;
        }

        float narrow = (float)factor;
        Scale(source, destination, narrow, n);
    }

    internal static void Stockham(int width, ulong real, ulong imag, int length, int stride, int span, int innerPitch, int group, int grid)
    {
        DriverSession.Rotation(width, length, out ulong twiddleReal, out ulong twiddleImag);
        uint n = (uint)length;
        uint strideBits = (uint)stride;
        uint spanBits = (uint)span;
        uint pitch = (uint)innerPitch;
        uint groupBits = (uint)group;
        int threads = Math.Max(32, length / 4);
        uint shared = (uint)length * (uint)width * 2u;
        string name = width == 8 ? "stockham_f64" : "stockham_f32";
        DriverSession.Launch(name, grid, threads, shared,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&twiddleReal), (IntPtr)(&twiddleImag),
            (IntPtr)(&n), (IntPtr)(&strideBits), (IntPtr)(&spanBits), (IntPtr)(&pitch), (IntPtr)(&groupBits));
    }

    internal static void Transpose(int width, ulong source, ulong destination, int n1, int n2, int total)
    {
        uint rows = (uint)n1;
        uint cols = (uint)n2;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "transpose_f64" : "transpose_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&rows), (IntPtr)(&cols), (IntPtr)(&count));
    }

    internal static void FourTwiddle(int width, ulong real, ulong imag, int n2, int span, int total)
    {
        DriverSession.Rotation(width, span, out ulong twiddleReal, out ulong twiddleImag);
        uint cols = (uint)n2;
        uint spanBits = (uint)span;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "four_twiddle_f64" : "four_twiddle_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&twiddleReal), (IntPtr)(&twiddleImag),
            (IntPtr)(&cols), (IntPtr)(&spanBits), (IntPtr)(&count));
    }

    internal static void PackPairs(int width, ulong input, ulong real, ulong imag, int n, int total)
    {
        uint length = (uint)n;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "pack_pairs_f64" : "pack_pairs_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&input), (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&length), (IntPtr)(&count));
    }

    internal static void UnpackPairs(int width, ulong real, ulong imag, ulong output, int n, int total)
    {
        uint length = (uint)n;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "unpack_pairs_f64" : "unpack_pairs_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&output), (IntPtr)(&length), (IntPtr)(&count));
    }

    internal static void RealPost(int width, ulong inReal, ulong inImag, ulong outReal, ulong outImag, int half, int spectrum, int total)
    {
        ulong coeff = DriverSession.RealCoefficients(width, half * 2);
        uint halfBits = (uint)half;
        uint spec = (uint)spectrum;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "real_post_f64" : "real_post_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&inReal), (IntPtr)(&inImag), (IntPtr)(&outReal), (IntPtr)(&outImag), (IntPtr)(&coeff),
            (IntPtr)(&halfBits), (IntPtr)(&spec), (IntPtr)(&count));
    }

    internal static void RealPre(int width, ulong inReal, ulong inImag, ulong outReal, ulong outImag, int half, int spectrum, int total)
    {
        ulong coeff = DriverSession.RealCoefficients(width, half * 2);
        uint halfBits = (uint)half;
        uint spec = (uint)spectrum;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        string name = width == 8 ? "real_pre_f64" : "real_pre_f32";
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&inReal), (IntPtr)(&inImag), (IntPtr)(&outReal), (IntPtr)(&outImag), (IntPtr)(&coeff),
            (IntPtr)(&halfBits), (IntPtr)(&spec), (IntPtr)(&count));
    }

    internal static void WidenHalf(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("widen_f16", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void NarrowHalf(ulong source, ulong destination, int n)
    {
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("narrow_f16", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void WidenBFloat(ulong source, ulong destination, int n)
    {
        DriverSession.EnsureBf16();
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("widen_bf16", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void NarrowBFloat(ulong source, ulong destination, int n)
    {
        DriverSession.EnsureBf16();
        uint count = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        DriverSession.Launch("narrow_bf16", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }
}

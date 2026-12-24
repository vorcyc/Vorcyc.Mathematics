namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>Launches for the DSP image and the dense linear kernels.</summary>
/// <remarks>
/// FIR, DCT, resampling, spectra, and LPC use the <c>direct_fir</c>, <c>dct</c>, <c>mdct</c>, <c>sinc_resample</c>, and <c>lpc_</c> names.
/// Dense linear names are <c>gemm</c>, <c>pack</c>, <c>sub_block</c>, <c>diag_add</c>, <c>max_abs</c>, and the Cholesky and LU panel and solve kernels.
/// <c>gemm</c> uses a 16×16 tile and 256 threads. Each K tile accumulates in thread order.
/// </remarks>
internal static unsafe class DspLaunch
{
    internal static ulong At(ulong pointer, int index, int width)
        => pointer + (ulong)index * (ulong)width;

    internal static void DirectFir(int width, ulong signal, ulong kernel, ulong destination, int signalLength, int kernelLength, int outputLength)
    {
        uint signalCount = (uint)signalLength;
        uint kernelCount = (uint)kernelLength;
        uint outputCount = (uint)outputLength;
        var shape = DriverSession.LaunchShape.For(outputLength);
        string name = Name(width, "direct_fir");
        DriverSession.Launch(name, shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&kernel), (IntPtr)(&destination),
            (IntPtr)(&signalCount), (IntPtr)(&kernelCount), (IntPtr)(&outputCount));
    }

    internal static void AddRange(int width, ulong destination, ulong source, int count)
    {
        if (count <= 0)
            return;
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "add_range"), shape.Blocks, shape.Threads,
            (IntPtr)(&destination), (IntPtr)(&source), (IntPtr)(&n));
    }

    internal static void BroadcastMultiply(int width, ulong real, ulong imag, ulong kernelReal, ulong kernelImag, int bins, int frames)
    {
        int total = bins * frames;
        uint binCount = (uint)bins;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        DriverSession.Launch(Name(width, "complex_mul_broadcast"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&kernelReal), (IntPtr)(&kernelImag),
            (IntPtr)(&binCount), (IntPtr)(&count));
    }

    internal static void PackDct2(int width, ulong source, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * (n / 2));
        var shape = DriverSession.LaunchShape.For(rows * (n / 2));
        DriverSession.Launch(Name(width, "dct2_pack"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void TwiddleDct2(int width, ulong real, ulong imag, ulong cosine, ulong sine, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "dct2_twiddle"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&cosine), (IntPtr)(&sine), (IntPtr)(&destination),
            (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void InverseDct2Pre(int width, ulong source, ulong real, ulong imag, ulong cosine, ulong sine, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "dct2_inv_pre"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&cosine), (IntPtr)(&sine),
            (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void InverseDct2Unpack(int width, ulong real, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * (n / 2));
        var shape = DriverSession.LaunchShape.For(rows * (n / 2));
        DriverSession.Launch(Name(width, "dct2_inv_unpack"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void Dct4Pre(int width, ulong source, ulong real, ulong imag, ulong cosine, ulong sine, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * (n / 2));
        var shape = DriverSession.LaunchShape.For(rows * (n / 2));
        DriverSession.Launch(Name(width, "dct4_pre"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&cosine), (IntPtr)(&sine),
            (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void Dct4Post(int width, ulong real, ulong imag, ulong cosine, ulong sine, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "dct4_post"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&cosine), (IntPtr)(&sine), (IntPtr)(&destination),
            (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void MdctPre(int width, ulong source, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "mdct_pre"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void MdctPost(int width, ulong source, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n * 2);
        var shape = DriverSession.LaunchShape.For(rows * n * 2);
        DriverSession.Launch(Name(width, "mdct_post"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void Gemv(int width, ulong matrix, ulong source, ulong destination, int n, int rows)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "gemv"), shape.Blocks, shape.Threads,
            (IntPtr)(&matrix), (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void Filterbank(int width, ulong spectrum, ulong weights, ulong bands, int bins, int filters, int frames)
    {
        uint binCount = (uint)bins;
        uint filterCount = (uint)filters;
        uint total = (uint)(frames * filters);
        var shape = DriverSession.LaunchShape.For(frames * filters);
        DriverSession.Launch(Name(width, "filterbank"), shape.Blocks, shape.Threads,
            (IntPtr)(&spectrum), (IntPtr)(&weights), (IntPtr)(&bands),
            (IntPtr)(&binCount), (IntPtr)(&filterCount), (IntPtr)(&total));
    }

    internal static void TakePrefix(int width, ulong source, ulong destination, int n, int keep, int rows)
    {
        uint length = (uint)n;
        uint kept = (uint)keep;
        uint total = (uint)(rows * keep);
        var shape = DriverSession.LaunchShape.For(rows * keep);
        DriverSession.Launch(Name(width, "take_prefix"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&length), (IntPtr)(&kept), (IntPtr)(&total));
    }

    internal static void Dct2Norm(int width, ulong data, int n, int rows, double scale, double dcScale)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        if (width == 8)
        {
            DriverSession.Launch("dct2_norm_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&length), (IntPtr)(&total), (IntPtr)(&scale), (IntPtr)(&dcScale));
            return;
        }

        float narrow = (float)scale;
        float dc = (float)dcScale;
        DriverSession.Launch("dct2_norm_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&length), (IntPtr)(&total), (IntPtr)(&narrow), (IntPtr)(&dc));
    }

    internal static void InverseDct2Norm(int width, ulong data, ulong source, int n, int rows, double norm, double norm0)
    {
        uint length = (uint)n;
        uint total = (uint)(rows * n);
        var shape = DriverSession.LaunchShape.For(rows * n);
        if (width == 8)
        {
            DriverSession.Launch("dct_inv_norm_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&source), (IntPtr)(&length), (IntPtr)(&total),
                (IntPtr)(&norm), (IntPtr)(&norm0));
            return;
        }

        float narrow = (float)norm;
        float dc = (float)norm0;
        DriverSession.Launch("dct_inv_norm_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&source), (IntPtr)(&length), (IntPtr)(&total),
            (IntPtr)(&narrow), (IntPtr)(&dc));
    }

    internal static void FrameWindow(int width, ulong signal, ulong window, ulong frames, int frameSize, int fftSize, int hop, int frameOffset, int signalLength, int localFrames)
    {
        uint frame = (uint)frameSize;
        uint fft = (uint)fftSize;
        uint hopBits = (uint)hop;
        uint offset = (uint)frameOffset;
        uint length = (uint)signalLength;
        uint total = (uint)(localFrames * fftSize);
        var shape = DriverSession.LaunchShape.For(localFrames * fftSize);
        DriverSession.Launch(Name(width, "frame_window"), shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&window), (IntPtr)(&frames),
            (IntPtr)(&frame), (IntPtr)(&fft), (IntPtr)(&hopBits),
            (IntPtr)(&offset), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void PackOla(int width, ulong signal, ulong blocks, int origin, int hop, int fftSize, int signalLength, int frames)
    {
        uint originBits = (uint)origin;
        uint hopBits = (uint)hop;
        uint fft = (uint)fftSize;
        uint length = (uint)signalLength;
        uint total = (uint)(frames * fftSize);
        var shape = DriverSession.LaunchShape.For(frames * fftSize);
        DriverSession.Launch(Name(width, "pack_ola"), shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&blocks),
            (IntPtr)(&originBits), (IntPtr)(&hopBits), (IntPtr)(&fft), (IntPtr)(&length), (IntPtr)(&total));
    }

    internal static void PackOls(int width, ulong signal, ulong tail, ulong block, int origin, int tailLength, int fftSize, int signalLength)
    {
        uint originBits = (uint)origin;
        uint tailBits = (uint)tailLength;
        uint fft = (uint)fftSize;
        uint length = (uint)signalLength;
        var shape = DriverSession.LaunchShape.For(fftSize);
        DriverSession.Launch(Name(width, "pack_ols"), shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&tail), (IntPtr)(&block),
            (IntPtr)(&originBits), (IntPtr)(&tailBits), (IntPtr)(&fft), (IntPtr)(&length));
    }

    internal static void CrossBins(int width, ulong realX, ulong imagX, ulong realY, ulong imagY, ulong powerX, ulong powerY, ulong crossReal, ulong crossImag, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "cross_bins"), shape.Blocks, shape.Threads,
            (IntPtr)(&realX), (IntPtr)(&imagX), (IntPtr)(&realY), (IntPtr)(&imagY),
            (IntPtr)(&powerX), (IntPtr)(&powerY), (IntPtr)(&crossReal), (IntPtr)(&crossImag),
            (IntPtr)(&n));
    }

    internal static void Coherence(int width, ulong powerX, ulong powerY, ulong crossReal, ulong crossImag, ulong destination, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "coherence"), shape.Blocks, shape.Threads,
            (IntPtr)(&powerX), (IntPtr)(&powerY), (IntPtr)(&crossReal), (IntPtr)(&crossImag),
            (IntPtr)(&destination), (IntPtr)(&n));
    }

    internal static void Transfer(int width, ulong powerX, ulong crossReal, ulong crossImag, ulong responseReal, ulong responseImag, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "transfer"), shape.Blocks, shape.Threads,
            (IntPtr)(&powerX), (IntPtr)(&crossReal), (IntPtr)(&crossImag),
            (IntPtr)(&responseReal), (IntPtr)(&responseImag), (IntPtr)(&n));
    }

    internal static void Upsample(int width, ulong source, ulong destination, int length, int factor)
    {
        uint n = (uint)length;
        uint step = (uint)factor;
        var shape = DriverSession.LaunchShape.For(length);
        DriverSession.Launch(Name(width, "upsample"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&n), (IntPtr)(&step));
    }

    internal static void Decimate(int width, ulong source, ulong destination, int count, int factor)
    {
        uint n = (uint)count;
        uint step = (uint)factor;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "decimate"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&n), (IntPtr)(&step));
    }

    internal static void SincResample(int width, ulong source, ulong destination, int sourceLength, int destinationLength, int order, float step, double stepWide)
    {
        uint srcLen = (uint)sourceLength;
        uint dstLen = (uint)destinationLength;
        uint taps = (uint)order;
        var shape = DriverSession.LaunchShape.For(destinationLength);
        if (width == 8)
        {
            double value = stepWide;
            DriverSession.Launch("sinc_resample_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&srcLen), (IntPtr)(&dstLen), (IntPtr)(&taps), (IntPtr)(&value));
            return;
        }

        float single = step;
        DriverSession.Launch("sinc_resample_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&srcLen), (IntPtr)(&dstLen), (IntPtr)(&taps), (IntPtr)(&single));
    }

    internal static void LombScargle(int width, ulong times, ulong samples, ulong freqs, ulong destination, int count, int freqCount, bool normalize, double energy)
    {
        uint sampleCount = (uint)count;
        uint frequencies = (uint)freqCount;
        uint flag = normalize ? 1u : 0u;
        var shape = DriverSession.LaunchShape.For(freqCount);
        if (width == 8)
        {
            double value = energy;
            DriverSession.Launch("lomb_scargle_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&times), (IntPtr)(&samples), (IntPtr)(&freqs), (IntPtr)(&destination),
                (IntPtr)(&sampleCount), (IntPtr)(&frequencies), (IntPtr)(&flag), (IntPtr)(&value));
            return;
        }

        float narrow = (float)energy;
        DriverSession.Launch("lomb_scargle_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&times), (IntPtr)(&samples), (IntPtr)(&freqs), (IntPtr)(&destination),
            (IntPtr)(&sampleCount), (IntPtr)(&frequencies), (IntPtr)(&flag), (IntPtr)(&narrow));
    }

    internal static void ArSpectrum(int width, ulong coeff, ulong sigma, ulong destination, int coeffCount, int fftSize, int bins, int samplingRate)
    {
        uint coefficients = (uint)coeffCount;
        uint fft = (uint)fftSize;
        uint binCount = (uint)bins;
        uint rate = (uint)samplingRate;
        var shape = DriverSession.LaunchShape.For(bins);
        DriverSession.Launch(Name(width, "ar_spectrum"), shape.Blocks, shape.Threads,
            (IntPtr)(&coeff), (IntPtr)(&sigma), (IntPtr)(&destination),
            (IntPtr)(&coefficients), (IntPtr)(&fft), (IntPtr)(&binCount), (IntPtr)(&rate));
    }

    internal static void MultitaperCombine(int width, ulong power, ulong lambdas, ulong variance, ulong destination, int tapers, int bins)
    {
        uint taperCount = (uint)tapers;
        uint binCount = (uint)bins;
        var shape = DriverSession.LaunchShape.For(bins);
        DriverSession.Launch(Name(width, "mt_combine"), shape.Blocks, shape.Threads,
            (IntPtr)(&power), (IntPtr)(&lambdas), (IntPtr)(&variance), (IntPtr)(&destination),
            (IntPtr)(&taperCount), (IntPtr)(&binCount));
    }

    internal static void LagCorrelation(int width, ulong samples, ulong correlation, int length, int order)
    {
        uint count = (uint)length;
        uint lags = (uint)order;
        var shape = DriverSession.LaunchShape.For(order + 1);
        DriverSession.Launch(Name(width, "lag_corr"), shape.Blocks, shape.Threads,
            (IntPtr)(&samples), (IntPtr)(&correlation), (IntPtr)(&count), (IntPtr)(&lags));
    }

    internal static void YuleLevinson(int width, ulong correlation, ulong coeff, ulong scratch, ulong sigma, int order)
    {
        uint lags = (uint)order;
        DriverSession.Launch(Name(width, "yule_levinson"), 1, 1,
            (IntPtr)(&correlation), (IntPtr)(&coeff), (IntPtr)(&scratch), (IntPtr)(&sigma), (IntPtr)(&lags));
    }

    internal static void Burg(int width, ulong samples, ulong forward, ulong backward, ulong coeff, ulong scratch, ulong sigma, int length, int order)
    {
        uint count = (uint)length;
        uint lags = (uint)order;
        DriverSession.Launch(Name(width, "burg"), 1, 1,
            (IntPtr)(&samples), (IntPtr)(&forward), (IntPtr)(&backward), (IntPtr)(&coeff),
            (IntPtr)(&scratch), (IntPtr)(&sigma), (IntPtr)(&count), (IntPtr)(&lags));
    }

    internal static void CovarianceSolve(int width, ulong samples, ulong matrix, ulong rhs, ulong coeff, ulong status, ulong sigma, int length, int order)
    {
        uint count = (uint)length;
        uint lags = (uint)order;
        DriverSession.Launch(Name(width, "covar_solve"), 1, 1,
            (IntPtr)(&samples), (IntPtr)(&matrix), (IntPtr)(&rhs), (IntPtr)(&coeff),
            (IntPtr)(&status), (IntPtr)(&sigma), (IntPtr)(&count), (IntPtr)(&lags));
    }

    internal static void PhaseUnwrap(int width, ulong real, ulong imag, ulong scratch, ulong delay, int n, double epsilon)
    {
        uint length = (uint)n;
        if (width == 8)
        {
            double value = epsilon;
            DriverSession.Launch("phase_unwrap_f64", 1, 1,
                (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&scratch), (IntPtr)(&delay), (IntPtr)(&length), (IntPtr)(&value));
            return;
        }

        float narrow = (float)epsilon;
        DriverSession.Launch("phase_unwrap_f32", 1, 1,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&scratch), (IntPtr)(&delay), (IntPtr)(&length), (IntPtr)(&narrow));
    }

    internal static void HartleyDiff(int width, ulong real, ulong imag, ulong destination, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "hartley_diff"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination), (IntPtr)(&n));
    }

    internal static void Goertzel(int width, ulong input, ulong real, ulong imag, int inputLength, int fftSize, int bins)
    {
        uint length = (uint)inputLength;
        uint fft = (uint)fftSize;
        uint binCount = (uint)bins;
        var shape = DriverSession.LaunchShape.For(bins);
        DriverSession.Launch(Name(width, "goertzel"), shape.Blocks, shape.Threads,
            (IntPtr)(&input), (IntPtr)(&real), (IntPtr)(&imag),
            (IntPtr)(&length), (IntPtr)(&fft), (IntPtr)(&binCount));
    }

    internal static void Dct1(int width, ulong input, ulong output, int n, int rows, bool normalize)
    {
        uint length = (uint)n;
        uint rowCount = (uint)rows;
        uint flag = normalize ? 1u : 0u;
        var shape = DriverSession.LaunchShape.For(rows * n);
        DriverSession.Launch(Name(width, "dct1"), shape.Blocks, shape.Threads,
            (IntPtr)(&input), (IntPtr)(&output), (IntPtr)(&length), (IntPtr)(&rowCount), (IntPtr)(&flag));
    }

    internal static void Preemphasis(int width, ulong signal, ulong frames, int frameSize, int hop, int frameOffset, int signalLength, int localFrames, double coeff)
    {
        uint frame = (uint)frameSize;
        uint hopBits = (uint)hop;
        uint offset = (uint)frameOffset;
        uint length = (uint)signalLength;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * frameSize);
        if (width == 8)
        {
            double value = coeff;
            DriverSession.Launch("preemphasis_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&signal), (IntPtr)(&frames), (IntPtr)(&frame), (IntPtr)(&hopBits),
                (IntPtr)(&offset), (IntPtr)(&length), (IntPtr)(&local), (IntPtr)(&value));
            return;
        }

        float narrow = (float)coeff;
        DriverSession.Launch("preemphasis_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&frames), (IntPtr)(&frame), (IntPtr)(&hopBits),
            (IntPtr)(&offset), (IntPtr)(&length), (IntPtr)(&local), (IntPtr)(&narrow));
    }

    internal static void LpcPack(int width, ulong frames, ulong block, ulong reversed, int frameSize, int fftSize, int localFrames)
    {
        uint frame = (uint)frameSize;
        uint fft = (uint)fftSize;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * fftSize);
        DriverSession.Launch(Name(width, "lpc_pack"), shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&block), (IntPtr)(&reversed),
            (IntPtr)(&frame), (IntPtr)(&fft), (IntPtr)(&local));
    }

    internal static void LpcProduct(int width, ulong realA, ulong imagA, ulong realB, ulong imagB, int count, int fftSize)
    {
        uint n = (uint)count;
        uint fft = (uint)fftSize;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "lpc_product"), shape.Blocks, shape.Threads,
            (IntPtr)(&realA), (IntPtr)(&imagA), (IntPtr)(&realB), (IntPtr)(&imagB),
            (IntPtr)(&n), (IntPtr)(&fft));
    }

    internal static void LpcLags(int width, ulong inverse, ulong correlation, int fftSize, int frameSize, int order, int localFrames)
    {
        uint fft = (uint)fftSize;
        uint frame = (uint)frameSize;
        uint lags = (uint)order;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * (order + 1));
        DriverSession.Launch(Name(width, "lpc_lags"), shape.Blocks, shape.Threads,
            (IntPtr)(&inverse), (IntPtr)(&correlation),
            (IntPtr)(&fft), (IntPtr)(&frame), (IntPtr)(&lags), (IntPtr)(&local));
    }

    internal static void LpcCorrelation(int width, ulong frames, ulong correlation, int frameSize, int order, int localFrames)
    {
        uint frame = (uint)frameSize;
        uint lags = (uint)order;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * (order + 1));
        DriverSession.Launch(Name(width, "lpc_corr"), shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&correlation), (IntPtr)(&frame), (IntPtr)(&lags), (IntPtr)(&local));
    }

    internal static void LpcLevinson(int width, ulong correlation, ulong coeff, ulong error, ulong scratch, int order, int frames)
    {
        uint lags = (uint)order;
        uint count = (uint)frames;
        var shape = DriverSession.LaunchShape.For(frames);
        DriverSession.Launch(Name(width, "lpc_levinson"), shape.Blocks, shape.Threads,
            (IntPtr)(&correlation), (IntPtr)(&coeff), (IntPtr)(&error), (IntPtr)(&scratch),
            (IntPtr)(&lags), (IntPtr)(&count));
    }

    internal static void Lifter(int width, ulong features, int featureCount, int lifterSize, int total)
    {
        uint featuresPerFrame = (uint)featureCount;
        uint lifter = (uint)lifterSize;
        uint count = (uint)total;
        var shape = DriverSession.LaunchShape.For(total);
        DriverSession.Launch(Name(width, "lifter"), shape.Blocks, shape.Threads,
            (IntPtr)(&features), (IntPtr)(&featuresPerFrame), (IntPtr)(&lifter), (IntPtr)(&count));
    }

    internal static void LpccCepstrum(int width, ulong coeff, ulong error, ulong output, int order, int featureCount, int frames)
    {
        uint lags = (uint)order;
        uint features = (uint)featureCount;
        uint count = (uint)frames;
        var shape = DriverSession.LaunchShape.For(frames);
        DriverSession.Launch(Name(width, "lpcc_cepstrum"), shape.Blocks, shape.Threads,
            (IntPtr)(&coeff), (IntPtr)(&error), (IntPtr)(&output),
            (IntPtr)(&lags), (IntPtr)(&features), (IntPtr)(&count));
    }

    internal static void Demean(int width, ulong source, ulong destination, int length)
    {
        uint count = (uint)length;
        DriverSession.Launch(Name(width, "demean"), 1, 1,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void FrameVariance(int width, ulong signal, ulong variance, int windowSize, int hop, int frameIndex)
    {
        uint window = (uint)windowSize;
        uint hopBits = (uint)hop;
        uint frame = (uint)frameIndex;
        DriverSession.Launch(Name(width, "frame_variance"), 1, 1,
            (IntPtr)(&signal), (IntPtr)(&variance), (IntPtr)(&window), (IntPtr)(&hopBits), (IntPtr)(&frame));
    }

    internal static void ScalePower(int width, ulong power, int count, int fftSize)
    {
        uint n = (uint)count;
        uint fft = (uint)fftSize;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "scale_power"), shape.Blocks, shape.Threads,
            (IntPtr)(&power), (IntPtr)(&n), (IntPtr)(&fft));
    }

    internal static void AddInto(int width, ulong destination, ulong source, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "add_into"), shape.Blocks, shape.Threads,
            (IntPtr)(&destination), (IntPtr)(&source), (IntPtr)(&n));
    }

    internal static void FinishSpectrum(int width, ulong spectrum, int bins, int frames, int samplingRate)
    {
        uint binCount = (uint)bins;
        uint frameCount = (uint)frames;
        uint rate = (uint)samplingRate;
        var shape = DriverSession.LaunchShape.For(bins);
        DriverSession.Launch(Name(width, "finish_spectrum"), shape.Blocks, shape.Threads,
            (IntPtr)(&spectrum), (IntPtr)(&binCount), (IntPtr)(&frameCount), (IntPtr)(&rate));
    }

    internal static void FrameGather(int width, ulong signal, ulong frames, int frameSize, int hop, int frameOffset, int signalLength, int localFrames)
    {
        uint frame = (uint)frameSize;
        uint hopBits = (uint)hop;
        uint offset = (uint)frameOffset;
        uint length = (uint)signalLength;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * frameSize);
        DriverSession.Launch(Name(width, "frame_gather"), shape.Blocks, shape.Threads,
            (IntPtr)(&signal), (IntPtr)(&frames), (IntPtr)(&frame), (IntPtr)(&hopBits),
            (IntPtr)(&offset), (IntPtr)(&length), (IntPtr)(&local));
    }

    internal static void FramePack(int width, ulong frames, ulong blocks, int frameSize, int fftSize, int localFrames)
    {
        uint frame = (uint)frameSize;
        uint fft = (uint)fftSize;
        uint local = (uint)localFrames;
        var shape = DriverSession.LaunchShape.For(localFrames * fftSize);
        DriverSession.Launch(Name(width, "frame_pack"), shape.Blocks, shape.Threads,
            (IntPtr)(&frames), (IntPtr)(&blocks), (IntPtr)(&frame), (IntPtr)(&fft), (IntPtr)(&local));
    }

    internal static void ComplexExp(int width, ulong real, ulong imag, int n, double delay)
    {
        uint length = (uint)n;
        var shape = DriverSession.LaunchShape.For(n);
        if (width == 8)
        {
            double value = delay;
            DriverSession.Launch("complex_exp_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&length), (IntPtr)(&value));
            return;
        }

        float narrow = (float)delay;
        DriverSession.Launch("complex_exp_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&length), (IntPtr)(&narrow));
    }

    internal static void SquareScale(int width, ulong data, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "square_scale"), shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&n));
    }

    internal static void PhaseDiff(int width, ulong source, ulong destination, int count)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "phase_diff"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&n));
    }

    internal static void SpectrumMap(int width, ulong real, ulong imag, ulong destination, int count, int fftSize, int kind)
    {
        uint n = (uint)count;
        uint fft = (uint)fftSize;
        uint mode = (uint)kind;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "spectrum_map"), shape.Blocks, shape.Threads,
            (IntPtr)(&real), (IntPtr)(&imag), (IntPtr)(&destination),
            (IntPtr)(&n), (IntPtr)(&fft), (IntPtr)(&mode));
    }

    internal static void Nonlinearity(int width, ulong data, int count, int mode, double floor, double epsilon)
    {
        uint n = (uint)count;
        uint kind = (uint)mode;
        var shape = DriverSession.LaunchShape.For(count);
        if (width == 8)
        {
            double floorValue = floor;
            double epsilonValue = epsilon;
            DriverSession.Launch("nonlinearity_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&kind), (IntPtr)(&floorValue), (IntPtr)(&epsilonValue));
            return;
        }

        float floorNarrow = (float)floor;
        float epsilonNarrow = (float)epsilon;
        DriverSession.Launch("nonlinearity_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&kind), (IntPtr)(&floorNarrow), (IntPtr)(&epsilonNarrow));
    }

    internal static void SumSquares(int width, ulong source, ulong destination, int length)
    {
        uint count = (uint)length;
        DriverSession.Launch(Name(width, "sum_squares"), 1, 1,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&count));
    }

    internal static void ScaleNorm(int width, ulong data, int count, double factor)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        if (width == 8)
        {
            double value = factor;
            DriverSession.Launch("scale_norm_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&value));
            return;
        }

        float narrow = (float)factor;
        DriverSession.Launch("scale_norm_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&narrow));
    }

    internal static void AddEpsilon(int width, ulong data, int count, double epsilon)
    {
        uint n = (uint)count;
        var shape = DriverSession.LaunchShape.For(count);
        if (width == 8)
        {
            double value = epsilon;
            DriverSession.Launch("add_epsilon_f64", shape.Blocks, shape.Threads,
                (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&value));
            return;
        }

        float narrow = (float)epsilon;
        DriverSession.Launch("add_epsilon_f32", shape.Blocks, shape.Threads,
            (IntPtr)(&data), (IntPtr)(&n), (IntPtr)(&narrow));
    }

    /// <summary>
    /// 16×16 tiled product. 256 threads, K tiles accumulate in thread order.
    /// </summary>
    internal static void Gemm(int width, ulong a, ulong b, ulong c, int rows, int depth, int columns)
    {
        uint m = (uint)rows;
        uint k = (uint)depth;
        uint n = (uint)columns;
        int tilesN = (columns + 15) / 16;
        int tilesM = (rows + 15) / 16;
        uint shared = (uint)(512 * width);
        DriverSession.Launch(Name(width, "gemm"), tilesM * tilesN, 256, shared,
            (IntPtr)(&a), (IntPtr)(&b), (IntPtr)(&c), (IntPtr)(&m), (IntPtr)(&k), (IntPtr)(&n));
    }

    internal static void Pack(int width, ulong source, int leading, int row, int column, int rows, int columns, ulong destination)
    {
        int count = rows * columns;
        if (count <= 0)
            return;
        uint ld = (uint)leading;
        uint row0 = (uint)row;
        uint column0 = (uint)column;
        uint m = (uint)rows;
        uint n = (uint)columns;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "pack"), shape.Blocks, shape.Threads,
            (IntPtr)(&source), (IntPtr)(&ld), (IntPtr)(&row0), (IntPtr)(&column0),
            (IntPtr)(&m), (IntPtr)(&n), (IntPtr)(&destination));
    }

    internal static void SubBlock(int width, ulong destination, int leading, int row, int column, ulong source, int rows, int columns)
    {
        int count = rows * columns;
        if (count <= 0)
            return;
        uint ld = (uint)leading;
        uint row0 = (uint)row;
        uint column0 = (uint)column;
        uint m = (uint)rows;
        uint n = (uint)columns;
        var shape = DriverSession.LaunchShape.For(count);
        DriverSession.Launch(Name(width, "sub_block"), shape.Blocks, shape.Threads,
            (IntPtr)(&destination), (IntPtr)(&ld), (IntPtr)(&row0), (IntPtr)(&column0),
            (IntPtr)(&source), (IntPtr)(&m), (IntPtr)(&n));
    }

    internal static void DiagAdd(int width, ulong a, int n, int start, float lambda)
    {
        if (width != 4)
            throw new InvalidOperationException("Float diagonal update requires a 4-byte element.");
        uint order = (uint)n;
        uint from = (uint)start;
        float value = lambda;
        DriverSession.Launch("diag_add_f32", 1, 1,
            (IntPtr)(&a), (IntPtr)(&order), (IntPtr)(&from), (IntPtr)(&value));
    }

    internal static void DiagAdd(int width, ulong a, int n, int start, double lambda)
    {
        if (width != 8)
            throw new InvalidOperationException("Double diagonal update requires an 8-byte element.");
        uint order = (uint)n;
        uint from = (uint)start;
        double value = lambda;
        DriverSession.Launch("diag_add_f64", 1, 1,
            (IntPtr)(&a), (IntPtr)(&order), (IntPtr)(&from), (IntPtr)(&value));
    }

    internal static void MaxAbs(int width, ulong source, ulong destination, int count)
    {
        uint n = (uint)count;
        DriverSession.Launch(Name(width, "max_abs"), 1, 1,
            (IntPtr)(&source), (IntPtr)(&destination), (IntPtr)(&n));
    }

    internal static void CholPanel(int width, ulong a, int n, int k, int kb, ulong flag)
    {
        uint order = (uint)n;
        uint start = (uint)k;
        uint panel = (uint)kb;
        DriverSession.Launch(Name(width, "chol_panel"), 1, 1,
            (IntPtr)(&a), (IntPtr)(&order), (IntPtr)(&start), (IntPtr)(&panel), (IntPtr)(&flag));
    }

    internal static void CholSolve(int width, ulong lower, ulong right, ulong solution, int n, int columns)
    {
        uint order = (uint)n;
        uint rhs = (uint)columns;
        DriverSession.Launch(Name(width, "chol_solve"), 1, 1,
            (IntPtr)(&lower), (IntPtr)(&right), (IntPtr)(&solution), (IntPtr)(&order), (IntPtr)(&rhs));
    }

    internal static void LuPanel(int width, ulong a, int n, int k, int kb, ulong pivot, ulong flag, float cutoff)
    {
        if (width != 4)
            throw new InvalidOperationException("Float LU requires a 4-byte element.");
        uint order = (uint)n;
        uint start = (uint)k;
        uint panel = (uint)kb;
        float limit = cutoff;
        DriverSession.Launch("lu_panel_f32", 1, 1,
            (IntPtr)(&a), (IntPtr)(&order), (IntPtr)(&start), (IntPtr)(&panel),
            (IntPtr)(&pivot), (IntPtr)(&flag), (IntPtr)(&limit));
    }

    internal static void LuPanel(int width, ulong a, int n, int k, int kb, ulong pivot, ulong flag, double cutoff)
    {
        if (width != 8)
            throw new InvalidOperationException("Double LU requires an 8-byte element.");
        uint order = (uint)n;
        uint start = (uint)k;
        uint panel = (uint)kb;
        double limit = cutoff;
        DriverSession.Launch("lu_panel_f64", 1, 1,
            (IntPtr)(&a), (IntPtr)(&order), (IntPtr)(&start), (IntPtr)(&panel),
            (IntPtr)(&pivot), (IntPtr)(&flag), (IntPtr)(&limit));
    }

    internal static void LuSolve(int width, ulong factors, ulong pivot, ulong right, ulong solution, int n, int columns)
    {
        uint order = (uint)n;
        uint rhs = (uint)columns;
        DriverSession.Launch(Name(width, "lu_solve"), 1, 1,
            (IntPtr)(&factors), (IntPtr)(&pivot), (IntPtr)(&right), (IntPtr)(&solution),
            (IntPtr)(&order), (IntPtr)(&rhs));
    }

    static string Name(int width, string stem) => width == 8 ? stem + "_f64" : stem + "_f32";
}

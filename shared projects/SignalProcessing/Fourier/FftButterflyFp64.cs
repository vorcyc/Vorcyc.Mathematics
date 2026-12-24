namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Double-precision radix-2 butterfly used by <see cref="FftFp64"/> and <see cref="RealFftFp64"/>.
/// </summary>
internal static class FftButterflyFp64
{
    /// <summary>
    /// Returns true when <paramref name="mode"/> and <paramref name="size"/> take the SIMD or parallel path.
    /// </summary>
    public static bool WillAccelerate(CpuExecutionMode mode, int size)
        => FftButterfly<double>.WillAccelerate(mode, size);

    /// <summary>
    /// Runs the in-place radix-2 stages and the bit-reversal permutation.
    /// </summary>
    public static void Transform(
        double[] re,
        double[] im,
        int size,
        bool inverse,
        CpuExecutionMode mode,
        ComputingContext? context = null)
        => FftButterfly<double>.Transform(re, im, size, inverse, mode, context);
}

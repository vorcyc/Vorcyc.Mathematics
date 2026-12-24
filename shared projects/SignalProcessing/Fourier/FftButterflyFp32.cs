namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Single-precision radix-2 butterfly used by <see cref="FftFp32"/> and <see cref="RealFftFp32"/>.
/// </summary>
internal static class FftButterflyFp32
{
    /// <summary>
    /// Returns true when <paramref name="mode"/> and <paramref name="size"/> take the SIMD or parallel path.
    /// </summary>
    public static bool WillAccelerate(CpuExecutionMode mode, int size)
        => FftButterfly<float>.WillAccelerate(mode, size);

    /// <summary>
    /// Runs the in-place radix-2 stages and the bit-reversal permutation.
    /// </summary>
    public static void Transform(
        float[] re,
        float[] im,
        int size,
        bool inverse,
        CpuExecutionMode mode,
        ComputingContext? context = null)
        => FftButterfly<float>.Transform(re, im, size, inverse, mode, context);
}

using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Resolves an FFT length from a requested size and a frame or window length.
/// Each method keeps the rule already used by its callers.
/// </summary>
public static class FftSize
{
    /// <summary>
    /// Keeps <paramref name="requested"/> when it is strictly larger than <paramref name="frame"/>.
    /// Otherwise returns the next power of two of the frame. The result is not forced to a power of two.
    /// </summary>
    public static int ExplicitIfLarger(int requested, int frame)
        => requested > frame ? requested : frame.NextPowerOf2;

    /// <summary>
    /// Keeps <paramref name="requested"/> when it is at least <paramref name="window"/>.
    /// Otherwise returns the next power of two of the window.
    /// A positive <paramref name="minimum"/> raises a smaller result and, on that branch, treats a non-positive window as 1.
    /// </summary>
    public static int AtLeast(int requested, int window, int minimum = 0)
    {
        int size = requested >= window
            ? requested
            : (minimum > 0 ? Math.Max(window, 1) : window).NextPowerOf2;
        if (size < minimum)
            size = minimum;
        return size;
    }

    /// <summary>
    /// Resolves a length that is at least <paramref name="minimum"/> and a power of two.
    /// A requested length that already covers <paramref name="window"/> is kept, then raised when it is not a power of two.
    /// </summary>
    public static int RoundUp(int requested, int window, int minimum = 2)
    {
        int size = requested >= window ? requested : window.NextPowerOf2;
        if (size < minimum)
            size = minimum;
        if ((size & (size - 1)) != 0)
            size = Math.Max(size, minimum).NextPowerOf2;
        return size;
    }

    /// <summary>
    /// Returns <paramref name="size"/> when it is a power of two and at least 2.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The size is below 2 or not a power of two.</exception>
    public static int Require(int size)
    {
        if (size < 2 || !size.IsPowerOf2)
            throw new ArgumentOutOfRangeException(nameof(size), "FFT size must be a power of two and at least 2.");
        return size;
    }
}

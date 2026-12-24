namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>The four storage types accepted by device kernels.</summary>
/// <remarks>
/// <see cref="float"/> and <see cref="double"/> are computed at that width.
/// <see cref="Half"/> and <see cref="BFloat16"/> are widened to float and rounded back on write.
/// </remarks>
internal static class ElementKind
{
    internal static void Check<T>() where T : unmanaged
    {
        if (typeof(T) == typeof(float) || typeof(T) == typeof(double)
            || typeof(T) == typeof(Half) || typeof(T) == typeof(BFloat16))
            return;
        throw new NotSupportedException("CUDA kernels accept float, double, Half, and BFloat16.");
    }

    internal static bool IsNarrow<T>() where T : unmanaged
        => typeof(T) == typeof(Half) || typeof(T) == typeof(BFloat16);

    internal static bool IsBFloat<T>() where T : unmanaged
        => typeof(T) == typeof(BFloat16);

    /// <summary>4 for float and the narrow formats, 8 for double.</summary>
    internal static int ComputeWidth<T>() where T : unmanaged
        => typeof(T) == typeof(double) ? 8 : 4;

    internal static double ToDouble<T>(T value) where T : unmanaged
    {
        if (typeof(T) == typeof(float))
            return (float)(object)value;
        if (typeof(T) == typeof(double))
            return (double)(object)value;
        if (typeof(T) == typeof(Half))
            return (float)(Half)(object)value;
        if (typeof(T) == typeof(BFloat16))
            return ((BFloat16)(object)value).ToSingle();
        throw new NotSupportedException("CUDA kernels accept float, double, Half, and BFloat16.");
    }

    internal static T FromDouble<T>(double value) where T : unmanaged
    {
        if (typeof(T) == typeof(float))
            return (T)(object)(float)value;
        if (typeof(T) == typeof(double))
            return (T)(object)value;
        if (typeof(T) == typeof(Half))
            return (T)(object)(Half)(float)value;
        if (typeof(T) == typeof(BFloat16))
            return (T)(object)BFloat16.FromSingle((float)value);
        throw new NotSupportedException("CUDA kernels accept float, double, Half, and BFloat16.");
    }
}

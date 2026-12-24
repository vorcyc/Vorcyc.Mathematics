namespace Vorcyc.Mathematics.Extensions.Vulkan.Internal;

internal static class Element
{
    internal static int Width<T>() where T : unmanaged
    {
        if (typeof(T) == typeof(float))
            return 4;
        if (typeof(T) == typeof(double))
            return 8;
        throw new NotSupportedException("Vulkan compute accepts float or double.");
    }

    internal static double ToDouble<T>(T value) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
            return (double)(object)value;
        if (typeof(T) == typeof(float))
            return (float)(object)value;
        throw new NotSupportedException("Vulkan compute accepts float or double.");
    }

    internal static T FromDouble<T>(double value) where T : unmanaged
    {
        if (typeof(T) == typeof(double))
            return (T)(object)value;
        if (typeof(T) == typeof(float))
            return (T)(object)(float)value;
        throw new NotSupportedException("Vulkan compute accepts float or double.");
    }
}

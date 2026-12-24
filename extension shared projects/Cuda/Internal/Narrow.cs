namespace Vorcyc.Mathematics.Extensions.Cuda.Internal;

/// <summary>Widens half and bfloat16 to float, then rounds the float result back, ties to even.</summary>
/// <remarks>Bfloat16 requires compute capability 8.0. The caller's buffer stays 16 bits wide.</remarks>
internal static class Narrow
{
    internal static void Gate<T>() where T : unmanaged
    {
        if (typeof(T) == typeof(BFloat16))
            DriverSession.EnsureBf16();
    }

    internal static CudaBuffer<float> Load<T>(CudaBuffer<T> source) where T : unmanaged
    {
        var buffer = new CudaBuffer<float>(source.Length);
        if (typeof(T) == typeof(BFloat16))
            Ptx.WidenBFloat(source.DevicePointer, buffer.DevicePointer, source.Length);
        else
            Ptx.WidenHalf(source.DevicePointer, buffer.DevicePointer, source.Length);
        return buffer;
    }

    internal static void Store<T>(CudaBuffer<float> source, CudaBuffer<T> destination, int count) where T : unmanaged
    {
        if (typeof(T) == typeof(BFloat16))
            Ptx.NarrowBFloat(source.DevicePointer, destination.DevicePointer, count);
        else
            Ptx.NarrowHalf(source.DevicePointer, destination.DevicePointer, count);
    }
}

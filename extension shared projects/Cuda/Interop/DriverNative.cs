using System.Runtime.InteropServices;

namespace Vorcyc.Mathematics.Extensions.Cuda.Interop;

internal static partial class DriverNative
{
    [LibraryImport("nvcuda", EntryPoint = "cuInit")]
    internal static partial int Init(uint flags);

    [LibraryImport("nvcuda", EntryPoint = "cuDriverGetVersion")]
    internal static partial int DriverGetVersion(out int version);

    [LibraryImport("nvcuda", EntryPoint = "cuDeviceGetCount")]
    internal static partial int DeviceGetCount(out int count);

    [LibraryImport("nvcuda", EntryPoint = "cuDeviceGet")]
    internal static partial int DeviceGet(out int device, int ordinal);

    [LibraryImport("nvcuda", EntryPoint = "cuDeviceGetName")]
    internal static partial int DeviceGetName(IntPtr name, int length, int device);

    [LibraryImport("nvcuda", EntryPoint = "cuDeviceTotalMem_v2")]
    internal static partial int DeviceTotalMem(out ulong bytes, int device);

    [LibraryImport("nvcuda", EntryPoint = "cuDeviceGetAttribute")]
    internal static partial int DeviceGetAttribute(out int value, int attribute, int device);

    [LibraryImport("nvcuda", EntryPoint = "cuDevicePrimaryCtxRetain")]
    internal static partial int PrimaryCtxRetain(out IntPtr context, int device);

    [LibraryImport("nvcuda", EntryPoint = "cuCtxSetCurrent")]
    internal static partial int CtxSetCurrent(IntPtr context);

    [LibraryImport("nvcuda", EntryPoint = "cuCtxSynchronize")]
    internal static partial int CtxSynchronize();

    [LibraryImport("nvcuda", EntryPoint = "cuMemAlloc_v2")]
    internal static partial int MemAlloc(out ulong devicePointer, ulong bytes);

    [LibraryImport("nvcuda", EntryPoint = "cuMemFree_v2")]
    internal static partial int MemFree(ulong devicePointer);

    [LibraryImport("nvcuda", EntryPoint = "cuMemcpyHtoD_v2")]
    internal static partial int MemcpyHtoD(ulong destination, IntPtr source, ulong bytes);

    [LibraryImport("nvcuda", EntryPoint = "cuMemcpyDtoH_v2")]
    internal static partial int MemcpyDtoH(IntPtr destination, ulong source, ulong bytes);

    [LibraryImport("nvcuda", EntryPoint = "cuMemcpyDtoD_v2")]
    internal static partial int MemcpyDtoD(ulong destination, ulong source, ulong bytes);

    [LibraryImport("nvcuda", EntryPoint = "cuMemsetD8_v2")]
    internal static partial int MemsetD8(ulong destination, byte value, ulong bytes);

    [LibraryImport("nvcuda", EntryPoint = "cuModuleLoadDataEx")]
    internal static partial int ModuleLoadDataEx(out IntPtr module, IntPtr image, uint numOptions, IntPtr options, IntPtr optionValues);

    [LibraryImport("nvcuda", EntryPoint = "cuModuleGetFunction", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int ModuleGetFunction(out IntPtr function, IntPtr module, string name);

    [LibraryImport("nvcuda", EntryPoint = "cuLaunchKernel")]
    internal static partial int LaunchKernel(
        IntPtr function,
        uint gridX, uint gridY, uint gridZ,
        uint blockX, uint blockY, uint blockZ,
        uint sharedMemoryBytes,
        IntPtr stream,
        IntPtr kernelParameters,
        IntPtr extra);

    [LibraryImport("nvcuda", EntryPoint = "cuGetErrorName")]
    internal static partial int GetErrorName(int error, out IntPtr name);

    [LibraryImport("nvcuda", EntryPoint = "cuGetErrorString")]
    internal static partial int GetErrorString(int error, out IntPtr text);
}

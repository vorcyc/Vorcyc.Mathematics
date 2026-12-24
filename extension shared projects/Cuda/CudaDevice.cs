using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Detects the NVIDIA driver. The probe loads <c>nvcuda.dll</c> only, never the CUDA Toolkit.
/// </summary>
/// <remarks>
/// <see cref="IsAvailable"/> probes once and caches the result. A missing driver makes these properties report unavailable; it does not throw.
/// A later compute call throws <see cref="CudaException"/>.
/// </remarks>
public static class CudaDevice
{
    /// <summary>
    /// <see langword="true"/> when device 0 can be retained. The result is cached for the process.
    /// </summary>
    public static bool IsAvailable => DriverSession.TryAvailable(out _);

    /// <summary>Why <see cref="IsAvailable"/> is <see langword="false"/>, or <see langword="null"/> when a device is ready.</summary>
    public static string? UnavailableReason
        => IsAvailable ? null : DriverSession.UnavailableReason;

    /// <summary>Device 0, or <see langword="null"/> when <see cref="IsAvailable"/> is <see langword="false"/>.</summary>
    public static CudaDeviceInfo? Info
        => IsAvailable ? DriverSession.Info : null;
}

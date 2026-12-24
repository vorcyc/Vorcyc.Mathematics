using Vorcyc.Mathematics.Extensions.Vulkan.Internal;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>
/// Detects a Vulkan 1.2 compute device. The probe loads <c>vulkan-1.dll</c> only.
/// </summary>
/// <remarks>
/// <see cref="IsAvailable"/> probes once and caches the result. A missing loader or device does not throw.
/// A later compute call throws <see cref="VulkanException"/>.
/// The default device is the discrete GPU with the most device-local memory.
/// <see cref="UseDevice"/> selects an eligible device by index and must run before the first probe.
/// NVIDIA GPUs remain usable here; the CUDA package is the NVIDIA path.
/// </remarks>
public static class VulkanDevice
{
    /// <summary>
    /// <see langword="true"/> when a Vulkan 1.2 compute device was retained.
    /// </summary>
    public static bool IsAvailable => Session.TryAvailable(out _);

    /// <summary>Why <see cref="IsAvailable"/> is <see langword="false"/>, or <see langword="null"/> when a device is ready.</summary>
    public static string? UnavailableReason => Session.UnavailableReason;

    /// <summary>The selected device, or <see langword="null"/> when <see cref="IsAvailable"/> is <see langword="false"/>.</summary>
    public static VulkanDeviceInfo? Info => Session.Info;

    /// <summary>Number of Vulkan 1.2 discrete or integrated GPUs with a compute queue.</summary>
    public static int EligibleCount => Session.EligibleCount;

    /// <summary>
    /// Selects an eligible device by enumeration order.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">A probe has already run.</exception>
    public static void UseDevice(int index) => Session.UseDevice(index);
}

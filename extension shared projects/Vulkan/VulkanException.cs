namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>
/// A Vulkan call failed, or no compute device is available.
/// </summary>
/// <remarks>
/// <see cref="VulkanDevice.IsAvailable"/> reports a missing loader or device without throwing.
/// Compute calls throw this exception instead.
/// </remarks>
public sealed class VulkanException : Exception
{
    /// <summary>Creates an exception whose driver code is unknown.</summary>
    public VulkanException(string message) : base(message)
    {
    }

    /// <summary>Creates an exception for a Vulkan result code.</summary>
    public VulkanException(string message, int driverError) : base(message)
    {
        DriverError = driverError;
    }

    /// <summary>Vulkan result. <c>0</c> means the failure was not a result code.</summary>
    public int DriverError { get; }

    /// <summary><see langword="true"/> when the device or the host ran out of memory.</summary>
    public bool IsOutOfMemory => DriverError == -1 || DriverError == -2;
}

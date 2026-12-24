namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Properties of the Vulkan device used by this process.</summary>
public sealed class VulkanDeviceInfo
{
    internal VulkanDeviceInfo(
        string name,
        string vendor,
        uint vendorId,
        uint apiVersion,
        uint driverVersion,
        int deviceType,
        ulong deviceMemory,
        uint sharedMemory,
        uint workGroupInvocations,
        int tile,
        bool supportsDouble,
        int doubleTile)
    {
        Name = name;
        Vendor = vendor;
        VendorId = vendorId;
        ApiVersion = apiVersion;
        DriverVersion = driverVersion;
        Discrete = deviceType == 2;
        DeviceMemory = deviceMemory;
        SharedMemory = sharedMemory;
        WorkGroupInvocations = workGroupInvocations;
        Tile = tile;
        SupportsDouble = supportsDouble;
        DoubleTile = doubleTile;
    }

    /// <summary>Device name reported by the driver.</summary>
    public string Name { get; }

    /// <summary>Vendor name when it is recognized, otherwise a hexadecimal vendor id.</summary>
    public string Vendor { get; }

    /// <summary>PCI vendor id.</summary>
    public uint VendorId { get; }

    /// <summary>Vulkan API version packed by the specification.</summary>
    public uint ApiVersion { get; }

    /// <summary>Vendor-specific driver version.</summary>
    public uint DriverVersion { get; }

    /// <summary><see langword="true"/> for a discrete GPU.</summary>
    public bool Discrete { get; }

    /// <summary>Device-local memory, in bytes.</summary>
    public ulong DeviceMemory { get; }

    /// <summary>Maximum compute shared memory, in bytes.</summary>
    public uint SharedMemory { get; }

    /// <summary>Maximum invocations in one compute workgroup.</summary>
    public uint WorkGroupInvocations { get; }

    /// <summary>Longest single-pass float FFT. Longer powers of two use four-step up to <c>Tile * Tile</c>.</summary>
    public int Tile { get; }

    /// <summary><see langword="true"/> when the device enabled <c>shaderFloat64</c> and a double FFT pipeline was created.</summary>
    public bool SupportsDouble { get; }

    /// <summary>Longest single-pass double FFT, or 0 when <see cref="SupportsDouble"/> is false. The four-step cap is <c>DoubleTile * DoubleTile</c>.</summary>
    public int DoubleTile { get; }

    /// <summary>API version as <c>major.minor.patch</c>.</summary>
    public string ApiVersionText
    {
        get
        {
            uint major = ApiVersion >> 22;
            uint minor = (ApiVersion >> 12) & 0x3ff;
            uint patch = ApiVersion & 0xfff;
            return major.ToString() + "." + minor.ToString() + "." + patch.ToString();
        }
    }

    /// <summary>Name, vendor, API version, tile, and memory.</summary>
    public override string ToString()
    {
        string kind = Discrete ? "discrete" : "integrated";
        string wide = SupportsDouble ? ", double tile " + DoubleTile.ToString() : ", double off";
        return $"{Name}, {Vendor}, {kind}, Vulkan {ApiVersionText}, driver 0x{DriverVersion:X}, tile {Tile}{wide}, {DeviceMemory / (1024 * 1024)} MiB, shared {SharedMemory} B, {WorkGroupInvocations} threads";
    }
}

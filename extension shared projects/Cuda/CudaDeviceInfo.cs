namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>Properties of the CUDA device used by this process.</summary>
public sealed class CudaDeviceInfo
{
    internal CudaDeviceInfo(string name, int computeMajor, int computeMinor, int multiprocessors, ulong totalMemory, int driverVersion)
    {
        Name = name;
        ComputeMajor = computeMajor;
        ComputeMinor = computeMinor;
        MultiprocessorCount = multiprocessors;
        TotalMemory = totalMemory;
        DriverVersion = driverVersion;
    }

    /// <summary>Device name reported by the driver.</summary>
    public string Name { get; }

    /// <summary>Compute capability major version.</summary>
    public int ComputeMajor { get; }

    /// <summary>Compute capability minor version.</summary>
    public int ComputeMinor { get; }

    /// <summary>Number of streaming multiprocessors.</summary>
    public int MultiprocessorCount { get; }

    /// <summary>Total device memory, in bytes.</summary>
    public ulong TotalMemory { get; }

    /// <summary>Driver-supported CUDA version, encoded as major * 1000 + minor * 10.</summary>
    public int DriverVersion { get; }

    /// <summary>Driver-supported CUDA version, such as <c>12.8</c>.</summary>
    public string DriverVersionText
    {
        get
        {
            int major = DriverVersion / 1000;
            int minor = (DriverVersion % 1000) / 10;
            return major + "." + minor.ToString();
        }
    }

    /// <summary>Name, architecture, driver version, and memory.</summary>
    public override string ToString()
        => $"{Name}, sm_{ComputeMajor}{ComputeMinor}, CUDA {DriverVersionText}, {TotalMemory / (1024 * 1024)} MiB";
}

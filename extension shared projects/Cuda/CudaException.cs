namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// A CUDA driver call failed, or no NVIDIA driver is available.
/// </summary>
/// <remarks>
/// <see cref="CudaDevice.IsAvailable"/> reports a missing driver without throwing. Compute calls throw this exception instead.
/// </remarks>
public sealed class CudaException : Exception
{
    /// <summary>Creates an exception whose driver code is unknown.</summary>
    public CudaException(string message) : base(message)
    {
    }

    /// <summary>Creates an exception for a driver status code.</summary>
    public CudaException(string message, int driverError) : base(message)
    {
        DriverError = driverError;
    }

    /// <summary>Driver status. <c>2</c> is out of memory. <c>0</c> means the failure was not a driver status.</summary>
    public int DriverError { get; }

    /// <summary><see langword="true"/> when the driver reported <c>CUDA_ERROR_OUT_OF_MEMORY</c>.</summary>
    public bool IsOutOfMemory => DriverError == 2;
}

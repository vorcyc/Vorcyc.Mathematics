using System.Runtime.CompilerServices;
using Vorcyc.Mathematics.Extensions.Cuda.Internal;

namespace Vorcyc.Mathematics.Extensions.Cuda;

/// <summary>
/// Device memory for one contiguous run of unmanaged elements.
/// </summary>
/// <remarks>
/// The allocation lives until <see cref="Dispose"/>. A second dispose does nothing.
/// Construction throws <see cref="CudaException"/> when the driver is unavailable or the allocation fails.
/// </remarks>
/// <typeparam name="T">Element type. Compute accepts <see cref="float"/>, <see cref="double"/>, <see cref="Half"/>, and <see cref="BFloat16"/>.</typeparam>
public sealed class CudaBuffer<T> : IDisposable where T : unmanaged
{
    readonly ulong _elementSize;
    ulong _device;
    int _disposed;

    /// <summary>Allocates <paramref name="length"/> elements on device 0.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is not positive.</exception>
    /// <exception cref="CudaException">The driver is unavailable or the allocation failed.</exception>
    public CudaBuffer(int length)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length), "Length must be positive.");
        _elementSize = (ulong)Unsafe.SizeOf<T>();
        if (_elementSize == 0 || (ulong)length > ulong.MaxValue / _elementSize)
            throw new ArgumentOutOfRangeException(nameof(length), "Allocation is too large.");

        using var session = DriverSession.Open();
        _device = DriverSession.Alloc((ulong)length * _elementSize);
        Length = length;
    }

    /// <summary>Number of elements.</summary>
    public int Length { get; }

    internal ulong DevicePointer
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return _device;
        }
    }

    /// <summary>Copies <paramref name="host"/> into the device buffer at <paramref name="offset"/>.</summary>
    public void Upload(ReadOnlySpan<T> host, int offset = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if ((uint)offset > (uint)Length || host.Length > Length - offset)
            throw new ArgumentOutOfRangeException(nameof(offset));

        using var session = DriverSession.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (host.Length == 0)
            return;
        UploadCore(host, offset);
    }

    /// <summary>Copies <paramref name="host"/>.Length elements from the device buffer at <paramref name="offset"/>.</summary>
    public void Download(Span<T> host, int offset = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if ((uint)offset > (uint)Length || host.Length > Length - offset)
            throw new ArgumentOutOfRangeException(nameof(offset));

        using var session = DriverSession.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (host.Length == 0)
            return;
        DownloadCore(host, offset);
    }

    /// <summary>Sets every byte of the allocation to zero.</summary>
    public void Clear()
    {
        using var session = DriverSession.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        DriverSession.Memset(_device, (ulong)Length * _elementSize, 0);
    }

    /// <summary>Releases the device allocation. A second call does nothing.</summary>
    public void Dispose()
    {
        using var session = DriverSession.Open();
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        ulong pointer = _device;
        _device = 0;
        DriverSession.Free(pointer);
        GC.SuppressFinalize(this);
    }

    /// <summary>Releases the device allocation if <see cref="Dispose"/> was not called.</summary>
    ~CudaBuffer()
    {
        try
        {
            Dispose();
        }
        catch (Exception)
        {
        }
    }

    unsafe void UploadCore(ReadOnlySpan<T> host, int offset)
    {
        fixed (T* pointer = host)
        {
            DriverSession.CopyHostToDevice(
                _device + (ulong)offset * _elementSize,
                (IntPtr)pointer,
                (ulong)host.Length * _elementSize);
        }
    }

    unsafe void DownloadCore(Span<T> host, int offset)
    {
        fixed (T* pointer = host)
        {
            DriverSession.CopyDeviceToHost(
                (IntPtr)pointer,
                _device + (ulong)offset * _elementSize,
                (ulong)host.Length * _elementSize);
        }
    }
}

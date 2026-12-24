using Vorcyc.Mathematics.Extensions.Vulkan.Internal;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Device memory for one contiguous run of <see cref="float"/> or <see cref="double"/> values.</summary>
/// <remarks>
/// The allocation lives until <see cref="Dispose"/>. A second dispose does nothing.
/// Construction throws <see cref="NotSupportedException"/> for any other element type, before the device is touched.
/// Construction throws <see cref="VulkanException"/> when no device is available, double is requested without <c>shaderFloat64</c>, or the allocation fails.
/// </remarks>
public sealed class VulkanBuffer<T> : IDisposable where T : unmanaged
{
    GpuBuffer? _buffer;
    int _disposed;

    /// <summary>Allocates <paramref name="length"/> elements on the selected device.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is not positive.</exception>
    /// <exception cref="NotSupportedException"><typeparamref name="T"/> is neither <see cref="float"/> nor <see cref="double"/>.</exception>
    /// <exception cref="VulkanException">No device is available, double is unsupported, or the allocation failed.</exception>
    public VulkanBuffer(int length)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length), "Length must be positive.");
        int width = Element.Width<T>();
        using var lease = Session.Lease.Open();
        _buffer = Session.Alloc(length, width);
        Length = length;
    }

    /// <summary>Number of elements.</summary>
    public int Length { get; }

    internal GpuBuffer Handle
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, this);
            return _buffer ?? throw new ObjectDisposedException(nameof(VulkanBuffer<T>));
        }
    }

    /// <summary>Copies <paramref name="host"/> into the device buffer at <paramref name="offset"/>.</summary>
    public void Upload(ReadOnlySpan<T> host, int offset = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if ((uint)offset > (uint)Length || host.Length > Length - offset)
            throw new ArgumentOutOfRangeException(nameof(offset));
        using var lease = Session.Lease.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (host.Length == 0)
            return;
        Session.Upload(Handle, host, offset);
    }

    /// <summary>Copies <paramref name="host"/>.Length elements from the device buffer at <paramref name="offset"/>.</summary>
    public void Download(Span<T> host, int offset = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if ((uint)offset > (uint)Length || host.Length > Length - offset)
            throw new ArgumentOutOfRangeException(nameof(offset));
        using var lease = Session.Lease.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (host.Length == 0)
            return;
        Session.Download(Handle, host, offset);
    }

    /// <summary>Sets every element in the allocation to zero.</summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        using var lease = Session.Lease.Open();
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        Session.Clear(Handle, 0, Length);
    }

    /// <summary>Releases the device allocation.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        using var lease = Session.Lease.Open();
        Session.Free(_buffer);
        _buffer = null;
    }
}

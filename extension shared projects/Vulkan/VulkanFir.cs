using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Extensions.Vulkan.Internal;
using Vorcyc.Mathematics.Extensions.Vulkan.Interop;

namespace Vorcyc.Mathematics.Extensions.Vulkan;

/// <summary>Direct and block FIR convolution kept in device memory.</summary>
/// <remarks>
/// <see cref="Direct"/> writes <c>signal.Length + kernel.Length - 1</c> samples, the same sum as
/// <c>FirFilter&lt;T&gt;.ApplyDifferenceEquation</c>.
/// </remarks>
public static class VulkanFir
{
    /// <summary>Full linear convolution. Writes <c>signal.Length + kernel.Length - 1</c> samples.</summary>
    public static void Direct<T>(VulkanBuffer<T> signal, VulkanBuffer<T> kernel, VulkanBuffer<T> output) where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(kernel);
        ArgumentNullException.ThrowIfNull(output);
        if (signal.Length < 1 || kernel.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(signal), "Signal and kernel must be non-empty.");
        int full = checked(signal.Length + kernel.Length - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output) || ReferenceEquals(kernel, output) || ReferenceEquals(signal, kernel))
            throw new ArgumentException("Signal, kernel, and output must be distinct.");

        using var lease = Session.Lease.Open();
        Session.Dispatch(
            Session.Named(signal.Handle.Width, "direct_fir"),
            Session.Groups(full),
            new PushConstants { A = (uint)signal.Length, B = (uint)kernel.Length, C = (uint)full },
            signal.Handle, kernel.Handle, output.Handle);
    }

    /// <summary>Overlap-add convolver. <paramref name="fftSize"/> is rounded up to a power of two.</summary>
    public static VulkanBlockConvolver<T> OverlapAdd<T>(ReadOnlySpan<T> kernel, int fftSize) where T : unmanaged
        => new(kernel, fftSize, overlapSave: false);

    /// <summary>Overlap-save convolver. <paramref name="fftSize"/> is rounded up to a power of two.</summary>
    public static VulkanBlockConvolver<T> OverlapSave<T>(ReadOnlySpan<T> kernel, int fftSize) where T : unmanaged
        => new(kernel, fftSize, overlapSave: true);
}

/// <summary>
/// Overlap-add or overlap-save convolution. The kernel spectrum stays on the device.
/// </summary>
/// <remarks>
/// <see cref="Apply"/> resets and writes <c>signal.Length + kernel length - 1</c> samples, including the flushed tail.
/// <see cref="Process"/> keeps the overlap and emits one sample per input sample.
/// <c>fftSize</c> rounds up to a power of two and must cover the kernel. The hop is <c>fftSize - kernel length + 1</c>.
/// </remarks>
public sealed class VulkanBlockConvolver<T> : IDisposable where T : unmanaged
{
    readonly bool _overlapAdd;
    readonly int _bins;
    readonly int _tailLength;
    readonly VulkanBuffer<T> _kernelReal;
    readonly VulkanBuffer<T> _kernelImag;
    readonly VulkanBuffer<T> _tail;
    readonly VulkanBuffer<T> _time;
    readonly VulkanBuffer<T> _spectrumReal;
    readonly VulkanBuffer<T> _spectrumImag;
    int _disposed;

    internal VulkanBlockConvolver(ReadOnlySpan<T> kernel, int fftSize, bool overlapSave)
    {
        if (kernel.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(kernel), "Kernel must be non-empty.");
        if (fftSize < 1)
            throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be positive.");

        FftSize = fftSize.NextPowerOf2;
        if (kernel.Length > FftSize)
            throw new ArgumentOutOfRangeException(nameof(kernel), "Kernel is longer than the FFT.");
        VulkanFft.RequirePowerOfTwo(FftSize, nameof(fftSize));
        KernelLength = kernel.Length;
        HopSize = FftSize - KernelLength + 1;
        _bins = FftSize / 2 + 1;
        _tailLength = Math.Max(0, KernelLength - 1);
        _overlapAdd = !overlapSave;

        using var lease = Session.Lease.Open();
        FftPlan.Require(Math.Max(FftSize / 2, 1), Element.Width<T>());
        VulkanBuffer<T>? kernelReal = null;
        VulkanBuffer<T>? kernelImag = null;
        VulkanBuffer<T>? tail = null;
        VulkanBuffer<T>? time = null;
        VulkanBuffer<T>? spectrumReal = null;
        VulkanBuffer<T>? spectrumImag = null;
        try
        {
            kernelReal = new VulkanBuffer<T>(_bins);
            kernelImag = new VulkanBuffer<T>(_bins);
            tail = new VulkanBuffer<T>(Math.Max(_tailLength, 1));
            time = new VulkanBuffer<T>(FftSize);
            spectrumReal = new VulkanBuffer<T>(_bins);
            spectrumImag = new VulkanBuffer<T>(_bins);
            tail.Clear();
            using var padded = new VulkanBuffer<T>(FftSize);
            padded.Clear();
            padded.Upload(kernel);
            FftPlan.RealForward(padded.Handle, kernelReal.Handle, kernelImag.Handle, FftSize, 1);
            _kernelReal = kernelReal;
            _kernelImag = kernelImag;
            _tail = tail;
            _time = time;
            _spectrumReal = spectrumReal;
            _spectrumImag = spectrumImag;
        }
        catch
        {
            kernelReal?.Dispose();
            kernelImag?.Dispose();
            tail?.Dispose();
            time?.Dispose();
            spectrumReal?.Dispose();
            spectrumImag?.Dispose();
            throw;
        }
    }

    /// <summary>FFT length after rounding up to a power of two.</summary>
    public int FftSize { get; }

    /// <summary>Kernel length.</summary>
    public int KernelLength { get; }

    /// <summary>Samples consumed and produced by one block.</summary>
    public int HopSize { get; }

    /// <summary>Clears the retained overlap.</summary>
    public void Reset()
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (_tailLength == 0)
            return;
        using var lease = Session.Lease.Open();
        Session.Clear(_tail.Handle, 0, _tailLength);
    }

    /// <summary>One-shot convolution. Resets first and writes <c>signal.Length + kernel length - 1</c> samples.</summary>
    public void Apply(VulkanBuffer<T> signal, VulkanBuffer<T> output)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (signal.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(signal), "Signal must be non-empty.");
        int full = checked(signal.Length + KernelLength - 1);
        if (output.Length < full)
            throw new ArgumentException("Need " + full.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("Signal and output must be distinct.");

        Reset();
        int pending = signal.Length >= HopSize - 1 ? 0 : HopSize - 1 - signal.Length;
        int leading = Math.Min(pending, full);
        using var lease = Session.Lease.Open();
        if (leading > 0)
            Session.Clear(output.Handle, 0, leading);
        if (leading < full)
            Emit(signal, signal.Length, output, leading, full - leading);
    }

    /// <summary>
    /// Continues a stream. <paramref name="signal"/> length must be a positive multiple of <see cref="HopSize"/>.
    /// Writes the same number of samples.
    /// </summary>
    public void Process(VulkanBuffer<T> signal, VulkanBuffer<T> output)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        ArgumentNullException.ThrowIfNull(signal);
        ArgumentNullException.ThrowIfNull(output);
        if (signal.Length < 1 || signal.Length % HopSize != 0)
            throw new ArgumentException("Input length must be a positive multiple of the hop.", nameof(signal));
        if (output.Length < signal.Length)
            throw new ArgumentException("Need " + signal.Length.ToString() + " output samples.", nameof(output));
        if (ReferenceEquals(signal, output))
            throw new ArgumentException("Signal and output must be distinct.");

        using var lease = Session.Lease.Open();
        Emit(signal, signal.Length, output, 0, signal.Length);
    }

    /// <summary>Releases the retained spectrum and overlap.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _kernelReal?.Dispose();
        _kernelImag?.Dispose();
        _tail?.Dispose();
        _time?.Dispose();
        _spectrumReal?.Dispose();
        _spectrumImag?.Dispose();
    }

    void Emit(VulkanBuffer<T> signal, int signalLength, VulkanBuffer<T> output, int outputOffset, int count)
    {
        int produced = 0;
        int fed = 0;
        while (produced < count)
        {
            int origin = fed * HopSize;
            if (_overlapAdd)
            {
                Session.Dispatch(
                    Session.Named(_time.Handle.Width, "pack_ola"),
                    Session.Groups(FftSize),
                    new PushConstants
                    {
                        A = (uint)origin,
                        B = (uint)HopSize,
                        C = (uint)FftSize,
                        D = (uint)signalLength,
                        E = (uint)FftSize
                    },
                    signal.Handle, _time.Handle);
            }
            else
            {
                Session.Dispatch(
                    Session.Named(_time.Handle.Width, "pack_ols"),
                    Session.Groups(FftSize),
                    new PushConstants
                    {
                        A = (uint)origin,
                        B = (uint)_tailLength,
                        C = (uint)FftSize,
                        D = (uint)signalLength
                    },
                    signal.Handle, _tail.Handle, _time.Handle);
                if (_tailLength > 0)
                    Session.Copy(_time.Handle, HopSize, _tail.Handle, 0, _tailLength);
            }

            FftPlan.RealForward(_time.Handle, _spectrumReal.Handle, _spectrumImag.Handle, FftSize, 1);
            Session.Dispatch(
                Session.Named(_time.Handle.Width, "broadcast_mul"),
                Session.Groups(_bins),
                new PushConstants { A = (uint)_bins, B = (uint)_bins },
                _spectrumReal.Handle, _spectrumImag.Handle, _kernelReal.Handle, _kernelImag.Handle);
            FftPlan.RealInverse(_spectrumReal.Handle, _spectrumImag.Handle, _time.Handle, FftSize, 1);

            int emitAt = 0;
            if (_overlapAdd)
            {
                if (_tailLength > 0)
                {
                    Session.Dispatch(
                        Session.Named(_time.Handle.Width, "add_range"),
                        Session.Groups(_tailLength),
                        new PushConstants { A = (uint)_tailLength },
                        _time.Handle, _tail.Handle);
                    Session.Copy(_time.Handle, HopSize, _tail.Handle, 0, _tailLength);
                }
            }
            else
                emitAt = _tailLength;

            int take = Math.Min(HopSize, count - produced);
            Session.Copy(_time.Handle, emitAt, output.Handle, outputOffset + produced, take);
            produced += take;
            fed++;
        }
    }
}

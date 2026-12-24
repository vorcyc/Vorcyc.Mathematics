using System.Numerics;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Real FFT for one floating type. <see cref="float"/> and <see cref="double"/> are built in.
/// Any other <typeparamref name="T"/> throws <see cref="NotSupportedException"/> until <see cref="Register"/> is called.
/// </summary>
/// <typeparam name="T">IEEE-754 sample type.</typeparam>
public static class FftBackend<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    /// <summary>Forward real FFT of a power-of-two buffer into one-sided spectra.</summary>
    public delegate void RealDirect(ReadOnlySpan<T> input, Span<T> real, Span<T> imag, ComputingContext? context = null);

    static RealDirect? _registered;

    /// <summary>Registers the forward transform used for <typeparamref name="T"/>.</summary>
    public static void Register(RealDirect direct)
    {
        ArgumentNullException.ThrowIfNull(direct);
        _registered = direct;
    }

    /// <summary>True when <typeparamref name="T"/> is built in or a backend has been registered.</summary>
    public static bool IsAvailable => typeof(T) == typeof(float) || typeof(T) == typeof(double) || _registered is not null;

    internal static RealFftSession<T> Open(int fftSize) => new(fftSize);

    internal static void InvokeRegistered(T[] input, T[] real, T[] imag, ComputingContext? context)
    {
        if (_registered is null)
            throw Missing();
        _registered(input, real, imag, context);
    }

    internal static NotSupportedException Missing()
        => new($"No FFT backend is registered for {typeof(T)}.");
}

/// <summary>One real FFT plan for <typeparamref name="T"/>.</summary>
internal sealed class RealFftSession<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly RealFftFp32? _float;
    readonly RealFftFp64? _double;
    readonly bool _custom;

    public RealFftSession(int fftSize)
    {
        if (typeof(T) == typeof(float))
            _float = new RealFftFp32(fftSize);
        else if (typeof(T) == typeof(double))
            _double = new RealFftFp64(fftSize);
        else if (!FftBackend<T>.IsAvailable)
            throw FftBackend<T>.Missing();
        else
            _custom = true;
    }

    public void Direct(T[] input, T[] real, T[] imag, ComputingContext? context = null)
    {
        if (_float is not null)
        {
            _float.Direct((float[])(object)input, (float[])(object)real, (float[])(object)imag, context);
            return;
        }

        if (_double is not null)
        {
            _double.Direct((double[])(object)input, (double[])(object)real, (double[])(object)imag, context);
            return;
        }

        if (_custom)
            FftBackend<T>.InvokeRegistered(input, real, imag, context);
    }

    public void Inverse(ReadOnlySpan<T> real, ReadOnlySpan<T> imag, Span<T> output, ComputingContext? context = null)
    {
        if (_float is not null)
        {
            _float.Inverse(
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(real),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(imag),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, float>(output),
                context);
            return;
        }

        if (_double is not null)
        {
            _double.Inverse(
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(real),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(imag),
                System.Runtime.InteropServices.MemoryMarshal.Cast<T, double>(output),
                context);
            return;
        }

        throw FftBackend<T>.Missing();
    }
}

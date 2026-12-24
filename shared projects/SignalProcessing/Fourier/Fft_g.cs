using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>
/// Generic complex FFT facade: <see cref="float"/> dispatches to <see cref="FftFp32"/>,
/// <see cref="double"/> to <see cref="FftFp64"/>. Other <typeparamref name="T"/> types are rejected.
/// </summary>
/// <typeparam name="T">IEEE-754 sample type (<see cref="float"/> or <see cref="double"/>).</typeparam>
public sealed class Fft<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    private readonly FftFp32? _fft32;
    private readonly FftFp64? _fft64;

    /// <summary>Gets the transform length (power of two).</summary>
    public int Size { get; }

    /// <summary>Constructs an FFT of the given power-of-two <paramref name="fftSize"/>.</summary>
    public Fft(int fftSize = 512)
    {
        Size = fftSize;
        if (typeof(T) == typeof(float))
            _fft32 = new FftFp32(fftSize);
        else if (typeof(T) == typeof(double))
            _fft64 = new FftFp64(fftSize);
        else
            throw new NotSupportedException("Fft<T> supports float and double only.");
    }

    /// <summary>Forward FFT in place. A null <paramref name="context"/> follows <see cref="ComputingScope"/>, then <see cref="ComputingContext.Auto"/>.</summary>
    public void Direct(T[] re, T[] im, ComputingContext? context = null)
    {
        if (re is float[] rf && im is float[] ri)
        {
            _fft32!.Direct(rf, ri, context);
            return;
        }

        if (re is double[] rd && im is double[] id)
        {
            _fft64!.Direct(rd, id, context);
            return;
        }

        throw new NotSupportedException("Fft<T> supports float and double only.");
    }

    /// <summary>Inverse FFT in place. A null <paramref name="context"/> follows <see cref="ComputingScope"/>, then <see cref="ComputingContext.Auto"/>.</summary>
    public void Inverse(T[] re, T[] im, ComputingContext? context = null)
    {
        if (re is float[] rf && im is float[] ri)
        {
            _fft32!.Inverse(rf, ri, context);
            return;
        }

        if (re is double[] rd && im is double[] id)
        {
            _fft64!.Inverse(rd, id, context);
            return;
        }

        throw new NotSupportedException("Fft<T> supports float and double only.");
    }

    /// <summary>Normalized inverse FFT in place (÷ N). A null <paramref name="context"/> follows <see cref="ComputingScope"/>, then <see cref="ComputingContext.Auto"/>.</summary>
    public void InverseNorm(T[] re, T[] im, ComputingContext? context = null)
    {
        if (re is float[] rf && im is float[] ri)
        {
            _fft32!.InverseNorm(rf, ri, context);
            return;
        }

        if (re is double[] rd && im is double[] id)
        {
            _fft64!.InverseNorm(rd, id, context);
            return;
        }

        throw new NotSupportedException("Fft<T> supports float and double only.");
    }
}

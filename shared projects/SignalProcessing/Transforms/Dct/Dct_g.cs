using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

/// <summary>Generic DCT-II. <see cref="float"/> and <see cref="double"/> use the dedicated kernels.</summary>
public sealed class Dct2<T>
    where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly Dct2Fp32? _float;
    readonly Dct2Fp64? _double;

    /// <summary>Transform length.</summary>
    public int Size { get; }

    /// <summary>Creates a DCT-II of the given size.</summary>
    public Dct2(int dctSize)
    {
        Size = dctSize;
        if (typeof(T) == typeof(float))
            _float = new Dct2Fp32(dctSize);
        else if (typeof(T) == typeof(double))
            _double = new Dct2Fp64(dctSize);
        else
            throw new NotSupportedException("Dct2<T> supports float and double only.");
    }

    /// <summary>Forward DCT-II.</summary>
    public void Direct(T[] input, T[] output, ComputingContext? context = null)
    {
        if (input is float[] fi && output is float[] fo)
        {
            _float!.Direct(fi, fo, context);
            return;
        }

        _double!.Direct((double[])(object)input, (double[])(object)output, context);
    }

    /// <summary>Inverse DCT-II.</summary>
    public void Inverse(T[] input, T[] output, ComputingContext? context = null)
    {
        if (input is float[] fi && output is float[] fo)
        {
            _float!.Inverse(fi, fo, context);
            return;
        }

        _double!.Inverse((double[])(object)input, (double[])(object)output, context);
    }
}

/// <summary>Generic DCT-I.</summary>
public sealed class Dct1<T> where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly Dct1Fp32? _float;
    readonly Dct1Fp64? _double;
    /// <summary>Transform length.</summary>
    public int Size { get; }
    /// <summary>Creates a DCT-I of the given size.</summary>
    public Dct1(int dctSize)
    {
        Size = dctSize;
        if (typeof(T) == typeof(float)) _float = new Dct1Fp32(dctSize);
        else if (typeof(T) == typeof(double)) _double = new Dct1Fp64(dctSize);
        else throw new NotSupportedException("Dct1<T> supports float and double only.");
    }
    /// <summary>Forward DCT-I.</summary>
    public void Direct(T[] input, T[] output, ComputingContext? context = null)
    {
        if (input is float[] fi && output is float[] fo) { _float!.Direct(fi, fo, context); return; }
        _double!.Direct((double[])(object)input, (double[])(object)output, context);
    }
}

/// <summary>Generic DCT-III.</summary>
public sealed class Dct3<T> where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly Dct3Fp32? _float;
    readonly Dct3Fp64? _double;
    /// <summary>Transform length.</summary>
    public int Size { get; }
    /// <summary>Creates a DCT-III of the given size.</summary>
    public Dct3(int dctSize)
    {
        Size = dctSize;
        if (typeof(T) == typeof(float)) _float = new Dct3Fp32(dctSize);
        else if (typeof(T) == typeof(double)) _double = new Dct3Fp64(dctSize);
        else throw new NotSupportedException("Dct3<T> supports float and double only.");
    }
    /// <summary>Forward DCT-III.</summary>
    public void Direct(T[] input, T[] output, ComputingContext? context = null)
    {
        if (input is float[] fi && output is float[] fo) { _float!.Direct(fi, fo, context); return; }
        _double!.Direct((double[])(object)input, (double[])(object)output, context);
    }
}

/// <summary>Generic DCT-IV.</summary>
public sealed class Dct4<T> where T : unmanaged, IFloatingPointIeee754<T>
{
    readonly Dct4Fp32? _float;
    readonly Dct4Fp64? _double;
    /// <summary>Transform length.</summary>
    public int Size { get; }
    /// <summary>Creates a DCT-IV of the given size.</summary>
    public Dct4(int dctSize)
    {
        Size = dctSize;
        if (typeof(T) == typeof(float)) _float = new Dct4Fp32(dctSize);
        else if (typeof(T) == typeof(double)) _double = new Dct4Fp64(dctSize);
        else throw new NotSupportedException("Dct4<T> supports float and double only.");
    }
    /// <summary>Forward DCT-IV.</summary>
    public void Direct(T[] input, T[] output, ComputingContext? context = null)
    {
        if (input is float[] fi && output is float[] fo) { _float!.Direct(fi, fo, context); return; }
        _double!.Direct((double[])(object)input, (double[])(object)output, context);
    }
}

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Double-precision four-dimensional tensor that forwards to <see cref="Tensor4D{T}"/> of <see cref="double"/>.</summary>
public sealed class Tensor4DFp64
{
    readonly Tensor4D<double> _tensor;

    /// <summary>Creates an uninitialized tensor.</summary>
    /// <param name="dim0">Extent of axis 0.</param>
    /// <param name="dim1">Extent of axis 1.</param>
    /// <param name="dim2">Extent of axis 2.</param>
    /// <param name="dim3">Extent of axis 3.</param>
    public Tensor4DFp64(int dim0, int dim1, int dim2, int dim3)
    {
        _tensor = new Tensor4D<double>(dim0, dim1, dim2, dim3);
    }

    Tensor4DFp64(Tensor4D<double> tensor) => _tensor = tensor;

    /// <summary>Tensor shape.</summary>
    public Tensor4DShape Shape => _tensor.Shape;

    /// <summary>Extent of axis 0.</summary>
    public int Dim0 => _tensor.Dim0;

    /// <summary>Extent of axis 1.</summary>
    public int Dim1 => _tensor.Dim1;

    /// <summary>Extent of axis 2.</summary>
    public int Dim2 => _tensor.Dim2;

    /// <summary>Extent of axis 3.</summary>
    public int Dim3 => _tensor.Dim3;

    /// <summary>Contiguous values.</summary>
    public Span<double> Values => _tensor.Values;

    /// <summary>Gets or sets an element.</summary>
    public double this[int d0, int d1, int d2, int d3]
    {
        get => _tensor[d0, d1, d2, d3];
        set => _tensor[d0, d1, d2, d3] = value;
    }

    /// <summary>Fills every element with <paramref name="value"/>.</summary>
    /// <param name="value">Fill value.</param>
    public void Fill(double value) => _tensor.Fill(value);

    /// <summary>Returns the generic tensor that stores the same values.</summary>
    /// <returns>The forwarded <see cref="Tensor4D{T}"/>.</returns>
    public Tensor4D<double> ToGeneric() => _tensor;

    /// <summary>Wraps an existing generic tensor without copying.</summary>
    /// <param name="tensor">Tensor to wrap.</param>
    /// <returns>A named tensor over the same storage.</returns>
    public static Tensor4DFp64 FromGeneric(Tensor4D<double> tensor)
    {
        ArgumentNullException.ThrowIfNull(tensor);
        return new Tensor4DFp64(tensor);
    }
}

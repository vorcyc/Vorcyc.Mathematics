namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Double-precision three-dimensional tensor. The type inherits <see cref="Tensor{T}"/> of <see cref="double"/>.</summary>
public sealed class TensorFp64 : Tensor<double>
{
    /// <summary>Creates a tensor with the given dimensions. Entries start at zero.</summary>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="depth">Depth.</param>
    public TensorFp64(int width, int height, int depth) : base(width, height, depth)
    {
    }

    /// <summary>Creates a tensor filled with one value.</summary>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="depth">Depth.</param>
    /// <param name="initialValue">Value stored in every entry.</param>
    public TensorFp64(int width, int height, int depth, double initialValue) : base(width, height, depth, initialValue)
    {
    }

    /// <summary>Creates a tensor from a three-dimensional array.</summary>
    /// <param name="array">Source values.</param>
    public TensorFp64(double[,,] array) : base(array)
    {
    }
}

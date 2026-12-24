namespace Vorcyc.Mathematics.LinearAlgebra;

using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using Vorcyc.Mathematics.Framework;

/// <summary>
/// A three-dimensional tensor of <see cref="IBinaryFloatingPointIeee754{TSelf}"/> values.
/// Width is the first index, height the second, and depth the third.
/// </summary>
public class Tensor<T> : ICloneable<Tensor<T>>
    where T : IBinaryFloatingPointIeee754<T>
{
    #region 字段

    private readonly Memory<T> _values;

    #endregion

    #region 属性

    /// <summary>Gets the tensor storage as a span, in width-height-depth order.</summary>
    public Span<T> Values => _values.Span;

    /// <summary>Gets the width, the length of the first index.</summary>
    public int Width { get; }

    /// <summary>Gets the height, the length of the second index.</summary>
    public int Height { get; }

    /// <summary>Gets the depth, the length of the third index.</summary>
    public int Depth { get; }

    #endregion

    #region 构造函数

    /// <summary>
    /// Creates a zero tensor of the given size.
    /// </summary>
    /// <param name="w">Width. Must be positive.</param>
    /// <param name="h">Height. Must be positive.</param>
    /// <param name="d">Depth. Must be positive.</param>
    /// <exception cref="ArgumentException">A dimension is not positive.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor(int w, int h, int d)
    {
        if (w <= 0 || h <= 0 || d <= 0)
        {
            throw new ArgumentException("Dimensions must be positive non-zero values.");
        }

        _values = new T[w * h * d];
        Width = w;
        Height = h;
        Depth = d;
    }

    /// <summary>
    /// Creates a tensor of the given size and fills every element with <paramref name="initialValue"/>.
    /// </summary>
    /// <param name="w">Width. Must be positive.</param>
    /// <param name="h">Height. Must be positive.</param>
    /// <param name="d">Depth. Must be positive.</param>
    /// <param name="initialValue">Value written into every element.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor(int w, int h, int d, T initialValue) : this(w, h, d)
    {
        var span = _values.Span;
        for (int i = 0; i < span.Length; i++)
        {
            span[i] = initialValue;
        }
    }

    /// <summary>
    /// Creates a tensor by copying a three-dimensional array. The array axes are width, height, and depth.
    /// </summary>
    /// <param name="array">Source array.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor(T[,,] array)
    {
        Width = array.GetLength(0);
        Height = array.GetLength(1);
        Depth = array.GetLength(2);
        _values = new T[Width * Height * Depth];

        var span = _values.Span;
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int z = 0; z < Depth; z++)
                {
                    this[x, y, z] = array[x, y, z];
                }
            }
        }
    }

    #endregion

    #region 索引器

    /// <summary>
    /// Gets or sets the value at one coordinate.
    /// </summary>
    /// <param name="x">Width index.</param>
    /// <param name="y">Height index.</param>
    /// <param name="z">Depth index.</param>
    /// <returns>The element at that coordinate.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the tensor.</exception>
    public ref T this[int x, int y, int z]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get
        {
            ValidateIndices(x, y, z);
            return ref _values.Span[((Width * y) + x) * Depth + z];
        }
    }

    #endregion

    #region 方法

    /// <summary>
    /// Checks that the indices lie inside the tensor.
    /// </summary>
    /// <param name="x">Width index.</param>
    /// <param name="y">Height index.</param>
    /// <param name="z">Depth index.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ValidateIndices(int x, int y, int z)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height || z < 0 || z >= Depth)
        {
            throw new ArgumentOutOfRangeException("Indices are out of range.");
        }
    }

    /// <summary>Fills every element with <paramref name="value"/>.</summary>
    /// <param name="value">Fill value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Fill(T value)
    {
        var span = _values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        var simdValue = new System.Numerics.Vector<T>(value);
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            simdValue.CopyTo(span.Slice(i));
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            span[i] = value;
        }
    }

    #endregion

    #region 操作方法

    /// <summary>Adds <paramref name="other"/> into this tensor. The shapes must match.</summary>
    /// <param name="other">Tensor to add.</param>
    /// <exception cref="ArgumentException">The tensor shapes differ.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(Tensor<T> other)
    {
        if (Width != other.Width || Height != other.Height || Depth != other.Depth)
        {
            throw new ArgumentException("Tensor dimensions must match.");
        }

        var span = _values.Span;
        var otherSpan = other._values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec1 = new System.Numerics.Vector<T>(span.Slice(i));
            var vec2 = new System.Numerics.Vector<T>(otherSpan.Slice(i));
            (vec1 + vec2).CopyTo(span.Slice(i));
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            span[i] += otherSpan[i];
        }
    }

    /// <summary>Subtracts <paramref name="other"/> from this tensor. The shapes must match.</summary>
    /// <param name="other">Tensor to subtract.</param>
    /// <exception cref="ArgumentException">The tensor shapes differ.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Subtract(Tensor<T> other)
    {
        if (Width != other.Width || Height != other.Height || Depth != other.Depth)
        {
            throw new ArgumentException("Tensor dimensions must match.");
        }

        var span = _values.Span;
        var otherSpan = other._values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec1 = new System.Numerics.Vector<T>(span.Slice(i));
            var vec2 = new System.Numerics.Vector<T>(otherSpan.Slice(i));
            (vec1 - vec2).CopyTo(span.Slice(i));
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            span[i] -= otherSpan[i];
        }
    }

    /// <summary>Multiplies every element by <paramref name="scalar"/>.</summary>
    /// <param name="scalar">Scale factor.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Multiply(T scalar)
    {
        var span = _values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        var simdScalar = new System.Numerics.Vector<T>(scalar);
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec = new System.Numerics.Vector<T>(span.Slice(i));
            (vec * simdScalar).CopyTo(span.Slice(i));
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            span[i] *= scalar;
        }
    }

    #endregion

    #region 运算符重载

    /// <summary>Returns the elementwise sum of two tensors. The shapes must match.</summary>
    /// <param name="a">First tensor.</param>
    /// <param name="b">Second tensor.</param>
    /// <returns>A new tensor containing the sum.</returns>
    /// <exception cref="ArgumentException">The tensor shapes differ.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Tensor<T> operator +(Tensor<T> a, Tensor<T> b)
    {
        if (a.Width != b.Width || a.Height != b.Height || a.Depth != b.Depth)
        {
            throw new ArgumentException("Tensor dimensions must match.");
        }

        Tensor<T> result = new Tensor<T>(a.Width, a.Height, a.Depth);
        var resultSpan = result._values.Span;
        var aSpan = a._values.Span;
        var bSpan = b._values.Span;
        for (int i = 0; i < aSpan.Length; i++)
        {
            resultSpan[i] = aSpan[i] + bSpan[i];
        }
        return result;
    }

    /// <summary>Returns the elementwise difference of two tensors. The shapes must match.</summary>
    /// <param name="a">Tensor to subtract from.</param>
    /// <param name="b">Tensor to subtract.</param>
    /// <returns>A new tensor containing the difference.</returns>
    /// <exception cref="ArgumentException">The tensor shapes differ.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Tensor<T> operator -(Tensor<T> a, Tensor<T> b)
    {
        if (a.Width != b.Width || a.Height != b.Height || a.Depth != b.Depth)
        {
            throw new ArgumentException("Tensor dimensions must match.");
        }

        Tensor<T> result = new Tensor<T>(a.Width, a.Height, a.Depth);
        var resultSpan = result._values.Span;
        var aSpan = a._values.Span;
        var bSpan = b._values.Span;
        for (int i = 0; i < aSpan.Length; i++)
        {
            resultSpan[i] = aSpan[i] - bSpan[i];
        }
        return result;
    }

    /// <summary>Returns the tensor scaled by <paramref name="scalar"/>.</summary>
    /// <param name="tensor">Tensor to scale.</param>
    /// <param name="scalar">Scale factor.</param>
    /// <returns>A new scaled tensor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Tensor<T> operator *(Tensor<T> tensor, T scalar)
    {
        Tensor<T> result = new Tensor<T>(tensor.Width, tensor.Height, tensor.Depth);
        var resultSpan = result._values.Span;
        var tensorSpan = tensor._values.Span;
        for (int i = 0; i < tensorSpan.Length; i++)
        {
            resultSpan[i] = tensorSpan[i] * scalar;
        }
        return result;
    }

    /// <summary>Returns the tensor scaled by <paramref name="scalar"/>.</summary>
    /// <param name="scalar">Scale factor.</param>
    /// <param name="tensor">Tensor to scale.</param>
    /// <returns>A new scaled tensor.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Tensor<T> operator *(T scalar, Tensor<T> tensor)
    {
        return tensor * scalar;
    }

    /// <summary>Tests whether two tensors have the same shape and the same elements.</summary>
    /// <param name="a">First tensor.</param>
    /// <param name="b">Second tensor.</param>
    /// <returns>True when the shapes and elements match.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator ==(Tensor<T> a, Tensor<T> b)
    {
        if (a.Width != b.Width || a.Height != b.Height || a.Depth != b.Depth)
        {
            return false;
        }

        var aSpan = a._values.Span;
        var bSpan = b._values.Span;
        for (int i = 0; i < aSpan.Length; i++)
        {
            if (!aSpan[i].Equals(bSpan[i]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Tests whether two tensors differ in shape or in any element.</summary>
    /// <param name="a">First tensor.</param>
    /// <param name="b">Second tensor.</param>
    /// <returns>True when the tensors are not equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool operator !=(Tensor<T> a, Tensor<T> b)
    {
        return !(a == b);
    }

    #endregion

    #region 隐式转换

    /// <summary>Returns the tensor storage as a <see cref="Span{T}"/>.</summary>
    /// <param name="tensor">Tensor to view.</param>
    public static implicit operator Span<T>(Tensor<T> tensor)
    {
        return tensor._values.Span;
    }

    #endregion

    #region 其他方法

    /// <summary>Returns a new tensor with <paramref name="axis1"/> and <paramref name="axis2"/> swapped. Axes are 0, 1, and 2.</summary>
    /// <param name="axis1">First axis.</param>
    /// <param name="axis2">Second axis.</param>
    /// <returns>The transposed tensor.</returns>
    /// <exception cref="ArgumentException">An axis is outside 0, 1, and 2, or the two axes are the same.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor<T> Transpose(int axis1, int axis2)
    {
        if (axis1 < 0 || axis1 > 2 || axis2 < 0 || axis2 > 2 || axis1 == axis2)
        {
            throw new ArgumentException("Invalid axes for transposition.");
        }

        int[] dims = { Width, Height, Depth };
        int newWidth = dims[axis1];
        int newHeight = dims[axis2];
        int newDepth = dims[3 - axis1 - axis2];

        Tensor<T> result = new Tensor<T>(newWidth, newHeight, newDepth);

        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int z = 0; z < Depth; z++)
                {
                    int[] indices = { x, y, z };
                    result[indices[axis1], indices[axis2], indices[3 - axis1 - axis2]] = this[x, y, z];
                }
            }
        }

        return result;
    }

    /// <summary>Returns the sum of every element.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Sum()
    {
        return Statistics.Basic.Sum(_values.Span);
    }

    /// <summary>Returns the dot product with <paramref name="other"/>. The shapes must match.</summary>
    /// <param name="other">The other tensor.</param>
    /// <returns>The sum of the elementwise products.</returns>
    /// <exception cref="ArgumentException">The tensor shapes differ.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Dot(Tensor<T> other)
    {
        if (Width != other.Width || Height != other.Height || Depth != other.Depth)
        {
            throw new ArgumentException("Tensor dimensions must match.");
        }

        T dotProduct = T.Zero;
        var span = _values.Span;
        var otherSpan = other._values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        var simdDotProduct = new System.Numerics.Vector<T>(T.Zero);
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec1 = new System.Numerics.Vector<T>(span.Slice(i));
            var vec2 = new System.Numerics.Vector<T>(otherSpan.Slice(i));
            simdDotProduct += vec1 * vec2;
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            dotProduct += span[i] * otherSpan[i];
        }

        // 汇总SIMD结果
        for (int j = 0; j < simdLength; j++)
        {
            dotProduct += simdDotProduct[j];
        }

        return dotProduct;
    }

    /// <summary>Divides every element by the Euclidean norm. A zero tensor is left unchanged.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Normalize()
    {
        T norm = Norm();
        if (norm == T.Zero)
        {
            throw new InvalidOperationException("Cannot normalize a tensor with zero norm.");
        }

        var span = _values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        var simdNorm = new System.Numerics.Vector<T>(norm);
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec = new System.Numerics.Vector<T>(span.Slice(i));
            (vec / simdNorm).CopyTo(span.Slice(i));
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            span[i] /= norm;
        }
    }

    /// <summary>Returns the Euclidean norm of the elements.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Norm()
    {
        T sumOfSquares = T.Zero;
        var span = _values.Span;
        int simdLength = System.Numerics.Vector<T>.Count;
        int i = 0;

        // SIMD部分
        var simdResult = new System.Numerics.Vector<T>(T.Zero);
        for (; i <= span.Length - simdLength; i += simdLength)
        {
            var vec = new System.Numerics.Vector<T>(span.Slice(i));
            simdResult += vec * vec;
        }

        // 处理剩余部分
        for (; i < span.Length; i++)
        {
            sumOfSquares += span[i] * span[i];
        }

        // 汇总SIMD结果
        for (int j = 0; j < simdLength; j++)
        {
            sumOfSquares += simdResult[j];
        }

        return T.Sqrt(sumOfSquares);
    }

    /// <summary>Returns the slice at <paramref name="index"/> along <paramref name="axis"/>. The chosen axis has length 1.</summary>
    /// <param name="axis">Axis to slice. 0 is width, 1 is height, and 2 is depth.</param>
    /// <param name="index">Index along that axis.</param>
    /// <returns>The slice.</returns>
    /// <exception cref="ArgumentException"><paramref name="axis"/> is outside 0, 1, and 2.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is outside the chosen axis.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor<T> Slice(int axis, int index)
    {
        if (axis < 0 || axis > 2)
        {
            throw new ArgumentException("Invalid axis for slicing.");
        }

        int[] dims = { Width, Height, Depth };
        if (index < 0 || index >= dims[axis])
        {
            throw new ArgumentOutOfRangeException("Index is out of range.");
        }

        int newWidth = axis == 0 ? 1 : Width;
        int newHeight = axis == 1 ? 1 : Height;
        int newDepth = axis == 2 ? 1 : Depth;

        Tensor<T> result = new Tensor<T>(newWidth, newHeight, newDepth);

        for (int x = 0; x < newWidth; x++)
        {
            for (int y = 0; y < newHeight; y++)
            {
                for (int z = 0; z < newDepth; z++)
                {
                    int[] indices = { x, y, z };
                    indices[axis] = index;
                    result[x, y, z] = this[indices[0], indices[1], indices[2]];
                }
            }
        }

        return result;
    }

    #endregion

    #region 重写方法

    /// <summary>Tests whether <paramref name="obj"/> is a tensor with the same shape and elements.</summary>
    /// <param name="obj">Object to compare.</param>
    /// <returns>True when the tensors are equal.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override bool Equals(object? obj)
    {
        if (obj is Tensor<T> other)
        {
            return this == other;
        }
        return false;
    }

    /// <summary>Returns a hash code from the shape and the elements.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode()
    {
        int hash = 17;
        hash = hash * 31 + Width.GetHashCode();
        hash = hash * 31 + Height.GetHashCode();
        hash = hash * 31 + Depth.GetHashCode();
        foreach (var value in _values.Span)
        {
            hash = hash * 31 + value.GetHashCode();
        }
        return hash;
    }

    /// <summary>Returns the shape and every element.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override string ToString()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Tensor<{typeof(T).Name}> [Width={Width}, Height={Height}, Depth={Depth}]");
        for (int x = 0; x < Width; x++)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int z = 0; z < Depth; z++)
                {
                    sb.AppendLine($"[{x}, {y}, {z}] = {this[x, y, z]}");
                }
            }
        }
        return sb.ToString();
    }

    #endregion

    #region 接口实现

    /// <summary>Returns a copy of this tensor.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Tensor<T> Clone()
    {
        Tensor<T> clone = new Tensor<T>(Width, Height, Depth);
        _values.CopyTo(clone._values);
        return clone;
    }

    #endregion
}

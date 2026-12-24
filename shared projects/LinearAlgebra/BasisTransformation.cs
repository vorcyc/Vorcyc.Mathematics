using System.Numerics;
using System.Runtime.CompilerServices;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Changes the basis of a vector.
/// </summary>
/// <remarks>
/// Each basis matrix stores one basis vector per column.
/// The change of basis maps through the standard basis: apply the inverse of the source basis, then the target basis.
/// </remarks>
public static class BasisTransformation
{
    /// <summary>
    /// Expresses <paramref name="vector"/> in <paramref name="toBasis"/> coordinates, starting from <paramref name="fromBasis"/> coordinates.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the vector and the bases.</typeparam>
    /// <param name="vector">Coordinates in the source basis.</param>
    /// <param name="fromBasis">Source basis. Each column is one basis vector.</param>
    /// <param name="toBasis">Target basis. Each column is one basis vector.</param>
    /// <returns>Coordinates in the target basis.</returns>
    /// <exception cref="ArgumentException">A basis is not square, or a dimension does not match the vector.</exception>
    /// <exception cref="InvalidOperationException">The source basis is not invertible.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T[] Transform<T>(T[] vector, Matrix<T> fromBasis, Matrix<T> toBasis) where T : struct, IFloatingPointIeee754<T>
    {
        if (fromBasis.Rows != fromBasis.Columns || toBasis.Rows != toBasis.Columns)
            throw new ArgumentException("Basis matrices must be square.", nameof(fromBasis));
        if (fromBasis.Rows != vector.Length || toBasis.Rows != vector.Length)
            throw new ArgumentException("Basis matrix dimensions must match the vector length.", nameof(vector));

        int n = vector.Length;

        // 检查原基是否可逆
        T det = fromBasis.Determinant();
        if (T.Abs(det) < T.CreateChecked(1e-10))
            throw new InvalidOperationException("The original basis matrix is not invertible; the transformation cannot be performed.");

        // 计算从原基到标准基的变换矩阵 (fromBasis⁻¹)
        var fromBasisInverse = fromBasis.Inverse();

        // 计算从标准基到目标基的变换矩阵 (toBasis * fromBasis⁻¹)
        var transformationMatrix = toBasis * fromBasisInverse;

        // 变换向量
        var transformedVector = new T[n];
        for (int i = 0; i < n; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j < n; j++)
            {
                sum += transformationMatrix[i, j] * vector[j];
            }
            transformedVector[i] = sum;
        }

        return transformedVector;
    }

    /// <summary>
    /// Expresses <paramref name="vector"/> in <paramref name="toBasis"/> coordinates by an LU solve against <paramref name="fromBasis"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the vector and the bases.</typeparam>
    /// <param name="vector">Coordinates in the source basis.</param>
    /// <param name="fromBasis">Source basis. Each column is one basis vector.</param>
    /// <param name="toBasis">Target basis. Each column is one basis vector.</param>
    /// <returns>Coordinates in the target basis.</returns>
    /// <exception cref="ArgumentException">A basis is not square, or a dimension does not match the vector.</exception>
    /// <exception cref="InvalidOperationException">The source basis is not invertible.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T[] TransformWithLU<T>(T[] vector, Matrix<T> fromBasis, Matrix<T> toBasis) where T : struct, IFloatingPointIeee754<T>
    {
        if (fromBasis.Rows != fromBasis.Columns || toBasis.Rows != toBasis.Columns)
            throw new ArgumentException("Basis matrices must be square.", nameof(fromBasis));
        if (fromBasis.Rows != vector.Length || toBasis.Rows != vector.Length)
            throw new ArgumentException("Basis matrix dimensions must match the vector length.", nameof(vector));

        int n = vector.Length;

        // 从原基到标准基：解 fromBasis * x' = vector
        var xPrime = LinearEquationSolver.LUSolve(fromBasis, vector);

        // 从标准基到目标基：y = toBasis * x'
        var transformedVector = new T[n];
        for (int i = 0; i < n; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j < n; j++)
            {
                sum += toBasis[i, j] * xPrime[j];
            }
            transformedVector[i] = sum;
        }

        return transformedVector;
    }
}
using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>CP and Tucker decompositions of a three-way array.</summary>
public static class TensorDecomposition
{
    /// <summary>
    /// Factorizes a three-way array by CP alternating least squares.
    /// Each factor update solves a least-squares problem with the Khatri–Rao product of the other two factors.
    /// </summary>
    public static (Matrix<T> First, Matrix<T> Second, Matrix<T> Third) CpAls<T>(T[,,] tensor, int rank, int iterations = 40, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(tensor);
        if (rank < 1 || iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(rank));
        int iCount = tensor.GetLength(0);
        int jCount = tensor.GetLength(1);
        int kCount = tensor.GetLength(2);
        var random = new System.Random(seed);
        var first = RandomFactor<T>(iCount, rank, random);
        var second = RandomFactor<T>(jCount, rank, random);
        var third = RandomFactor<T>(kCount, rank, random);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            first = UpdateFactor(tensor, second, third, mode: 0);
            second = UpdateFactor(tensor, first, third, mode: 1);
            third = UpdateFactor(tensor, first, second, mode: 2);
            NormalizeColumns(second);
            NormalizeColumns(third);
        }

        return (first, second, third);
    }

    /// <summary>
    /// Computes the higher-order SVD of a three-way array.
    /// Each factor is the leading left singular subspace of one unfolding, from <see cref="MatrixAdvanced.PartialSvd{T}"/>.
    /// </summary>
    public static (T[,,] Core, Matrix<T> First, Matrix<T> Second, Matrix<T> Third) TuckerHosvd<T>(
        T[,,] tensor, int firstRank, int secondRank, int thirdRank, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(tensor);
        if (firstRank < 1 || secondRank < 1 || thirdRank < 1)
            throw new ArgumentOutOfRangeException(nameof(firstRank));
        var first = MatrixAdvanced.PartialSvd(Unfold(tensor, 0), firstRank, context).U;
        var second = MatrixAdvanced.PartialSvd(Unfold(tensor, 1), secondRank, context).U;
        var third = MatrixAdvanced.PartialSvd(Unfold(tensor, 2), thirdRank, context).U;
        int iCount = tensor.GetLength(0);
        int jCount = tensor.GetLength(1);
        int kCount = tensor.GetLength(2);
        var core = new T[first.Columns, second.Columns, third.Columns];
        for (int p = 0; p < first.Columns; p++)
            for (int q = 0; q < second.Columns; q++)
                for (int r = 0; r < third.Columns; r++)
                {
                    T sum = T.Zero;
                    for (int i = 0; i < iCount; i++)
                        for (int j = 0; j < jCount; j++)
                            for (int k = 0; k < kCount; k++)
                                sum += tensor[i, j, k] * first[i, p] * second[j, q] * third[k, r];
                    core[p, q, r] = sum;
                }

        return (core, first, second, third);
    }

    static Matrix<T> UpdateFactor<T>(T[,,] tensor, Matrix<T> left, Matrix<T> right, int mode)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = mode == 0 ? tensor.GetLength(0) : mode == 1 ? tensor.GetLength(1) : tensor.GetLength(2);
        int rank = left.Columns;
        var updated = new Matrix<T>(rows, rank);
        int leftCount = left.Rows;
        int rightCount = right.Rows;
        var design = new Matrix<T>(leftCount * rightCount, rank);
        for (int row = 0; row < leftCount; row++)
            for (int column = 0; column < rightCount; column++)
                for (int factor = 0; factor < rank; factor++)
                    design[row * rightCount + column, factor] = left[row, factor] * right[column, factor];
        for (int row = 0; row < rows; row++)
        {
            var observations = new T[leftCount * rightCount];
            int cursor = 0;
            for (int leftIndex = 0; leftIndex < leftCount; leftIndex++)
                for (int rightIndex = 0; rightIndex < rightCount; rightIndex++)
                {
                    observations[cursor++] = mode switch
                    {
                        0 => tensor[row, leftIndex, rightIndex],
                        1 => tensor[leftIndex, row, rightIndex],
                        _ => tensor[leftIndex, rightIndex, row]
                    };
                }

            T[] solved = design.SolveLeastSquares(observations);
            for (int factor = 0; factor < rank; factor++)
                updated[row, factor] = solved[factor];
        }

        return updated;
    }

    static Matrix<T> Unfold<T>(T[,,] tensor, int mode) where T : struct, IFloatingPointIeee754<T>
    {
        int iCount = tensor.GetLength(0);
        int jCount = tensor.GetLength(1);
        int kCount = tensor.GetLength(2);
        int rows = mode == 0 ? iCount : mode == 1 ? jCount : kCount;
        int columns = iCount * jCount * kCount / rows;
        var matrix = new Matrix<T>(rows, columns);
        for (int i = 0; i < iCount; i++)
            for (int j = 0; j < jCount; j++)
                for (int k = 0; k < kCount; k++)
                {
                    int row = mode == 0 ? i : mode == 1 ? j : k;
                    int column = mode == 0 ? j * kCount + k : mode == 1 ? i * kCount + k : i * jCount + j;
                    matrix[row, column] = tensor[i, j, k];
                }

        return matrix;
    }

    static Matrix<T> RandomFactor<T>(int rows, int columns, System.Random random) where T : struct, IFloatingPointIeee754<T>
    {
        var factor = new Matrix<T>(rows, columns);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
                factor[row, column] = T.CreateTruncating(random.NextDouble() + 0.1);
        return factor;
    }

    static void NormalizeColumns<T>(Matrix<T> factor) where T : struct, IFloatingPointIeee754<T>
    {
        for (int column = 0; column < factor.Columns; column++)
        {
            T norm = T.Zero;
            for (int row = 0; row < factor.Rows; row++)
                norm += factor[row, column] * factor[row, column];
            norm = T.Sqrt(norm);
            if (norm <= T.Zero)
                continue;
            for (int row = 0; row < factor.Rows; row++)
                factor[row, column] /= norm;
        }
    }
}

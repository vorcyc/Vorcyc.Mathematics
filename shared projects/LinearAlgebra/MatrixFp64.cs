namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Double-precision matrix. The type is <see cref="Matrix{T}"/> of <see cref="double"/>.
/// </summary>
public sealed class MatrixFp64 : Matrix<double>
{
    /// <summary>Creates a matrix with the given shape. Entries start at zero.</summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    public MatrixFp64(int rows, int columns) : base(rows, columns)
    {
    }

    /// <summary>Creates a square matrix. Entries start at zero.</summary>
    /// <param name="size">Number of rows and columns. The value must be positive.</param>
    public MatrixFp64(int size) : base(size)
    {
    }

    /// <summary>Copies a row-major array.</summary>
    /// <param name="values">Source entries. The first index is the row.</param>
    public MatrixFp64(double[,] values) : base(values)
    {
    }

    /// <summary>Copies a generic double matrix.</summary>
    /// <param name="source">Matrix to copy.</param>
    /// <returns>A <see cref="MatrixFp64"/> with the same entries.</returns>
    public static MatrixFp64 From(Matrix<double> source)
    {
        var copy = new MatrixFp64(source.Rows, source.Columns);
        for (int row = 0; row < source.Rows; row++)
            for (int column = 0; column < source.Columns; column++)
                copy[row, column] = source[row, column];
        return copy;
    }
}

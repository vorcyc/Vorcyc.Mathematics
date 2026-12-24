using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Real banded matrix stored by diagonals.
/// </summary>
/// <typeparam name="T">Floating-point type of the entries.</typeparam>
public class BandMatrix<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T[] _values;

    /// <summary>Creates a zero banded matrix.</summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    /// <param name="lowerBandwidth">Number of subdiagonals. The value must be nonnegative.</param>
    /// <param name="upperBandwidth">Number of superdiagonals. The value must be nonnegative.</param>
    public BandMatrix(int rows, int columns, int lowerBandwidth, int upperBandwidth)
    {
        if (rows <= 0 || columns <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows));
        if (lowerBandwidth < 0 || upperBandwidth < 0)
            throw new ArgumentOutOfRangeException(nameof(lowerBandwidth));
        Rows = rows;
        Columns = columns;
        LowerBandwidth = lowerBandwidth;
        UpperBandwidth = upperBandwidth;
        _values = new T[rows * (lowerBandwidth + upperBandwidth + 1)];
    }

    /// <summary>Number of rows.</summary>
    public int Rows { get; }

    /// <summary>Number of columns.</summary>
    public int Columns { get; }

    /// <summary>Number of stored subdiagonals.</summary>
    public int LowerBandwidth { get; }

    /// <summary>Number of stored superdiagonals.</summary>
    public int UpperBandwidth { get; }

    /// <summary>Gets or sets an entry inside the band. Entries outside the band are zero and cannot be set.</summary>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>Stored entry, or zero outside the band.</returns>
    public T this[int row, int column]
    {
        get
        {
            if ((uint)row >= (uint)Rows || (uint)column >= (uint)Columns)
                throw new IndexOutOfRangeException();
            int diagonal = column - row;
            if (diagonal < -LowerBandwidth || diagonal > UpperBandwidth)
                return T.Zero;
            return _values[row * Band() + diagonal + LowerBandwidth];
        }
        set
        {
            if ((uint)row >= (uint)Rows || (uint)column >= (uint)Columns)
                throw new IndexOutOfRangeException();
            int diagonal = column - row;
            if (diagonal < -LowerBandwidth || diagonal > UpperBandwidth)
                throw new ArgumentOutOfRangeException(nameof(column), "The entry is outside the stored band.");
            _values[row * Band() + diagonal + LowerBandwidth] = value;
        }
    }

    /// <summary>Copies the band of a dense matrix.</summary>
    /// <param name="dense">Source matrix.</param>
    /// <param name="lowerBandwidth">Number of subdiagonals to keep.</param>
    /// <param name="upperBandwidth">Number of superdiagonals to keep.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Banded matrix.</returns>
    public static BandMatrix<T> FromDense(Matrix<T> dense, int lowerBandwidth, int upperBandwidth, ComputingContext? context = null)
    {
        var band = new BandMatrix<T>(dense.Rows, dense.Columns, lowerBandwidth, upperBandwidth);
        ComputingContextExecution.ForEach(context, 0, dense.Rows, row =>
        {
            int start = Math.Max(0, row - lowerBandwidth);
            int end = Math.Min(dense.Columns - 1, row + upperBandwidth);
            for (int column = start; column <= end; column++)
                band[row, column] = dense[row, column];
        }, workPerItem: lowerBandwidth + upperBandwidth + 1);
        return band;
    }

    /// <summary>Multiplies the band by a vector.</summary>
    /// <param name="vector">Right-hand vector. The length must equal <see cref="Columns"/>.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Product.</returns>
    public T[] Multiply(ReadOnlySpan<T> vector, ComputingContext? context = null)
    {
        if (vector.Length != Columns)
            throw new ArgumentException("Vector length must match the column count.");
        var input = vector.ToArray();
        var result = new T[Rows];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            T sum = T.Zero;
            int start = Math.Max(0, row - LowerBandwidth);
            int end = Math.Min(Columns - 1, row + UpperBandwidth);
            for (int column = start; column <= end; column++)
                sum += this[row, column] * input[column];
            result[row] = sum;
        }, workPerItem: LowerBandwidth + UpperBandwidth + 1);
        return result;
    }

    /// <summary>
    /// Solves a square banded system by banded LU factorization with partial pivoting.
    /// Pivoting can widen the stored upper bandwidth by the lower bandwidth.
    /// </summary>
    /// <param name="rightHandSide">Right-hand side. The length must equal <see cref="Rows"/>.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection and triangular solves stay sequential.</param>
    /// <returns>Solution.</returns>
    public T[] Solve(ReadOnlySpan<T> rightHandSide, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Banded solve requires a square matrix.");
        if (rightHandSide.Length != Rows)
            throw new ArgumentException("Right-hand side length must match the row count.");
        int n = Rows;
        int upper = UpperBandwidth + LowerBandwidth;
        var factor = new BandMatrix<T>(n, n, LowerBandwidth, upper);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            int end = Math.Min(n - 1, row + UpperBandwidth);
            for (int column = Math.Max(0, row - LowerBandwidth); column <= end; column++)
                factor[row, column] = this[row, column];
        }, workPerItem: LowerBandwidth + UpperBandwidth + 1);

        var pivot = new int[n];
        var right = rightHandSide.ToArray();
        for (int i = 0; i < n; i++)
            pivot[i] = i;
        for (int k = 0; k < n; k++)
        {
            int best = k;
            T bestValue = T.Abs(factor[k, k]);
            int last = Math.Min(n - 1, k + LowerBandwidth);
            for (int row = k + 1; row <= last; row++)
            {
                T value = T.Abs(factor[row, k]);
                if (value > bestValue)
                {
                    bestValue = value;
                    best = row;
                }
            }

            if (bestValue <= T.Epsilon)
                throw new InvalidOperationException("The banded matrix is singular.");
            if (best != k)
            {
                int end = Math.Min(n - 1, k + upper);
                for (int column = k; column <= end; column++)
                    (factor[k, column], factor[best, column]) = (factor[best, column], factor[k, column]);
                (right[k], right[best]) = (right[best], right[k]);
                (pivot[k], pivot[best]) = (pivot[best], pivot[k]);
            }

            int rowEnd = last;
            int columnEnd = Math.Min(n - 1, k + upper);
            T diagonal = factor[k, k];
            ComputingContextExecution.ForEach(context, k + 1, rowEnd + 1, row =>
            {
                T multiplier = factor[row, k] / diagonal;
                factor[row, k] = multiplier;
                for (int column = k + 1; column <= columnEnd; column++)
                    factor[row, column] -= multiplier * factor[k, column];
            }, workPerItem: Math.Max(1, columnEnd - k));
        }

        var y = new T[n];
        for (int row = 0; row < n; row++)
        {
            T sum = right[row];
            int start = Math.Max(0, row - LowerBandwidth);
            for (int column = start; column < row; column++)
                sum -= factor[row, column] * y[column];
            y[row] = sum;
        }

        var solution = new T[n];
        for (int row = n - 1; row >= 0; row--)
        {
            T sum = y[row];
            int end = Math.Min(n - 1, row + upper);
            for (int column = row + 1; column <= end; column++)
                sum -= factor[row, column] * solution[column];
            solution[row] = sum / factor[row, row];
        }

        return solution;
    }

    int Band() => LowerBandwidth + UpperBandwidth + 1;
}

/// <summary>Single-precision banded matrix.</summary>
public sealed class BandMatrixFp32 : BandMatrix<float>
{
    /// <summary>Creates a zero banded matrix.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="lowerBandwidth">Number of subdiagonals.</param>
    /// <param name="upperBandwidth">Number of superdiagonals.</param>
    public BandMatrixFp32(int rows, int columns, int lowerBandwidth, int upperBandwidth)
        : base(rows, columns, lowerBandwidth, upperBandwidth)
    {
    }
}

/// <summary>Double-precision banded matrix.</summary>
public sealed class BandMatrixFp64 : BandMatrix<double>
{
    /// <summary>Creates a zero banded matrix.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="lowerBandwidth">Number of subdiagonals.</param>
    /// <param name="upperBandwidth">Number of superdiagonals.</param>
    public BandMatrixFp64(int rows, int columns, int lowerBandwidth, int upperBandwidth)
        : base(rows, columns, lowerBandwidth, upperBandwidth)
    {
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Complex sparse matrix in compressed row storage. The element type is <see cref="Complex{T}"/>.
/// </summary>
/// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
public class ComplexSparseMatrix<T>
    where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    readonly int[] _rowPointer;
    readonly int[] _columns;
    readonly Complex<T>[] _values;

    /// <summary>Copies the storage of another complex sparse matrix.</summary>
    /// <param name="source">Matrix whose compressed storage is shared by reference.</param>
    protected ComplexSparseMatrix(ComplexSparseMatrix<T> source)
        : this(source.Rows, source.Columns, source._rowPointer, source._columns, source._values)
    {
    }

    ComplexSparseMatrix(int rows, int columns, int[] rowPointer, int[] columnIndex, Complex<T>[] values)
    {
        Rows = rows;
        Columns = columns;
        _rowPointer = rowPointer;
        _columns = columnIndex;
        _values = values;
    }

    /// <summary>Number of rows.</summary>
    public int Rows { get; }

    /// <summary>Number of columns.</summary>
    public int Columns { get; }

    /// <summary>
    /// Builds a compressed matrix from complex triplets. Duplicate coordinates are added together.
    /// </summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="rowIndex">Row of each stored entry.</param>
    /// <param name="columnIndex">Column of each stored entry.</param>
    /// <param name="values">Stored values.</param>
    /// <param name="context">Execution policy for independent rows after sorting. Null uses the ambient context.</param>
    /// <returns>Compressed complex matrix.</returns>
    public static ComplexSparseMatrix<T> FromTriplets(int rows, int columns, int[] rowIndex, int[] columnIndex, Complex<T>[] values, ComputingContext? context = null)
    {
        if (rows <= 0 || columns <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows));
        if (rowIndex.Length != columnIndex.Length || rowIndex.Length != values.Length)
            throw new ArgumentException("Triplet arrays must have the same length.");
        var entries = new List<(int Row, int Column, Complex<T> Value)>(values.Length);
        for (int i = 0; i < values.Length; i++)
            entries.Add((rowIndex[i], columnIndex[i], values[i]));
        entries.Sort((left, right) =>
        {
            int row = left.Row.CompareTo(right.Row);
            return row != 0 ? row : left.Column.CompareTo(right.Column);
        });
        var rowColumns = new int[rows][];
        var rowValues = new Complex<T>[rows][];
        var starts = new int[rows + 1];
        int cursor = 0;
        for (int row = 0; row < rows; row++)
        {
            starts[row] = cursor;
            while (cursor < entries.Count && entries[cursor].Row == row)
                cursor++;
        }

        starts[rows] = entries.Count;
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var cols = new List<int>();
            var stored = new List<Complex<T>>();
            int index = starts[row];
            int end = starts[row + 1];
            while (index < end)
            {
                int column = entries[index].Column;
                Complex<T> sum = Complex<T>.Zero;
                while (index < end && entries[index].Column == column)
                {
                    sum += entries[index].Value;
                    index++;
                }

                if (sum != Complex<T>.Zero)
                {
                    cols.Add(column);
                    stored.Add(sum);
                }
            }

            rowColumns[row] = cols.ToArray();
            rowValues[row] = stored.ToArray();
        }, workPerItem: Math.Max(1, values.Length / Math.Max(rows, 1)));
        var pointer = new int[rows + 1];
        for (int row = 0; row < rows; row++)
            pointer[row + 1] = pointer[row] + rowColumns[row].Length;
        var packedColumns = new int[pointer[rows]];
        var packedValues = new Complex<T>[pointer[rows]];
        for (int row = 0; row < rows; row++)
        {
            rowColumns[row].CopyTo(packedColumns, pointer[row]);
            rowValues[row].CopyTo(packedValues, pointer[row]);
        }

        return new ComplexSparseMatrix<T>(rows, columns, pointer, packedColumns, packedValues);
    }

    /// <summary>Multiplies the matrix by a complex vector.</summary>
    /// <param name="vector">Right-hand vector.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Product.</returns>
    public Complex<T>[] Multiply(ReadOnlySpan<Complex<T>> vector, ComputingContext? context = null)
    {
        if (vector.Length != Columns)
            throw new ArgumentException("Vector length must match the column count.");
        var input = vector.ToArray();
        var result = new Complex<T>[Rows];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            Complex<T> sum = Complex<T>.Zero;
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                sum += _values[index] * input[_columns[index]];
            result[row] = sum;
        }, workPerItem: Math.Max(1, Columns));
        return result;
    }

    /// <summary>Solves a square complex system by sparse Gaussian elimination with partial pivoting.</summary>
    /// <param name="rightHandSide">Right-hand side.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection and back substitution stay sequential.</param>
    /// <returns>Solution.</returns>
    public Complex<T>[] Solve(ReadOnlySpan<Complex<T>> rightHandSide, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Complex sparse solve requires a square matrix.");
        if (rightHandSide.Length != Rows)
            throw new ArgumentException("Right-hand side length must match the row count.");
        int n = Rows;
        var rows = new List<(int Column, Complex<T> Value)>[n];
        var right = rightHandSide.ToArray();
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            rows[row] = [];
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                rows[row].Add((_columns[index], _values[index]));
        }, workPerItem: Math.Max(1, _values.Length / Math.Max(n, 1)));
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = Magnitude(Entry(rows[k], k));
            for (int row = k + 1; row < n; row++)
            {
                T value = Magnitude(Entry(rows[row], k));
                if (value > best)
                {
                    best = value;
                    pivot = row;
                }
            }

            if (best <= T.Epsilon)
                throw new InvalidOperationException("The complex sparse matrix is singular.");
            if (pivot != k)
            {
                (rows[k], rows[pivot]) = (rows[pivot], rows[k]);
                (right[k], right[pivot]) = (right[pivot], right[k]);
            }

            Complex<T> diagonal = Entry(rows[k], k);
            var pivotRow = rows[k];
            Complex<T> pivotRight = right[k];
            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                Complex<T> factor = Entry(rows[row], k) / diagonal;
                if (factor == Complex<T>.Zero)
                    return;
                rows[row] = Combine(rows[row], pivotRow, k, factor);
                right[row] -= factor * pivotRight;
            }, workPerItem: Math.Max(1, n - k));
        }

        var solution = new Complex<T>[n];
        for (int row = n - 1; row >= 0; row--)
        {
            Complex<T> sum = right[row];
            foreach ((int column, Complex<T> value) in rows[row])
                if (column > row)
                    sum -= value * solution[column];
            solution[row] = sum / Entry(rows[row], row);
        }

        return solution;
    }

    static T Magnitude(Complex<T> value) => value.Magnitude;

    static Complex<T> Entry(List<(int Column, Complex<T> Value)> row, int column)
    {
        foreach ((int key, Complex<T> value) in row)
            if (key == column)
                return value;
        return Complex<T>.Zero;
    }

    static List<(int Column, Complex<T> Value)> Combine(List<(int Column, Complex<T> Value)> row, List<(int Column, Complex<T> Value)> pivot, int column, Complex<T> factor)
    {
        var map = new Dictionary<int, Complex<T>>();
        foreach ((int key, Complex<T> value) in row)
            if (key != column)
                map[key] = value;
        foreach ((int key, Complex<T> value) in pivot)
        {
            if (key <= column)
                continue;
            map[key] = map.TryGetValue(key, out Complex<T> current) ? current - factor * value : -factor * value;
        }

        var keys = map.Keys.ToArray();
        Array.Sort(keys);
        var combined = new List<(int, Complex<T>)>();
        foreach (int key in keys)
            if (map[key] != Complex<T>.Zero)
                combined.Add((key, map[key]));
        return combined;
    }
}

/// <summary>Single-precision complex sparse matrix.</summary>
public sealed class ComplexSparseMatrixFp32 : ComplexSparseMatrix<float>
{
    /// <summary>Builds a matrix from single-precision triplets.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="rowIndex">Row indices.</param>
    /// <param name="columnIndex">Column indices.</param>
    /// <param name="values">Complex values.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Single-precision complex sparse matrix.</returns>
    public static ComplexSparseMatrixFp32 FromTriplets(int rows, int columns, int[] rowIndex, int[] columnIndex, Complex<float>[] values, ComputingContext? context = null)
        => new(ComplexSparseMatrix<float>.FromTriplets(rows, columns, rowIndex, columnIndex, values, context));

    ComplexSparseMatrixFp32(ComplexSparseMatrix<float> source) : base(source)
    {
    }
}

/// <summary>Double-precision complex sparse matrix.</summary>
public sealed class ComplexSparseMatrixFp64 : ComplexSparseMatrix<double>
{
    /// <summary>Builds a matrix from double-precision triplets.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="rowIndex">Row indices.</param>
    /// <param name="columnIndex">Column indices.</param>
    /// <param name="values">Complex values.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Double-precision complex sparse matrix.</returns>
    public static ComplexSparseMatrixFp64 FromTriplets(int rows, int columns, int[] rowIndex, int[] columnIndex, Complex<double>[] values, ComputingContext? context = null)
        => new(ComplexSparseMatrix<double>.FromTriplets(rows, columns, rowIndex, columnIndex, values, context));

    ComplexSparseMatrixFp64(ComplexSparseMatrix<double> source) : base(source)
    {
    }
}

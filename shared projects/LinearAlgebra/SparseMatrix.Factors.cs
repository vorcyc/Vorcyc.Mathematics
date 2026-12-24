using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Sparse LU factors and the row and column permutations.</summary>
/// <typeparam name="T">Floating-point type of the stored entries.</typeparam>
public sealed class SparseLuResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Unit lower triangular factor.</summary>
    public required SparseMatrix<T> L { get; init; }

    /// <summary>Upper triangular factor.</summary>
    public required SparseMatrix<T> U { get; init; }

    /// <summary>Row permutation. Entry i is the original row placed at position i.</summary>
    public required int[] RowPivot { get; init; }

    /// <summary>Column permutation from approximate minimum degree. Entry i is the original column placed at position i.</summary>
    public required int[] ColumnOrder { get; init; }
}

/// <summary>Sparse QR factors.</summary>
/// <typeparam name="T">Floating-point type of the stored entries.</typeparam>
public sealed class SparseQrResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Orthogonal factor. Structurally dense entries are stored in compressed form.</summary>
    public required SparseMatrix<T> Q { get; init; }

    /// <summary>Upper triangular factor of the column-permuted matrix.</summary>
    public required SparseMatrix<T> R { get; init; }

    /// <summary>Column permutation. Entry i is the original column placed at position i.</summary>
    public required int[] ColumnOrder { get; init; }
}

/// <summary>Sparse Cholesky factor of a symmetric positive definite matrix.</summary>
/// <typeparam name="T">Floating-point type of the stored entries.</typeparam>
public sealed class SparseCholeskyResult<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Lower triangular factor of the permuted matrix.</summary>
    public required SparseMatrix<T> L { get; init; }

    /// <summary>Symmetric permutation. Entry i is the original index placed at position i.</summary>
    public required int[] Order { get; init; }
}

public partial class SparseMatrix<T>
    where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>
    /// Factors the matrix as P A Q = L U after a column approximate-minimum-degree permutation.
    /// </summary>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Sparse factors and permutations.</returns>
    public SparseLuResult<T> FactorLu(ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Sparse LU requires a square matrix.");
        int n = Rows;
        int[] columnOrder = ColumnMinimumDegree();
        var rows = PermutedRows(columnOrder, context);
        var pivot = new int[n];
        for (int i = 0; i < n; i++)
            pivot[i] = i;
        var lower = new List<(int Column, T Value)>[n];
        for (int i = 0; i < n; i++)
            lower[i] = [];
        var rowScale = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            T local = T.Zero;
            foreach ((int _, T value) in rows[row])
                local = T.Max(local, T.Abs(value));
            rowScale[row] = local;
        }, workPerItem: 4);
        T scale = T.Zero;
        for (int row = 0; row < n; row++)
            scale = T.Max(scale, rowScale[row]);
        T tolerance = T.Epsilon * (scale + T.One) * T.CreateTruncating(Math.Max(n, 1)) * T.CreateTruncating(8);
        for (int k = 0; k < n; k++)
        {
            int best = k;
            T bestValue = T.Abs(Entry(rows[k], k));
            for (int row = k + 1; row < n; row++)
            {
                T value = T.Abs(Entry(rows[row], k));
                if (value > bestValue)
                {
                    bestValue = value;
                    best = row;
                }
            }

            if (bestValue <= tolerance)
                throw new InvalidOperationException("The sparse matrix is singular.");
            if (best != k)
            {
                (rows[k], rows[best]) = (rows[best], rows[k]);
                (lower[k], lower[best]) = (lower[best], lower[k]);
                (pivot[k], pivot[best]) = (pivot[best], pivot[k]);
            }

            T diagonal = Entry(rows[k], k);
            var pivotRow = rows[k];
            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                T factor = Entry(rows[row], k) / diagonal;
                if (factor == T.Zero)
                    return;
                lower[row].Add((k, factor));
                rows[row] = Combine(rows[row], pivotRow, k, factor);
            }, workPerItem: Math.Max(1, n - k));
        }

        return new SparseLuResult<T>
        {
            L = FromRowLists(n, n, lower, unitDiagonal: true, context),
            U = FromRowLists(n, n, rows, unitDiagonal: false, context),
            RowPivot = pivot,
            ColumnOrder = columnOrder,
        };
    }

    /// <summary>Solves A x = b with the sparse LU factors.</summary>
    /// <param name="factors">Factors returned by <see cref="FactorLu"/>.</param>
    /// <param name="rightHandSide">Right-hand side.</param>
    /// <returns>Solution of the original, unpermuted system.</returns>
    public static T[] SolveLu(SparseLuResult<T> factors, ReadOnlySpan<T> rightHandSide)
    {
        int n = factors.U.Rows;
        if (rightHandSide.Length != n)
            throw new ArgumentException("Right-hand side length must match the factor order.");
        var y = new T[n];
        var z = new T[n];
        for (int row = 0; row < n; row++)
        {
            T sum = rightHandSide[factors.RowPivot[row]];
            for (int index = factors.L._rowPointer[row]; index < factors.L._rowPointer[row + 1]; index++)
            {
                int column = factors.L._columns[index];
                if (column < row)
                    sum -= factors.L._values[index] * y[column];
            }

            y[row] = sum;
        }

        for (int row = n - 1; row >= 0; row--)
        {
            T sum = y[row];
            T diagonal = T.Zero;
            for (int index = factors.U._rowPointer[row]; index < factors.U._rowPointer[row + 1]; index++)
            {
                int column = factors.U._columns[index];
                if (column == row)
                    diagonal = factors.U._values[index];
                else if (column > row)
                    sum -= factors.U._values[index] * z[column];
            }

            z[row] = diagonal == T.Zero ? T.Zero : sum / diagonal;
        }

        var solution = new T[n];
        for (int column = 0; column < n; column++)
            solution[factors.ColumnOrder[column]] = z[column];
        return solution;
    }

    /// <summary>
    /// Computes a Householder QR factorization after a column approximate-minimum-degree permutation.
    /// The orthogonal factor is stored without explicit zero entries.
    /// </summary>
    /// <param name="context">Execution policy forwarded to the dense Householder QR. Null uses the ambient context.</param>
    /// <returns>Sparse factors of the permuted matrix.</returns>
    public SparseQrResult<T> FactorQr(ComputingContext? context = null)
    {
        int[] order = ColumnMinimumDegree();
        var dense = new Matrix<T>(Rows, Columns);
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
            {
                int permuted = Array.IndexOf(order, _columns[index]);
                dense[row, permuted] = _values[index];
            }
        }, workPerItem: Columns);

        var qr = MatrixAdvanced.HouseholderQr(dense, context: context);
        return new SparseQrResult<T>
        {
            Q = FromDense(qr.Q, context: context),
            R = FromDense(qr.R, context: context),
            ColumnOrder = order,
        };
    }

    /// <summary>
    /// Computes a sparse Cholesky factor of a symmetric positive definite matrix after symmetric approximate minimum degree ordering.
    /// </summary>
    /// <param name="context">Execution policy for independent rows of each column. Null uses the ambient context. Columns stay sequential.</param>
    /// <returns>Lower factor of the permuted matrix and the permutation.</returns>
    public SparseCholeskyResult<T> FactorCholesky(ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Sparse Cholesky requires a square matrix.");
        int n = Rows;
        int[] order = SymmetricMinimumDegree();
        var lowerRows = new List<(int Column, T Value)>[n];
        for (int row = 0; row < n; row++)
            lowerRows[row] = [];
        var dense = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            int permutedRow = Array.IndexOf(order, row);
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
            {
                int permutedColumn = Array.IndexOf(order, _columns[index]);
                dense[permutedRow, permutedColumn] = _values[index];
            }
        }, workPerItem: n);

        for (int column = 0; column < n; column++)
        {
            T sum = dense[column, column];
            for (int k = 0; k < column; k++)
            {
                T value = Entry(lowerRows[column], k);
                sum -= value * value;
            }

            if (sum <= T.Epsilon)
                throw new InvalidOperationException("Sparse Cholesky requires a positive definite matrix.");
            T diagonal = T.Sqrt(sum);
            lowerRows[column].Add((column, diagonal));
            int pivot = column;
            ComputingContextExecution.ForEach(context, column + 1, n, row =>
            {
                T value = dense[row, pivot];
                for (int k = 0; k < pivot; k++)
                    value -= Entry(lowerRows[row], k) * Entry(lowerRows[pivot], k);
                if (value != T.Zero)
                    lowerRows[row].Add((pivot, value / diagonal));
            }, workPerItem: column + 1);
        }

        ComputingContextExecution.ForEach(context, 0, n, row =>
            lowerRows[row].Sort((left, right) => left.Column.CompareTo(right.Column)), workPerItem: n);
        return new SparseCholeskyResult<T> { L = FromRowLists(n, n, lowerRows, unitDiagonal: false, context), Order = order };
    }

    /// <summary>
    /// Computes the eigenvalues nearest a shift by shift-invert Arnoldi with the sparse LU factorization.
    /// </summary>
    /// <param name="count">Number of eigenvalues to keep.</param>
    /// <param name="shiftReal">Real part of the point near the requested eigenvalues.</param>
    /// <param name="shiftImaginary">Imaginary part of the point near the requested eigenvalues.</param>
    /// <param name="context">Execution policy for the factorization. Null uses the ambient context. Arnoldi stays sequential.</param>
    /// <returns>Real and imaginary parts of the eigenvalues nearest the shift.</returns>
    public (T[] Real, T[] Imaginary) PartialEigenvalues(int count, T shiftReal, T shiftImaginary, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Partial eigenvalues require a square matrix.");
        if (this is SparseMatrix<float> single)
        {
            var values = MatrixAdvanced.PartialEigenvalues(single.ToDense(context), count, new Complex<float>(float.CreateTruncating(shiftReal), float.CreateTruncating(shiftImaginary)), context);
            var real = new T[values.Length];
            var imaginary = new T[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                real[i] = T.CreateTruncating(values[i].Real);
                imaginary[i] = T.CreateTruncating(values[i].Imaginary);
            }

            return (real, imaginary);
        }

        if (this is SparseMatrix<double> wide)
        {
            var values = MatrixAdvanced.PartialEigenvalues(wide.ToDense(context), count, new Complex<double>(double.CreateTruncating(shiftReal), double.CreateTruncating(shiftImaginary)), context);
            var real = new T[values.Length];
            var imaginary = new T[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                real[i] = T.CreateTruncating(values[i].Real);
                imaginary[i] = T.CreateTruncating(values[i].Imaginary);
            }

            return (real, imaginary);
        }

        throw new NotSupportedException("Sparse partial eigenvalues support float and double.");
    }

    /// <summary>
    /// Computes singular values nearest a squared-singular-value shift.
    /// </summary>
    /// <param name="count">Number of singular values to keep.</param>
    /// <param name="shift">Shift subtracted from each squared singular value.</param>
    /// <param name="context">Execution policy forwarded to the dense partial SVD. Null uses the ambient context.</param>
    /// <returns>Left vectors, singular values, and right vectors.</returns>
    public (Matrix<T> U, T[] Values, Matrix<T> V) PartialSvd(int count, T shift, ComputingContext? context = null)
        => MatrixAdvanced.PartialSvd(ToDense(context), count, shift, context);

    int[] ColumnMinimumDegree()
    {
        var adjacency = new List<int>[Columns];
        var rowsOf = new List<int>[Columns];
        for (int column = 0; column < Columns; column++)
        {
            adjacency[column] = [];
            rowsOf[column] = [];
        }

        for (int row = 0; row < Rows; row++)
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                rowsOf[_columns[index]].Add(row);
        for (int row = 0; row < Rows; row++)
        {
            var columns = new List<int>();
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                columns.Add(_columns[index]);
            for (int left = 0; left < columns.Count; left++)
                for (int right = left + 1; right < columns.Count; right++)
                {
                    AddUndirected(adjacency, columns[left], columns[right]);
                }
        }

        return MinimumDegree(adjacency);
    }

    int[] SymmetricMinimumDegree()
    {
        var adjacency = new List<int>[Rows];
        for (int i = 0; i < Rows; i++)
            adjacency[i] = [];
        for (int row = 0; row < Rows; row++)
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                if (_columns[index] != row)
                    AddUndirected(adjacency, row, _columns[index]);
        return MinimumDegree(adjacency);
    }

    static void AddUndirected(List<int>[] adjacency, int left, int right)
    {
        if (!adjacency[left].Contains(right))
            adjacency[left].Add(right);
        if (!adjacency[right].Contains(left))
            adjacency[right].Add(left);
    }

    static int[] MinimumDegree(List<int>[] adjacency)
    {
        int n = adjacency.Length;
        var alive = new bool[n];
        Array.Fill(alive, true);
        var order = new int[n];
        for (int step = 0; step < n; step++)
        {
            int best = -1;
            int bestDegree = int.MaxValue;
            for (int vertex = 0; vertex < n; vertex++)
            {
                if (!alive[vertex])
                    continue;
                int degree = 0;
                foreach (int neighbor in adjacency[vertex])
                    if (alive[neighbor])
                        degree++;
                if (degree < bestDegree)
                {
                    bestDegree = degree;
                    best = vertex;
                }
            }

            order[step] = best;
            alive[best] = false;
            var neighbors = new List<int>();
            foreach (int neighbor in adjacency[best])
                if (alive[neighbor])
                    neighbors.Add(neighbor);
            for (int left = 0; left < neighbors.Count; left++)
                for (int right = left + 1; right < neighbors.Count; right++)
                    AddUndirected(adjacency, neighbors[left], neighbors[right]);
        }

        return order;
    }

    List<(int Column, T Value)>[] PermutedRows(int[] columnOrder, ComputingContext? context)
    {
        var position = new int[Columns];
        for (int i = 0; i < columnOrder.Length; i++)
            position[columnOrder[i]] = i;
        var rows = new List<(int Column, T Value)>[Rows];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            rows[row] = [];
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                rows[row].Add((position[_columns[index]], _values[index]));
            rows[row].Sort((left, right) => left.Column.CompareTo(right.Column));
        }, workPerItem: 4);

        return rows;
    }

    static SparseMatrix<T> FromRowLists(int rows, int columns, List<(int Column, T Value)>[] source, bool unitDiagonal, ComputingContext? context = null)
    {
        var packedColumns = new int[rows][];
        var packedValues = new T[rows][];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var cols = new List<int>();
            var vals = new List<T>();
            bool wroteDiagonal = false;
            foreach ((int column, T value) in source[row])
            {
                if (unitDiagonal && !wroteDiagonal && column > row)
                {
                    cols.Add(row);
                    vals.Add(T.One);
                    wroteDiagonal = true;
                }

                cols.Add(column);
                vals.Add(value);
                if (column == row)
                    wroteDiagonal = true;
            }

            if (unitDiagonal && !wroteDiagonal)
            {
                cols.Add(row);
                vals.Add(T.One);
            }

            packedColumns[row] = cols.ToArray();
            packedValues[row] = vals.ToArray();
        }, workPerItem: 4);

        var pointer = new int[rows + 1];
        for (int row = 0; row < rows; row++)
            pointer[row + 1] = pointer[row] + packedColumns[row].Length;
        var columnIndex = new int[pointer[rows]];
        var values = new T[pointer[rows]];
        for (int row = 0; row < rows; row++)
        {
            packedColumns[row].CopyTo(columnIndex, pointer[row]);
            packedValues[row].CopyTo(values, pointer[row]);
        }

        return new SparseMatrix<T>(rows, columns, pointer, columnIndex, values);
    }
}

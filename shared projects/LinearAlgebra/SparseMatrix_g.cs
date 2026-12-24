using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Real sparse matrix in compressed sparse row storage.
/// </summary>
/// <typeparam name="T">Floating-point type of the nonzero entries.</typeparam>
public partial class SparseMatrix<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly int[] _rowPointer;
    readonly int[] _columns;
    readonly T[] _values;

    SparseMatrix(int rows, int columns, int[] rowPointer, int[] columnIndex, T[] values)
    {
        Rows = rows;
        Columns = columns;
        _rowPointer = rowPointer;
        _columns = columnIndex;
        _values = values;
    }

    /// <summary>Copies the storage of another sparse matrix.</summary>
    /// <param name="source">Matrix whose compressed storage is shared by reference with this instance.</param>
    protected SparseMatrix(SparseMatrix<T> source)
        : this(source.Rows, source.Columns, source._rowPointer, source._columns, source._values)
    {
    }

    /// <summary>Number of rows.</summary>
    public int Rows { get; }

    /// <summary>Number of columns.</summary>
    public int Columns { get; }

    /// <summary>Number of stored entries.</summary>
    public int NonZeroCount => _values.Length;

    /// <summary>
    /// Builds a compressed matrix from row, column, and value triplets. Duplicate coordinates are added together.
    /// </summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    /// <param name="rowIndex">Row of each stored entry.</param>
    /// <param name="columnIndex">Column of each stored entry.</param>
    /// <param name="values">Stored values, one per coordinate.</param>
    /// <param name="context">Execution policy for independent rows after the triplets are sorted. Null uses the ambient context.</param>
    /// <returns>Compressed row matrix.</returns>
    public static SparseMatrix<T> FromTriplets(int rows, int columns, int[] rowIndex, int[] columnIndex, T[] values, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(rowIndex);
        ArgumentNullException.ThrowIfNull(columnIndex);
        ArgumentNullException.ThrowIfNull(values);
        if (rows <= 0 || columns <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows));
        if (rowIndex.Length != columnIndex.Length || rowIndex.Length != values.Length)
            throw new ArgumentException("Triplet arrays must have the same length.");
        var entries = new List<(int Row, int Column, T Value)>(values.Length);
        for (int i = 0; i < values.Length; i++)
        {
            if ((uint)rowIndex[i] >= (uint)rows || (uint)columnIndex[i] >= (uint)columns)
                throw new ArgumentOutOfRangeException(nameof(rowIndex));
            entries.Add((rowIndex[i], columnIndex[i], values[i]));
        }

        entries.Sort((left, right) =>
        {
            int row = left.Row.CompareTo(right.Row);
            return row != 0 ? row : left.Column.CompareTo(right.Column);
        });
        var starts = new int[rows + 1];
        int cursor = 0;
        for (int row = 0; row < rows; row++)
        {
            starts[row] = cursor;
            while (cursor < entries.Count && entries[cursor].Row == row)
                cursor++;
        }

        starts[rows] = entries.Count;
        var rowColumns = new int[rows][];
        var rowValues = new T[rows][];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var cols = new List<int>();
            var stored = new List<T>();
            int index = starts[row];
            int end = starts[row + 1];
            while (index < end)
            {
                int column = entries[index].Column;
                T sum = T.Zero;
                while (index < end && entries[index].Column == column)
                {
                    sum += entries[index].Value;
                    index++;
                }

                if (sum != T.Zero)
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
        var columnsOut = new int[pointer[rows]];
        var valuesOut = new T[pointer[rows]];
        for (int row = 0; row < rows; row++)
        {
            rowColumns[row].CopyTo(columnsOut, pointer[row]);
            rowValues[row].CopyTo(valuesOut, pointer[row]);
        }

        return new SparseMatrix<T>(rows, columns, pointer, columnsOut, valuesOut);
    }

    /// <summary>Reads one entry. Missing entries are zero.</summary>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>Stored value, or zero.</returns>
    public T this[int row, int column]
    {
        get
        {
            if ((uint)row >= (uint)Rows || (uint)column >= (uint)Columns)
                throw new IndexOutOfRangeException();
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
            {
                if (_columns[index] == column)
                    return _values[index];
                if (_columns[index] > column)
                    break;
            }

            return T.Zero;
        }
    }

    /// <summary>Adds two sparse matrices of the same shape.</summary>
    /// <param name="other">Matrix to add.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Sparse sum.</returns>
    public SparseMatrix<T> Add(SparseMatrix<T> other, ComputingContext? context = null) => Combine(other, subtract: false, context);

    /// <summary>Subtracts a sparse matrix of the same shape.</summary>
    /// <param name="other">Matrix to subtract.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Sparse difference.</returns>
    public SparseMatrix<T> Subtract(SparseMatrix<T> other, ComputingContext? context = null) => Combine(other, subtract: true, context);

    SparseMatrix<T> Combine(SparseMatrix<T> other, bool subtract, ComputingContext? context)
    {
        if (Rows != other.Rows || Columns != other.Columns)
            throw new ArgumentException("Sparse addition requires matrices of the same shape.");
        var rowColumns = new int[Rows][];
        var rowValues = new T[Rows][];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            var columns = new List<int>();
            var values = new List<T>();
            int left = _rowPointer[row], leftEnd = _rowPointer[row + 1];
            int right = other._rowPointer[row], rightEnd = other._rowPointer[row + 1];
            while (left < leftEnd || right < rightEnd)
            {
                int leftColumn = left < leftEnd ? _columns[left] : int.MaxValue;
                int rightColumn = right < rightEnd ? other._columns[right] : int.MaxValue;
                if (leftColumn < rightColumn)
                {
                    columns.Add(leftColumn);
                    values.Add(_values[left]);
                    left++;
                }
                else if (rightColumn < leftColumn)
                {
                    columns.Add(rightColumn);
                    values.Add(subtract ? -other._values[right] : other._values[right]);
                    right++;
                }
                else
                {
                    T value = subtract ? _values[left] - other._values[right] : _values[left] + other._values[right];
                    if (value != T.Zero)
                    {
                        columns.Add(leftColumn);
                        values.Add(value);
                    }

                    left++;
                    right++;
                }
            }

            rowColumns[row] = columns.ToArray();
            rowValues[row] = values.ToArray();
        }, workPerItem: Math.Max(1, Columns));

        var pointer = new int[Rows + 1];
        for (int row = 0; row < Rows; row++)
            pointer[row + 1] = pointer[row] + rowColumns[row].Length;
        var packedColumns = new int[pointer[Rows]];
        var packedValues = new T[pointer[Rows]];
        for (int row = 0; row < Rows; row++)
        {
            rowColumns[row].CopyTo(packedColumns, pointer[row]);
            rowValues[row].CopyTo(packedValues, pointer[row]);
        }

        return new SparseMatrix<T>(Rows, Columns, pointer, packedColumns, packedValues);
    }

    /// <summary>
    /// Solves a symmetric positive definite system by conjugate gradient, using sparse matrix-vector products.
    /// </summary>
    /// <param name="rightHandSide">Right-hand side, with one entry per row.</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses four times the row count.</param>
    /// <param name="tolerance">Relative residual tolerance. Null uses the square root of the working epsilon.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public KrylovResult<T> ConjugateGradient(T[] rightHandSide, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Conjugate gradient requires a square matrix.");
        if (rightHandSide.Length != Rows)
            throw new ArgumentException("Right-hand side length must match the row count.");
        int n = Rows;
        if (maxIterations <= 0)
            maxIterations = Math.Max(20, n * 4);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = new T[n];
        var r = (T[])rightHandSide.Clone();
        var p = (T[])r.Clone();
        T rs = Dot(r, r);
        T bnorm = T.Sqrt(Dot(rightHandSide, rightHandSide));
        var history = new List<T> { T.Sqrt(rs) };
        int iterations = 0;
        bool converged = history[0] <= tol * (bnorm + T.One);
        for (; iterations < maxIterations && !converged; iterations++)
        {
            var ap = Multiply(p, context);
            T denom = Dot(p, ap);
            if (denom == T.Zero)
                break;
            T alpha = rs / denom;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                x[i] += alpha * p[i];
                r[i] -= alpha * ap[i];
            }, workPerItem: 1);

            T next = Dot(r, r);
            history.Add(T.Sqrt(next));
            T relative = bnorm == T.Zero ? history[^1] : history[^1] / bnorm;
            if (relative <= tol)
            {
                converged = true;
                iterations++;
                break;
            }

            T beta = next / rs;
            ComputingContextExecution.ForEach(context, 0, n, i => p[i] = r[i] + beta * p[i], workPerItem: 1);
            rs = next;
        }

        T residual = history[^1];
        return new KrylovResult<T>
        {
            Solution = x,
            Iterations = iterations,
            Residual = residual,
            Converged = converged,
            Flag = converged ? 0 : 1,
            RelativeResidual = bnorm == T.Zero ? residual : residual / bnorm,
            ResidualHistory = history.ToArray(),
        };
    }

    /// <summary>
    /// Solves a square system by restarted GMRES, using sparse matrix-vector products.
    /// </summary>
    /// <param name="rightHandSide">Right-hand side, with one entry per row.</param>
    /// <param name="restart">Restart length. Zero or a negative value uses min(n, 30).</param>
    /// <param name="maxIterations">Maximum iterations. Zero or a negative value uses twice the row count.</param>
    /// <param name="tolerance">Residual tolerance. Null uses the square root of the working epsilon.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <returns>Approximate solution, residual history, and convergence flag.</returns>
    public KrylovResult<T> Gmres(T[] rightHandSide, int restart = 0, int maxIterations = 0, T? tolerance = null, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("GMRES requires a square matrix.");
        if (rightHandSide.Length != Rows)
            throw new ArgumentException("Right-hand side length must match the row count.");
        int n = Rows;
        if (restart <= 0)
            restart = Math.Min(n, 30);
        if (maxIterations <= 0)
            maxIterations = Math.Max(restart, n * 2);
        T tol = tolerance ?? T.Sqrt(T.Epsilon);
        var x = new T[n];
        var history = new List<T>();
        int iterations = 0;
        T residual = T.Zero;
        while (iterations < maxIterations)
        {
            var ax = Multiply(x, context);
            var r = new T[n];
            ComputingContextExecution.ForEach(context, 0, n, i => r[i] = rightHandSide[i] - ax[i], workPerItem: 1);
            residual = T.Sqrt(Dot(r, r));
            history.Add(residual);
            if (residual <= tol)
                break;
            int m = Math.Min(restart, maxIterations - iterations);
            var basis = new T[m + 1][];
            basis[0] = new T[n];
            ComputingContextExecution.ForEach(context, 0, n, i => basis[0][i] = r[i] / residual, workPerItem: 1);
            var hessenberg = new T[m + 1, m];
            var cs = new T[m];
            var sn = new T[m];
            var g = new T[m + 1];
            g[0] = residual;
            int used = 0;
            for (int j = 0; j < m; j++)
            {
                var w = Multiply(basis[j], context);
                for (int i = 0; i <= j; i++)
                {
                    hessenberg[i, j] = Dot(w, basis[i]);
                    T projection = hessenberg[i, j];
                    var basisColumn = basis[i];
                    ComputingContextExecution.ForEach(context, 0, n, k => w[k] -= projection * basisColumn[k], workPerItem: 1);
                }

                hessenberg[j + 1, j] = T.Sqrt(Dot(w, w));
                basis[j + 1] = new T[n];
                if (hessenberg[j + 1, j] > T.Epsilon)
                {
                    T scale = hessenberg[j + 1, j];
                    var nextBasis = basis[j + 1];
                    ComputingContextExecution.ForEach(context, 0, n, k => nextBasis[k] = w[k] / scale, workPerItem: 1);
                }

                for (int i = 0; i < j; i++)
                {
                    T temp = cs[i] * hessenberg[i, j] + sn[i] * hessenberg[i + 1, j];
                    hessenberg[i + 1, j] = -sn[i] * hessenberg[i, j] + cs[i] * hessenberg[i + 1, j];
                    hessenberg[i, j] = temp;
                }

                T denom = T.Sqrt(hessenberg[j, j] * hessenberg[j, j] + hessenberg[j + 1, j] * hessenberg[j + 1, j]);
                cs[j] = denom == T.Zero ? T.One : hessenberg[j, j] / denom;
                sn[j] = denom == T.Zero ? T.Zero : hessenberg[j + 1, j] / denom;
                hessenberg[j, j] = cs[j] * hessenberg[j, j] + sn[j] * hessenberg[j + 1, j];
                hessenberg[j + 1, j] = T.Zero;
                g[j + 1] = -sn[j] * g[j];
                g[j] = cs[j] * g[j];
                used = j + 1;
                iterations++;
                residual = T.Abs(g[j + 1]);
                if (residual <= tol)
                    break;
            }

            var y = new T[used];
            for (int i = used - 1; i >= 0; i--)
            {
                T sum = g[i];
                for (int j = i + 1; j < used; j++)
                    sum -= hessenberg[i, j] * y[j];
                y[i] = T.Abs(hessenberg[i, i]) <= T.Epsilon ? T.Zero : sum / hessenberg[i, i];
            }

            for (int j = 0; j < used; j++)
            {
                T coefficient = y[j];
                var basisColumn = basis[j];
                ComputingContextExecution.ForEach(context, 0, n, i => x[i] += basisColumn[i] * coefficient, workPerItem: 1);
            }
        }

        return new KrylovResult<T>
        {
            Solution = x,
            Iterations = iterations,
            Residual = residual,
            Converged = residual <= tol * T.CreateTruncating(10),
            Flag = residual <= tol * T.CreateTruncating(10) ? 0 : 1,
            RelativeResidual = residual,
            ResidualHistory = history.ToArray(),
        };
    }

    static T Dot(T[] left, T[] right)
    {
        T sum = T.Zero;
        for (int i = 0; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }

    /// <summary>
    /// Copies the nonzero entries of a dense matrix.
    /// </summary>
    /// <param name="dense">Source matrix.</param>
    /// <param name="drop">Absolute values at or below this threshold are omitted. Null keeps every nonzero entry.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Compressed row matrix.</returns>
    public static SparseMatrix<T> FromDense(Matrix<T> dense, T? drop = null, ComputingContext? context = null)
    {
        T threshold = drop ?? T.Zero;
        var rowColumns = new int[dense.Rows][];
        var rowValues = new T[dense.Rows][];
        ComputingContextExecution.ForEach(context, 0, dense.Rows, row =>
        {
            var columns = new List<int>();
            var values = new List<T>();
            for (int column = 0; column < dense.Columns; column++)
            {
                T value = dense[row, column];
                if (T.Abs(value) <= threshold)
                    continue;
                columns.Add(column);
                values.Add(value);
            }

            rowColumns[row] = columns.ToArray();
            rowValues[row] = values.ToArray();
        }, workPerItem: dense.Columns);

        var pointer = new int[dense.Rows + 1];
        for (int row = 0; row < dense.Rows; row++)
            pointer[row + 1] = pointer[row] + rowColumns[row].Length;
        var packedColumns = new int[pointer[dense.Rows]];
        var packedValues = new T[pointer[dense.Rows]];
        for (int row = 0; row < dense.Rows; row++)
        {
            rowColumns[row].CopyTo(packedColumns, pointer[row]);
            rowValues[row].CopyTo(packedValues, pointer[row]);
        }

        return new SparseMatrix<T>(dense.Rows, dense.Columns, pointer, packedColumns, packedValues);
    }

    /// <summary>Expands the stored entries into a dense matrix. Missing entries are zero.</summary>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Dense row-major matrix.</returns>
    public Matrix<T> ToDense(ComputingContext? context = null)
    {
        var dense = new Matrix<T>(Rows, Columns);
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                dense[row, _columns[index]] = _values[index];
        }, workPerItem: Math.Max(1, Columns));

        return dense;
    }

    /// <summary>
    /// Multiplies the matrix by a vector. Independent rows follow <paramref name="context"/>.
    /// </summary>
    /// <param name="vector">Right-hand vector. The length must equal <see cref="Columns"/>.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Product, with one entry per row.</returns>
    public T[] Multiply(ReadOnlySpan<T> vector, ComputingContext? context = null)
    {
        if (vector.Length != Columns)
            throw new ArgumentException("Vector length must match the column count.");
        var input = vector.ToArray();
        var result = new T[Rows];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            T sum = T.Zero;
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                sum += _values[index] * input[_columns[index]];
            result[row] = sum;
        }, workPerItem: Math.Max(1, NonZeroCount / Math.Max(Rows, 1)));
        return result;
    }

    /// <summary>Returns the transpose in compressed row storage.</summary>
    /// <param name="context">Execution policy for independent source rows while counting entries. Null uses the ambient context. Placement stays sequential so each transposed row keeps source-row order.</param>
    /// <returns>Transposed sparse matrix.</returns>
    public SparseMatrix<T> Transpose(ComputingContext? context = null)
    {
        var count = new int[Columns];
        var rowCounts = new int[Rows][];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            var local = new int[Columns];
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
                local[_columns[index]]++;
            rowCounts[row] = local;
        }, workPerItem: Math.Max(1, Columns));
        for (int row = 0; row < Rows; row++)
        {
            for (int column = 0; column < Columns; column++)
                count[column] += rowCounts[row][column];
        }
        var pointer = new int[Columns + 1];
        for (int column = 0; column < Columns; column++)
            pointer[column + 1] = pointer[column] + count[column];
        var next = (int[])pointer.Clone();
        var columns = new int[_columns.Length];
        var values = new T[_values.Length];
        for (int row = 0; row < Rows; row++)
        {
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
            {
                int slot = next[_columns[index]]++;
                columns[slot] = row;
                values[slot] = _values[index];
            }
        }

        return new SparseMatrix<T>(Columns, Rows, pointer, columns, values);
    }

    /// <summary>
    /// Multiplies two sparse matrices. The product is stored without explicit zeros.
    /// </summary>
    /// <param name="right">Right-hand matrix. Its row count must equal <see cref="Columns"/>.</param>
    /// <param name="context">Execution policy for independent rows of the product. Null uses the ambient context.</param>
    /// <returns>Sparse product.</returns>
    public SparseMatrix<T> Multiply(SparseMatrix<T> right, ComputingContext? context = null)
    {
        if (Columns != right.Rows)
            throw new ArgumentException("The inner dimensions must agree.");
        var rowColumns = new int[Rows][];
        var rowValues = new T[Rows][];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            var accumulator = new Dictionary<int, T>();
            for (int left = _rowPointer[row]; left < _rowPointer[row + 1]; left++)
            {
                T scale = _values[left];
                int rightRow = _columns[left];
                for (int index = right._rowPointer[rightRow]; index < right._rowPointer[rightRow + 1]; index++)
                {
                    int column = right._columns[index];
                    accumulator[column] = accumulator.TryGetValue(column, out T current)
                        ? current + scale * right._values[index]
                        : scale * right._values[index];
                }
            }

            var keys = accumulator.Keys.ToArray();
            Array.Sort(keys);
            rowColumns[row] = keys;
            rowValues[row] = new T[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                rowValues[row][i] = accumulator[keys[i]];
        }, workPerItem: Math.Max(1, right.NonZeroCount));

        var pointer = new int[Rows + 1];
        for (int row = 0; row < Rows; row++)
            pointer[row + 1] = pointer[row] + rowColumns[row].Length;
        var columns = new int[pointer[Rows]];
        var values = new T[pointer[Rows]];
        for (int row = 0; row < Rows; row++)
        {
            rowColumns[row].CopyTo(columns, pointer[row]);
            rowValues[row].CopyTo(values, pointer[row]);
        }

        return new SparseMatrix<T>(Rows, right.Columns, pointer, columns, values);
    }

    /// <summary>
    /// Solves a square system by sparse Gaussian elimination with partial pivoting.
    /// </summary>
    /// <param name="rightHandSide">Right-hand side. The length must equal <see cref="Rows"/>.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection and back substitution stay sequential.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="InvalidOperationException">The matrix is singular at the working tolerance.</exception>
    public T[] Solve(ReadOnlySpan<T> rightHandSide, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Sparse solve requires a square matrix.");
        if (rightHandSide.Length != Rows)
            throw new ArgumentException("Right-hand side length must match the row count.");
        int n = Rows;
        var rows = new List<(int Column, T Value)>[n];
        var rhs = rightHandSide.ToArray();
        var rowScale = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            rows[row] = new List<(int, T)>();
            T local = T.Zero;
            for (int index = _rowPointer[row]; index < _rowPointer[row + 1]; index++)
            {
                rows[row].Add((_columns[index], _values[index]));
                local = T.Max(local, T.Abs(_values[index]));
            }

            rowScale[row] = local;
        }, workPerItem: Math.Max(1, NonZeroCount / Math.Max(n, 1)));
        T scale = T.Zero;
        for (int row = 0; row < n; row++)
            scale = T.Max(scale, rowScale[row]);

        T tolerance = T.Epsilon * (scale + T.One) * T.CreateTruncating(Math.Max(n, 1)) * T.CreateTruncating(8);
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = Entry(rows[k], k);
            best = T.Abs(best);
            for (int row = k + 1; row < n; row++)
            {
                T value = T.Abs(Entry(rows[row], k));
                if (value > best)
                {
                    best = value;
                    pivot = row;
                }
            }

            if (best <= tolerance)
                throw new InvalidOperationException("The sparse matrix is singular.");
            if (pivot != k)
            {
                (rows[k], rows[pivot]) = (rows[pivot], rows[k]);
                (rhs[k], rhs[pivot]) = (rhs[pivot], rhs[k]);
            }

            T diagonal = Entry(rows[k], k);
            var pivotRow = rows[k];
            T pivotRhs = rhs[k];
            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                T factor = Entry(rows[row], k) / diagonal;
                if (factor == T.Zero)
                    return;
                rows[row] = Combine(rows[row], pivotRow, k, factor);
                rhs[row] -= factor * pivotRhs;
            }, workPerItem: Math.Max(1, n - k));
        }

        var solution = new T[n];
        for (int row = n - 1; row >= 0; row--)
        {
            T sum = rhs[row];
            for (int index = 0; index < rows[row].Count; index++)
            {
                int column = rows[row][index].Column;
                if (column > row)
                    sum -= rows[row][index].Value * solution[column];
            }

            solution[row] = sum / Entry(rows[row], row);
        }

        return solution;
    }

    static T Entry(List<(int Column, T Value)> row, int column)
    {
        for (int index = 0; index < row.Count; index++)
            if (row[index].Column == column)
                return row[index].Value;
        return T.Zero;
    }

    static List<(int Column, T Value)> Combine(List<(int Column, T Value)> row, List<(int Column, T Value)> pivot, int column, T factor)
    {
        var map = new Dictionary<int, T>();
        foreach ((int key, T value) in row)
            if (key != column)
                map[key] = value;
        foreach ((int key, T value) in pivot)
        {
            if (key <= column)
                continue;
            map[key] = map.TryGetValue(key, out T current) ? current - factor * value : -factor * value;
        }

        var keys = map.Keys.ToArray();
        Array.Sort(keys);
        var combined = new List<(int, T)>(keys.Length);
        foreach (int key in keys)
        {
            if (map[key] != T.Zero)
                combined.Add((key, map[key]));
        }

        return combined;
    }
}

/// <summary>Single-precision sparse matrix. The type is <see cref="SparseMatrix{T}"/> of <see cref="float"/>.</summary>
public sealed class SparseMatrixFp32 : SparseMatrix<float>
{
    SparseMatrixFp32(SparseMatrix<float> source) : base(source)
    {
    }

    /// <summary>Copies the nonzero entries of a single-precision dense matrix.</summary>
    /// <param name="dense">Source matrix.</param>
    /// <param name="drop">Absolute values at or below this threshold are omitted. Null keeps every nonzero entry.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Single-precision sparse matrix.</returns>
    public static SparseMatrixFp32 FromDense(MatrixFp32 dense, float? drop = null, ComputingContext? context = null)
        => new(SparseMatrix<float>.FromDense(dense.ToGeneric(), drop, context));

    /// <summary>Copies a generic single-precision sparse matrix.</summary>
    /// <param name="source">Sparse matrix to copy.</param>
    /// <returns>Single-precision sparse matrix.</returns>
    public static SparseMatrixFp32 From(SparseMatrix<float> source) => new(source);
}

/// <summary>Double-precision sparse matrix. The type is <see cref="SparseMatrix{T}"/> of <see cref="double"/>.</summary>
public sealed class SparseMatrixFp64 : SparseMatrix<double>
{
    SparseMatrixFp64(SparseMatrix<double> source) : base(source)
    {
    }

    /// <summary>Copies the nonzero entries of a double-precision dense matrix.</summary>
    /// <param name="dense">Source matrix.</param>
    /// <param name="drop">Absolute values at or below this threshold are omitted. Null keeps every nonzero entry.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Double-precision sparse matrix.</returns>
    public static SparseMatrixFp64 FromDense(MatrixFp64 dense, double? drop = null, ComputingContext? context = null)
        => new(SparseMatrix<double>.FromDense(dense, drop, context));

    /// <summary>Copies a generic double-precision sparse matrix.</summary>
    /// <param name="source">Sparse matrix to copy.</param>
    /// <returns>Double-precision sparse matrix.</returns>
    public static SparseMatrixFp64 From(SparseMatrix<double> source) => new(source);
}

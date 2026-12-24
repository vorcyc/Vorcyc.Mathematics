using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Householder QR factorization, optionally with column pivoting.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class HouseholderQrResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Orthogonal factor Q.</summary>
    public required Matrix<T> Q { get; init; }

    /// <summary>Upper triangular factor R, or the pivoted factor when column pivoting is used.</summary>
    public required Matrix<T> R { get; init; }

    /// <summary>Column permutation. Entry j is the original column placed at position j. The identity when pivoting is off.</summary>
    public required int[] Pivot { get; init; }
}

/// <summary>Eigenvalues and eigenvectors of a real square matrix.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class EigenResult<T> where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Eigenvalues. A complex conjugate pair occupies consecutive entries.</summary>
    public required Complex<T>[] Values { get; init; }

    /// <summary>Real parts of the eigenvectors, stored as columns.</summary>
    public required Matrix<T> VectorsReal { get; init; }

    /// <summary>Imaginary parts of the eigenvectors, stored as columns.</summary>
    public required Matrix<T> VectorsImag { get; init; }
}

/// <summary>LU factors with row permutation.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class LuResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Unit lower triangular factor.</summary>
    public required Matrix<T> L { get; init; }

    /// <summary>Upper triangular factor.</summary>
    public required Matrix<T> U { get; init; }

    /// <summary>Row permutation. Entry i is the original row placed at position i.</summary>
    public required int[] Pivot { get; init; }
}

public static partial class MatrixAdvanced
{
    /// <summary>
    /// Forms the Kronecker product of two matrices.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="left">Left factor.</param>
    /// <param name="right">Right factor.</param>
    /// <param name="context">Execution policy for independent blocks. Null uses the ambient context.</param>
    /// <returns>Block matrix whose block (i, j) is left[i, j] times <paramref name="right"/>.</returns>
    public static Matrix<T> Kronecker<T>(Matrix<T> left, Matrix<T> right, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new Matrix<T>(left.Rows * right.Rows, left.Columns * right.Columns);
        ComputingContextExecution.ForEach(context, 0, left.Rows, row =>
        {
            for (int column = 0; column < left.Columns; column++)
            {
                T scale = left[row, column];
                for (int i = 0; i < right.Rows; i++)
                    for (int j = 0; j < right.Columns; j++)
                        result[row * right.Rows + i, column * right.Columns + j] = scale * right[i, j];
            }
        }, workPerItem: left.Columns * right.Rows * right.Columns);
        return result;
    }

    /// <summary>
    /// Builds a Toeplitz matrix from its first column and first row.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the entries.</typeparam>
    /// <param name="column">First column. The first entry is the diagonal.</param>
    /// <param name="row">First row. A null value uses the first column as the first row. The first entry of <paramref name="row"/> is ignored when both are supplied; the diagonal comes from <paramref name="column"/>.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Toeplitz matrix.</returns>
    public static Matrix<T> Toeplitz<T>(ReadOnlySpan<T> column, ReadOnlySpan<T> row = default, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (column.Length == 0)
            throw new ArgumentException("The first column must not be empty.");
        T[] firstColumn = column.ToArray();
        T[] firstRow = row.Length == 0 ? (T[])firstColumn.Clone() : row.ToArray();
        var matrix = new Matrix<T>(firstColumn.Length, firstRow.Length);
        ComputingContextExecution.ForEach(context, 0, firstColumn.Length, i =>
        {
            for (int j = 0; j < firstRow.Length; j++)
                matrix[i, j] = i >= j ? firstColumn[i - j] : firstRow[j - i];
        }, workPerItem: firstRow.Length);
        return matrix;
    }

    /// <summary>
    /// Builds a Hankel matrix whose anti-diagonals are constant.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the entries.</typeparam>
    /// <param name="column">First column, read from the top.</param>
    /// <param name="row">Last row, read from the left. A null or empty value pads the trailing anti-diagonals with zero. The first entry of <paramref name="row"/> should match the last entry of <paramref name="column"/>.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Hankel matrix.</returns>
    public static Matrix<T> Hankel<T>(ReadOnlySpan<T> column, ReadOnlySpan<T> row = default, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (column.Length == 0)
            throw new ArgumentException("The first column must not be empty.");
        T[] firstColumn = column.ToArray();
        T[] lastRow = row.Length == 0 ? new T[firstColumn.Length] : row.ToArray();
        if (row.Length == 0)
            lastRow[0] = firstColumn[^1];
        int rows = firstColumn.Length;
        int columns = lastRow.Length;
        var sequence = new T[rows + columns - 1];
        firstColumn.CopyTo(sequence, 0);
        for (int j = 1; j < columns; j++)
            sequence[rows - 1 + j] = j < lastRow.Length ? lastRow[j] : T.Zero;
        var matrix = new Matrix<T>(rows, columns);
        ComputingContextExecution.ForEach(context, 0, rows, i =>
        {
            for (int j = 0; j < columns; j++)
                matrix[i, j] = sequence[i + j];
        }, workPerItem: columns);
        return matrix;
    }

    /// <summary>
    /// Builds a Hankel matrix by sliding a window across a sequence.
    /// Entry (row, column) is <paramref name="values"/>[start + row + column].
    /// </summary>
    /// <typeparam name="T">Floating-point type of the entries.</typeparam>
    /// <param name="values">Source sequence.</param>
    /// <param name="start">Index of the first entry of the first row.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="columns">Number of columns.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Hankel matrix of the requested shape.</returns>
    public static Matrix<T> Hankel<T>(ReadOnlySpan<T> values, int start, int rows, int columns, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows <= 0 || columns <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows), "Rows and columns must be positive.");
        if (start < 0 || start + rows + columns - 2 >= values.Length)
            throw new ArgumentOutOfRangeException(nameof(start), "The window extends past the sequence.");
        T[] source = values.ToArray();
        var matrix = new Matrix<T>(rows, columns);
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            int origin = start + row;
            for (int column = 0; column < columns; column++)
                matrix[row, column] = source[origin + column];
        }, workPerItem: columns);
        return matrix;
    }

    /// <summary>
    /// Builds a Vandermonde design matrix. Column j holds the sample raised to the power j.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="values">Sample abscissae.</param>
    /// <param name="degree">Highest power. The result has degree + 1 columns.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Design matrix with an intercept column of ones.</returns>
    public static Matrix<T> Vandermonde<T>(ReadOnlySpan<T> values, int degree, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (degree < 0)
            throw new ArgumentOutOfRangeException(nameof(degree));
        T[] samples = values.ToArray();
        var matrix = new Matrix<T>(samples.Length, degree + 1);
        ComputingContextExecution.ForEach(context, 0, samples.Length, i =>
        {
            for (int j = 0; j <= degree; j++)
                matrix[i, j] = T.Pow(samples[i], T.CreateChecked(j));
        }, workPerItem: degree + 1);
        return matrix;
    }

    /// <summary>
    /// Builds the convolution matrix of a kernel. The product of the matrix and a vector of length <paramref name="length"/> is the full convolution.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the kernel.</typeparam>
    /// <param name="kernel">Convolution kernel.</param>
    /// <param name="length">Length of the vector that the matrix multiplies. The value must be positive.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Matrix with kernel.Length + length - 1 rows and <paramref name="length"/> columns.</returns>
    public static Matrix<T> ConvolutionMatrix<T>(ReadOnlySpan<T> kernel, int length, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (kernel.Length == 0)
            throw new ArgumentException("The kernel must not be empty.");
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));
        T[] taps = kernel.ToArray();
        int rows = taps.Length + length - 1;
        var matrix = new Matrix<T>(rows, length);
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            for (int column = 0; column < length; column++)
            {
                int index = row - column;
                matrix[row, column] = index >= 0 && index < taps.Length ? taps[index] : T.Zero;
            }
        }, workPerItem: length);
        return matrix;
    }

    /// <summary>
    /// Reduces a square matrix to upper Hessenberg form by the orthogonal similarity used by the Schur factorization.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for independent Hessenberg updates. Null uses the ambient context.</param>
    /// <returns>Hessenberg form H and orthogonal factor Q such that matrix = Q H Q^T.</returns>
    public static (Matrix<T> Form, Matrix<T> Q) Hessenberg<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("Hessenberg reduction requires a square matrix.");
        int n = matrix.Rows;
        var h = ToJagged(matrix);
        var v = IdentityJagged<T>(n);
        Orthes(h, v, n, context);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < i - 1; j++)
                h[i][j] = T.Zero;
        }, workPerItem: n);
        return (FromJagged(h), FromJagged(v));
    }

    /// <summary>
    /// Computes a Householder QR factorization, reusing the reflectors of the column-pivoted rectangular solve.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix to factor.</param>
    /// <param name="columnPivoting">When true, columns are ordered by decreasing remaining norm.</param>
    /// <param name="context">Execution policy for independent reflector columns and rows. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Factors Q and R, and the column permutation.</returns>
    public static HouseholderQrResult<T> HouseholderQr<T>(Matrix<T> matrix, bool columnPivoting = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int m = matrix.Rows, n = matrix.Columns;
        var work = Copy(matrix);
        var q = Matrix<T>.Eye(m);
        var pivot = new int[n];
        for (int j = 0; j < n; j++)
            pivot[j] = j;
        int limit = Math.Min(m, n);
        for (int k = 0; k < limit; k++)
        {
            if (columnPivoting)
            {
                int bestColumn = k;
                T best = ColumnNormSquared(work, k, k);
                for (int j = k + 1; j < n; j++)
                {
                    T norm = ColumnNormSquared(work, j, k);
                    if (norm > best)
                    {
                        best = norm;
                        bestColumn = j;
                    }
                }

                SwapColumns(work, k, bestColumn);
                (pivot[k], pivot[bestColumn]) = (pivot[bestColumn], pivot[k]);
            }

            T beta = Householder(work, k, out T tau, out T[] v);
            ComputingContextExecution.ForEach(context, k + 1, n, j => ApplyReflector(work, j, k, v, tau), workPerItem: v.Length);
            ApplyReflectorToRows(q, k, v, tau, context);
            work[k, k] = beta;
            for (int i = k + 1; i < m; i++)
                work[i, k] = T.Zero;
        }

        return new HouseholderQrResult<T> { Q = q, R = work, Pivot = pivot };
    }

    static void ApplyReflectorToRows<T>(Matrix<T> q, int k, T[] v, T tau, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (tau == T.Zero)
            return;
        ComputingContextExecution.ForEach(context, 0, q.Rows, row =>
        {
            T dot = T.Zero;
            for (int i = 0; i < v.Length; i++)
                dot += q[row, k + i] * v[i];
            dot *= tau;
            for (int i = 0; i < v.Length; i++)
                q[row, k + i] -= dot * v[i];
        }, workPerItem: v.Length);
    }

    /// <summary>
    /// Counts singular values above a tolerance. The default tolerance is max(rows, columns) times the working epsilon times the largest singular value.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix whose numerical rank is requested.</param>
    /// <param name="tolerance">Singular values at or below this value are treated as zero. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition. Null uses the ambient context.</param>
    /// <returns>Numerical rank.</returns>
    public static int NumericalRank<T>(Matrix<T> matrix, T? tolerance = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, null, context);
        T cutoff = tolerance ?? DefaultRankTolerance(matrix, svd.SingularValues);
        int rank = 0;
        foreach (T value in svd.SingularValues)
            if (value > cutoff)
                rank++;
        return rank;
    }

    /// <summary>
    /// Returns an orthonormal basis for the null space, taken from the right singular vectors of the small singular values.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix whose null space is requested.</param>
    /// <param name="tolerance">Singular values at or below this value belong to the null space. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition and independent basis columns. Null uses the ambient context.</param>
    /// <returns>Matrix whose columns form the basis. The column count is zero when the null space is trivial.</returns>
    public static Matrix<T> NullSpace<T>(Matrix<T> matrix, T? tolerance = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, null, context);
        T cutoff = tolerance ?? DefaultRankTolerance(matrix, svd.SingularValues);
        var keep = new List<int>();
        for (int i = 0; i < svd.SingularValues.Length; i++)
            if (svd.SingularValues[i] <= cutoff)
                keep.Add(i);
        int rows = svd.VT.Columns;
        if (keep.Count == 0)
            return new Matrix<T>(new T[Math.Max(rows, 1), 0]);
        var basis = new Matrix<T>(rows, keep.Count);
        ComputingContextExecution.ForEach(context, 0, keep.Count, column =>
        {
            for (int row = 0; row < rows; row++)
                basis[row, column] = svd.VT[keep[column], row];
        }, workPerItem: rows);
        return basis;
    }

    /// <summary>
    /// Returns an orthonormal basis for the column space, taken from the left singular vectors of the nonzero singular values.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix whose column space is requested.</param>
    /// <param name="tolerance">Singular values at or below this value are treated as zero. Null selects the scale-aware default.</param>
    /// <param name="context">Execution policy for the singular-value decomposition and independent basis columns. Null uses the ambient context.</param>
    /// <returns>Matrix whose columns form the basis.</returns>
    public static Matrix<T> OrthogonalBasis<T>(Matrix<T> matrix, T? tolerance = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var svd = MatrixDecomposition.SingularValueDecomposition(matrix, null, context);
        T cutoff = tolerance ?? DefaultRankTolerance(matrix, svd.SingularValues);
        var keep = new List<int>();
        for (int i = 0; i < svd.SingularValues.Length; i++)
            if (svd.SingularValues[i] > cutoff)
                keep.Add(i);
        if (keep.Count == 0)
            return new Matrix<T>(new T[matrix.Rows, 0]);
        var basis = new Matrix<T>(svd.U.Rows, keep.Count);
        ComputingContextExecution.ForEach(context, 0, keep.Count, column =>
        {
            for (int row = 0; row < basis.Rows; row++)
                basis[row, column] = svd.U[row, keep[column]];
        }, workPerItem: basis.Rows);
        return basis;
    }

    static T DefaultRankTolerance<T>(Matrix<T> matrix, T[] singularValues)
        where T : struct, IFloatingPointIeee754<T>
    {
        T largest = T.Zero;
        foreach (T value in singularValues)
            largest = T.Max(largest, value);
        return T.CreateTruncating(Math.Max(matrix.Rows, matrix.Columns)) * UnitRoundoff<T>() * largest;
    }

    /// <summary>
    /// Computes eigenvalues and eigenvectors of a real square matrix.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for independent eigenvector columns. Null uses the ambient context. Schur reduction and repeated-eigenvalue separation stay sequential.</param>
    /// <returns>Eigenvalues and the corresponding eigenvectors.</returns>
    public static EigenResult<T> Eigen<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("Eigenvectors require a square matrix.");
        var schur = Schur(matrix, context);
        var values = EigenvaluesFromSchur(schur.Form);
        int n = matrix.Rows;
        var real = new Matrix<T>(n, n);
        var imag = new Matrix<T>(n, n);
        var rawReal = new T[n][];
        var rawImag = new T[n][];
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            var start = SchurEigenvector(schur, values, column, context);
            var refined = InverseIterate(matrix, values[column], start.Real, start.Imag, context);
            var vectorReal = ResidualNorm(matrix, values[column], refined.Real, refined.Imag)
                <= ResidualNorm(matrix, values[column], start.Real, start.Imag)
                ? refined.Real
                : start.Real;
            var vectorImag = ReferenceEquals(vectorReal, refined.Real) ? refined.Imag : start.Imag;
            rawReal[column] = vectorReal;
            rawImag[column] = vectorImag;
        }, workPerItem: (long)n * n);

        for (int column = 0; column < n; column++)
        {
            var vectorReal = rawReal[column];
            var vectorImag = rawImag[column];
            SeparateRepeated(real, imag, values, column, vectorReal, vectorImag);
            T norm = T.Zero;
            for (int row = 0; row < n; row++)
                norm += vectorReal[row] * vectorReal[row] + vectorImag[row] * vectorImag[row];
            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                norm = T.One;
            T divisor = norm;
            int target = column;
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                real[row, target] = vectorReal[row] / divisor;
                imag[row, target] = vectorImag[row] / divisor;
            }, workPerItem: 1);
        }

        return new EigenResult<T> { Values = values, VectorsReal = real, VectorsImag = imag };
    }

    static T ResidualNorm<T>(Matrix<T> matrix, Complex<T> eigenvalue, T[] real, T[] imag)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = matrix.Rows;
        T sum = T.Zero;
        T scale = T.Zero;
        for (int i = 0; i < n; i++)
        {
            T ar = T.Zero, ai = T.Zero;
            for (int j = 0; j < n; j++)
            {
                ar += matrix[i, j] * real[j];
                ai += matrix[i, j] * imag[j];
            }

            T dr = ar - (eigenvalue.Real * real[i] - eigenvalue.Imaginary * imag[i]);
            T di = ai - (eigenvalue.Real * imag[i] + eigenvalue.Imaginary * real[i]);
            sum += dr * dr + di * di;
            scale += real[i] * real[i] + imag[i] * imag[i];
        }

        return scale <= T.Epsilon ? T.MaxValue : T.Sqrt(sum);
    }

    static (T[] Real, T[] Imag) SchurEigenvector<T>(SchurResult<T> schur, Complex<T>[] values, int column, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var form = schur.Form;
        int n = form.Rows;
        var blocks = new List<(int Start, int Size)>();
        for (int i = 0; i < n;)
        {
            bool pair = IsSchurPair(form, i);
            blocks.Add((i, pair ? 2 : 1));
            i += pair ? 2 : 1;
        }

        int blockIndex = 0;
        while (blockIndex + 1 < blocks.Count && blocks[blockIndex].Start + blocks[blockIndex].Size <= column)
            blockIndex++;
        var (start, size) = blocks[blockIndex];
        var yr = new T[n];
        var yi = new T[n];
        Complex<T> lambda = values[column];
        if (size == 1)
        {
            yr[start] = T.One;
        }
        else if (lambda.Imaginary != T.Zero)
        {
            if (T.Abs(form[start, start + 1]) > T.Epsilon)
            {
                yr[start] = form[start, start + 1];
                yr[start + 1] = lambda.Real - form[start, start];
                yi[start + 1] = lambda.Imaginary;
            }
            else
            {
                yr[start + 1] = T.One;
                yr[start] = lambda.Real - form[start + 1, start + 1];
                yi[start] = lambda.Imaginary;
            }
        }
        else
        {
            T a = form[start, start] - lambda.Real;
            T b = form[start, start + 1];
            T c = form[start + 1, start];
            T d = form[start + 1, start + 1] - lambda.Real;
            if (T.Abs(b) >= T.Abs(c) && T.Abs(b) > T.Epsilon)
            {
                yr[start] = b;
                yr[start + 1] = -a;
            }
            else if (T.Abs(c) > T.Epsilon)
            {
                yr[start] = -d;
                yr[start + 1] = c;
            }
            else
            {
                yr[start + (column == start ? 0 : 1)] = T.One;
            }
        }

        for (int previous = blockIndex - 1; previous >= 0; previous--)
        {
            var (row, width) = blocks[previous];
            if (width == 1)
            {
                T sr = T.Zero, si = T.Zero;
                int last = start + size - 1;
                for (int j = row + 1; j <= last; j++)
                {
                    sr += form[row, j] * yr[j];
                    si += form[row, j] * yi[j];
                }

                T dr = form[row, row] - lambda.Real;
                T di = -lambda.Imaginary;
                T denom = dr * dr + di * di;
                if (denom <= T.Epsilon)
                {
                    yr[row] = T.Zero;
                    yi[row] = T.Zero;
                }
                else
                {
                    yr[row] = -(sr * dr + si * di) / denom;
                    yi[row] = -(si * dr - sr * di) / denom;
                }
            }
            else
            {
                T s0r = T.Zero, s0i = T.Zero, s1r = T.Zero, s1i = T.Zero;
                int last = start + size - 1;
                for (int j = row + 2; j <= last; j++)
                {
                    s0r += form[row, j] * yr[j];
                    s0i += form[row, j] * yi[j];
                    s1r += form[row + 1, j] * yr[j];
                    s1i += form[row + 1, j] * yi[j];
                }

                SolveBlock(form[row, row] - lambda.Real, -lambda.Imaginary, form[row, row + 1], T.Zero,
                    form[row + 1, row], T.Zero, form[row + 1, row + 1] - lambda.Real, -lambda.Imaginary,
                    -s0r, -s0i, -s1r, -s1i,
                    out yr[row], out yi[row], out yr[row + 1], out yi[row + 1]);
            }
        }

        var real = new T[n];
        var imag = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
            {
                real[i] += schur.U[i, j] * yr[j];
                imag[i] += schur.U[i, j] * yi[j];
            }
        }, workPerItem: n);

        T norm = T.Zero;
        for (int i = 0; i < n; i++)
            norm += real[i] * real[i] + imag[i] * imag[i];
        norm = T.Sqrt(norm);
        if (norm > T.Epsilon)
        {
            for (int i = 0; i < n; i++)
            {
                real[i] /= norm;
                imag[i] /= norm;
            }
        }

        return (real, imag);
    }

    static void SolveBlock<T>(
        T a00r, T a00i, T a01r, T a01i, T a10r, T a10i, T a11r, T a11i,
        T b0r, T b0i, T b1r, T b1i,
        out T x0r, out T x0i, out T x1r, out T x1i)
        where T : struct, IFloatingPointIeee754<T>
    {
        T detr = a00r * a11r - a00i * a11i - (a01r * a10r - a01i * a10i);
        T deti = a00r * a11i + a00i * a11r - (a01r * a10i + a01i * a10r);
        T denom = detr * detr + deti * deti;
        if (denom <= T.Epsilon)
        {
            x0r = T.Zero;
            x0i = T.Zero;
            x1r = T.Zero;
            x1i = T.Zero;
            return;
        }

        T n0r = b0r * a11r - b0i * a11i - (a01r * b1r - a01i * b1i);
        T n0i = b0r * a11i + b0i * a11r - (a01r * b1i + a01i * b1r);
        T n1r = a00r * b1r - a00i * b1i - (b0r * a10r - b0i * a10i);
        T n1i = a00r * b1i + a00i * b1r - (b0r * a10i + b0i * a10r);
        x0r = (n0r * detr + n0i * deti) / denom;
        x0i = (n0i * detr - n0r * deti) / denom;
        x1r = (n1r * detr + n1i * deti) / denom;
        x1i = (n1i * detr - n1r * deti) / denom;
    }

    static void SeparateRepeated<T>(Matrix<T> real, Matrix<T> imag, Complex<T>[] values, int column, T[] vectorReal, T[] vectorImag)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = vectorReal.Length;
        for (int previous = 0; previous < column; previous++)
        {
            T gap = Complex<T>.Abs(values[previous] - values[column]);
            if (gap > T.CreateTruncating(1e-8) * (T.One + Complex<T>.Abs(values[column])))
                continue;
            T dotReal = T.Zero, dotImag = T.Zero;
            for (int row = 0; row < n; row++)
            {
                dotReal += real[row, previous] * vectorReal[row] + imag[row, previous] * vectorImag[row];
                dotImag += real[row, previous] * vectorImag[row] - imag[row, previous] * vectorReal[row];
            }

            for (int row = 0; row < n; row++)
            {
                vectorReal[row] -= dotReal * real[row, previous] - dotImag * imag[row, previous];
                vectorImag[row] -= dotReal * imag[row, previous] + dotImag * real[row, previous];
            }
        }
    }

    static (T[] Real, T[] Imag) InverseIterate<T>(Matrix<T> matrix, Complex<T> eigenvalue, T[] startReal, T[] startImag, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = matrix.Rows;
        var real = (T[])startReal.Clone();
        var imag = (T[])startImag.Clone();
        for (int iteration = 0; iteration < 12; iteration++)
        {
            var shifted = new Complex<T>[n, n];
            var rhs = new Complex<T>[n, 1];
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = 0; j < n; j++)
                    shifted[i, j] = new Complex<T>(matrix[i, j], T.Zero);
                shifted[i, i] -= eigenvalue;
                if (shifted[i, i].Magnitude <= T.Epsilon)
                    shifted[i, i] -= new Complex<T>(T.Epsilon * T.CreateTruncating(16), T.Zero);
                rhs[i, 0] = new Complex<T>(real[i], imag[i]);
            }, workPerItem: n);

            var solved = ComplexRectangularSolve(shifted, rhs, context);
            T norm = T.Zero;
            for (int i = 0; i < n; i++)
            {
                real[i] = solved[i, 0].Real;
                imag[i] = solved[i, 0].Imaginary;
                norm += real[i] * real[i] + imag[i] * imag[i];
            }

            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                break;
            for (int i = 0; i < n; i++)
            {
                real[i] /= norm;
                imag[i] /= norm;
            }
        }

        return (real, imag);
    }

    /// <summary>
    /// Computes the eigenvalues of a matrix polynomial. Coefficients are ordered with the highest degree first.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="coefficients">Coefficient matrices of equal square order. The first matrix is the leading coefficient and must be nonsingular.</param>
    /// <param name="context">Execution policy for the rectangular solves and Schur updates. Null uses the ambient context.</param>
    /// <returns>Eigenvalues of the polynomial, including values at infinity only when they appear as finite companion eigenvalues.</returns>
    public static Complex<T>[] PolynomialMatrixEigenvalues<T>(Matrix<T>[] coefficients, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length < 2)
            throw new ArgumentException("A matrix polynomial needs at least a leading term and a constant term.");
        int n = coefficients[0].Rows;
        int degree = coefficients.Length - 1;
        foreach (var coefficient in coefficients)
        {
            if (coefficient.Rows != n || coefficient.Columns != n)
                throw new ArgumentException("Coefficient matrices must be square and of equal order.");
        }

        int size = n * degree;
        var companion = new Matrix<T>(size, size);
        ComputingContextExecution.ForEach(context, 0, Math.Max(degree - 1, 0), block =>
        {
            for (int i = 0; i < n; i++)
                companion[block * n + i, (block + 1) * n + i] = T.One;
        }, workPerItem: n);

        for (int block = 0; block < degree; block++)
        {
            var right = coefficients[degree - block];
            var solved = RectangularSolve(coefficients[0], right, context);
            int target = block;
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = 0; j < n; j++)
                    companion[(degree - 1) * n + i, target * n + j] = -solved[i, j];
            }, workPerItem: n);
        }

        return EigenvaluesFromSchur(Schur(companion, context).Form);
    }

    /// <summary>
    /// Factors a square matrix as P A = L U. The default pivot tolerance follows the matrix scale and the working precision.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="tolerance">Pivots with absolute value at or below this threshold are rejected. Null selects max(order, 1) times the working epsilon times the largest absolute entry.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Factors and the row permutation.</returns>
    /// <exception cref="InvalidOperationException">A pivot is at or below the tolerance.</exception>
    public static LuResult<T> FactorLu<T>(Matrix<T> matrix, T? tolerance = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("LU factorization requires a square matrix.");
        int n = matrix.Rows;
        var u = Copy(matrix);
        var l = Matrix<T>.Eye(n);
        var pivot = new int[n];
        for (int i = 0; i < n; i++)
            pivot[i] = i;
        T scale = T.Zero;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                scale = T.Max(scale, T.Abs(matrix[i, j]));
        T cutoff = tolerance ?? T.CreateTruncating(Math.Max(n, 1)) * T.Epsilon * (scale + T.One);
        for (int k = 0; k < n; k++)
        {
            int best = k;
            T bestValue = T.Abs(u[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                T value = T.Abs(u[i, k]);
                if (value > bestValue)
                {
                    bestValue = value;
                    best = i;
                }
            }

            if (bestValue <= cutoff)
                throw new InvalidOperationException("The matrix is singular at the requested tolerance.");
            if (best != k)
            {
                for (int j = 0; j < n; j++)
                    (u[k, j], u[best, j]) = (u[best, j], u[k, j]);
                for (int j = 0; j < k; j++)
                    (l[k, j], l[best, j]) = (l[best, j], l[k, j]);
                (pivot[k], pivot[best]) = (pivot[best], pivot[k]);
            }

            ComputingContextExecution.ForEach(context, k + 1, n, i =>
            {
                T factor = u[i, k] / u[k, k];
                l[i, k] = factor;
                for (int j = k; j < n; j++)
                    u[i, j] -= factor * u[k, j];
            }, workPerItem: n - k);
        }

        return new LuResult<T> { L = l, U = u, Pivot = pivot };
    }

    internal static (Matrix<T> U, T[] Values, Matrix<T> V) PartialSvdCore<T>(Matrix<T> matrix, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = matrix.Rows, columns = matrix.Columns;
        int available = Math.Min(rows, columns);
        int k = Math.Clamp(count, 1, available);
        var q = new Matrix<T>(columns, k);
        for (int j = 0; j < k; j++)
            q[j % columns, j] = T.One;
        var previous = new T[k];
        var transposed = matrix.Transpose();
        for (int iteration = 0; iteration < 200; iteration++)
        {
            var projected = Matrix<T>.Multiply(transposed, Matrix<T>.Multiply(matrix, q, context), context);
            var qr = HouseholderQr(projected, context: context);
            var next = new Matrix<T>(columns, k);
            ComputingContextExecution.ForEach(context, 0, k, column =>
            {
                for (int row = 0; row < columns; row++)
                    next[row, column] = qr.Q[row, column];
            }, workPerItem: columns);
            q = next;
            var sample = Matrix<T>.Multiply(matrix, q, context);
            var current = new T[k];
            ComputingContextExecution.ForEach(context, 0, k, column =>
            {
                T norm = T.Zero;
                for (int row = 0; row < rows; row++)
                    norm += sample[row, column] * sample[row, column];
                current[column] = T.Sqrt(norm);
            }, workPerItem: rows);

            Array.Sort(current, (left, right) => right.CompareTo(left));
            T change = T.Zero;
            for (int column = 0; column < k; column++)
                change = T.Max(change, T.Abs(current[column] - previous[column]));
            previous = current;
            if (iteration > 2 && change <= T.CreateTruncating(1e-12) * (T.One + current[0]))
                break;
        }

        var aq = Matrix<T>.Multiply(matrix, q, context);
        var values = new T[k];
        var u = new Matrix<T>(rows, k);
        var order = new int[k];
        ComputingContextExecution.ForEach(context, 0, k, column =>
        {
            T norm = T.Zero;
            for (int row = 0; row < rows; row++)
                norm += aq[row, column] * aq[row, column];
            values[column] = T.Sqrt(norm);
            order[column] = column;
        }, workPerItem: rows);

        Array.Sort(order, (left, right) => values[right].CompareTo(values[left]));
        var sortedValues = new T[k];
        var v = new Matrix<T>(columns, k);
        ComputingContextExecution.ForEach(context, 0, k, column =>
        {
            int source = order[column];
            sortedValues[column] = values[source];
            T norm = values[source];
            for (int row = 0; row < rows; row++)
                u[row, column] = norm <= T.Epsilon ? T.Zero : aq[row, source] / norm;
            for (int row = 0; row < columns; row++)
                v[row, column] = q[row, source];
        }, workPerItem: rows + columns);

        return (u, sortedValues, v);
    }

    internal static Complex<T>[] PartialEigenvaluesCore<T>(Matrix<T> matrix, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("Partial eigenvalues require a square matrix.");
        int n = matrix.Rows;
        int k = Math.Clamp(count, 1, n);
        int dimension = Math.Min(n, Math.Max(k + 8, 2 * k + 2));
        var basis = new Matrix<T>(n, dimension);
        T startNorm = T.Sqrt(T.CreateTruncating(n));
        ComputingContextExecution.ForEach(context, 0, n, i => basis[i, 0] = T.One / startNorm, workPerItem: 1);
        var hessenberg = new Matrix<T>(dimension, dimension);
        int used = dimension;
        for (int column = 0; column < dimension; column++)
        {
            var product = new T[n];
            var vector = new T[n];
            int sourceColumn = column;
            ComputingContextExecution.ForEach(context, 0, n, row => vector[row] = basis[row, sourceColumn], workPerItem: 1);
            matrix.Multiply(vector, product, context);
            for (int row = 0; row <= column; row++)
            {
                T dot = T.Zero;
                for (int i = 0; i < n; i++)
                    dot += basis[i, row] * product[i];
                hessenberg[row, column] = dot;
                for (int i = 0; i < n; i++)
                    product[i] -= dot * basis[i, row];
            }

            for (int row = 0; row <= column; row++)
            {
                T dot = T.Zero;
                for (int i = 0; i < n; i++)
                    dot += basis[i, row] * product[i];
                hessenberg[row, column] += dot;
                for (int i = 0; i < n; i++)
                    product[i] -= dot * basis[i, row];
            }

            if (column + 1 == dimension)
                break;
            T norm = T.Zero;
            for (int i = 0; i < n; i++)
                norm += product[i] * product[i];
            norm = T.Sqrt(norm);
            hessenberg[column + 1, column] = norm;
            if (norm <= T.Epsilon * T.CreateTruncating(32))
            {
                used = column + 1;
                break;
            }

            int nextColumn = column + 1;
            T divisor = norm;
            ComputingContextExecution.ForEach(context, 0, n, i => basis[i, nextColumn] = product[i] / divisor, workPerItem: 1);
        }

        var reduced = new Matrix<T>(used, used);
        ComputingContextExecution.ForEach(context, 0, used, i =>
        {
            for (int j = 0; j < used; j++)
                reduced[i, j] = hessenberg[i, j];
        }, workPerItem: used);
        var values = QrEigenvalues(reduced, context);
        Array.Sort(values, (left, right) => right.Magnitude.CompareTo(left.Magnitude));
        if (values.Length < k)
        {
            values = EigenvaluesFromSchur(Schur(matrix, context).Form);
            Array.Sort(values, (left, right) => right.Magnitude.CompareTo(left.Magnitude));
        }

        var result = new Complex<T>[k];
        Array.Copy(values, result, k);
        return result;
    }

    static T UnitRoundoff<T>() where T : struct, IFloatingPointIeee754<T>
    {
        T eps = T.One;
        T half = T.CreateTruncating(0.5);
        for (int i = 0; i < 2048; i++)
        {
            T next = eps * half;
            if (T.One + next == T.One)
                return eps;
            eps = next;
        }

        return eps;
    }

    static Complex<T>[] QrEigenvalues<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = matrix.Rows;
        var a = matrix.Clone();
        T scale = T.Zero;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                scale = T.Max(scale, T.Abs(a[i, j]));
        T tol = UnitRoundoff<T>() * (scale + T.One) * T.CreateTruncating(64);
        for (int iteration = 0; iteration < Math.Max(40, 30 * n); iteration++)
        {
            T shift = a[n - 1, n - 1];
            for (int i = 0; i < n; i++)
                a[i, i] -= shift;
            var qr = HouseholderQr(a, context: context);
            a = Matrix<T>.Multiply(qr.R, qr.Q, context);
            for (int i = 0; i < n; i++)
                a[i, i] += shift;
        }

        for (int i = 1; i < n; i++)
        {
            if (T.Abs(a[i, i - 1]) <= tol * (T.One + T.Abs(a[i, i]) + T.Abs(a[i - 1, i - 1])))
                a[i, i - 1] = T.Zero;
        }

        return EigenvaluesFromSchur(a);
    }

    internal static Matrix<T> SolveSylvesterBartelsStewart<T>(Matrix<T> a, Matrix<T> b, Matrix<T> c, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var left = Schur(a, context);
        var right = Schur(b, context);
        var transformed = Matrix<T>.Multiply(left.U.Transpose(), Matrix<T>.Multiply(c, right.U, context), context);
        var y = SolveQuasiSylvester(left.Form, right.Form, transformed);
        return Matrix<T>.Multiply(left.U, Matrix<T>.Multiply(y, right.U.Transpose(), context), context);
    }

    static Matrix<T> SolveQuasiSylvester<T>(Matrix<T> t, Matrix<T> s, Matrix<T> f)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = t.Rows, m = s.Rows;
        var y = Copy(f);
        var rowBlocks = QuasiBlocks(t);
        var columnBlocks = QuasiBlocks(s);
        for (int jb = columnBlocks.Count - 1; jb >= 0; jb--)
        {
            (int j0, int q) = columnBlocks[jb];
            for (int ib = rowBlocks.Count - 1; ib >= 0; ib--)
            {
                (int i0, int p) = rowBlocks[ib];
                var rhs = new T[p * q];
                for (int a = 0; a < p; a++)
                {
                    for (int b = 0; b < q; b++)
                    {
                        T sum = y[i0 + a, j0 + b];
                        for (int later = ib + 1; later < rowBlocks.Count; later++)
                        {
                            (int k0, int size) = rowBlocks[later];
                            for (int c = 0; c < size; c++)
                                sum -= t[i0 + a, k0 + c] * y[k0 + c, j0 + b];
                        }

                        for (int later = jb + 1; later < columnBlocks.Count; later++)
                        {
                            (int l0, int size) = columnBlocks[later];
                            for (int d = 0; d < size; d++)
                                sum -= y[i0 + a, l0 + d] * s[l0 + d, j0 + b];
                        }

                        rhs[a * q + b] = sum;
                    }
                }

                int unknowns = p * q;
                var system = new T[unknowns, unknowns];
                for (int a = 0; a < p; a++)
                {
                    for (int b = 0; b < q; b++)
                    {
                        int equation = a * q + b;
                        for (int c = 0; c < p; c++)
                        {
                            for (int d = 0; d < q; d++)
                            {
                                T value = T.Zero;
                                if (d == b)
                                    value += t[i0 + a, i0 + c];
                                if (c == a)
                                    value += s[j0 + d, j0 + b];
                                system[equation, c * q + d] = value;
                            }
                        }
                    }
                }

                T[] solution = SolveSmall(system, rhs);
                for (int a = 0; a < p; a++)
                    for (int b = 0; b < q; b++)
                        y[i0 + a, j0 + b] = solution[a * q + b];
            }
        }

        return y;
    }

    static List<(int Start, int Size)> QuasiBlocks<T>(Matrix<T> form)
        where T : struct, IFloatingPointIeee754<T>
    {
        var blocks = new List<(int Start, int Size)>();
        int i = 0;
        int n = form.Rows;
        while (i < n)
        {
            if (IsSchurPair(form, i))
            {
                blocks.Add((i, 2));
                i += 2;
            }
            else
            {
                blocks.Add((i, 1));
                i++;
            }
        }

        return blocks;
    }

    static T[] SolveSmall<T>(T[,] system, T[] rhs)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = rhs.Length;
        var a = (T[,])system.Clone();
        var b = (T[])rhs.Clone();
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = T.Abs(a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                T value = T.Abs(a[i, k]);
                if (value > best)
                {
                    best = value;
                    pivot = i;
                }
            }

            if (pivot != k)
            {
                for (int j = 0; j < n; j++)
                    (a[k, j], a[pivot, j]) = (a[pivot, j], a[k, j]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            T diagonal = a[k, k];
            if (T.Abs(diagonal) <= T.Epsilon)
                continue;
            for (int i = k + 1; i < n; i++)
            {
                T factor = a[i, k] / diagonal;
                for (int j = k; j < n; j++)
                    a[i, j] -= factor * a[k, j];
                b[i] -= factor * b[k];
            }
        }

        var x = new T[n];
        for (int i = n - 1; i >= 0; i--)
        {
            T sum = b[i];
            for (int j = i + 1; j < n; j++)
                sum -= a[i, j] * x[j];
            x[i] = T.Abs(a[i, i]) <= T.Epsilon ? T.Zero : sum / a[i, i];
        }

        return x;
    }
}

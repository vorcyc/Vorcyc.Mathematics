using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

public static partial class MatrixAdvanced
{
    /// <summary>
    /// Computes a generalized singular value decomposition of the pair (A, B).
    /// The stacked matrix [A; B] must have full column rank.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Matrix A. The column count must match <paramref name="b"/>.</param>
    /// <param name="b">Matrix B.</param>
    /// <param name="context">Execution policy for independent reflector columns, Jacobi rows, and matrix products. Null uses the ambient context. The factorizations stay sequential.</param>
    /// <returns>Factors U, V, and X, together with the generalized singular values alpha and beta.</returns>
    public static (Matrix<T> U, Matrix<T> V, Matrix<T> X, T[] Alpha, T[] Beta) GeneralizedSvd<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Columns != b.Columns)
            throw new ArgumentException("Generalized SVD requires A and B to have the same number of columns.");
        int rowsA = a.Rows, rowsB = b.Rows, columns = a.Columns;
        if (columns < 1 || rowsA + rowsB < columns)
            throw new InvalidOperationException("Generalized SVD requires [A; B] to have full column rank.");

        var stacked = new Matrix<T>(rowsA + rowsB, columns);
        ComputingContextExecution.ForEach(context, 0, columns, col =>
        {
            for (int row = 0; row < rowsA; row++)
                stacked[row, col] = a[row, col];
            for (int row = 0; row < rowsB; row++)
                stacked[rowsA + row, col] = b[row, col];
        }, workPerItem: rowsA + rowsB);

        var (thin, triangular) = ThinQrFactor(stacked, columns, context);
        var q1 = new Matrix<T>(rowsA, columns);
        var q2 = new Matrix<T>(Math.Max(rowsB, 1), columns);
        ComputingContextExecution.ForEach(context, 0, columns, col =>
        {
            for (int row = 0; row < rowsA; row++)
                q1[row, col] = thin[row, col];
            for (int row = 0; row < rowsB; row++)
                q2[row, col] = thin[rowsA + row, col];
        }, workPerItem: rowsA + rowsB);

        var (uThin, values, z) = JacobiSvdFactor(q1, context);
        var wRaw = Multiply(q2, z, context);
        var sRaw = new T[columns];
        for (int col = 0; col < columns; col++)
        {
            T norm = T.Zero;
            for (int row = 0; row < rowsB; row++)
                norm += wRaw[row, col] * wRaw[row, col];
            sRaw[col] = T.Sqrt(norm);
        }

        var order = Enumerable.Range(0, columns)
            .OrderByDescending(i => sRaw[i] <= N<T>(1e-14) ? T.PositiveInfinity : values[i] / sRaw[i])
            .ToArray();
        uThin = PermuteColumns(uThin, order, context);
        z = PermuteColumns(z, order, context);
        var alpha = order.Select(i => values[i]).ToArray();
        var beta = order.Select(i => sRaw[i]).ToArray();
        var w = PermuteColumns(wRaw, order, context);
        var vThin = new Matrix<T>(Math.Max(rowsB, 1), columns);
        ComputingContextExecution.ForEach(context, 0, columns, col =>
        {
            T scale = beta[col] > N<T>(1e-14) ? T.One / beta[col] : T.Zero;
            for (int row = 0; row < rowsB; row++)
                vThin[row, col] = w[row, col] * scale;
        }, workPerItem: rowsB);

        var u = rowsA > columns ? CompleteOrthogonal(uThin, rowsA, columns, thinOnRight: true) : uThin;
        var v = rowsB > columns ? CompleteOrthogonal(vThin, rowsB, columns, thinOnRight: false) : TrimRows(vThin, rowsB, columns);
        var x = new Matrix<T>(columns, columns);
        ComputingContextExecution.ForEach(context, 0, columns, col =>
        {
            for (int row = 0; row < columns; row++)
            {
                T sum = T.Zero;
                for (int k = 0; k < columns; k++)
                    sum += triangular[row, k] * z[k, col];
                x[row, col] = sum;
            }
        }, workPerItem: columns * columns);

        return (u, v, x, alpha, beta);
    }

    static (Matrix<T> Thin, Matrix<T> Triangular) ThinQrFactor<T>(Matrix<T> matrix, int columns, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = matrix.Rows;
        var q = Matrix<T>.Eye(rows);
        var r = matrix.Clone();
        for (int k = 0; k < columns; k++)
        {
            T norm = T.Zero;
            for (int i = k; i < rows; i++)
                norm += r[i, k] * r[i, k];
            norm = T.Sqrt(norm);
            if (norm <= N<T>(1e-14))
                throw new InvalidOperationException("Generalized SVD requires [A; B] to have full column rank.");
            var v = new T[rows - k];
            T pivot = r[k, k];
            v[0] = pivot + (pivot < T.Zero ? -norm : norm);
            for (int i = k + 1; i < rows; i++)
                v[i - k] = r[i, k];
            T vnorm = T.Zero;
            for (int i = 0; i < v.Length; i++)
                vnorm += v[i] * v[i];
            if (vnorm <= T.Epsilon)
                continue;
            T beta = N<T>(2) / vnorm;
            ReflectLeft(r, k, v, beta, context);
            ReflectLeft(q, k, v, beta, context);
            for (int i = k + 1; i < rows; i++)
                r[i, k] = T.Zero;
        }

        var thin = new Matrix<T>(rows, columns);
        var triangular = new Matrix<T>(columns, columns);
        ComputingContextExecution.ForEach(context, 0, columns, col =>
        {
            for (int row = 0; row < rows; row++)
                thin[row, col] = q[col, row];
            for (int row = 0; row <= col; row++)
                triangular[row, col] = r[row, col];
        }, workPerItem: rows);

        return (thin, triangular);
    }

    static void ReflectLeft<T>(Matrix<T> matrix, int k, T[] v, T beta, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        ComputingContextExecution.ForEach(context, 0, matrix.Columns, col =>
        {
            T dot = T.Zero;
            for (int i = 0; i < v.Length; i++)
                dot += v[i] * matrix[k + i, col];
            dot *= beta;
            for (int i = 0; i < v.Length; i++)
                matrix[k + i, col] -= dot * v[i];
        }, workPerItem: v.Length);
    }

    static (Matrix<T> U, T[] Values, Matrix<T> Z) JacobiSvdFactor<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = matrix.Rows, cols = matrix.Columns;
        var u = matrix.Clone();
        var z = Matrix<T>.Eye(cols);
        T tol = N<T>(1e-14);
        for (int sweep = 0; sweep < 40; sweep++)
        {
            bool done = true;
            for (int i = 0; i < cols; i++)
            {
                for (int j = i + 1; j < cols; j++)
                {
                    T aa = T.Zero, bb = T.Zero, d = T.Zero;
                    for (int row = 0; row < rows; row++)
                    {
                        T ui = u[row, i];
                        T uj = u[row, j];
                        aa += ui * ui;
                        bb += uj * uj;
                        d += ui * uj;
                    }

                    if (T.Abs(d) <= tol * T.Sqrt((aa + N<T>(1e-30)) * (bb + N<T>(1e-30))))
                        continue;
                    done = false;
                    T tau = (bb - aa) / (N<T>(2) * d);
                    T t = (tau < T.Zero ? -T.One : T.One) / (T.Abs(tau) + T.Sqrt(T.One + tau * tau));
                    T c = T.One / T.Sqrt(T.One + t * t);
                    T s = c * t;
                    RotateColumns(u, i, j, c, s, context);
                    RotateColumns(z, i, j, c, s, context);
                }
            }

            if (done)
                break;
        }

        var values = new T[cols];
        for (int col = 0; col < cols; col++)
        {
            T norm = T.Zero;
            for (int row = 0; row < rows; row++)
                norm += u[row, col] * u[row, col];
            values[col] = T.Sqrt(norm);
            if (values[col] > N<T>(1e-14))
            {
                for (int row = 0; row < rows; row++)
                    u[row, col] /= values[col];
            }
        }

        return (u, values, z);
    }

    static void RotateColumns<T>(Matrix<T> matrix, int i, int j, T c, T s, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        ComputingContextExecution.ForEach(context, 0, matrix.Rows, row =>
        {
            T left = matrix[row, i];
            T right = matrix[row, j];
            matrix[row, i] = c * left - s * right;
            matrix[row, j] = s * left + c * right;
        }, workPerItem: 1);
    }

    static Matrix<T> PermuteColumns<T>(Matrix<T> matrix, int[] order, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var next = new Matrix<T>(matrix.Rows, order.Length);
        ComputingContextExecution.ForEach(context, 0, order.Length, col =>
        {
            for (int row = 0; row < matrix.Rows; row++)
                next[row, col] = matrix[row, order[col]];
        }, workPerItem: matrix.Rows);
        return next;
    }

    static Matrix<T> TrimRows<T>(Matrix<T> matrix, int rows, int columns)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows == rows && matrix.Columns == columns)
            return matrix;
        var trimmed = new Matrix<T>(Math.Max(rows, 1), columns);
        for (int row = 0; row < rows; row++)
            for (int col = 0; col < columns; col++)
                trimmed[row, col] = matrix[row, col];
        return trimmed;
    }

    static Matrix<T> CompleteOrthogonal<T>(Matrix<T> thin, int rows, int cols, bool thinOnRight)
        where T : struct, IFloatingPointIeee754<T>
    {
        var full = new Matrix<T>(rows, rows);
        int dest = thinOnRight ? rows - cols : 0;
        for (int col = 0; col < cols; col++)
            for (int row = 0; row < rows; row++)
                full[row, dest + col] = thin[row, col];

        var occupied = new List<int>(rows);
        for (int col = 0; col < cols; col++)
            occupied.Add(dest + col);
        for (int seed = 0; seed < rows && occupied.Count < rows; seed++)
        {
            var v = new T[rows];
            v[seed] = T.One;
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (int col in occupied)
                {
                    T dot = T.Zero;
                    for (int row = 0; row < rows; row++)
                        dot += v[row] * full[row, col];
                    for (int row = 0; row < rows; row++)
                        v[row] -= dot * full[row, col];
                }
            }

            T norm = T.Zero;
            for (int row = 0; row < rows; row++)
                norm += v[row] * v[row];
            norm = T.Sqrt(norm);
            if (norm <= N<T>(1e-10))
                continue;
            int index = thinOnRight ? occupied.Count - cols : occupied.Count;
            for (int row = 0; row < rows; row++)
                full[row, index] = v[row] / norm;
            occupied.Add(index);
        }

        if (occupied.Count < rows)
            throw new InvalidOperationException("Generalized SVD could not complete the orthogonal factor.");
        return full;
    }

    /// <summary>
    /// Computes the roots of a polynomial from the eigenvalues of its companion matrix.
    /// Coefficients are highest degree first, including the leading coefficient. Leading zeros are ignored.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="coefficients">Polynomial coefficients, highest degree first.</param>
    /// <param name="context">Execution policy for the Schur updates. Null uses the ambient context.</param>
    /// <returns>Complex roots. An empty array is returned when the degree is zero.</returns>
    public static Complex<T>[] PolynomialEigenvalues<T>(T[] coefficients, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients.Length < 2)
            return [];
        int start = 0;
        while (start < coefficients.Length - 1 && coefficients[start] == T.Zero)
            start++;
        int degree = coefficients.Length - start - 1;
        if (degree <= 0)
            return [];
        var companion = new Matrix<T>(degree, degree);
        T lead = coefficients[start];
        for (int i = 1; i < degree; i++)
            companion[i, i - 1] = T.One;
        for (int i = 0; i < degree; i++)
            companion[i, degree - 1] = -coefficients[start + degree - i] / lead;

        var schur = Schur(companion, context);
        return EigenvaluesFromSchur(schur.Form);
    }

    /// <summary>
    /// Computes the eigenvalues of a matrix polynomial A0 + λ A1 + … + λ^d Ad.
    /// Coefficients are ordered from the constant term to the leading term.
    /// A singular leading coefficient produces infinite eigenvalues.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="coefficients">Square coefficients of equal order, lowest degree first.</param>
    /// <param name="context">Execution policy forwarded to the generalized eigenproblem. Null uses the ambient context.</param>
    /// <returns>Eigenvalues of the companion linearization.</returns>
    public static Complex<T>[] MatrixPolynomialEigenvalues<T>(Matrix<T>[] coefficients, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (coefficients is null || coefficients.Length < 2)
            throw new ArgumentException("A matrix polynomial needs a constant term and at least one higher coefficient.");
        int n = coefficients[0].Rows;
        if (n < 1 || coefficients[0].Columns != n)
            throw new ArgumentException("Matrix polynomial coefficients must be non-empty square matrices.");
        for (int k = 1; k < coefficients.Length; k++)
        {
            if (coefficients[k].Rows != n || coefficients[k].Columns != n)
                throw new ArgumentException("Matrix polynomial coefficients must share one order.");
        }

        int degree = coefficients.Length - 1;
        int dim = n * degree;
        var left = new Matrix<T>(dim, dim);
        var right = new Matrix<T>(dim, dim);
        for (int block = 0; block < degree - 1; block++)
        {
            for (int i = 0; i < n; i++)
            {
                left[block * n + i, (block + 1) * n + i] = T.One;
                right[block * n + i, block * n + i] = T.One;
            }
        }

        int last = (degree - 1) * n;
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
            {
                for (int k = 0; k < degree; k++)
                    left[last + row, k * n + column] = -coefficients[k][row, column];
                right[last + row, last + column] = coefficients[degree][row, column];
            }
        }

        return GeneralizedEigen(left, right, context).Values;
    }

    /// <summary>
    /// Returns the largest singular values and the corresponding singular vectors.
    /// Subspace iteration continues until the singular values stop changing.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix to decompose.</param>
    /// <param name="count">Number of singular values to keep. The value is limited to the available count and is at least 1.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. Subspace iteration stays sequential.</param>
    /// <returns>Left singular vectors, singular values, and right singular vectors.</returns>
    public static (Matrix<T> U, T[] Values, Matrix<T> V) PartialSvd<T>(Matrix<T> matrix, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        return PartialSvdCore(matrix, count, context);
    }

    /// <summary>
    /// Returns the eigenvalues of largest magnitude, computed by Arnoldi iteration.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="count">Number of eigenvalues to keep. The value is limited to the matrix order and is at least 1.</param>
    /// <param name="context">Execution policy for the matrix-vector products. Null uses the ambient context. Arnoldi iteration stays sequential.</param>
    /// <returns>Eigenvalues ordered by decreasing magnitude.</returns>
    public static Complex<T>[] PartialEigenvalues<T>(Matrix<T> matrix, int count, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        return PartialEigenvaluesCore(matrix, count, context);
    }

    /// <summary>
    /// Updates a QR factorization after the rank-one change A + u v^T.
    /// The triangular form is restored with Givens rotations.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="q">Orthogonal factor of the current factorization.</param>
    /// <param name="r">Upper-triangular factor of the current factorization.</param>
    /// <param name="u">Left update vector, with one entry per row of <paramref name="q"/>.</param>
    /// <param name="v">Right update vector, with one entry per column of <paramref name="r"/>.</param>
    /// <param name="context">Execution policy for independent update entries and Givens columns. Null uses the ambient context. The rotation sequence stays sequential.</param>
    /// <returns>Updated orthogonal factor and triangular factor.</returns>
    public static (Matrix<T> Q, Matrix<T> R) QrRankOneUpdate<T>(Matrix<T> q, Matrix<T> r, T[] u, T[] v, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int m = q.Rows, n = r.Columns;
        var w = new T[m];
        ComputingContextExecution.ForEach(context, 0, m, i =>
        {
            T sum = T.Zero;
            for (int j = 0; j < m; j++)
                sum += q[j, i] * u[j];
            w[i] = sum;
        }, workPerItem: m);

        var updated = r.Clone();
        ComputingContextExecution.ForEach(context, 0, Math.Min(m, n), i =>
        {
            for (int j = 0; j < n; j++)
                updated[i, j] += w[i] * v[j];
        }, workPerItem: n);

        // Restore triangular form with Givens rotations from the bottom.
        var qq = q.Clone();
        for (int i = Math.Min(m, n) - 1; i > 0; i--)
        {
            if (updated[i, i - 1] == T.Zero && i >= n)
                continue;
            for (int row = m - 1; row > 0; row--)
            {
                if (row >= updated.Rows || row - 1 >= updated.Columns)
                    continue;
                if (row >= updated.Rows)
                    continue;
                T a = updated[row - 1, Math.Min(row - 1, n - 1)];
                T b = row < updated.Rows ? updated[row, Math.Min(row - 1, n - 1)] : T.Zero;
                if (b == T.Zero)
                    continue;
                Givens(a, b, out T c, out T s);
                ApplyGivensLeft(updated, row - 1, row, c, s, context);
                ApplyGivensRight(qq, row - 1, row, c, s, context);
            }
        }

        for (int i = 1; i < updated.Rows; i++)
            for (int j = 0; j < Math.Min(i, updated.Columns); j++)
                if (T.Abs(updated[i, j]) <= T.Epsilon * N<T>(32))
                    updated[i, j] = T.Zero;
        return (qq, updated);
    }

    /// <summary>
    /// Updates a lower-triangular Cholesky factor for the rank-one change L L^T + x x^T, or the corresponding downdate.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="lower">Lower-triangular Cholesky factor.</param>
    /// <param name="x">Update vector, with one entry per row of <paramref name="lower"/>.</param>
    /// <param name="downdate">True to subtract x x^T. False to add it.</param>
    /// <param name="context">Execution policy for independent trailing entries of each column. Null uses the ambient context. Columns stay sequential.</param>
    /// <returns>Updated lower-triangular factor.</returns>
    public static Matrix<T> CholeskyRankOneUpdate<T>(Matrix<T> lower, T[] x, bool downdate = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = lower.Rows;
        var l = lower.Clone();
        var w = (T[])x.Clone();
        T sign = downdate ? -T.One : T.One;
        for (int k = 0; k < n; k++)
        {
            T r = T.Sqrt(T.Max(l[k, k] * l[k, k] + sign * w[k] * w[k], T.Zero));
            if (r <= T.Epsilon)
                throw new InvalidOperationException("Cholesky update is not positive definite.");
            T c = r / l[k, k];
            T s = w[k] / l[k, k];
            l[k, k] = r;
            int column = k;
            T cosine = c;
            T sine = s;
            T direction = sign;
            ComputingContextExecution.ForEach(context, k + 1, n, i =>
            {
                l[i, column] = (l[i, column] + direction * sine * w[i]) / cosine;
                w[i] = cosine * w[i] - sine * l[i, column];
            }, workPerItem: 1);
        }

        return l;
    }

    /// <summary>
    /// Estimates the matrix 2-norm by power iteration on A^T A.
    /// Matrix-vector products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix whose 2-norm is estimated.</param>
    /// <param name="iterations">Number of power iterations.</param>
    /// <param name="context">Execution policy for matrix-vector products. Null uses the ambient context.</param>
    /// <returns>Estimated 2-norm.</returns>
    public static T NormEstimate<T>(Matrix<T> matrix, int iterations = 12, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Columns;
        var x = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i => x[i] = T.One, workPerItem: 1);
        T norm = Norm2(x);
        T initial = norm;
        ComputingContextExecution.ForEach(context, 0, n, i => x[i] /= initial, workPerItem: 1);
        var at = matrix.Transpose();
        for (int iter = 0; iter < iterations; iter++)
        {
            var y = MatVec(matrix, x, context);
            x = MatVec(at, y, context);
            norm = Norm2(x);
            if (norm <= T.Epsilon)
                return T.Zero;
            T scale = norm;
            ComputingContextExecution.ForEach(context, 0, n, i => x[i] /= scale, workPerItem: 1);
        }

        return T.Sqrt(norm);
    }

    /// <summary>
    /// Estimates the 1-norm condition number as ||A||_1 times ||A^{-1}||_1.
    /// A singular matrix returns positive infinity.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for independent column sums. Null uses the ambient context. The maximum is selected in column order.</param>
    /// <returns>Estimated 1-norm condition number.</returns>
    public static T ConditionEstimate<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T norm = MaxColumnSum(matrix, context);

        Matrix<T> inverse;
        try
        {
            inverse = matrix.Inverse();
        }
        catch (Exception)
        {
            return T.PositiveInfinity;
        }

        return norm * MaxColumnSum(inverse, context);
    }

    static T MaxColumnSum<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var sums = new T[matrix.Columns];
        ComputingContextExecution.ForEach(context, 0, matrix.Columns, j =>
        {
            T sum = T.Zero;
            for (int i = 0; i < matrix.Rows; i++)
                sum += T.Abs(matrix[i, j]);
            sums[j] = sum;
        }, workPerItem: matrix.Rows);
        T norm = T.Zero;
        for (int j = 0; j < sums.Length; j++)
        {
            if (sums[j] > norm)
                norm = sums[j];
        }

        return norm;
    }

    /// <summary>
    /// Converts a complex diagonal into a real block-diagonal matrix.
    /// A value with a negligible imaginary part stays on the diagonal. A conjugate pair becomes a 2-by-2 block.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="diagonal">Complex diagonal entries, with conjugate pairs stored next to each other.</param>
    /// <param name="context">Execution policy for independent diagonal blocks. Null uses the ambient context.</param>
    /// <returns>Real matrix of order equal to the length of <paramref name="diagonal"/>.</returns>
    public static Matrix<T> ComplexDiagonalToReal<T>(Complex<T>[] diagonal, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = diagonal.Length;
        var result = new Matrix<T>(n, n);
        var starts = new int[n];
        var sizes = new int[n];
        int blocks = 0;
        for (int i = 0; i < n; i++)
        {
            bool single = T.Abs(diagonal[i].Imaginary) <= T.Epsilon * (T.One + T.Abs(diagonal[i].Real)) || i + 1 >= n;
            starts[blocks] = i;
            sizes[blocks] = single ? 1 : 2;
            blocks++;
            if (!single)
                i++;
        }

        ComputingContextExecution.ForEach(context, 0, blocks, block =>
        {
            int i = starts[block];
            if (sizes[block] == 1)
            {
                result[i, i] = diagonal[i].Real;
                return;
            }

            result[i, i] = diagonal[i].Real;
            result[i, i + 1] = diagonal[i].Imaginary;
            result[i + 1, i] = -diagonal[i].Imaginary;
            result[i + 1, i + 1] = diagonal[i].Real;
        }, workPerItem: 1);

        return result;
    }

    /// <summary>
    /// Evaluates a scalar function of a square matrix by the block Parlett recurrence on the real Schur form.
    /// Nearby eigenvalues are merged into blocks. The result is the real part of the matrix function.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="function">Scalar function applied to the spectrum.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Matrix function f(A).</returns>
    public static Matrix<T> Funm<T>(Matrix<T> matrix, Func<T, T> function, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => ApplyFunm(matrix, function, context);

    /// <summary>
    /// Computes the principal matrix square root by Denman-Beavers iteration.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="iterations">Number of Denman-Beavers iterations.</param>
    /// <param name="context">Execution policy for the independent matrix entries of each iteration. Null uses the ambient context. The iteration stays sequential.</param>
    /// <returns>Principal square root of <paramref name="matrix"/>.</returns>
    public static Matrix<T> Sqrtm<T>(Matrix<T> matrix, int iterations = 20, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var y = matrix.Clone();
        var z = Matrix<T>.Eye(matrix.Rows);
        for (int iter = 0; iter < iterations; iter++)
        {
            var yNext = AverageWithInverse(y, z, context);
            var zNext = AverageWithInverse(z, y, context);
            y = yNext;
            z = zNext;
        }

        return y;
    }

    /// <summary>
    /// Computes the principal matrix logarithm by inverse scaling and squaring, followed by a Taylor series.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Principal logarithm of <paramref name="matrix"/>.</returns>
    public static Matrix<T> Logm<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var a = matrix.Clone();
        int squares = 0;
        while (FrobeniusDistanceFromIdentity(a) > N<T>(0.5) && squares < 16)
        {
            a = Sqrtm(a, 12, context);
            squares++;
        }

        var x = a.Clone();
        for (int i = 0; i < a.Rows; i++)
            x[i, i] -= T.One;
        var term = x.Clone();
        var sum = x.Clone();
        for (int k = 2; k <= 24; k++)
        {
            term = Multiply(term, x, context);
            T sign = (k & 1) == 0 ? -T.One : T.One;
            ComputingContextExecution.ForEach(context, 0, sum.Rows, i =>
            {
                for (int j = 0; j < sum.Columns; j++)
                    sum[i, j] += sign * term[i, j] / N<T>(k);
            }, workPerItem: sum.Columns);
        }

        for (int s = 0; s < squares; s++)
        {
            var doubled = new Matrix<T>(sum.Rows, sum.Columns);
            ComputingContextExecution.ForEach(context, 0, sum.Rows, i =>
            {
                for (int j = 0; j < sum.Columns; j++)
                    doubled[i, j] = sum[i, j] * N<T>(2);
            }, workPerItem: sum.Columns);
            sum = doubled;
        }

        return sum;
    }

    /// <summary>
    /// Computes the matrix exponential by scaling and squaring, followed by a Taylor series.
    /// Matrix products follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Matrix exponential of <paramref name="matrix"/>.</returns>
    public static Matrix<T> Expm<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T norm = T.Zero;
        for (int i = 0; i < matrix.Rows; i++)
            for (int j = 0; j < matrix.Columns; j++)
                norm += T.Abs(matrix[i, j]);
        int squares = 0;
        var scaled = matrix.Clone();
        while (norm > N<T>(0.5) && squares < 20)
        {
            var halved = new Matrix<T>(scaled.Rows, scaled.Columns);
            ComputingContextExecution.ForEach(context, 0, scaled.Rows, i =>
            {
                for (int j = 0; j < scaled.Columns; j++)
                    halved[i, j] = scaled[i, j] / N<T>(2);
            }, workPerItem: scaled.Columns);
            scaled = halved;
            norm /= N<T>(2);
            squares++;
        }

        var term = Matrix<T>.Eye(matrix.Rows);
        var sum = Matrix<T>.Eye(matrix.Rows);
        for (int k = 1; k <= 18; k++)
        {
            var product = Multiply(term, scaled, context);
            var nextTerm = new Matrix<T>(product.Rows, product.Columns);
            var nextSum = new Matrix<T>(sum.Rows, sum.Columns);
            T divisor = N<T>(k);
            ComputingContextExecution.ForEach(context, 0, product.Rows, i =>
            {
                for (int j = 0; j < product.Columns; j++)
                {
                    nextTerm[i, j] = product[i, j] / divisor;
                    nextSum[i, j] = sum[i, j] + nextTerm[i, j];
                }
            }, workPerItem: product.Columns);
            term = nextTerm;
            sum = nextSum;
        }

        for (int s = 0; s < squares; s++)
            sum = Multiply(sum, sum, context);
        return sum;
    }

    /// <summary>
    /// Solves the continuous Lyapunov equation A X + X A^T = C by the Bartels-Stewart algorithm.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square coefficient matrix A.</param>
    /// <param name="c">Right-hand side C, with the same order as <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for the Schur updates and matrix products. Null uses the ambient context. The triangular solve stays sequential.</param>
    /// <returns>Solution matrix X.</returns>
    public static Matrix<T> Lyapunov<T>(Matrix<T> a, Matrix<T> c, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => Sylvester(a, a.Transpose(), c, context);

    /// <summary>
    /// Solves the Sylvester equation A X + X B = C by the Bartels-Stewart algorithm.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square matrix A. The order is the row count of X.</param>
    /// <param name="b">Square matrix B. The order is the column count of X.</param>
    /// <param name="c">Right-hand side C, with the row count of <paramref name="a"/> and the column count of <paramref name="b"/>.</param>
    /// <param name="context">Execution policy for the Schur updates and matrix products. Null uses the ambient context. The triangular solve stays sequential.</param>
    /// <returns>Solution matrix X.</returns>
    public static Matrix<T> Sylvester<T>(Matrix<T> a, Matrix<T> b, Matrix<T> c, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Rows != a.Columns || b.Rows != b.Columns)
            throw new ArgumentException("Sylvester coefficients must be square.");
        if (c.Rows != a.Rows || c.Columns != b.Rows)
            throw new ArgumentException("The right-hand side shape must match A and B.");
        return SolveSylvesterBartelsStewart(a, b, c, context);
    }

    /// <summary>
    /// Computes an incomplete LU factorization.
    /// With no drop tolerance, no modified correction, and no pivoting, fill-in is kept only where the original matrix is nonzero.
    /// A positive drop tolerance, a modified row-sum correction, or pivoting selects the threshold factorization.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="dropTolerance">Drop tolerance. Null or a nonpositive value keeps the zero-fill pattern unless another option selects the threshold path.</param>
    /// <param name="modified">True to apply the modified incomplete factorization, which moves dropped mass onto the diagonal.</param>
    /// <param name="pivot">True to use partial pivoting.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. The elimination stays sequential.</param>
    /// <returns>Lower factor L and upper factor U.</returns>
    public static (Matrix<T> L, Matrix<T> U) IncompleteLu<T>(Matrix<T> matrix, T? dropTolerance = null, bool modified = false, bool pivot = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (dropTolerance is T drop && drop > T.Zero || modified || pivot)
            return ThresholdLu(matrix, dropTolerance ?? T.Zero, modified, pivot || (dropTolerance is T value && value > T.Zero), context);
        return ZeroFillLu(matrix, context);
    }

    static (Matrix<T> L, Matrix<T> U) ZeroFillLu<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var a = matrix.Clone();
        for (int k = 0; k < n - 1; k++)
        {
            if (T.Abs(a[k, k]) <= T.Epsilon)
                a[k, k] = T.Epsilon;
            int column = k;
            ComputingContextExecution.ForEach(context, k + 1, n, i =>
            {
                if (matrix[i, column] == T.Zero)
                    return;
                a[i, column] /= a[column, column];
                for (int j = column + 1; j < n; j++)
                {
                    if (matrix[i, j] == T.Zero)
                        continue;
                    a[i, j] -= a[i, column] * a[column, j];
                }
            }, workPerItem: n - k);
        }

        var l = Matrix<T>.Eye(n);
        var u = new Matrix<T>(n, n);
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                if (i > j) l[i, j] = a[i, j];
                else u[i, j] = a[i, j];
            }
        }

        return (l, u);
    }

    /// <summary>
    /// Computes an incomplete Cholesky factorization and returns the lower factor.
    /// With no drop tolerance and no modified correction, fill-in is kept only where the original matrix is nonzero.
    /// A positive drop tolerance or a modified row-sum correction selects the threshold factorization.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Symmetric square matrix.</param>
    /// <param name="dropTolerance">Drop tolerance. Null or a nonpositive value keeps the zero-fill pattern unless <paramref name="modified"/> is true.</param>
    /// <param name="modified">True to apply the modified incomplete factorization, which moves dropped mass onto the diagonal.</param>
    /// <param name="context">Execution policy for independent rows of each column. Null uses the ambient context. Columns stay sequential.</param>
    /// <returns>Lower-triangular incomplete Cholesky factor.</returns>
    public static Matrix<T> IncompleteCholesky<T>(Matrix<T> matrix, T? dropTolerance = null, bool modified = false, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (dropTolerance is T drop && drop > T.Zero || modified)
            return ThresholdCholesky(matrix, dropTolerance ?? T.Zero, modified, context);
        return ZeroFillCholesky(matrix, context);
    }

    static Matrix<T> ZeroFillCholesky<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var l = new Matrix<T>(n, n);
        for (int j = 0; j < n; j++)
        {
            T sum = matrix[j, j];
            for (int k = 0; k < j; k++)
                sum -= l[j, k] * l[j, k];
            if (sum <= T.Epsilon)
                sum = T.Epsilon;
            l[j, j] = T.Sqrt(sum);
            int column = j;
            ComputingContextExecution.ForEach(context, j + 1, n, i =>
            {
                if (matrix[i, column] == T.Zero)
                    return;
                T value = matrix[i, column];
                for (int k = 0; k < column; k++)
                    value -= l[i, k] * l[column, k];
                l[i, column] = value / l[column, column];
            }, workPerItem: j + 1);
        }

        return l;
    }

    /// <summary>
    /// Computes a single-input state-feedback gain that places the closed-loop poles of A - b k^T.
    /// The construction follows Ackermann's formula.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square system matrix A.</param>
    /// <param name="b">Input vector, with one entry per state.</param>
    /// <param name="poles">Desired closed-loop poles, one per state.</param>
    /// <param name="context">Execution policy for the matrix products. Null uses the ambient context. The controllability recurrence stays sequential.</param>
    /// <returns>Feedback gain k, with one entry per state.</returns>
    public static T[] PlacePoles<T>(Matrix<T> a, T[] b, T[] poles, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = a.Rows;
        if (b.Length != n || poles.Length != n)
            throw new ArgumentException("Pole placement dimensions do not match.");
        var controllability = new Matrix<T>(n, n);
        var column = (T[])b.Clone();
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
                controllability[i, j] = column[i];
            column = MatVec(a, column, context);
        }

        var characteristic = CharacteristicFromPoles(poles);
        var phi = Matrix<T>.Eye(n);
        for (int i = 0; i < n; i++)
            phi[i, i] = characteristic[n];
        var power = Matrix<T>.Eye(n);
        for (int k = 1; k <= n; k++)
        {
            power = Multiply(power, a, context);
            T coeff = characteristic[n - k];
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = 0; j < n; j++)
                    phi[i, j] += coeff * power[i, j];
            }, workPerItem: n);
        }

        var inverse = controllability.Inverse();
        var gain = new T[n];
        for (int j = 0; j < n; j++)
            gain[j] = inverse[n - 1, j];
        var result = new T[n];
        for (int j = 0; j < n; j++)
        {
            T sum = T.Zero;
            for (int i = 0; i < n; i++)
                sum += gain[i] * phi[i, j];
            result[j] = sum;
        }

        return result;
    }

    static T[] CharacteristicFromPoles<T>(T[] poles) where T : struct, IFloatingPointIeee754<T>
    {
        var coeff = new T[poles.Length + 1];
        coeff[0] = T.One;
        int degree = 0;
        foreach (T pole in poles)
        {
            degree++;
            for (int k = degree; k >= 1; k--)
                coeff[k] = coeff[k] - pole * coeff[k - 1];
        }

        return coeff;
    }

    static Complex<T>[] EigenvaluesFromSchur<T>(Matrix<T> form)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = form.Rows;
        var values = new Complex<T>[n];
        int i = 0;
        while (i < n)
        {
            if (IsSchurPair(form, i))
            {
                T a = form[i, i], b = form[i, i + 1], c = form[i + 1, i], d = form[i + 1, i + 1];
                T trace = a + d;
                T det = a * d - b * c;
                T disc = trace * trace - N<T>(4) * det;
                if (disc < T.Zero)
                {
                    T imag = T.Sqrt(-disc) / N<T>(2);
                    values[i] = new Complex<T>(trace / N<T>(2), imag);
                    values[i + 1] = new Complex<T>(trace / N<T>(2), -imag);
                }
                else
                {
                    T root = T.Sqrt(disc);
                    values[i] = new Complex<T>((trace + root) / N<T>(2), T.Zero);
                    values[i + 1] = new Complex<T>((trace - root) / N<T>(2), T.Zero);
                }

                i += 2;
            }
            else
            {
                values[i] = new Complex<T>(form[i, i], T.Zero);
                i++;
            }
        }

        return values;
    }

    static Matrix<T> AverageWithInverse<T>(Matrix<T> left, Matrix<T> right, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var inverse = right.Inverse();
        var result = new Matrix<T>(left.Rows, left.Columns);
        ComputingContextExecution.ForEach(context, 0, left.Rows, row =>
        {
            for (int column = 0; column < left.Columns; column++)
                result[row, column] = (left[row, column] + inverse[row, column]) / N<T>(2);
        }, workPerItem: left.Columns);
        return result;
    }

    static T FrobeniusDistanceFromIdentity<T>(Matrix<T> a) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < a.Rows; i++)
            for (int j = 0; j < a.Columns; j++)
            {
                T d = a[i, j] - (i == j ? T.One : T.Zero);
                sum += d * d;
            }

        return T.Sqrt(sum);
    }
}

using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Generalized eigenvalues and eigenvectors of a real matrix pencil.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class GeneralizedEigenResult<T>
    where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Generalized eigenvalues. An infinite value means the corresponding diagonal entry of B is zero.</summary>
    public required Complex<T>[] Values { get; init; }

    /// <summary>Real parts of the right generalized eigenvectors, stored as columns.</summary>
    public required Matrix<T> RightReal { get; init; }

    /// <summary>Imaginary parts of the right generalized eigenvectors, stored as columns.</summary>
    public required Matrix<T> RightImag { get; init; }

    /// <summary>Real parts of the left generalized eigenvectors, stored as columns.</summary>
    public required Matrix<T> LeftReal { get; init; }

    /// <summary>Imaginary parts of the left generalized eigenvectors, stored as columns.</summary>
    public required Matrix<T> LeftImag { get; init; }
}

public static partial class MatrixAdvanced
{
    /// <summary>
    /// Computes generalized eigenvalues and left and right eigenvectors from the complex generalized Schur form.
    /// A zero diagonal entry of B produces an infinite eigenvalue.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square matrix A.</param>
    /// <param name="b">Square matrix B of the same order.</param>
    /// <param name="context">Execution policy for the Schur updates and independent eigenvector rows. Null uses the ambient context. The QZ iteration stays sequential.</param>
    /// <returns>Generalized eigenvalues and eigenvectors.</returns>
    public static GeneralizedEigenResult<T> GeneralizedEigen<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var form = GeneralizedSchur(a, b, context);
        int n = a.Rows;
        var values = new Complex<T>[n];
        var rightReal = new Matrix<T>(n, n);
        var rightImag = new Matrix<T>(n, n);
        var leftReal = new Matrix<T>(n, n);
        var leftImag = new Matrix<T>(n, n);
        T scale = T.One;
        for (int i = 0; i < n; i++)
            scale = T.Max(scale, T.Abs(form.S[i, i]) + T.Abs(form.TForm[i, i]));
        T cutoff = T.Epsilon * (scale + T.One) * T.CreateTruncating(32);
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            Complex<T> s = Entry(form.S, form.SImag, column, column);
            Complex<T> t = Entry(form.TForm, form.TImag, column, column);
            bool infinite = t.Magnitude <= cutoff;
            values[column] = infinite ? new Complex<T>(T.PositiveInfinity, T.Zero) : s / t;
            Complex<T>[] right = TriangularPencilVector(form.S, form.SImag, form.TForm, form.TImag, column, values[column], infinite, left: false);
            Complex<T>[] left = TriangularPencilVector(form.S, form.SImag, form.TForm, form.TImag, column, values[column], infinite, left: true);
            WriteProduct(form.Z, form.ZImag, right, rightReal, rightImag, column, context);
            WriteProduct(form.Q, form.QImag, left, leftReal, leftImag, column, context);
        }, workPerItem: (long)n * n);

        return new GeneralizedEigenResult<T>
        {
            Values = values,
            RightReal = rightReal,
            RightImag = rightImag,
            LeftReal = leftReal,
            LeftImag = leftImag,
        };
    }

    /// <summary>
    /// Computes left eigenvectors satisfying y^H A = λ y^H.
    /// The eigenvalues match <see cref="Eigen{T}"/>. The vectors are the right eigenvectors of A^T paired with the conjugate eigenvalues.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy forwarded to the two eigenproblems. Null uses the ambient context.</param>
    /// <returns>Eigenvalues and the corresponding left eigenvectors.</returns>
    public static EigenResult<T> LeftEigen<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var values = Eigen(matrix, context);
        var transposed = Eigen(matrix.Transpose(), context);
        int n = matrix.Rows;
        var real = new Matrix<T>(n, n);
        var imag = new Matrix<T>(n, n);
        var used = new bool[n];
        for (int column = 0; column < n; column++)
        {
            Complex<T> target = Complex<T>.Conjugate(values.Values[column]);
            int match = 0;
            T best = T.MaxValue;
            for (int candidate = 0; candidate < n; candidate++)
            {
                if (used[candidate])
                    continue;
                T gap = (transposed.Values[candidate] - target).Magnitude;
                if (gap < best)
                {
                    best = gap;
                    match = candidate;
                }
            }

            used[match] = true;
            int source = match;
            int targetColumn = column;
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                real[row, targetColumn] = transposed.VectorsReal[row, source];
                imag[row, targetColumn] = transposed.VectorsImag[row, source];
            }, workPerItem: 1);
        }

        return new EigenResult<T> { Values = values.Values, VectorsReal = real, VectorsImag = imag };
    }

    /// <summary>Computes the matrix 1-norm, the maximum absolute column sum.</summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix.</param>
    /// <param name="context">Execution policy for independent column sums. Null uses the ambient context. The maximum is selected in column order.</param>
    /// <returns>One-norm.</returns>
    public static T OneNorm<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => MaxColumnSum(matrix, context);

    /// <summary>Computes the matrix infinity-norm, the maximum absolute row sum.</summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix.</param>
    /// <param name="context">Execution policy for independent row sums. Null uses the ambient context. The maximum is selected in row order.</param>
    /// <returns>Infinity-norm.</returns>
    public static T InfinityNorm<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var sums = new T[matrix.Rows];
        ComputingContextExecution.ForEach(context, 0, matrix.Rows, row =>
        {
            T sum = T.Zero;
            for (int column = 0; column < matrix.Columns; column++)
                sum += T.Abs(matrix[row, column]);
            sums[row] = sum;
        }, workPerItem: matrix.Columns);
        T norm = T.Zero;
        for (int row = 0; row < sums.Length; row++)
            if (sums[row] > norm)
                norm = sums[row];
        return norm;
    }

    /// <summary>Computes the Frobenius norm, the square root of the sum of squared entries.</summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix.</param>
    /// <param name="context">Execution policy for independent row squares. Null uses the ambient context. The squares are added in row order.</param>
    /// <returns>Frobenius norm.</returns>
    public static T FrobeniusNorm<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var squares = new T[matrix.Rows];
        ComputingContextExecution.ForEach(context, 0, matrix.Rows, row =>
        {
            T sum = T.Zero;
            for (int column = 0; column < matrix.Columns; column++)
                sum += matrix[row, column] * matrix[row, column];
            squares[row] = sum;
        }, workPerItem: matrix.Columns);
        T total = T.Zero;
        for (int row = 0; row < squares.Length; row++)
            total += squares[row];
        return T.Sqrt(total);
    }

    /// <summary>
    /// Computes the inverse by LU factorization with partial pivoting.
    /// The existing adjoint inverse remains <see cref="Matrix{T}.Inverse"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="context">Execution policy for the factorization and independent right-hand columns. Null uses the ambient context. Each triangular solve stays sequential.</param>
    /// <returns>Inverse matrix.</returns>
    public static Matrix<T> InverseLu<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var lu = FactorLu(matrix, context: context);
        int n = matrix.Rows;
        var inverse = new Matrix<T>(n, n);
        var columns = new T[n][];
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            var right = new T[n];
            right[column] = T.One;
            columns[column] = SolveLu(lu, right);
        }, workPerItem: (long)n * n);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
                inverse[row, column] = columns[column][row];
        }, workPerItem: n);
        return inverse;
    }

    /// <summary>
    /// Solves the discrete Lyapunov equation A X A^T - X + Q = 0 by the real Schur form of A.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square coefficient matrix.</param>
    /// <param name="q">Right-hand matrix Q, with the same order as <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for the Schur factorization and the basis products. Null uses the ambient context. The block solve stays sequential.</param>
    /// <returns>Solution matrix X.</returns>
    public static Matrix<T> DiscreteLyapunov<T>(Matrix<T> a, Matrix<T> q, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Rows != a.Columns || q.Rows != a.Rows || q.Columns != a.Rows)
            throw new ArgumentException("Discrete Lyapunov requires square matrices of equal order.");
        var schur = Schur(a, context);
        var transformed = Matrix<T>.Multiply(schur.U.Transpose(), Matrix<T>.Multiply(q, schur.U, context), context);
        int n = a.Rows;
        var right = new Matrix<T>(n, n);
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                right[row, column] = -transformed[row, column];
        var y = SolveQuasiDiscreteLyapunov(schur.Form, right);
        return Matrix<T>.Multiply(schur.U, Matrix<T>.Multiply(y, schur.U.Transpose(), context), context);
    }

    /// <summary>
    /// Returns eigenvalues nearest a shift by shift-invert Arnoldi.
    /// The existing overload without a shift still returns the eigenvalues of largest magnitude.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="count">Number of eigenvalues to keep.</param>
    /// <param name="shift">Point near the requested eigenvalues.</param>
    /// <param name="context">Execution policy for the factorization and solves. Null uses the ambient context. Arnoldi stays sequential.</param>
    /// <returns>Eigenvalues ordered by increasing distance from <paramref name="shift"/>.</returns>
    public static Complex<T>[] PartialEigenvalues<T>(Matrix<T> matrix, int count, Complex<T> shift, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("Partial eigenvalues require a square matrix.");
        int n = matrix.Rows;
        int k = Math.Clamp(count, 1, n);
        Func<T[], T[]> apply = BuildShiftInverse(matrix, shift, context);
        Complex<T>[] inverted = ArnoldiEigenvalues(apply, n, k, context);
        var values = new Complex<T>[inverted.Length];
        for (int i = 0; i < inverted.Length; i++)
            values[i] = inverted[i].Magnitude <= T.Epsilon ? shift : shift + Complex<T>.One / inverted[i];
        Array.Sort(values, (left, right) => (left - shift).Magnitude.CompareTo((right - shift).Magnitude));
        if (values.Length > k)
            Array.Resize(ref values, k);
        return values;
    }

    /// <summary>
    /// Returns singular values whose squares are nearest <paramref name="shift"/>, with the matching singular vectors.
    /// The search is shift-invert subspace iteration on the smaller Gram matrix, not a full singular value decomposition.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix to decompose.</param>
    /// <param name="count">Number of singular values to keep.</param>
    /// <param name="shift">Target for the squared singular values.</param>
    /// <param name="context">Execution policy for the Gram product and the basis products. Null uses the ambient context. Factorization and iteration stay sequential.</param>
    /// <returns>Left vectors, singular values, and right vectors, ordered by increasing distance of the squared value from <paramref name="shift"/>.</returns>
    public static (Matrix<T> U, T[] Values, Matrix<T> V) PartialSvd<T>(Matrix<T> matrix, int count, T shift, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows == 0 || matrix.Columns == 0)
            throw new ArgumentException("Partial SVD requires a non-empty matrix.");
        bool onRows = matrix.Rows <= matrix.Columns;
        int n = onRows ? matrix.Rows : matrix.Columns;
        int k = Math.Clamp(count, 1, n);
        var gram = onRows
            ? Matrix<T>.Multiply(matrix, matrix.Transpose(), context)
            : Matrix<T>.Multiply(matrix.Transpose(), matrix, context);
        var factors = FactorShiftedGram(gram, shift);
        var basis = new Matrix<T>(n, k);
        for (int row = 0; row < n; row++)
            for (int column = 0; column < k; column++)
                basis[row, column] = T.Sin(T.CreateTruncating((row + 1) * (column + 1)));
        basis = OrthonormalColumns(basis, context);

        T[] previous = new T[k];
        for (int iteration = 0; iteration < 40; iteration++)
        {
            var applied = new Matrix<T>(n, k);
            for (int column = 0; column < k; column++)
            {
                var right = new T[n];
                for (int row = 0; row < n; row++)
                    right[row] = basis[row, column];
                T[] solved = SolveLu(factors, right);
                for (int row = 0; row < n; row++)
                    applied[row, column] = solved[row];
            }

            basis = OrthonormalColumns(applied, context);
            T[] ritz = GramRitz(basis, gram, context);
            T change = T.Zero;
            for (int index = 0; index < k; index++)
                change = T.Max(change, T.Abs(ritz[index] - previous[index]));
            previous = ritz;
            if (iteration > 1 && change <= T.CreateTruncating(1e-10) * (T.One + T.Abs(shift)))
                break;
        }

        var projected = ProjectGram(basis, gram, context);
        var eigen = MatrixDecomposition.SymmetricEigendecomposition(projected, context: context);
        var order = new int[k];
        for (int index = 0; index < k; index++)
            order[index] = index;
        Array.Sort(order, (left, right) => T.Abs(eigen.Eigenvalues[left] - shift).CompareTo(T.Abs(eigen.Eigenvalues[right] - shift)));

        var values = new T[k];
        var directions = new Matrix<T>(n, k);
        for (int column = 0; column < k; column++)
        {
            int source = order[column];
            values[column] = T.Sqrt(T.Max(eigen.Eigenvalues[source], T.Zero));
            for (int row = 0; row < n; row++)
            {
                T sum = T.Zero;
                for (int inner = 0; inner < k; inner++)
                    sum += basis[row, inner] * eigen.Eigenvectors[inner, source];
                directions[row, column] = sum;
            }
        }

        var u = new Matrix<T>(matrix.Rows, k);
        var v = new Matrix<T>(matrix.Columns, k);
        for (int column = 0; column < k; column++)
        {
            T sigma = values[column];
            T scale = sigma > T.Epsilon * (T.One + T.Sqrt(T.Abs(shift) + T.One)) ? T.One / sigma : T.Zero;
            if (onRows)
            {
                for (int row = 0; row < matrix.Rows; row++)
                    u[row, column] = directions[row, column];
                for (int row = 0; row < matrix.Columns; row++)
                {
                    T sum = T.Zero;
                    for (int inner = 0; inner < matrix.Rows; inner++)
                        sum += matrix[inner, row] * directions[inner, column];
                    v[row, column] = sum * scale;
                }
            }
            else
            {
                for (int row = 0; row < matrix.Columns; row++)
                    v[row, column] = directions[row, column];
                for (int row = 0; row < matrix.Rows; row++)
                {
                    T sum = T.Zero;
                    for (int inner = 0; inner < matrix.Columns; inner++)
                        sum += matrix[row, inner] * directions[inner, column];
                    u[row, column] = sum * scale;
                }
            }
        }

        return (u, values, v);
    }

    static T[] SolveLu<T>(LuResult<T> lu, T[] right)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = right.Length;
        var y = new T[n];
        var x = new T[n];
        for (int row = 0; row < n; row++)
        {
            T sum = right[lu.Pivot[row]];
            for (int column = 0; column < row; column++)
                sum -= lu.L[row, column] * y[column];
            y[row] = sum;
        }

        for (int row = n - 1; row >= 0; row--)
        {
            T sum = y[row];
            for (int column = row + 1; column < n; column++)
                sum -= lu.U[row, column] * x[column];
            x[row] = lu.U[row, row] == T.Zero ? T.Zero : sum / lu.U[row, row];
        }

        return x;
    }

    static Complex<T> Entry<T>(Matrix<T> real, Matrix<T>? imag, int row, int column)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => new(real[row, column], imag is null ? T.Zero : imag[row, column]);

    static Complex<T>[] TriangularPencilVector<T>(
        Matrix<T> s, Matrix<T>? sImag, Matrix<T> t, Matrix<T>? tImag,
        int column, Complex<T> value, bool infinite, bool left)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = s.Rows;
        var y = new Complex<T>[n];
        y[column] = Complex<T>.One;
        if (!left)
        {
            for (int row = column - 1; row >= 0; row--)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int k = row + 1; k <= column; k++)
                    sum += Pencil(s, sImag, t, tImag, row, k, value, infinite) * y[k];
                Complex<T> diagonal = Pencil(s, sImag, t, tImag, row, row, value, infinite);
                y[row] = diagonal.Magnitude <= T.Epsilon ? Complex<T>.Zero : -sum / diagonal;
            }
        }
        else
        {
            for (int row = column + 1; row < n; row++)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int k = column; k < row; k++)
                    sum += Complex<T>.Conjugate(Pencil(s, sImag, t, tImag, k, row, value, infinite)) * y[k];
                Complex<T> diagonal = Complex<T>.Conjugate(Pencil(s, sImag, t, tImag, row, row, value, infinite));
                y[row] = diagonal.Magnitude <= T.Epsilon ? Complex<T>.Zero : -sum / diagonal;
            }
        }

        return y;
    }

    static Complex<T> Pencil<T>(Matrix<T> s, Matrix<T>? sImag, Matrix<T> t, Matrix<T>? tImag, int row, int column, Complex<T> value, bool infinite)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> left = Entry(s, sImag, row, column);
        Complex<T> right = Entry(t, tImag, row, column);
        return infinite ? right : left - value * right;
    }

    static void WriteProduct<T>(Matrix<T> real, Matrix<T>? imag, Complex<T>[] vector, Matrix<T> targetReal, Matrix<T> targetImag, int column, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = real.Rows;
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            Complex<T> sum = Complex<T>.Zero;
            for (int k = 0; k < n; k++)
                sum += Entry(real, imag, row, k) * vector[k];
            T norm = T.Zero;
            targetReal[row, column] = sum.Real;
            targetImag[row, column] = sum.Imaginary;
            _ = norm;
        }, workPerItem: n);
        T scale = T.Zero;
        for (int row = 0; row < n; row++)
            scale += targetReal[row, column] * targetReal[row, column] + targetImag[row, column] * targetImag[row, column];
        scale = T.Sqrt(scale);
        if (scale <= T.Epsilon)
            return;
        T divisor = scale;
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            targetReal[row, column] /= divisor;
            targetImag[row, column] /= divisor;
        }, workPerItem: 1);
    }

    static Func<T[], T[]> BuildShiftInverse<T>(Matrix<T> matrix, Complex<T> shift, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = matrix.Rows;
        if (T.Abs(shift.Imaginary) <= T.Epsilon)
        {
            var shifted = matrix.Clone();
            ComputingContextExecution.ForEach(context, 0, n, i => shifted[i, i] -= shift.Real, workPerItem: 1);
            var lu = FactorLu(shifted, context: context);
            return vector => SolveLu(lu, vector);
        }

        var complex = new Complex<T>[n, n];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < n; column++)
                complex[row, column] = new Complex<T>(matrix[row, column] - (row == column ? shift.Real : T.Zero), row == column ? -shift.Imaginary : T.Zero);
        }, workPerItem: n);
        return vector =>
        {
            var right = new Complex<T>[n, 1];
            for (int i = 0; i < n; i++)
                right[i, 0] = new Complex<T>(vector[i], T.Zero);
            var solved = ComplexRectangularSolve(complex, right, context);
            var real = new T[n];
            for (int i = 0; i < n; i++)
                real[i] = solved[i, 0].Real;
            return real;
        };
    }

    static Complex<T>[] ArnoldiEigenvalues<T>(Func<T[], T[]> apply, int n, int count, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int dimension = Math.Min(n, Math.Max(count + 4, 2 * count));
        var basis = new T[dimension][];
        basis[0] = new T[n];
        T scale = T.Sqrt(T.CreateTruncating(n));
        for (int i = 0; i < n; i++)
            basis[0][i] = T.One / scale;
        var hessenberg = new Matrix<T>(dimension, dimension);
        int used = dimension;
        for (int column = 0; column < dimension; column++)
        {
            T[] product = apply(basis[column]);
            T productNorm = T.Zero;
            for (int i = 0; i < n; i++)
                productNorm += product[i] * product[i];
            productNorm = T.Sqrt(productNorm);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int row = 0; row <= column; row++)
                {
                    T dot = T.Zero;
                    for (int i = 0; i < n; i++)
                        dot += basis[row][i] * product[i];
                    if (pass == 0)
                        hessenberg[row, column] = dot;
                    else
                        hessenberg[row, column] += dot;
                    T capturedDot = dot;
                    int capturedRow = row;
                    ComputingContextExecution.ForEach(context, 0, n, i => product[i] -= capturedDot * basis[capturedRow][i], workPerItem: 1);
                }
            }

            if (column + 1 == dimension)
                break;
            T norm = T.Zero;
            for (int i = 0; i < n; i++)
                norm += product[i] * product[i];
            norm = T.Sqrt(norm);
            if (norm <= T.CreateTruncating(1e-10) * (productNorm + T.One))
            {
                hessenberg[column + 1, column] = T.Zero;
                var next = new T[n];
                bool found = false;
                for (int seed = 0; seed < n && !found; seed++)
                {
                    Array.Clear(next);
                    next[seed] = T.One;
                    for (int row = 0; row <= column; row++)
                    {
                        T dot = T.Zero;
                        for (int i = 0; i < n; i++)
                            dot += basis[row][i] * next[i];
                        T capturedDot = dot;
                        int capturedRow = row;
                        ComputingContextExecution.ForEach(context, 0, n, i => next[i] -= capturedDot * basis[capturedRow][i], workPerItem: 1);
                    }

                    T nextNorm = T.Zero;
                    for (int i = 0; i < n; i++)
                        nextNorm += next[i] * next[i];
                    nextNorm = T.Sqrt(nextNorm);
                    if (nextNorm <= T.CreateTruncating(1e-8))
                        continue;
                    for (int i = 0; i < n; i++)
                        next[i] /= nextNorm;
                    found = true;
                }

                if (!found)
                {
                    used = column + 1;
                    break;
                }

                basis[column + 1] = next;
                continue;
            }

            hessenberg[column + 1, column] = norm;
            basis[column + 1] = new T[n];
            T capturedNorm = norm;
            var destination = basis[column + 1];
            ComputingContextExecution.ForEach(context, 0, n, i => destination[i] = product[i] / capturedNorm, workPerItem: 1);
        }

        var reduced = new Matrix<T>(used, used);
        for (int row = 0; row < used; row++)
            for (int column = 0; column < used; column++)
                reduced[row, column] = hessenberg[row, column];
        var values = Eigen(reduced, context).Values;
        Array.Sort(values, (left, right) => right.Magnitude.CompareTo(left.Magnitude));
        int keep = Math.Min(count, values.Length);
        var result = new Complex<T>[keep];
        Array.Copy(values, result, keep);
        return result;
    }

    static Matrix<T> SolveQuasiDiscreteLyapunov<T>(Matrix<T> t, Matrix<T> f)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = t.Rows;
        var y = Copy(f);
        var blocks = QuasiBlocks(t);
        for (int columnBlock = blocks.Count - 1; columnBlock >= 0; columnBlock--)
        {
            (int columnStart, int columnSize) = blocks[columnBlock];
            for (int rowBlock = blocks.Count - 1; rowBlock >= 0; rowBlock--)
            {
                (int rowStart, int rowSize) = blocks[rowBlock];
                int unknowns = rowSize * columnSize;
                var rhs = new T[unknowns];
                for (int a = 0; a < rowSize; a++)
                {
                    for (int b = 0; b < columnSize; b++)
                    {
                        int row = rowStart + a;
                        int column = columnStart + b;
                        T known = T.Zero;
                        for (int k = rowStart; k < n; k++)
                        {
                            bool rowInside = k < rowStart + rowSize;
                            for (int l = columnStart; l < n; l++)
                            {
                                bool columnInside = l < columnStart + columnSize;
                                bool bothInside = rowInside && columnInside;
                                bool solved = !rowInside || !columnInside;
                                if (bothInside || !solved)
                                    continue;
                                known += t[row, k] * y[k, l] * t[column, l];
                            }
                        }

                        rhs[a * columnSize + b] = y[row, column] - known;
                    }
                }

                var system = new T[unknowns, unknowns];
                for (int a = 0; a < rowSize; a++)
                {
                    for (int b = 0; b < columnSize; b++)
                    {
                        int equation = a * columnSize + b;
                        for (int c = 0; c < rowSize; c++)
                        {
                            for (int d = 0; d < columnSize; d++)
                            {
                                T value = t[rowStart + a, rowStart + c] * t[columnStart + b, columnStart + d];
                                if (c == a && d == b)
                                    value -= T.One;
                                system[equation, c * columnSize + d] = value;
                            }
                        }
                    }
                }

                T[] solution = SolveSmall(system, rhs);
                for (int a = 0; a < rowSize; a++)
                    for (int b = 0; b < columnSize; b++)
                        y[rowStart + a, columnStart + b] = solution[a * columnSize + b];
            }
        }

        return y;
    }

    static LuResult<T> FactorShiftedGram<T>(Matrix<T> gram, T shift)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = gram.Rows;
        T bump = T.Zero;
        T step = UnitRoundoff<T>() * (T.One + T.Abs(shift));
        for (int attempt = 0; attempt < 5; attempt++)
        {
            var shifted = gram.Clone();
            for (int i = 0; i < n; i++)
                shifted[i, i] = gram[i, i] - shift + bump;
            try
            {
                return FactorLu(shifted);
            }
            catch (InvalidOperationException) when (attempt < 4)
            {
                bump = bump == T.Zero ? step : bump * T.CreateTruncating(32);
            }
        }

        throw new InvalidOperationException("The shifted Gram matrix is singular.");
    }

    static Matrix<T> OrthonormalColumns<T>(Matrix<T> matrix, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var qr = HouseholderQr(matrix, context: context);
        int columns = matrix.Columns;
        var basis = new Matrix<T>(matrix.Rows, columns);
        for (int column = 0; column < columns; column++)
            for (int row = 0; row < matrix.Rows; row++)
                basis[row, column] = qr.Q[row, column];
        return basis;
    }

    static T[] GramRitz<T>(Matrix<T> basis, Matrix<T> gram, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var projected = ProjectGram(basis, gram, context);
        var values = new T[basis.Columns];
        for (int i = 0; i < values.Length; i++)
            values[i] = projected[i, i];
        Array.Sort(values);
        return values;
    }

    static Matrix<T> ProjectGram<T>(Matrix<T> basis, Matrix<T> gram, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        var product = Matrix<T>.Multiply(gram, basis, context);
        return Matrix<T>.Multiply(basis.Transpose(), product, context);
    }
}

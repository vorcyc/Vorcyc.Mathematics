using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Real Schur factorization A = U T U^T.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class SchurResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Orthogonal factor U.</summary>
    public required Matrix<T> U { get; init; }

    /// <summary>Quasi-triangular factor T. Real eigenvalues lie on the diagonal, and complex pairs occupy 2-by-2 blocks.</summary>
    public required Matrix<T> Form { get; init; }
}

/// <summary>Generalized Schur factorization of a matrix pencil.</summary>
/// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
public sealed class GeneralizedSchurResult<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Left factor Q. For the complex form this is the real part.</summary>
    public required Matrix<T> Q { get; init; }

    /// <summary>Right factor Z. For the complex form this is the real part.</summary>
    public required Matrix<T> Z { get; init; }

    /// <summary>Form of the first matrix. For the complex form this is the real part of the triangular factor.</summary>
    public required Matrix<T> S { get; init; }

    /// <summary>Form of the second matrix. For the complex form this is the real part of the triangular factor.</summary>
    public required Matrix<T> TForm { get; init; }

    /// <summary>Imaginary part of <see cref="Q"/> for the complex generalized Schur form. Null for the real form.</summary>
    public Matrix<T>? QImag { get; init; }

    /// <summary>Imaginary part of <see cref="Z"/> for the complex generalized Schur form. Null for the real form.</summary>
    public Matrix<T>? ZImag { get; init; }

    /// <summary>Imaginary part of <see cref="S"/> for the complex generalized Schur form. Null for the real form.</summary>
    public Matrix<T>? SImag { get; init; }

    /// <summary>Imaginary part of <see cref="TForm"/> for the complex generalized Schur form. Null for the real form.</summary>
    public Matrix<T>? TImag { get; init; }
}

/// <summary>Additional factorizations and solvers on <see cref="Matrix{T}"/>.</summary>
public static partial class MatrixAdvanced
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Solves A X = B by Householder QR with column pivoting.
    /// A rank-deficient system returns a basic solution: free variables are set to zero.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Coefficient matrix A.</param>
    /// <param name="b">Right-hand side B. The row count must match <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context. Pivot selection and the triangular solve stay sequential.</param>
    /// <returns>Solution matrix X, with one row per column of <paramref name="a"/> and one column per right-hand side.</returns>
    public static Matrix<T> RectangularSolve<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Rows != b.Rows)
            throw new ArgumentException("Right-hand side row count must match A.");
        int m = a.Rows, n = a.Columns, nrhs = b.Columns;
        var work = Copy(a);
        var rhs = Copy(b);
        var pivot = new int[n];
        for (int j = 0; j < n; j++) pivot[j] = j;

        int rank = 0;
        T tolerance = T.Zero;
        int limit = Math.Min(m, n);
        for (int k = 0; k < limit; k++)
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
            T beta = Householder(work, k, out T tau, out T[] v);
            if (k == 0)
                tolerance = N<T>(Math.Max(m, n)) * T.Epsilon * T.Abs(beta) * N<T>(8);
            if (T.Abs(beta) <= tolerance)
                break;
            ComputingContextExecution.ForEach(context, k + 1, n, j => ApplyReflector(work, j, k, v, tau), workPerItem: v.Length);
            ComputingContextExecution.ForEach(context, 0, nrhs, j => ApplyReflector(rhs, j, k, v, tau), workPerItem: v.Length);
            work[k, k] = beta;
            rank++;
        }

        var pivoted = new Matrix<T>(n, nrhs);
        for (int col = 0; col < nrhs; col++)
        {
            for (int i = rank - 1; i >= 0; i--)
            {
                T sum = rhs[i, col];
                for (int j = i + 1; j < rank; j++)
                    sum -= work[i, j] * pivoted[pivot[j], col];
                T diag = work[i, i];
                pivoted[pivot[i], col] = T.Abs(diag) <= T.Epsilon ? T.Zero : sum / diag;
            }
        }

        return pivoted;
    }

    /// <summary>
    /// Solves a complex system A X = B by Householder QR with column pivoting.
    /// A rank-deficient system returns a basic solution: free variables are set to zero.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
    /// <param name="a">Coefficient matrix, stored as [row, column].</param>
    /// <param name="b">Right-hand side, stored as [row, column]. The row count must match <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context. Pivot selection and the triangular solve stay sequential.</param>
    /// <returns>Solution matrix, stored as [row, column].</returns>
    public static Complex<T>[,] ComplexRectangularSolve<T>(Complex<T>[,] a, Complex<T>[,] b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int m = a.GetLength(0), n = a.GetLength(1), nrhs = b.GetLength(1);
        if (b.GetLength(0) != m)
            throw new ArgumentException("Right-hand side row count must match A.");
        var work = (Complex<T>[,])a.Clone();
        var rhs = (Complex<T>[,])b.Clone();
        var pivot = new int[n];
        for (int j = 0; j < n; j++) pivot[j] = j;
        int rank = 0;
        int limit = Math.Min(m, n);
        T tolerance = T.Zero;
        for (int k = 0; k < limit; k++)
        {
            int bestColumn = k;
            T best = ComplexColumnNorm(work, k, k);
            for (int j = k + 1; j < n; j++)
            {
                T norm = ComplexColumnNorm(work, j, k);
                if (norm > best)
                {
                    best = norm;
                    bestColumn = j;
                }
            }

            for (int i = 0; i < m; i++)
                (work[i, k], work[i, bestColumn]) = (work[i, bestColumn], work[i, k]);
            (pivot[k], pivot[bestColumn]) = (pivot[bestColumn], pivot[k]);

            T normK = ComplexColumnNorm(work, k, k);
            if (k == 0)
                tolerance = N<T>(Math.Max(m, n)) * T.Epsilon * normK * N<T>(8);
            if (normK <= tolerance)
                break;

            var v = new Complex<T>[m - k];
            for (int i = k; i < m; i++)
                v[i - k] = work[i, k];
            Complex<T> alpha = v[0];
            T phase = alpha.Magnitude == T.Zero ? T.One : T.One;
            Complex<T> beta = new(-normK * (alpha.Real >= T.Zero ? T.One : -T.One), T.Zero);
            if (alpha.Magnitude != T.Zero)
                beta = alpha / alpha.Magnitude * (-normK);
            v[0] -= beta;
            T vnorm = T.Zero;
            for (int i = 0; i < v.Length; i++)
                vnorm += v[i].Real * v[i].Real + v[i].Imaginary * v[i].Imaginary;
            if (vnorm > T.Epsilon)
            {
                ComputingContextExecution.ForEach(context, k, n, j => ApplyComplexReflector(work, j, k, v, vnorm), workPerItem: v.Length);
                ComputingContextExecution.ForEach(context, 0, nrhs, j => ApplyComplexReflector(rhs, j, k, v, vnorm), workPerItem: v.Length);
            }

            work[k, k] = beta;
            rank++;
            _ = phase;
        }

        var x = new Complex<T>[n, nrhs];
        for (int col = 0; col < nrhs; col++)
        {
            for (int i = rank - 1; i >= 0; i--)
            {
                Complex<T> sum = rhs[i, col];
                for (int j = i + 1; j < rank; j++)
                    sum -= work[i, j] * x[pivot[j], col];
                Complex<T> diag = work[i, i];
                x[pivot[i], col] = diag.Magnitude <= T.Epsilon ? Complex<T>.Zero : sum / diag;
            }
        }

        return x;
    }

    /// <summary>
    /// Computes the real Schur factorization A = U T U^T of a square matrix.
    /// The matrix is reduced to Hessenberg form and then to quasi-triangular form by QR iteration.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix A.</param>
    /// <param name="context">Execution policy for independent Hessenberg and QR updates. Null uses the ambient context. The QR iteration stays sequential.</param>
    /// <returns>Orthogonal factor and quasi-triangular factor.</returns>
    public static SchurResult<T> Schur<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("Schur factorization requires a square matrix.");
        int n = matrix.Rows;
        var h = ToJagged(matrix);
        var v = IdentityJagged<T>(n);
        Orthes(h, v, n, context);
        Hqr2(h, v, n, context);
        for (int i = 1; i < n; i++)
        {
            if (i >= 2 && IsComplexBlock(h, i, n))
                continue;
            if (T.Abs(h[i][i - 1]) <= SchurTolerance(h, n))
                h[i][i - 1] = T.Zero;
            for (int j = 0; j < i - 1; j++)
                h[i][j] = T.Zero;
        }

        return new SchurResult<T> { U = FromJagged(v), Form = FromJagged(h) };
    }

    /// <summary>
    /// Reorders a real Schur form so eigenvalues selected by <paramref name="select"/> move toward the leading block.
    /// Selection uses the diagonal entry of each 1-by-1 block.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="schur">Schur factorization to reorder. The input matrices are not modified.</param>
    /// <param name="select">Returns true for a diagonal value that should move forward.</param>
    /// <param name="context">Execution policy for independent similarity rows. Null uses the ambient context. Block swaps stay sequential.</param>
    /// <returns>Reordered orthogonal factor and quasi-triangular factor.</returns>
    public static SchurResult<T> ReorderSchur<T>(SchurResult<T> schur, Func<T, bool> select, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var u = schur.U.Clone();
        var t = schur.Form.Clone();
        int n = t.Rows;
        bool moved = true;
        int guard = 0;
        while (moved && guard++ < n * n + 8)
        {
            moved = false;
            var blocks = SchurBlocks(t);
            for (int index = 1; index < blocks.Count; index++)
            {
                var previous = blocks[index - 1];
                var current = blocks[index];
                if (!select(t[current.Start, current.Start]) || select(t[previous.Start, previous.Start]))
                    continue;
                SwapAdjacentSchurBlocks(t, u, previous.Start, previous.Size, current.Size, context);
                moved = true;
                break;
            }
        }

        return new SchurResult<T> { U = u, Form = t };
    }

    /// <summary>
    /// Computes the complex generalized Schur factorization of the real pencil (A, B).
    /// The factors are stored as separate real and imaginary matrices.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square matrix A.</param>
    /// <param name="b">Square matrix B, with the same order as <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for independent rotation updates. Null uses the ambient context. The QZ iteration stays sequential.</param>
    /// <returns>Left and right factors, the triangular forms, and their imaginary parts.</returns>
    public static GeneralizedSchurResult<T> GeneralizedSchur<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => ComplexGeneralizedSchur(a, b, context);

    static GeneralizedSchurResult<T> ComplexGeneralizedSchur<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (a.Rows != a.Columns || b.Rows != b.Columns || a.Rows != b.Rows)
            throw new ArgumentException("Generalized Schur requires square matrices of the same size.");
        int n = a.Rows;
        if (n == 0)
            throw new ArgumentException("Generalized Schur requires a non-empty matrix.");

        var aa = new Complex<T>[n, n];
        var bb = new Complex<T>[n, n];
        var q = new Complex<T>[n, n];
        var z = new Complex<T>[n, n];
        T scale = T.One;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                aa[i, j] = new Complex<T>(a[i, j], T.Zero);
                bb[i, j] = new Complex<T>(b[i, j], T.Zero);
                scale = T.Max(scale, T.Max(T.Abs(a[i, j]), T.Abs(b[i, j])));
            }

            q[i, i] = Complex<T>.One;
            z[i, i] = Complex<T>.One;
        }

        T tol = N<T>(1e-12) * scale;
        for (int col = 0; col < n - 1; col++)
        {
            for (int row = n - 1; row > col; row--)
            {
                if (bb[row, col].Magnitude <= tol)
                {
                    bb[row, col] = Complex<T>.Zero;
                    continue;
                }

                var (c, s) = ComplexRotg(bb[row - 1, col], bb[row, col]);
                ApplyComplexRows(aa, n, row - 1, row, c, s, context);
                ApplyComplexRows(bb, n, row - 1, row, c, s, context);
                ApplyComplexRows(q, n, row - 1, row, c, s, context);
                bb[row, col] = Complex<T>.Zero;
            }
        }

        for (int col = 0; col < n - 2; col++)
        {
            for (int row = n - 1; row > col + 1; row--)
            {
                if (aa[row, col].Magnitude <= tol)
                {
                    aa[row, col] = Complex<T>.Zero;
                    continue;
                }

                var (c, s) = ComplexRotg(aa[row - 1, col], aa[row, col]);
                ApplyComplexRows(aa, n, row - 1, row, c, s, context);
                ApplyComplexRows(bb, n, row - 1, row, c, s, context);
                ApplyComplexRows(q, n, row - 1, row, c, s, context);
                aa[row, col] = Complex<T>.Zero;
                if (bb[row, row - 1].Magnitude > tol)
                {
                    (c, s) = ComplexRotg(bb[row, row], bb[row, row - 1]);
                    ApplyComplexCols(aa, n, row, row - 1, c, s, context);
                    ApplyComplexCols(bb, n, row, row - 1, c, s, context);
                    ApplyComplexCols(z, n, row, row - 1, c, s, context);
                    bb[row, row - 1] = Complex<T>.Zero;
                }
            }
        }

        int maxIter = 40 * n * n;
        int iterations = 0;
        int right = n - 1;
        while (right > 0 && iterations < maxIter)
        {
            for (int i = right; i >= 1; i--)
            {
                T here = aa[i, i].Magnitude + aa[i - 1, i - 1].Magnitude + T.One;
                if (aa[i, i - 1].Magnitude <= tol * here)
                    aa[i, i - 1] = Complex<T>.Zero;
                else
                    break;
            }

            if (aa[right, right - 1].Magnitude == T.Zero)
            {
                right--;
                continue;
            }

            int left = 0;
            for (int i = right - 1; i >= 1; i--)
            {
                T here = aa[i, i].Magnitude + aa[i - 1, i - 1].Magnitude + T.One;
                if (aa[i, i - 1].Magnitude <= tol * here)
                {
                    aa[i, i - 1] = Complex<T>.Zero;
                    left = i;
                    break;
                }
            }

            ChaseQz(aa, bb, q, z, n, left, right, QzShift(aa, bb, n, right), tol, context);
            iterations++;
        }

        return PackComplexSchur(aa, bb, q, z, n, context);
    }

    static Complex<T> QzShift<T>(Complex<T>[,] a, Complex<T>[,] b, int n, int r)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        _ = n;
        var a11 = a[r - 1, r - 1];
        var a12 = a[r - 1, r];
        var a21 = a[r, r - 1];
        var a22 = a[r, r];
        var b11 = b[r - 1, r - 1];
        var b12 = b[r - 1, r];
        var b22 = b[r, r];
        var aa = b11 * b22;
        var bb = -(a11 * b22 + a22 * b11 - a21 * b12);
        var cc = a11 * a22 - a12 * a21;
        var target = b22.Magnitude > N<T>(1e-30) ? a22 / b22 : Complex<T>.Zero;
        if (aa.Magnitude < N<T>(1e-30))
            return target;
        var root = Complex<T>.Sqrt(bb * bb - new Complex<T>(N<T>(4), T.Zero) * aa * cc);
        var two = new Complex<T>(N<T>(2), T.Zero);
        var l1 = (-bb + root) / (two * aa);
        var l2 = (-bb - root) / (two * aa);
        return (l1 - target).Magnitude <= (l2 - target).Magnitude ? l1 : l2;
    }

    static void ChaseQz<T>(Complex<T>[,] a, Complex<T>[,] b, Complex<T>[,] q, Complex<T>[,] z, int n, int left, int right, Complex<T> sigma, T tol, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int p = left;
        var bp = b[p, p];
        var alpha = bp.Magnitude > tol ? a[p, p] / bp - sigma : a[p, p];
        var beta = bp.Magnitude > tol ? a[p + 1, p] / bp : a[p + 1, p];
        var (c, s) = ComplexRotg(alpha, beta);
        ApplyComplexRows(a, n, p, p + 1, c, s, context);
        ApplyComplexRows(b, n, p, p + 1, c, s, context);
        ApplyComplexRows(q, n, p, p + 1, c, s, context);
        if (b[p + 1, p].Magnitude > T.Zero)
        {
            (c, s) = ComplexRotg(b[p + 1, p + 1], b[p + 1, p]);
            ApplyComplexCols(a, n, p + 1, p, c, s, context);
            ApplyComplexCols(b, n, p + 1, p, c, s, context);
            ApplyComplexCols(z, n, p + 1, p, c, s, context);
            b[p + 1, p] = Complex<T>.Zero;
        }

        for (int k = left; k < right - 1; k++)
        {
            if (a[k + 2, k].Magnitude <= tol)
            {
                a[k + 2, k] = Complex<T>.Zero;
                continue;
            }

            (c, s) = ComplexRotg(a[k + 1, k], a[k + 2, k]);
            ApplyComplexRows(a, n, k + 1, k + 2, c, s, context);
            ApplyComplexRows(b, n, k + 1, k + 2, c, s, context);
            ApplyComplexRows(q, n, k + 1, k + 2, c, s, context);
            a[k + 2, k] = Complex<T>.Zero;
            if (b[k + 2, k + 1].Magnitude > tol)
            {
                (c, s) = ComplexRotg(b[k + 2, k + 2], b[k + 2, k + 1]);
                ApplyComplexCols(a, n, k + 2, k + 1, c, s, context);
                ApplyComplexCols(b, n, k + 2, k + 1, c, s, context);
                ApplyComplexCols(z, n, k + 2, k + 1, c, s, context);
                b[k + 2, k + 1] = Complex<T>.Zero;
            }
        }
    }

    static (Complex<T> C, Complex<T> S) ComplexRotg<T>(Complex<T> a, Complex<T> b)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (b.Magnitude == T.Zero)
            return (Complex<T>.One, Complex<T>.Zero);
        T radius = T.Sqrt(a.Magnitude * a.Magnitude + b.Magnitude * b.Magnitude);
        if (a.Magnitude == T.Zero)
            return (Complex<T>.Zero, b / b.Magnitude);
        var alpha = a / a.Magnitude;
        return (new Complex<T>(a.Magnitude / radius, T.Zero), alpha * Complex<T>.Conjugate(b) / radius);
    }

    static void ApplyComplexRows<T>(Complex<T>[,] m, int n, int i, int j, Complex<T> c, Complex<T> s, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var cs = Complex<T>.Conjugate(s);
        var cc = Complex<T>.Conjugate(c);
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            var ri = m[i, col];
            var rj = m[j, col];
            m[i, col] = c * ri + s * rj;
            m[j, col] = -cs * ri + cc * rj;
        }, workPerItem: 1);
    }

    static void ApplyComplexCols<T>(Complex<T>[,] m, int n, int i, int j, Complex<T> c, Complex<T> s, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var cs = Complex<T>.Conjugate(s);
        var cc = Complex<T>.Conjugate(c);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            var ci = m[row, i];
            var cj = m[row, j];
            m[row, i] = c * ci + s * cj;
            m[row, j] = -cs * ci + cc * cj;
        }, workPerItem: 1);
    }

    static GeneralizedSchurResult<T> PackComplexSchur<T>(Complex<T>[,] aa, Complex<T>[,] bb, Complex<T>[,] q, Complex<T>[,] z, int n, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var s = new Matrix<T>(n, n);
        var t = new Matrix<T>(n, n);
        var qm = new Matrix<T>(n, n);
        var zm = new Matrix<T>(n, n);
        var si = new Matrix<T>(n, n);
        var ti = new Matrix<T>(n, n);
        var qi = new Matrix<T>(n, n);
        var zi = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
            {
                s[i, j] = aa[i, j].Real;
                t[i, j] = bb[i, j].Real;
                qm[i, j] = q[i, j].Real;
                zm[i, j] = z[i, j].Real;
                si[i, j] = aa[i, j].Imaginary;
                ti[i, j] = bb[i, j].Imaginary;
                qi[i, j] = q[i, j].Imaginary;
                zi[i, j] = z[i, j].Imaginary;
            }
        }, workPerItem: n);

        return new GeneralizedSchurResult<T>
        {
            Q = qm,
            Z = zm,
            S = s,
            TForm = t,
            QImag = qi,
            ZImag = zi,
            SImag = si,
            TImag = ti,
        };
    }

    /// <summary>
    /// Computes the real generalized Schur factorization of the pencil (A, B).
    /// B is reduced to triangular form and A to quasi-triangular form.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="a">Square matrix A.</param>
    /// <param name="b">Square matrix B, with the same order as <paramref name="a"/>.</param>
    /// <param name="context">Execution policy for independent rotation updates. Null uses the ambient context. The reduction stays sequential.</param>
    /// <returns>Orthogonal factors and the real generalized Schur forms. Imaginary parts are null.</returns>
    public static GeneralizedSchurResult<T> RealGeneralizedSchur<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (a.Rows != a.Columns || b.Rows != b.Columns || a.Rows != b.Rows)
            throw new ArgumentException("Generalized Schur requires square matrices of the same size.");
        int n = a.Rows;
        var q = Matrix<T>.Eye(n);
        var z = Matrix<T>.Eye(n);
        var s = a.Clone();
        var t = b.Clone();

        // Reduce B to upper triangular by Householder QR, applying Q^T to A.
        for (int k = 0; k < n; k++)
        {
            T beta = HouseholderColumn(t, k, k, out T tau, out T[] v);
            ApplyHouseholderLeft(t, k, k, v, tau, context);
            ApplyHouseholderLeft(s, k, 0, v, tau, context);
            ApplyHouseholderRightVectors(q, k, v, tau, context);
            t[k, k] = beta;
            for (int i = k + 1; i < n; i++)
                t[i, k] = T.Zero;
        }

        // Reduce A to Hessenberg while keeping B triangular.
        for (int k = 0; k < n - 2; k++)
        {
            for (int i = n - 1; i > k + 1; i--)
            {
                Givens(s[i - 1, k], s[i, k], out T c, out T sn);
                ApplyGivensLeft(s, i - 1, i, c, sn, context);
                ApplyGivensLeft(t, i - 1, i, c, sn, context);
                ApplyGivensRight(q, i - 1, i, c, sn, context);
                Givens(t[i, i], t[i, i - 1], out c, out sn);
                ApplyGivensRight(t, i - 1, i, c, sn, context);
                ApplyGivensRight(s, i - 1, i, c, sn, context);
                ApplyGivensRight(z, i - 1, i, c, sn, context);
            }
        }

        for (int iter = 0; iter < 40 * n; iter++)
        {
            bool changed = false;
            for (int i = n - 1; i > 0; i--)
            {
                T scale = T.Abs(s[i, i]) + T.Abs(s[i - 1, i - 1]) + T.Epsilon;
                if (T.Abs(s[i, i - 1]) <= T.Epsilon * scale * N<T>(16))
                {
                    s[i, i - 1] = T.Zero;
                    continue;
                }

                Givens(s[i - 1, i - 1], s[i, i - 1], out T c, out T sn);
                ApplyGivensLeft(s, i - 1, i, c, sn, context);
                ApplyGivensLeft(t, i - 1, i, c, sn, context);
                ApplyGivensRight(q, i - 1, i, c, sn, context);
                if (i < n)
                {
                    Givens(t[i, i], t[i, i - 1], out c, out sn);
                    ApplyGivensRight(t, i - 1, i, c, sn, context);
                    ApplyGivensRight(s, i - 1, i, c, sn, context);
                    ApplyGivensRight(z, i - 1, i, c, sn, context);
                }

                changed = true;
            }

            if (!changed)
                break;
        }

        return new GeneralizedSchurResult<T> { Q = q, Z = z, S = s, TForm = t };
    }

    /// <summary>
    /// Reorders a real generalized Schur form so selected diagonal ratios move toward the leading block.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="form">Real generalized Schur form to reorder. The input matrices are not modified.</param>
    /// <param name="select">Returns true for a diagonal pair (S[i, i], T[i, i]) that should move forward.</param>
    /// <param name="context">Execution policy for independent swap rows. Null uses the ambient context. The reorder walk stays sequential.</param>
    /// <returns>Reordered factors and forms.</returns>
    public static GeneralizedSchurResult<T> ReorderQz<T>(GeneralizedSchurResult<T> form, Func<T, T, bool> select, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var q = form.Q.Clone();
        var z = form.Z.Clone();
        var s = form.S.Clone();
        var t = form.TForm.Clone();
        int n = s.Rows;
        for (int i = 0; i < n; i++)
        {
            if (!select(s[i, i], t[i, i]))
                continue;
            int j = i;
            while (j > 0 && !select(s[j - 1, j - 1], t[j - 1, j - 1]))
            {
                SwapQz(s, t, q, z, j - 1, context);
                j--;
            }
        }

        return new GeneralizedSchurResult<T> { Q = q, Z = z, S = s, TForm = t };
    }

    /// <summary>
    /// Computes a Bunch-Kaufman LDL factorization of a symmetric matrix.
    /// The diagonal factor D contains 1-by-1 and 2-by-2 blocks.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Symmetric square matrix. The lower triangle is used together with the upper triangle after symmetric swaps.</param>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Unit lower factor L, block-diagonal factor D, and the pivot permutation.</returns>
    public static (Matrix<T> L, Matrix<T> D, int[] Pivot) BunchKaufman<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (matrix.Rows != matrix.Columns)
            throw new ArgumentException("LDL requires a square matrix.");
        int n = matrix.Rows;
        var a = matrix.Clone();
        var l = Matrix<T>.Eye(n);
        var d = new Matrix<T>(n, n);
        var pivot = new int[n];
        for (int i = 0; i < n; i++) pivot[i] = i;
        T alpha = (T.One + T.Sqrt(N<T>(17))) / N<T>(8);

        int k = 0;
        while (k < n)
        {
            int p = k;
            T max = T.Abs(a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                if (T.Abs(a[i, i]) > max)
                {
                    max = T.Abs(a[i, i]);
                    p = i;
                }
            }

            if (p != k)
            {
                SwapSymmetric(a, k, p);
                (pivot[k], pivot[p]) = (pivot[p], pivot[k]);
            }

            T akk = a[k, k];
            if (k == n - 1 || T.Abs(akk) >= alpha * MaxOff(a, k))
            {
                d[k, k] = akk;
                if (T.Abs(akk) > T.Epsilon)
                {
                    int pivotIndex = k;
                    T diagonal = akk;
                    ComputingContextExecution.ForEach(context, k + 1, n, i =>
                    {
                        l[i, pivotIndex] = a[i, pivotIndex] / diagonal;
                        for (int j = pivotIndex + 1; j <= i; j++)
                        {
                            a[i, j] -= l[i, pivotIndex] * a[j, pivotIndex];
                            a[j, i] = a[i, j];
                        }
                    }, workPerItem: n - k);
                }

                k++;
            }
            else
            {
                d[k, k] = a[k, k];
                d[k + 1, k + 1] = a[k + 1, k + 1];
                d[k, k + 1] = a[k, k + 1];
                d[k + 1, k] = a[k + 1, k];
                T det = d[k, k] * d[k + 1, k + 1] - d[k, k + 1] * d[k + 1, k];
                if (T.Abs(det) <= T.Epsilon)
                    det = T.Epsilon;
                int blockIndex = k;
                T blockDet = det;
                ComputingContextExecution.ForEach(context, k + 2, n, i =>
                {
                    T r1 = a[i, blockIndex];
                    T r2 = a[i, blockIndex + 1];
                    l[i, blockIndex] = (r1 * d[blockIndex + 1, blockIndex + 1] - r2 * d[blockIndex + 1, blockIndex]) / blockDet;
                    l[i, blockIndex + 1] = (r2 * d[blockIndex, blockIndex] - r1 * d[blockIndex, blockIndex + 1]) / blockDet;
                    for (int j = blockIndex + 2; j <= i; j++)
                    {
                        a[i, j] -= l[i, blockIndex] * a[j, blockIndex] + l[i, blockIndex + 1] * a[j, blockIndex + 1];
                        a[j, i] = a[i, j];
                    }
                }, workPerItem: n - k);

                k += 2;
            }
        }

        return (l, d, pivot);
    }

    /// <summary>
    /// Balances a square matrix by diagonal similarity so that row and column norms become closer.
    /// Scaling uses powers of two.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix to balance. The input is not modified.</param>
    /// <param name="context">Execution policy for independent scaling entries. Null uses the ambient context. The balancing passes stay sequential.</param>
    /// <returns>Balanced matrix and the diagonal scale applied to each index.</returns>
    public static (Matrix<T> Balanced, T[] Scale) Balance<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var a = matrix.Clone();
        var scale = new T[n];
        for (int i = 0; i < n; i++) scale[i] = T.One;
        bool changed = true;
        int guard = 0;
        while (changed && guard++ < 20 * n)
        {
            changed = false;
            for (int i = 0; i < n; i++)
            {
                T row = T.Zero, col = T.Zero;
                for (int j = 0; j < n; j++)
                {
                    if (j == i) continue;
                    row += T.Abs(a[i, j]);
                    col += T.Abs(a[j, i]);
                }

                if (row == T.Zero || col == T.Zero)
                    continue;
                T f = T.One;
                T c = col;
                T r = row;
                T g = r / N<T>(2);
                while (c < g)
                {
                    f *= N<T>(2);
                    c *= N<T>(4);
                }

                g = r * N<T>(2);
                while (c > g)
                {
                    f /= N<T>(2);
                    c /= N<T>(4);
                }

                if ((c + r) / f < N<T>(0.95) * (c + r))
                {
                    changed = true;
                    scale[i] *= f;
                    int index = i;
                    T factor = f;
                    ComputingContextExecution.ForEach(context, 0, n, j =>
                    {
                        a[index, j] /= factor;
                        a[j, index] *= factor;
                    }, workPerItem: 1);
                }
            }
        }

        return (a, scale);
    }

    /// <summary>
    /// Computes the reduced row echelon form by Gaussian elimination with partial pivoting.
    /// Row updates follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Matrix to reduce. The input is not modified.</param>
    /// <param name="context">Execution policy for row updates. Null uses the ambient context.</param>
    /// <returns>Reduced row echelon form of <paramref name="matrix"/>.</returns>
    public static Matrix<T> RowEchelon<T>(Matrix<T> matrix, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var a = matrix.Clone();
        int rows = a.Rows, cols = a.Columns;
        int lead = 0;
        T tol = T.Epsilon * N<T>(Math.Max(rows, cols) * 8);
        for (int r = 0; r < rows && lead < cols; r++)
        {
            int pivot = r;
            for (int i = r + 1; i < rows; i++)
            {
                if (T.Abs(a[i, lead]) > T.Abs(a[pivot, lead]))
                    pivot = i;
            }

            while (lead < cols && T.Abs(a[pivot, lead]) <= tol)
            {
                lead++;
                if (lead >= cols)
                    return a;
                pivot = r;
                for (int i = r + 1; i < rows; i++)
                {
                    if (T.Abs(a[i, lead]) > T.Abs(a[pivot, lead]))
                        pivot = i;
                }
            }

            if (lead >= cols)
                break;
            if (pivot != r)
            {
                for (int j = 0; j < cols; j++)
                    (a[r, j], a[pivot, j]) = (a[pivot, j], a[r, j]);
            }

            T diag = a[r, lead];
            for (int j = 0; j < cols; j++)
                a[r, j] /= diag;
            int column = lead;
            ComputingContextExecution.ForEach(context, 0, rows, i =>
            {
                if (i == r) return;
                T factor = a[i, column];
                for (int j = 0; j < cols; j++)
                    a[i, j] -= factor * a[r, j];
            }, workPerItem: cols);
            lead++;
        }

        return a;
    }
}

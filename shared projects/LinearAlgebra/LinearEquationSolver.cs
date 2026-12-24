namespace Vorcyc.Mathematics.LinearAlgebra;

using System.Numerics;
using Vorcyc.Mathematics;

/// <summary>
/// Solves linear systems Ax = b.
/// </summary>
/// <remarks>
/// The solvers are Gaussian elimination with pivoting, LU factorization, Cholesky factorization, least squares, Jacobi iteration, and Gauss–Seidel iteration.
/// Square-system methods require a square coefficient matrix. Element types are floating-point.
/// </remarks>
public static class LinearEquationSolver
{
    /// <summary>
    /// Solves Ax = b by Gaussian elimination with partial pivoting.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Coefficient matrix.</param>
    /// <param name="b">Right-hand side.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, or its row count does not match <paramref name="b"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix is not invertible.</exception>
    public static T[] GaussianEliminationSolve<T>(Matrix<T> A, T[] b) where T : struct, IFloatingPointIeee754<T>
    {
        var x = new T[b.Length];
        GaussianEliminationSolve(A, b, x);
        return x;
    }

    /// <summary>
    /// Solves Ax = b by Gaussian elimination and writes the solution into <paramref name="x"/>.
    /// <paramref name="augmentedWorkspace"/>, when supplied, must be n by n+1 and is reused as the augmented matrix.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Coefficient matrix.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="x">Buffer that receives the solution. Its length must be at least the length of <paramref name="b"/>.</param>
    /// <param name="augmentedWorkspace">Optional n by n+1 workspace. A new matrix is allocated when the size does not match.</param>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, <paramref name="b"/> has the wrong length, or <paramref name="x"/> is too short.</exception>
    /// <exception cref="InvalidOperationException">The matrix is not invertible.</exception>
    public static void GaussianEliminationSolve<T>(
        Matrix<T> A,
        ReadOnlySpan<T> b,
        Span<T> x,
        T[,]? augmentedWorkspace = null) where T : struct, IFloatingPointIeee754<T>
    {
        if (A.Rows != A.Columns)
            throw new ArgumentException("Matrix A must be square.", nameof(A));
        if (A.Rows != b.Length)
            throw new ArgumentException("The number of rows in matrix A must match the length of vector b.", nameof(b));
        if (x.Length < b.Length)
            throw new ArgumentException("Solution vector buffer length is insufficient.", nameof(x));

        int n = A.Rows;
        T[,] augmented = augmentedWorkspace is not null
                          && augmentedWorkspace.GetLength(0) == n
                          && augmentedWorkspace.GetLength(1) == n + 1
            ? augmentedWorkspace
            : new T[n, n + 1];

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
                augmented[i, j] = A[i, j];
            augmented[i, n] = b[i];
        }

        for (int i = 0; i < n; i++)
        {
            int maxRow = i;
            for (int k = i + 1; k < n; k++)
            {
                if (T.Abs(augmented[k, i]) > T.Abs(augmented[maxRow, i]))
                    maxRow = k;
            }

            if (T.Abs(augmented[maxRow, i]) < T.CreateChecked(1e-10))
                throw new InvalidOperationException("The matrix is not invertible; cannot solve.");

            if (maxRow != i)
            {
                for (int j = 0; j <= n; j++)
                    (augmented[maxRow, j], augmented[i, j]) = (augmented[i, j], augmented[maxRow, j]);
            }

            for (int k = i + 1; k < n; k++)
            {
                T factor = augmented[k, i] / augmented[i, i];
                for (int j = i; j <= n; j++)
                    augmented[k, j] -= factor * augmented[i, j];
            }
        }

        for (int i = n - 1; i >= 0; i--)
        {
            T xi = augmented[i, n];
            for (int j = i + 1; j < n; j++)
                xi -= augmented[i, j] * x[j];
            x[i] = xi / augmented[i, i];
        }
    }

    /// <summary>
    /// Solves Ax = b from an LU factorization with partial pivoting.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Coefficient matrix.</param>
    /// <param name="b">Right-hand side.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, or its row count does not match <paramref name="b"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix is not invertible.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T[] LUSolve<T>(Matrix<T> A, T[] b) where T : struct, IFloatingPointIeee754<T>
    {
        if (A.Rows != A.Columns)
            throw new ArgumentException("Matrix A must be square.", nameof(A));
        if (A.Rows != b.Length)
            throw new ArgumentException("The number of rows in matrix A must match the length of vector b.", nameof(b));

        int n = A.Rows;
        A.LUDecomposition(out Matrix<T> L, out Matrix<T> U, out int[] P);

        // 检查矩阵是否可逆
        for (int i = 0; i < n; i++)
        {
            if (T.Abs(U[i, i]) < T.CreateChecked(1e-10))
                throw new InvalidOperationException("The matrix is not invertible; cannot solve.");
        }

        // 前向代入 Ly = Pb
        var Pb = new T[n];
        for (int i = 0; i < n; i++)
            Pb[i] = b[P[i]];

        var y = new T[n];
        for (int i = 0; i < n; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j < i; j++)
                sum += L[i, j] * y[j];
            y[i] = (Pb[i] - sum) / L[i, i];
        }

        // 回代求解 Ux = y
        var x = new T[n];
        for (int i = n - 1; i >= 0; i--)
        {
            T sum = T.Zero;
            for (int j = i + 1; j < n; j++)
                sum += U[i, j] * x[j];
            x[i] = (y[i] - sum) / U[i, i];
        }

        return x;
    }

    /// <summary>
    /// Solves the symmetric positive-definite system Ax = b by Cholesky factorization, A = LLᵀ.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Symmetric positive-definite coefficient matrix.</param>
    /// <param name="b">Right-hand side.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, or its row count does not match <paramref name="b"/>.</exception>
    /// <exception cref="InvalidOperationException">The matrix is not positive definite.</exception>
    public static T[] CholeskySolve<T>(Matrix<T> A, T[] b)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (A.Rows != A.Columns)
            throw new ArgumentException("Matrix A must be square.", nameof(A));
        if (A.Rows != b.Length)
            throw new ArgumentException("The number of rows in matrix A must match the length of vector b.", nameof(b));

        int n = A.Rows;
        Matrix<T> L = A.CholeskyDecomposition();

        var y = new T[n];
        for (int i = 0; i < n; i++)
        {
            T sum = T.Zero;
            for (int j = 0; j < i; j++)
                sum += L[i, j] * y[j];
            y[i] = (b[i] - sum) / L[i, i];
        }

        var x = new T[n];
        for (int i = n - 1; i >= 0; i--)
        {
            T sum = T.Zero;
            for (int j = i + 1; j < n; j++)
                sum += L[j, i] * x[j];
            x[i] = (y[i] - sum) / L[i, i];
        }

        return x;
    }

    /// <summary>
    /// Solves the least-squares problem min ‖Ax − y‖² by the normal equations, using Cholesky or LU.
    /// An ill-conditioned or indefinite normal matrix falls back to the thin SVD pseudoinverse.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the design matrix and the observations.</typeparam>
    /// <param name="designMatrix">Design matrix A, with one row per observation.</param>
    /// <param name="y">Observation vector. Its length is the row count of <paramref name="designMatrix"/>.</param>
    /// <param name="context">Execution policy for the normal-equation products. Null uses the ambient context.</param>
    /// <returns>Least-squares coefficient vector.</returns>
    /// <exception cref="ArgumentException">The length of <paramref name="y"/> does not match the row count.</exception>
    public static T[] SolveLeastSquares<T>(Matrix<T> designMatrix, ReadOnlySpan<T> y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (y.Length != designMatrix.Rows)
            throw new ArgumentException("Observation vector length must match the number of matrix rows.", nameof(y));

        var xt = designMatrix.Transpose();
        var xtx = Matrix<T>.Multiply(xt, designMatrix, context);
        var xty = NormalRightHandSide(xt, y, context);
        return SolveNormalEquations(designMatrix, xtx, xty, y);
    }

    /// <summary>
    /// Solves the ridge problem min ‖Ax − y‖² + λ‖β‖².
    /// </summary>
    /// <typeparam name="T">Floating-point type of the design matrix and the observations.</typeparam>
    /// <param name="designMatrix">Design matrix A, with one row per observation.</param>
    /// <param name="y">Observation vector. Its length is the row count of <paramref name="designMatrix"/>.</param>
    /// <param name="lambda">Nonnegative ridge penalty.</param>
    /// <param name="regularizeIntercept">When false, the first coefficient is left unpenalized.</param>
    /// <returns>Ridge coefficient vector.</returns>
    /// <exception cref="ArgumentException">The length of <paramref name="y"/> does not match the row count.</exception>
    public static T[] SolveRidgeLeastSquares<T>(
        Matrix<T> designMatrix,
        ReadOnlySpan<T> y,
        T lambda,
        bool regularizeIntercept = true)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (y.Length != designMatrix.Rows)
            throw new ArgumentException("Observation vector length must match the number of matrix rows.", nameof(y));

        var xt = designMatrix.Transpose();
        var xtx = Matrix<T>.Multiply(xt, designMatrix, context: null);
        int p = designMatrix.Columns;
        int start = regularizeIntercept ? 0 : 1;
        for (int i = start; i < p; i++)
            xtx[i, i] += lambda;

        var xty = NormalRightHandSide(xt, y, context: null);
        return SolveNormalEquations(designMatrix, xtx, xty, y);
    }

    /// <summary>
    /// Each column of <c>Xᵀ y</c> is an independent reduction. Cholesky and LU stay scalar.
    /// </summary>
    static T[] NormalRightHandSide<T>(Matrix<T> xt, ReadOnlySpan<T> y, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int p = xt.Rows;
        int n = y.Length;
        var yData = y.ToArray();
        var xty = new T[p];
        bool outer = ComputingContextExecution.UseParallelIndexed(context, p, Math.Max(n, 1));
        var inner = SampleKernels.Nested(context, outer);
        ComputingContextExecution.ForEach(context, 0, p, column =>
        {
            xty[column] = xt.DotRow(column, yData, inner);
        }, workPerItem: Math.Max(n, 1));
        return xty;
    }

    private static T[] SolveNormalEquations<T>(
        Matrix<T> designMatrix,
        Matrix<T> normalMatrix,
        T[] normalRhs,
        ReadOnlySpan<T> observations)
        where T : struct, IFloatingPointIeee754<T>
    {
        T threshold = T.CreateChecked(1e10);
        if (MatrixDiagnostics.IsIllConditioned(designMatrix, threshold))
            return SolveLeastSquaresSvd(designMatrix, observations);

        try
        {
            return CholeskySolve(normalMatrix, normalRhs);
        }
        catch (InvalidOperationException)
        {
            try
            {
                return LUSolve(normalMatrix, normalRhs);
            }
            catch (InvalidOperationException)
            {
                return SolveLeastSquaresSvd(designMatrix, observations);
            }
        }
    }

    /// <summary>
    /// Solves min ‖Ax − y‖² with the thin SVD pseudoinverse. Suitable for a rank-deficient or ill-conditioned design matrix.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the design matrix and the observations.</typeparam>
    /// <param name="designMatrix">Design matrix A, with one row per observation.</param>
    /// <param name="y">Observation vector. Its length is the row count of <paramref name="designMatrix"/>.</param>
    /// <param name="tolerance">Singular-value cutoff. Null uses the pseudoinverse default.</param>
    /// <param name="context">Execution policy for the pseudoinverse and the product. Null uses the ambient context.</param>
    /// <returns>Least-squares coefficient vector.</returns>
    /// <exception cref="ArgumentException">The length of <paramref name="y"/> does not match the row count.</exception>
    public static T[] SolveLeastSquaresSvd<T>(
        Matrix<T> designMatrix,
        ReadOnlySpan<T> y,
        T? tolerance = null,
        ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (y.Length != designMatrix.Rows)
            throw new ArgumentException("Observation vector length must match the number of matrix rows.", nameof(y));

        var pseudoinverse = MatrixDecomposition.Pseudoinverse(designMatrix, tolerance, context);
        return pseudoinverse.Multiply(y, context);
    }

    /// <summary>
    /// Solves Ax = b by Jacobi iteration.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Coefficient matrix. Diagonal entries must be nonzero.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="tolerance">Convergence tolerance on the maximum component change.</param>
    /// <param name="maxIterations">Iteration limit. The default is 1000.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, or its row count does not match <paramref name="b"/>.</exception>
    /// <exception cref="InvalidOperationException">A diagonal entry is zero, or the iteration does not converge.</exception>
    public static T[] JacobiSolve<T>(Matrix<T> A, T[] b, T tolerance, int maxIterations = 1000) where T : struct, IFloatingPointIeee754<T>
    {
        if (A.Rows != A.Columns)
            throw new ArgumentException("Matrix A must be square.", nameof(A));
        if (A.Rows != b.Length)
            throw new ArgumentException("The number of rows in matrix A must match the length of vector b.", nameof(b));

        int n = A.Rows;
        var x = new T[n];
        var xNew = new T[n];

        // 检查对角线元素
        for (int i = 0; i < n; i++)
        {
            if (T.Abs(A[i, i]) < T.CreateChecked(1e-10))
                throw new InvalidOperationException("Diagonal elements must not be zero or too small; the Jacobi method cannot converge.");
        }

        for (int iter = 0; iter < maxIterations; iter++)
        {
            T maxDiff = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T sum = b[i];
                for (int j = 0; j < n; j++)
                {
                    if (i != j)
                        sum -= A[i, j] * x[j];
                }
                xNew[i] = sum / A[i, i];
                maxDiff = T.Max(maxDiff, T.Abs(xNew[i] - x[i]));
            }

            if (maxDiff < tolerance)
                return xNew;

            Array.Copy(xNew, x, n);
        }

        throw new InvalidOperationException($"Jacobi iteration failed to converge to tolerance {tolerance} within {maxIterations} iterations.");
    }

    /// <summary>
    /// Solves Ax = b by Gauss–Seidel iteration.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix and the vectors.</typeparam>
    /// <param name="A">Coefficient matrix. Diagonal entries must be nonzero.</param>
    /// <param name="b">Right-hand side.</param>
    /// <param name="tolerance">Convergence tolerance on the maximum component change.</param>
    /// <param name="maxIterations">Iteration limit. The default is 1000.</param>
    /// <returns>Solution vector.</returns>
    /// <exception cref="ArgumentException"><paramref name="A"/> is not square, or its row count does not match <paramref name="b"/>.</exception>
    /// <exception cref="InvalidOperationException">A diagonal entry is zero, or the iteration does not converge.</exception>
    public static T[] GaussSeidelSolve<T>(Matrix<T> A, T[] b, T tolerance, int maxIterations = 1000) where T : struct, IFloatingPointIeee754<T>
    {
        if (A.Rows != A.Columns)
            throw new ArgumentException("Matrix A must be square.", nameof(A));
        if (A.Rows != b.Length)
            throw new ArgumentException("The number of rows in matrix A must match the length of vector b.", nameof(b));

        int n = A.Rows;
        var x = new T[n];

        // 检查对角线元素
        for (int i = 0; i < n; i++)
        {
            if (T.Abs(A[i, i]) < T.CreateChecked(1e-10))
                throw new InvalidOperationException("Diagonal elements must not be zero or too small; the Gauss-Seidel method cannot converge.");
        }

        for (int iter = 0; iter < maxIterations; iter++)
        {
            T maxDiff = T.Zero;
            for (int i = 0; i < n; i++)
            {
                T oldX = x[i];
                T sum = b[i];
                for (int j = 0; j < n; j++)
                {
                    if (i != j)
                        sum -= A[i, j] * x[j];
                }
                x[i] = sum / A[i, i];
                maxDiff = T.Max(maxDiff, T.Abs(x[i] - oldX));
            }

            if (maxDiff < tolerance)
                return x;
        }

        throw new InvalidOperationException($"Gauss-Seidel iteration failed to converge to tolerance {tolerance} within {maxIterations} iterations.");
    }
}
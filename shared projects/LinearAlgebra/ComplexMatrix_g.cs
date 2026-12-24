using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>
/// Dense complex matrix. Entries are <see cref="Complex{T}"/> and the real type stays <typeparamref name="T"/>.
/// </summary>
/// <typeparam name="T">Floating-point type of the real and imaginary parts.</typeparam>
public class ComplexMatrix<T>
    where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    readonly Complex<T>[] _values;

    /// <summary>Creates a zero matrix.</summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    public ComplexMatrix(int rows, int columns)
    {
        if (rows <= 0 || columns <= 0)
            throw new ArgumentOutOfRangeException(nameof(rows), "Rows and columns must be positive.");
        Rows = rows;
        Columns = columns;
        _values = new Complex<T>[rows * columns];
    }

    /// <summary>Creates a square zero matrix.</summary>
    /// <param name="size">Number of rows and columns. The value must be positive.</param>
    public ComplexMatrix(int size) : this(size, size)
    {
    }

    /// <summary>Copies a rectangular array of complex entries.</summary>
    /// <param name="values">Source entries. The first index is the row.</param>
    public ComplexMatrix(Complex<T>[,] values)
        : this(values.GetLength(0), values.GetLength(1))
    {
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
                _values[row * Columns + column] = values[row, column];
    }

    /// <summary>Copies the storage of another complex matrix.</summary>
    /// <param name="source">Matrix to copy.</param>
    protected ComplexMatrix(ComplexMatrix<T> source)
        : this(source.Rows, source.Columns)
    {
        source._values.CopyTo(_values, 0);
    }

    /// <summary>Number of rows.</summary>
    public int Rows { get; }

    /// <summary>Number of columns.</summary>
    public int Columns { get; }

    /// <summary>Gets or sets the entry at the given row and column.</summary>
    /// <param name="row">Zero-based row.</param>
    /// <param name="column">Zero-based column.</param>
    /// <returns>Reference to the entry.</returns>
    public ref Complex<T> this[int row, int column]
    {
        get
        {
            if ((uint)row >= (uint)Rows || (uint)column >= (uint)Columns)
                throw new IndexOutOfRangeException();
            return ref _values[row * Columns + column];
        }
    }

    /// <summary>Copies the entries into a rectangular array.</summary>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Array indexed by row and column.</returns>
    public Complex<T>[,] ToArray(ComputingContext? context = null)
    {
        var values = new Complex<T>[Rows, Columns];
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int column = 0; column < Columns; column++)
                values[row, column] = _values[row * Columns + column];
        }, workPerItem: Columns);
        return values;
    }

    /// <summary>Returns a deep copy.</summary>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>Independent copy of this matrix.</returns>
    public ComplexMatrix<T> Clone(ComputingContext? context = null)
    {
        var copy = new ComplexMatrix<T>(Rows, Columns);
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int column = 0; column < Columns; column++)
                copy[row, column] = this[row, column];
        }, workPerItem: Columns);
        return copy;
    }

    /// <summary>
    /// Multiplies two complex matrices. Independent output rows follow <paramref name="context"/>.
    /// </summary>
    /// <param name="right">Right-hand matrix. Its row count must equal <see cref="Columns"/>.</param>
    /// <param name="context">Execution policy. Null uses the ambient context.</param>
    /// <returns>Product matrix.</returns>
    public ComplexMatrix<T> Multiply(ComplexMatrix<T> right, ComputingContext? context = null)
    {
        if (Columns != right.Rows)
            throw new ArgumentException("The inner dimensions must agree.");
        var result = new ComplexMatrix<T>(Rows, right.Columns);
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int column = 0; column < right.Columns; column++)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int k = 0; k < Columns; k++)
                    sum += this[row, k] * right[k, column];
                result[row, column] = sum;
            }
        }, workPerItem: Columns * right.Columns);
        return result;
    }

    /// <summary>Returns the conjugate transpose.</summary>
    /// <param name="context">Execution policy for independent source rows. Null uses the ambient context.</param>
    /// <returns>Matrix whose entry (j, i) is the conjugate of entry (i, j).</returns>
    public ComplexMatrix<T> ConjugateTranspose(ComputingContext? context = null)
    {
        var result = new ComplexMatrix<T>(Columns, Rows);
        ComputingContextExecution.ForEach(context, 0, Rows, row =>
        {
            for (int column = 0; column < Columns; column++)
            {
                Complex<T> value = this[row, column];
                result[column, row] = new Complex<T>(value.Real, -value.Imaginary);
            }
        }, workPerItem: Columns);

        return result;
    }

    /// <summary>Solves A X = B by complex Householder QR with column pivoting.</summary>
    /// <param name="right">Right-hand side. The row count must equal <see cref="Rows"/>.</param>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context.</param>
    /// <returns>Solution matrix X.</returns>
    public ComplexMatrix<T> Solve(ComplexMatrix<T> right, ComputingContext? context = null)
    {
        if (right.Rows != Rows)
            throw new ArgumentException("Right-hand side row count must match this matrix.");
        return new ComplexMatrix<T>(MatrixAdvanced.ComplexRectangularSolve(ToArray(context), right.ToArray(context), context));
    }

    /// <summary>
    /// Computes eigenvalues by Hessenberg reduction and shifted QR iteration.
    /// </summary>
    /// <param name="iterations">Maximum number of QR steps. The value must be positive.</param>
    /// <param name="context">Execution policy for the QR products and independent Hessenberg rows. Null uses the ambient context. Shifted QR iteration stays sequential.</param>
    /// <returns>Eigenvalues, one value per row.</returns>
    public Complex<T>[] Eigenvalues(int iterations = 80, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Eigenvalues require a square matrix.");
        if (iterations <= 0)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        var work = ToHessenberg(Clone(context), context);
        int n = Rows;
        T scale = T.Zero;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                scale = T.Max(scale, work[i, j].Magnitude);
        T tolerance = T.Epsilon * (scale + T.One) * T.CreateTruncating(64);
        int active = n;
        int used = 0;
        while (active > 1 && used < iterations)
        {
            while (active > 1 && work[active - 1, active - 2].Magnitude <= tolerance * (work[active - 1, active - 1].Magnitude + work[active - 2, active - 2].Magnitude + T.One))
            {
                work[active - 1, active - 2] = Complex<T>.Zero;
                active--;
            }

            if (active <= 1)
                break;
            Complex<T> shift = work[active - 1, active - 1];
            for (int i = 0; i < active; i++)
                work[i, i] -= shift;
            var slice = new ComplexMatrix<T>(active, active);
            for (int i = 0; i < active; i++)
                for (int j = 0; j < active; j++)
                    slice[i, j] = work[i, j];
            var (q, r) = FactorQr(slice, context);
            var next = r.Multiply(q, context);
            for (int i = 0; i < active; i++)
            {
                for (int j = 0; j < active; j++)
                    work[i, j] = next[i, j];
                work[i, i] += shift;
            }

            used++;
        }

        var values = new Complex<T>[n];
        for (int i = 0; i < n; i++)
            values[i] = work[i, i];
        return values;
    }

    /// <summary>
    /// Computes eigenvalues and eigenvectors by Hessenberg reduction and shifted QR.
    /// Eigenvectors are the columns of the returned matrix and have unit Euclidean norm.
    /// </summary>
    /// <param name="iterations">Maximum number of QR steps. The value must be positive.</param>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context. Shifted QR iteration stays sequential.</param>
    /// <returns>Eigenvalues and the corresponding eigenvectors.</returns>
    public (Complex<T>[] Values, ComplexMatrix<T> Vectors) Eigenvectors(int iterations = 80, ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("Eigenvectors require a square matrix.");
        if (iterations <= 0)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        int n = Rows;
        var work = Clone(context);
        var vectors = new ComplexMatrix<T>(n, n);
        for (int i = 0; i < n; i++)
            vectors[i, i] = Complex<T>.One;
        ReduceHessenberg(work, vectors, context);
        T scale = T.Zero;
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                scale = T.Max(scale, work[row, column].Magnitude);
        T tolerance = T.Epsilon * (scale + T.One) * T.CreateTruncating(64);
        int active = n;
        int used = 0;
        while (active > 1 && used < iterations)
        {
            while (active > 1 && work[active - 1, active - 2].Magnitude <= tolerance * (work[active - 1, active - 1].Magnitude + work[active - 2, active - 2].Magnitude + T.One))
            {
                work[active - 1, active - 2] = Complex<T>.Zero;
                active--;
            }

            if (active <= 1)
                break;
            var slice = new ComplexMatrix<T>(active, active);
            for (int row = 0; row < active; row++)
                for (int column = 0; column < active; column++)
                    slice[row, column] = work[row, column];
            Complex<T> shift = slice[active - 1, active - 1];
            for (int i = 0; i < active; i++)
                slice[i, i] -= shift;
            var (q, r) = FactorQr(slice, context);
            var next = r.Multiply(q, context);
            for (int row = 0; row < active; row++)
            {
                for (int column = 0; column < active; column++)
                    work[row, column] = next[row, column];
                work[row, row] += shift;
            }

            var rotated = new ComplexMatrix<T>(n, n);
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                for (int column = 0; column < n; column++)
                {
                    Complex<T> sum = column < active ? Complex<T>.Zero : vectors[row, column];
                    if (column < active)
                    {
                        for (int k = 0; k < active; k++)
                            sum += vectors[row, k] * q[k, column];
                    }

                    rotated[row, column] = column < active ? sum : vectors[row, column];
                }
            }, workPerItem: n);
            vectors = rotated;
            used++;
        }

        var values = new Complex<T>[n];
        var triangular = new ComplexMatrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            values[column] = work[column, column];
            triangular[column, column] = Complex<T>.One;
            for (int row = column - 1; row >= 0; row--)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int k = row + 1; k <= column; k++)
                    sum += work[row, k] * triangular[k, column];
                Complex<T> diagonal = work[row, row] - values[column];
                triangular[row, column] = diagonal.Magnitude <= tolerance ? Complex<T>.Zero : -sum / diagonal;
            }
        }, workPerItem: (long)n * n);

        var result = new ComplexMatrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            T norm = T.Zero;
            var columnValues = new Complex<T>[n];
            for (int row = 0; row < n; row++)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int k = 0; k < n; k++)
                    sum += vectors[row, k] * triangular[k, column];
                columnValues[row] = sum;
                norm += sum.Magnitude * sum.Magnitude;
            }

            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                norm = T.One;
            for (int row = 0; row < n; row++)
                result[row, column] = columnValues[row] / norm;
        }, workPerItem: (long)n * n);
        return (values, result);
    }

    static void ReduceHessenberg(ComplexMatrix<T> matrix, ComplexMatrix<T> vectors, ComputingContext? context)
    {
        int n = matrix.Rows;
        for (int k = 0; k < n - 2; k++)
        {
            T norm = T.Zero;
            for (int i = k + 1; i < n; i++)
                norm += matrix[i, k].Magnitude * matrix[i, k].Magnitude;
            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                continue;
            var reflector = new Complex<T>[n - k - 1];
            for (int i = k + 1; i < n; i++)
                reflector[i - k - 1] = matrix[i, k];
            Complex<T> alpha = reflector[0];
            Complex<T> beta = alpha.Magnitude == T.Zero
                ? new Complex<T>(-norm, T.Zero)
                : alpha / alpha.Magnitude * new Complex<T>(-norm, T.Zero);
            reflector[0] -= beta;
            T reflectorNorm = T.Zero;
            for (int i = 0; i < reflector.Length; i++)
                reflectorNorm += reflector[i].Magnitude * reflector[i].Magnitude;
            if (reflectorNorm <= T.Epsilon)
                continue;
            ComputingContextExecution.ForEach(context, k, n, column => Apply(matrix, column, k + 1, reflector, reflectorNorm), workPerItem: reflector.Length);
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                Complex<T> dot = Complex<T>.Zero;
                for (int i = 0; i < reflector.Length; i++)
                    dot += matrix[row, k + 1 + i] * reflector[i];
                dot *= new Complex<T>(T.CreateTruncating(2) / reflectorNorm, T.Zero);
                for (int i = 0; i < reflector.Length; i++)
                    matrix[row, k + 1 + i] -= dot * Conjugate(reflector[i]);
            }, workPerItem: reflector.Length);
            ComputingContextExecution.ForEach(context, 0, n, column => ApplyRows(vectors, column, k + 1, reflector, reflectorNorm), workPerItem: reflector.Length);
            matrix[k + 1, k] = beta;
            for (int i = k + 2; i < n; i++)
                matrix[i, k] = Complex<T>.Zero;
        }
    }

    /// <summary>
    /// Factors a square matrix as P A = L U.
    /// The pivot tolerance follows the matrix scale and the working precision.
    /// </summary>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Unit lower triangular factor, upper triangular factor, and the row permutation. Entry i of the permutation is the original row placed at position i.</returns>
    /// <exception cref="InvalidOperationException">The matrix is not square, or a pivot is at or below the tolerance.</exception>
    public (ComplexMatrix<T> L, ComplexMatrix<T> U, int[] Pivot) Lu(ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("The matrix must be square.");
        int n = Rows;
        var upper = Clone(context);
        var lower = new ComplexMatrix<T>(n, n);
        for (int i = 0; i < n; i++)
            lower[i, i] = Complex<T>.One;
        var pivot = new int[n];
        for (int i = 0; i < n; i++)
            pivot[i] = i;
        T scale = T.Zero;
        for (int row = 0; row < n; row++)
            for (int column = 0; column < n; column++)
                scale = T.Max(scale, upper[row, column].Magnitude);
        T cutoff = T.CreateTruncating(Math.Max(n, 1)) * T.Epsilon * (scale + T.One);
        for (int k = 0; k < n; k++)
        {
            int best = k;
            T bestValue = upper[k, k].Magnitude;
            for (int row = k + 1; row < n; row++)
            {
                T value = upper[row, k].Magnitude;
                if (value > bestValue)
                {
                    bestValue = value;
                    best = row;
                }
            }

            if (bestValue <= cutoff)
                throw new InvalidOperationException("The matrix is singular at the requested tolerance.");
            if (best != k)
            {
                for (int column = 0; column < n; column++)
                    (upper[k, column], upper[best, column]) = (upper[best, column], upper[k, column]);
                for (int column = 0; column < k; column++)
                    (lower[k, column], lower[best, column]) = (lower[best, column], lower[k, column]);
                (pivot[k], pivot[best]) = (pivot[best], pivot[k]);
            }

            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                Complex<T> factor = upper[row, k] / upper[k, k];
                lower[row, k] = factor;
                for (int column = k; column < n; column++)
                    upper[row, column] -= factor * upper[k, column];
            }, workPerItem: n - k);
        }

        return (lower, upper, pivot);
    }

    /// <summary>
    /// Computes a Householder QR factorization without column pivoting.
    /// </summary>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context. The reflector sequence stays sequential.</param>
    /// <returns>Unitary factor and upper triangular factor, satisfying A = Q R.</returns>
    public (ComplexMatrix<T> Q, ComplexMatrix<T> R) Qr(ComputingContext? context = null)
        => FactorQr(this, context);

    /// <summary>
    /// Computes a Householder QR factorization. Column pivoting orders columns by the remaining squared modulus.
    /// </summary>
    /// <param name="columnPivoting">When true, columns are pivoted and the permutation is returned.</param>
    /// <param name="context">Execution policy for independent reflector columns. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Factors and the column permutation, satisfying A P = Q R.</returns>
    public (ComplexMatrix<T> Q, ComplexMatrix<T> R, int[] Pivot) Qr(bool columnPivoting, ComputingContext? context = null)
    {
        if (!columnPivoting)
        {
            var (q, r) = FactorQr(this, context);
            var identity = new int[Columns];
            for (int column = 0; column < Columns; column++)
                identity[column] = column;
            return (q, r, identity);
        }

        return FactorQrPivoted(this, context);
    }

    /// <summary>Computes the determinant by complex LU factorization with partial pivoting.</summary>
    /// <param name="context">Execution policy for independent trailing-row updates. Null uses the ambient context. Pivot selection stays sequential.</param>
    /// <returns>Determinant of this square matrix.</returns>
    public Complex<T> Determinant(ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("The determinant requires a square matrix.");
        var (lu, swaps) = FactorLu(context);
        Complex<T> det = swaps % 2 == 0 ? Complex<T>.One : -Complex<T>.One;
        for (int i = 0; i < Rows; i++)
            det *= lu[i, i];
        return det;
    }

    /// <summary>Computes the inverse by solving against the identity.</summary>
    /// <param name="context">Execution policy for the solve. Null uses the ambient context.</param>
    /// <returns>Inverse matrix.</returns>
    public ComplexMatrix<T> Inverse(ComputingContext? context = null)
    {
        if (Rows != Columns)
            throw new InvalidOperationException("The inverse requires a square matrix.");
        var identity = new ComplexMatrix<T>(Rows, Columns);
        for (int i = 0; i < Rows; i++)
            identity[i, i] = Complex<T>.One;
        return Solve(identity, context);
    }

    /// <summary>
    /// Computes singular values and singular vectors by one-sided Jacobi rotations.
    /// </summary>
    /// <param name="context">Execution policy for independent row updates of each Jacobi rotation. Null uses the ambient context. Sweeps stay sequential.</param>
    /// <returns>Left vectors, singular values, and right vectors.</returns>
    public (ComplexMatrix<T> U, T[] Values, ComplexMatrix<T> V) SingularValueDecomposition(ComputingContext? context = null)
    {
        int m = Rows, n = Columns;
        var work = Clone(context);
        var v = new ComplexMatrix<T>(n, n);
        for (int i = 0; i < n; i++)
            v[i, i] = Complex<T>.One;
        for (int sweep = 0; sweep < 40; sweep++)
        {
            T change = T.Zero;
            for (int p = 0; p < n - 1; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    Complex<T> app = Complex<T>.Zero, aqq = Complex<T>.Zero, apq = Complex<T>.Zero;
                    for (int i = 0; i < m; i++)
                    {
                        app += Conjugate(work[i, p]) * work[i, p];
                        aqq += Conjugate(work[i, q]) * work[i, q];
                        apq += Conjugate(work[i, p]) * work[i, q];
                    }

                    T alpha = app.Real, beta = aqq.Real;
                    T gamma = apq.Magnitude;
                    change = T.Max(change, gamma);
                    if (gamma <= T.Epsilon * (T.One + alpha + beta))
                        continue;
                    Complex<T> phase = gamma == T.Zero ? Complex<T>.One : apq / gamma;
                    T tau = (beta - alpha) / (T.CreateTruncating(2) * gamma);
                    T sign = tau < T.Zero ? -T.One : T.One;
                    T tangent = sign / (T.Abs(tau) + T.Sqrt(T.One + tau * tau));
                    T cosine = T.One / T.Sqrt(T.One + tangent * tangent);
                    T sine = tangent * cosine;
                    ComputingContextExecution.ForEach(context, 0, m, i =>
                    {
                        Complex<T> left = work[i, p];
                        Complex<T> right = work[i, q];
                        work[i, p] = left * cosine - right * phase * sine;
                        work[i, q] = left * Conjugate(phase) * sine + right * cosine;
                    });

                    ComputingContextExecution.ForEach(context, 0, n, i =>
                    {
                        Complex<T> left = v[i, p];
                        Complex<T> right = v[i, q];
                        v[i, p] = left * cosine - right * phase * sine;
                        v[i, q] = left * Conjugate(phase) * sine + right * cosine;
                    });
                }
            }

            if (change <= T.Epsilon * T.CreateTruncating(32))
                break;
        }

        var values = new T[n];
        var order = new int[n];
        for (int column = 0; column < n; column++)
        {
            T norm = T.Zero;
            for (int row = 0; row < m; row++)
                norm += work[row, column].Magnitude * work[row, column].Magnitude;
            values[column] = T.Sqrt(norm);
            order[column] = column;
        }

        Array.Sort(order, (left, right) => values[right].CompareTo(values[left]));
        var sorted = new T[n];
        var u = new ComplexMatrix<T>(m, n);
        var rightVectors = new ComplexMatrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, column =>
        {
            int source = order[column];
            sorted[column] = values[source];
            for (int row = 0; row < n; row++)
                rightVectors[row, column] = v[row, source];
            for (int row = 0; row < m; row++)
                u[row, column] = sorted[column] <= T.Epsilon ? Complex<T>.Zero : work[row, source] / sorted[column];
        }, workPerItem: m + n);

        return (u, sorted, rightVectors);
    }

    static Complex<T> Conjugate(Complex<T> value) => new(value.Real, -value.Imaginary);

    static ComplexMatrix<T> ToHessenberg(ComplexMatrix<T> matrix, ComputingContext? context)
    {
        int n = matrix.Rows;
        for (int k = 0; k < n - 2; k++)
        {
            T norm = T.Zero;
            for (int i = k + 1; i < n; i++)
                norm += matrix[i, k].Magnitude * matrix[i, k].Magnitude;
            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                continue;
            var v = new Complex<T>[n - k - 1];
            for (int i = k + 1; i < n; i++)
                v[i - k - 1] = matrix[i, k];
            Complex<T> alpha = v[0];
            Complex<T> beta = alpha.Magnitude == T.Zero
                ? new Complex<T>(-norm, T.Zero)
                : alpha / alpha.Magnitude * new Complex<T>(-norm, T.Zero);
            v[0] -= beta;
            T vnorm = T.Zero;
            for (int i = 0; i < v.Length; i++)
                vnorm += v[i].Magnitude * v[i].Magnitude;
            if (vnorm <= T.Epsilon)
                continue;
            ComputingContextExecution.ForEach(context, k, n, column => Apply(matrix, column, k + 1, v, vnorm), workPerItem: v.Length);
            ComputingContextExecution.ForEach(context, 0, n, row =>
            {
                Complex<T> dot = Complex<T>.Zero;
                for (int i = 0; i < v.Length; i++)
                    dot += matrix[row, k + 1 + i] * v[i];
                dot *= new Complex<T>(T.CreateTruncating(2) / vnorm, T.Zero);
                for (int i = 0; i < v.Length; i++)
                    matrix[row, k + 1 + i] -= dot * Conjugate(v[i]);
            }, workPerItem: v.Length);

            matrix[k + 1, k] = beta;
            for (int i = k + 2; i < n; i++)
                matrix[i, k] = Complex<T>.Zero;
        }

        return matrix;
    }

    (ComplexMatrix<T> Factors, int Swaps) FactorLu(ComputingContext? context)
    {
        int n = Rows;
        var lu = Clone(context);
        int swaps = 0;
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = lu[k, k].Magnitude;
            for (int row = k + 1; row < n; row++)
            {
                T magnitude = lu[row, k].Magnitude;
                if (magnitude > best)
                {
                    best = magnitude;
                    pivot = row;
                }
            }

            if (pivot != k)
            {
                for (int column = 0; column < n; column++)
                    (lu[k, column], lu[pivot, column]) = (lu[pivot, column], lu[k, column]);
                swaps++;
            }

            if (lu[k, k].Magnitude <= T.Epsilon)
                continue;
            ComputingContextExecution.ForEach(context, k + 1, n, row =>
            {
                lu[row, k] /= lu[k, k];
                for (int column = k + 1; column < n; column++)
                    lu[row, column] -= lu[row, k] * lu[k, column];
            }, workPerItem: n - k);
        }

        return (lu, swaps);
    }

    static (ComplexMatrix<T> Q, ComplexMatrix<T> R) FactorQr(ComplexMatrix<T> matrix, ComputingContext? context)
    {
        int m = matrix.Rows, n = matrix.Columns;
        var r = matrix.Clone(context);
        var q = new ComplexMatrix<T>(m, m);
        for (int i = 0; i < m; i++)
            q[i, i] = Complex<T>.One;
        int limit = Math.Min(m, n);
        for (int k = 0; k < limit; k++)
        {
            T norm = T.Zero;
            for (int i = k; i < m; i++)
                norm += r[i, k].Real * r[i, k].Real + r[i, k].Imaginary * r[i, k].Imaginary;
            norm = T.Sqrt(norm);
            if (norm <= T.Epsilon)
                continue;
            var v = new Complex<T>[m - k];
            for (int i = k; i < m; i++)
                v[i - k] = r[i, k];
            Complex<T> alpha = v[0];
            Complex<T> beta = alpha.Magnitude == T.Zero
                ? new Complex<T>(-norm, T.Zero)
                : alpha / alpha.Magnitude * new Complex<T>(-norm, T.Zero);
            v[0] -= beta;
            T vnorm = T.Zero;
            for (int i = 0; i < v.Length; i++)
                vnorm += v[i].Real * v[i].Real + v[i].Imaginary * v[i].Imaginary;
            if (vnorm <= T.Epsilon)
                continue;
            ComputingContextExecution.ForEach(context, k, n, column => Apply(r, column, k, v, vnorm), workPerItem: v.Length);
            ComputingContextExecution.ForEach(context, 0, m, column => ApplyRows(q, column, k, v, vnorm), workPerItem: v.Length);
            r[k, k] = beta;
            for (int i = k + 1; i < m; i++)
                r[i, k] = Complex<T>.Zero;
        }

        return (q, r);
    }

    static (ComplexMatrix<T> Q, ComplexMatrix<T> R, int[] Pivot) FactorQrPivoted(ComplexMatrix<T> matrix, ComputingContext? context)
    {
        int m = matrix.Rows, n = matrix.Columns;
        var r = matrix.Clone(context);
        var q = new ComplexMatrix<T>(m, m);
        for (int i = 0; i < m; i++)
            q[i, i] = Complex<T>.One;
        var pivot = new int[n];
        for (int column = 0; column < n; column++)
            pivot[column] = column;
        int limit = Math.Min(m, n);
        for (int k = 0; k < limit; k++)
        {
            int best = k;
            T bestNorm = ColumnTail(r, k, k);
            for (int column = k + 1; column < n; column++)
            {
                T norm = ColumnTail(r, column, k);
                if (norm > bestNorm)
                {
                    bestNorm = norm;
                    best = column;
                }
            }

            if (best != k)
            {
                for (int row = 0; row < m; row++)
                    (r[row, k], r[row, best]) = (r[row, best], r[row, k]);
                (pivot[k], pivot[best]) = (pivot[best], pivot[k]);
            }

            T normK = T.Sqrt(bestNorm);
            if (normK <= T.Epsilon)
                continue;
            var v = new Complex<T>[m - k];
            for (int i = k; i < m; i++)
                v[i - k] = r[i, k];
            Complex<T> alpha = v[0];
            Complex<T> beta = alpha.Magnitude == T.Zero
                ? new Complex<T>(-normK, T.Zero)
                : alpha / alpha.Magnitude * new Complex<T>(-normK, T.Zero);
            v[0] -= beta;
            T vnorm = T.Zero;
            for (int i = 0; i < v.Length; i++)
                vnorm += v[i].Real * v[i].Real + v[i].Imaginary * v[i].Imaginary;
            if (vnorm <= T.Epsilon)
                continue;
            ComputingContextExecution.ForEach(context, k, n, column => Apply(r, column, k, v, vnorm), workPerItem: v.Length);
            ComputingContextExecution.ForEach(context, 0, m, column => ApplyRows(q, column, k, v, vnorm), workPerItem: v.Length);
            r[k, k] = beta;
            for (int i = k + 1; i < m; i++)
                r[i, k] = Complex<T>.Zero;
        }

        return (q, r, pivot);
    }

    static T ColumnTail(ComplexMatrix<T> matrix, int column, int rowStart)
    {
        T sum = T.Zero;
        for (int row = rowStart; row < matrix.Rows; row++)
        {
            Complex<T> value = matrix[row, column];
            sum += value.Real * value.Real + value.Imaginary * value.Imaginary;
        }

        return sum;
    }

    static void Apply(ComplexMatrix<T> target, int column, int k, Complex<T>[] v, T vnorm)
    {
        Complex<T> dot = Complex<T>.Zero;
        for (int i = 0; i < v.Length; i++)
            dot += new Complex<T>(v[i].Real, -v[i].Imaginary) * target[k + i, column];
        dot *= new Complex<T>(T.CreateTruncating(2) / vnorm, T.Zero);
        for (int i = 0; i < v.Length; i++)
            target[k + i, column] -= dot * v[i];
    }

    static void ApplyRows(ComplexMatrix<T> target, int column, int k, Complex<T>[] v, T vnorm)
    {
        // Q := Q H, applied to columns of Q. The reflector is Hermitian, so the same update applies to Q from the right
        // when the reflector vector is conjugated in the inner product against the row.
        Complex<T> dot = Complex<T>.Zero;
        for (int i = 0; i < v.Length; i++)
            dot += target[column, k + i] * v[i];
        dot *= new Complex<T>(T.CreateTruncating(2) / vnorm, T.Zero);
        for (int i = 0; i < v.Length; i++)
            target[column, k + i] -= dot * new Complex<T>(v[i].Real, -v[i].Imaginary);
    }
}

/// <summary>Single-precision complex matrix. The type is <see cref="ComplexMatrix{T}"/> of <see cref="float"/>.</summary>
public sealed class ComplexMatrixFp32 : ComplexMatrix<float>
{
    /// <summary>Creates a zero matrix.</summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    public ComplexMatrixFp32(int rows, int columns) : base(rows, columns)
    {
    }

    /// <summary>Copies a rectangular array of complex entries.</summary>
    /// <param name="values">Source entries. The first index is the row.</param>
    public ComplexMatrixFp32(Complex<float>[,] values) : base(values)
    {
    }
}

/// <summary>Double-precision complex matrix. The type is <see cref="ComplexMatrix{T}"/> of <see cref="double"/>.</summary>
public sealed class ComplexMatrixFp64 : ComplexMatrix<double>
{
    /// <summary>Creates a zero matrix.</summary>
    /// <param name="rows">Number of rows. The value must be positive.</param>
    /// <param name="columns">Number of columns. The value must be positive.</param>
    public ComplexMatrixFp64(int rows, int columns) : base(rows, columns)
    {
    }

    /// <summary>Copies a rectangular array of complex entries.</summary>
    /// <param name="values">Source entries. The first index is the row.</param>
    public ComplexMatrixFp64(Complex<double>[,] values) : base(values)
    {
    }

    /// <summary>Copies a generic double-precision complex matrix.</summary>
    /// <param name="source">Matrix to copy.</param>
    public ComplexMatrixFp64(ComplexMatrix<double> source) : base(source)
    {
    }
}

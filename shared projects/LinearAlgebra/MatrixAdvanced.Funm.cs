using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

public static partial class MatrixAdvanced
{
    internal static Matrix<T> ApplyFunm<T>(Matrix<T> matrix, Func<T, T> function, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var complex = ApplyFunmComplex(matrix, value => new Complex<T>(function(value.Real), T.Zero), context, function);
        return complex.Real;
    }

    /// <summary>
    /// Evaluates a complex-valued scalar function of a square matrix by the block Parlett recurrence on the real Schur form.
    /// Nearby eigenvalues are merged into blocks of size at most 8.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="matrix">Square matrix.</param>
    /// <param name="function">Scalar function applied to the complex spectrum.</param>
    /// <param name="context">Execution policy for matrix products. Null uses the ambient context.</param>
    /// <returns>Real and imaginary parts of the matrix function.</returns>
    public static (Matrix<T> Real, Matrix<T> Imag) Funm<T>(Matrix<T> matrix, Func<Complex<T>, Complex<T>> function, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => ApplyFunmComplex(matrix, function, context, null);

    static (Matrix<T> Real, Matrix<T> Imag) ApplyFunmComplex<T>(Matrix<T> matrix, Func<Complex<T>, Complex<T>> function, ComputingContext? context, Func<T, T>? realFunction)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = matrix.Rows;
        if (n == 0)
            return (new Matrix<T>(0, 0), new Matrix<T>(0, 0));
        var schur = Schur(matrix, context);
        var blocks = MergeBlocks(schur.Form, IdentifyBlocks(schur.Form));
        var real = new Matrix<T>(n, n);
        var imag = new Matrix<T>(n, n);
        foreach (var block in blocks)
            EvaluateBlock(schur.Form, block, function, real, imag, realFunction, context);
        for (int distance = 1; distance < blocks.Count; distance++)
        {
            for (int left = 0; left + distance < blocks.Count; left++)
                ParlettBlock(schur.Form, blocks[left], blocks[left + distance], real, imag, context);
        }

        var ut = schur.U.Transpose();
        var outReal = Multiply(Multiply(schur.U, real, context), ut, context);
        var outImag = Multiply(Multiply(schur.U, imag, context), ut, context);
        return (outReal, outImag);
    }

    static List<(int Start, int Length)> IdentifyBlocks<T>(Matrix<T> form) where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int n = form.Rows;
        T tol = N<T>(1e-12) * FormScale(form);
        var blocks = new List<(int, int)>();
        for (int i = 0; i < n;)
        {
            if (i + 1 < n && T.Abs(form[i + 1, i]) > tol)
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

    static List<(int Start, int Length)> MergeBlocks<T>(Matrix<T> form, List<(int Start, int Length)> blocks)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T gap = N<T>(1e-2) * (T.One + FormScale(form));
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i + 1 < blocks.Count; i++)
            {
                var left = blocks[i];
                var right = blocks[i + 1];
                if (left.Length + right.Length > 8)
                    continue;
                if (!SpectraClose(form, left, right, gap))
                    continue;
                blocks[i] = (left.Start, left.Length + right.Length);
                blocks.RemoveAt(i + 1);
                changed = true;
                break;
            }
        }

        return blocks;
    }

    static bool SpectraClose<T>(Matrix<T> form, (int Start, int Length) left, (int Start, int Length) right, T gap)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var a = BlockSpectrum(form, left.Start, left.Length);
        var b = BlockSpectrum(form, right.Start, right.Length);
        foreach (var lambda in a)
        foreach (var mu in b)
        {
            T dr = lambda.Real - mu.Real;
            T di = lambda.Imaginary - mu.Imaginary;
            if (T.Sqrt(dr * dr + di * di) <= gap)
                return true;
        }

        return false;
    }

    static List<Complex<T>> BlockSpectrum<T>(Matrix<T> form, int start, int length) where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var values = new List<Complex<T>>();
        T tol = N<T>(1e-12) * FormScale(form);
        for (int i = 0; i < length;)
        {
            int row = start + i;
            if (i + 1 < length && T.Abs(form[row + 1, row]) > tol)
            {
                var pair = PairEigenvalues(form, row);
                values.Add(pair.First);
                values.Add(pair.Second);
                i += 2;
            }
            else
            {
                values.Add(new Complex<T>(form[row, row], T.Zero));
                i++;
            }
        }

        return values;
    }

    static (Complex<T> First, Complex<T> Second) PairEigenvalues<T>(Matrix<T> form, int i) where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T a = form[i, i], b = form[i, i + 1], c = form[i + 1, i], d = form[i + 1, i + 1];
        T trace = a + d;
        T det = a * d - b * c;
        T disc = trace * trace - N<T>(4) * det;
        T half = trace / N<T>(2);
        T root = T.Sqrt(T.Abs(disc)) / N<T>(2);
        return disc < T.Zero
            ? (new Complex<T>(half, root), new Complex<T>(half, -root))
            : (new Complex<T>(half + root, T.Zero), new Complex<T>(half - root, T.Zero));
    }

    static void EvaluateBlock<T>(Matrix<T> form, (int Start, int Length) block, Func<Complex<T>, Complex<T>> function, Matrix<T> real, Matrix<T> imag, Func<T, T>? realFunction, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int i = block.Start;
        if (block.Length == 1)
        {
            Complex<T> value = function(new Complex<T>(form[i, i], T.Zero));
            real[i, i] = value.Real;
            imag[i, i] = value.Imaginary;
            return;
        }

        if (block.Length == 2)
        {
            var pair = PairEigenvalues(form, i);
            T separation = T.Sqrt((pair.First.Real - pair.Second.Real) * (pair.First.Real - pair.Second.Real) + (pair.First.Imaginary - pair.Second.Imaginary) * (pair.First.Imaginary - pair.Second.Imaginary));
            if (separation > N<T>(1e-2) * (T.One + FormScale(form)))
            {
                MapPair(form, i, pair.First, pair.Second, function(pair.First), function(pair.Second), real, imag);
                return;
            }
        }

        EvaluateCluster(form, block, function, real, imag, realFunction, context);
    }

    static void MapPair<T>(Matrix<T> form, int i, Complex<T> lambda, Complex<T> other, Complex<T> f1, Complex<T> f2, Matrix<T> real, Matrix<T> imag)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T a = form[i, i], b = form[i, i + 1], c = form[i + 1, i], d = form[i + 1, i + 1];
        var v1 = NullVector(a, b, c, d, lambda);
        var v2 = NullVector(a, b, c, d, other);
        Complex<T> det = v1.Left * v2.Right - v2.Left * v1.Right;
        if (det.Magnitude < N<T>(1e-12))
            throw new InvalidOperationException("funm: a Schur block is too defective to evaluate.");
        Complex<T> i00 = v2.Right / det;
        Complex<T> i01 = -v2.Left / det;
        Complex<T> i10 = -v1.Right / det;
        Complex<T> i11 = v1.Left / det;
        Complex<T> d00 = f1 * i00;
        Complex<T> d01 = f1 * i01;
        Complex<T> d10 = f2 * i10;
        Complex<T> d11 = f2 * i11;
        Complex<T> m00 = v1.Left * d00 + v2.Left * d10;
        Complex<T> m01 = v1.Left * d01 + v2.Left * d11;
        Complex<T> m10 = v1.Right * d00 + v2.Right * d10;
        Complex<T> m11 = v1.Right * d01 + v2.Right * d11;
        real[i, i] = m00.Real;
        real[i, i + 1] = m01.Real;
        real[i + 1, i] = m10.Real;
        real[i + 1, i + 1] = m11.Real;
        imag[i, i] = m00.Imaginary;
        imag[i, i + 1] = m01.Imaginary;
        imag[i + 1, i] = m10.Imaginary;
        imag[i + 1, i + 1] = m11.Imaginary;
    }

    static (Complex<T> Left, Complex<T> Right) NullVector<T>(T a, T b, T c, T d, Complex<T> lambda)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> top = new Complex<T>(a, T.Zero) - lambda;
        Complex<T> right = new(b, T.Zero);
        Complex<T> bottom = new(c, T.Zero);
        Complex<T> low = new Complex<T>(d, T.Zero) - lambda;
        if (top.Magnitude + right.Magnitude >= bottom.Magnitude + low.Magnitude)
            return right.Magnitude >= top.Magnitude ? (right, -top) : (-right, top);
        return low.Magnitude >= bottom.Magnitude ? (low, -bottom) : (-low, bottom);
    }

    static void EvaluateCluster<T>(Matrix<T> form, (int Start, int Length) block, Func<Complex<T>, Complex<T>> function, Matrix<T> real, Matrix<T> imag, Func<T, T>? realFunction, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int start = block.Start;
        int p = block.Length;
        T tol = N<T>(1e-10) * FormScale(form);
        bool diagonal = true;
        for (int col = 0; col < p && diagonal; col++)
        for (int row = 0; row < p; row++)
        {
            if (row != col && T.Abs(form[start + row, start + col]) > tol)
                diagonal = false;
        }

        if (diagonal)
        {
            for (int k = 0; k < p; k++)
            {
                Complex<T> value = function(new Complex<T>(form[start + k, start + k], T.Zero));
                real[start + k, start + k] = value.Real;
                imag[start + k, start + k] = value.Imaginary;
            }

            return;
        }

        var cluster = new Matrix<T>(p, p);
        for (int col = 0; col < p; col++)
        for (int row = 0; row < p; row++)
            cluster[row, col] = form[start + row, start + col];
        bool estimated = realFunction is null
            ? TryTaylor(cluster, function, out var taylorReal, out var taylorImag)
            : TryRealTaylor(cluster, realFunction, out taylorReal, out taylorImag);
        if (estimated)
        {
            for (int col = 0; col < p; col++)
            for (int row = 0; row < p; row++)
            {
                real[start + row, start + col] = taylorReal[row, col];
                imag[start + row, start + col] = taylorImag[row, col];
            }

            return;
        }

        GeneralizedSchurResult<T> factored;
        try
        {
            factored = GeneralizedSchur(cluster, Matrix<T>.Eye(p), context);
        }
        catch (Exception)
        {
            throw new InvalidOperationException("funm: eigenvalues are too close for the Parlett recurrence.");
        }

        var vectors = new Complex<T>[p, p];
        var values = new Complex<T>[p];
        for (int col = 0; col < p; col++)
        {
            var diagonalS = new Complex<T>(factored.S[col, col], factored.SImag![col, col]);
            var diagonalT = new Complex<T>(factored.TForm[col, col], factored.TImag![col, col]);
            if (!T.IsFinite(diagonalS.Real) || !T.IsFinite(diagonalS.Imaginary))
                throw new InvalidOperationException("funm: eigenvalues are too close for the Parlett recurrence.");
            values[col] = diagonalT.Magnitude > N<T>(1e-30) ? diagonalS / diagonalT : diagonalS;
            var triangular = new Complex<T>[p];
            triangular[col] = Complex<T>.One;
            for (int row = col - 1; row >= 0; row--)
            {
                Complex<T> acc = Complex<T>.Zero;
                for (int k = row + 1; k <= col; k++)
                {
                    var sik = new Complex<T>(factored.S[row, k], factored.SImag[row, k]);
                    var tik = new Complex<T>(factored.TForm[row, k], factored.TImag[row, k]);
                    acc += (sik - values[col] * tik) * triangular[k];
                }

                var sii = new Complex<T>(factored.S[row, row], factored.SImag[row, row]);
                var tii = new Complex<T>(factored.TForm[row, row], factored.TImag[row, row]);
                var denom = sii - values[col] * tii;
                triangular[row] = denom.Magnitude > N<T>(1e-30) ? -acc / denom : Complex<T>.Zero;
            }

            for (int row = 0; row < p; row++)
            {
                Complex<T> acc = Complex<T>.Zero;
                for (int k = 0; k < p; k++)
                    acc += new Complex<T>(factored.Z[row, k], factored.ZImag![row, k]) * triangular[k];
                vectors[row, col] = acc;
            }
        }

        if (!InvertComplex(vectors, p, out var inverse))
            throw new InvalidOperationException("funm: eigenvalues are too close for the Parlett recurrence.");
        var mapped = new Complex<T>[p];
        for (int k = 0; k < p; k++)
            mapped[k] = function(values[k]);
        for (int col = 0; col < p; col++)
        for (int row = 0; row < p; row++)
        {
            Complex<T> acc = Complex<T>.Zero;
            for (int k = 0; k < p; k++)
                acc += vectors[row, k] * mapped[k] * inverse[k, col];
            real[start + row, start + col] = acc.Real;
            imag[start + row, start + col] = acc.Imaginary;
        }
    }

    static bool TryRealTaylor<T>(Matrix<T> cluster, Func<T, T> function, out T[,] real, out T[,] imag)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int p = cluster.Rows;
        real = new T[p, p];
        imag = new T[p, p];
        T center = T.Zero;
        for (int i = 0; i < p; i++)
            center += cluster[i, i];
        center /= N<T>(p);
        int terms = Math.Max(8, p + 4);
        T h = N<T>(1e-3);
        var coeff = new T[terms];
        coeff[0] = function(center);
        for (int k = 1; k < terms; k++)
        {
            T sum = T.Zero;
            T choose = T.One;
            for (int j = 0; j <= k; j++)
            {
                T sample = function(center + (N<T>(j) - N<T>(k) / N<T>(2)) * h);
                T sign = ((k - j) & 1) == 0 ? T.One : -T.One;
                sum += sign * choose * sample;
                if (j < k)
                    choose = choose * N<T>(k - j) / N<T>(j + 1);
            }

            T factorial = T.One;
            T power = T.One;
            for (int i = 1; i <= k; i++)
            {
                factorial *= N<T>(i);
                power *= h;
            }

            coeff[k] = sum / power / factorial;
        }

        var shifted = new T[p, p];
        var matrixPower = new T[p, p];
        for (int i = 0; i < p; i++)
        {
            matrixPower[i, i] = T.One;
            for (int j = 0; j < p; j++)
                shifted[i, j] = cluster[i, j] - (i == j ? center : T.Zero);
        }

        for (int k = 0; k < terms; k++)
        {
            for (int col = 0; col < p; col++)
            for (int row = 0; row < p; row++)
                real[row, col] += coeff[k] * matrixPower[row, col];
            var next = new T[p, p];
            for (int col = 0; col < p; col++)
            for (int row = 0; row < p; row++)
            {
                T sum = T.Zero;
                for (int mid = 0; mid < p; mid++)
                    sum += matrixPower[row, mid] * shifted[mid, col];
                next[row, col] = sum;
            }

            matrixPower = next;
        }

        for (int col = 0; col < p; col++)
        for (int row = 0; row < p; row++)
        {
            if (!T.IsFinite(real[row, col]))
                return false;
        }

        return true;
    }

    static bool TryTaylor<T>(Matrix<T> cluster, Func<Complex<T>, Complex<T>> function, out T[,] real, out T[,] imag)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int p = cluster.Rows;
        real = new T[p, p];
        imag = new T[p, p];
        T center = T.Zero;
        for (int i = 0; i < p; i++)
            center += cluster[i, i];
        center /= N<T>(p);
        T radius = N<T>(0.5);
        const int samples = 64;
        int terms = Math.Max(12, p + 8);
        var coeff = new Complex<T>[terms];
        for (int sample = 0; sample < samples; sample++)
        {
            T angle = N<T>(2 * Math.PI * sample / samples);
            var offset = new Complex<T>(radius * T.Cos(angle), radius * T.Sin(angle));
            Complex<T> value = function(new Complex<T>(center, T.Zero) + offset);
            if (!T.IsFinite(value.Real) || !T.IsFinite(value.Imaginary))
                return false;
            Complex<T> power = Complex<T>.One;
            for (int k = 0; k < terms; k++)
            {
                coeff[k] += value / power;
                power *= offset;
            }
        }

        for (int k = 0; k < terms; k++)
            coeff[k] /= N<T>(samples);

        var shifted = new Complex<T>[p, p];
        var matrixPower = new Complex<T>[p, p];
        var acc = new Complex<T>[p, p];
        for (int i = 0; i < p; i++)
        {
            matrixPower[i, i] = Complex<T>.One;
            for (int j = 0; j < p; j++)
                shifted[i, j] = new Complex<T>(cluster[i, j] - (i == j ? center : T.Zero), T.Zero);
        }

        for (int k = 0; k < terms; k++)
        {
            for (int col = 0; col < p; col++)
            for (int row = 0; row < p; row++)
                acc[row, col] += coeff[k] * matrixPower[row, col];
            var next = new Complex<T>[p, p];
            for (int col = 0; col < p; col++)
            for (int row = 0; row < p; row++)
            {
                Complex<T> sum = Complex<T>.Zero;
                for (int mid = 0; mid < p; mid++)
                    sum += matrixPower[row, mid] * shifted[mid, col];
                next[row, col] = sum;
            }

            matrixPower = next;
        }

        for (int col = 0; col < p; col++)
        for (int row = 0; row < p; row++)
        {
            real[row, col] = acc[row, col].Real;
            imag[row, col] = acc[row, col].Imaginary;
            if (!T.IsFinite(real[row, col]) || !T.IsFinite(imag[row, col]))
                return false;
        }

        return true;
    }

    static bool InvertComplex<T>(Complex<T>[,] matrix, int n, out Complex<T>[,] inverse)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        inverse = new Complex<T>[n, n];
        var work = new Complex<T>[n, n];
        for (int i = 0; i < n; i++)
        {
            inverse[i, i] = Complex<T>.One;
            for (int j = 0; j < n; j++)
                work[i, j] = matrix[i, j];
        }

        T scale = T.Zero;
        for (int i = 0; i < n; i++)
        for (int j = 0; j < n; j++)
            scale = T.Max(scale, work[i, j].Magnitude);
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            for (int row = k + 1; row < n; row++)
            {
                if (work[row, k].Magnitude > work[pivot, k].Magnitude)
                    pivot = row;
            }

            if (work[pivot, k].Magnitude <= N<T>(1e-8) * (T.One + scale))
                return false;
            if (pivot != k)
            {
                for (int col = 0; col < n; col++)
                {
                    (work[k, col], work[pivot, col]) = (work[pivot, col], work[k, col]);
                    (inverse[k, col], inverse[pivot, col]) = (inverse[pivot, col], inverse[k, col]);
                }
            }

            var diag = work[k, k];
            for (int row = k + 1; row < n; row++)
            {
                var factor = work[row, k] / diag;
                for (int col = k; col < n; col++)
                    work[row, col] -= factor * work[k, col];
                for (int col = 0; col < n; col++)
                    inverse[row, col] -= factor * inverse[k, col];
            }
        }

        for (int col = 0; col < n; col++)
        {
            for (int row = n - 1; row >= 0; row--)
            {
                Complex<T> acc = inverse[row, col];
                for (int k = row + 1; k < n; k++)
                    acc -= work[row, k] * inverse[k, col];
                inverse[row, col] = acc / work[row, row];
            }
        }

        return true;
    }

    static void ParlettBlock<T>(Matrix<T> form, (int Start, int Length) left, (int Start, int Length) right, Matrix<T> real, Matrix<T> imag, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        int p = left.Length;
        int q = right.Length;
        var rhsR = new Matrix<T>(p, q);
        var rhsI = new Matrix<T>(p, q);
        for (int col = 0; col < q; col++)
        for (int row = 0; row < p; row++)
        {
            T accR = T.Zero, accI = T.Zero;
            for (int k = 0; k < p; k++)
            {
                accR += real[left.Start + row, left.Start + k] * form[left.Start + k, right.Start + col];
                accI += imag[left.Start + row, left.Start + k] * form[left.Start + k, right.Start + col];
            }

            for (int k = 0; k < q; k++)
            {
                accR -= form[left.Start + row, right.Start + k] * real[right.Start + k, right.Start + col];
                accI -= form[left.Start + row, right.Start + k] * imag[right.Start + k, right.Start + col];
            }

            for (int mid = left.Start + p; mid < right.Start; mid++)
            {
                accR += real[left.Start + row, mid] * form[mid, right.Start + col] - form[left.Start + row, mid] * real[mid, right.Start + col];
                accI += imag[left.Start + row, mid] * form[mid, right.Start + col] - form[left.Start + row, mid] * imag[mid, right.Start + col];
            }

            rhsR[row, col] = accR;
            rhsI[row, col] = accI;
        }

        var a = new Matrix<T>(p, p);
        var b = new Matrix<T>(q, q);
        for (int col = 0; col < p; col++)
        for (int row = 0; row < p; row++)
            a[row, col] = form[left.Start + row, left.Start + col];
        for (int col = 0; col < q; col++)
        for (int row = 0; row < q; row++)
            b[row, col] = -form[right.Start + row, right.Start + col];
        try
        {
            var xr = Sylvester(a, b, rhsR, context);
            var xi = Sylvester(a, b, rhsI, context);
            for (int col = 0; col < q; col++)
            for (int row = 0; row < p; row++)
            {
                real[left.Start + row, right.Start + col] = xr[row, col];
                imag[left.Start + row, right.Start + col] = xi[row, col];
            }
        }
        catch (Exception)
        {
            throw new InvalidOperationException("funm: eigenvalues are too close for the Parlett recurrence.");
        }
    }

    static T FormScale<T>(Matrix<T> form) where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T scale = T.One;
        for (int i = 0; i < form.Rows; i++)
        for (int j = 0; j < form.Columns; j++)
            scale = T.Max(scale, T.Abs(form[i, j]));
        return scale;
    }
}

using System.Numerics;
using Vorcyc.Mathematics.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

public static partial class MatrixAdvanced
{
    static Matrix<T> Copy<T>(Matrix<T> source) where T : struct, IFloatingPointIeee754<T> => source.Clone();

    static T ColumnNormSquared<T>(Matrix<T> a, int column, int start) where T : struct, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = start; i < a.Rows; i++)
            sum += a[i, column] * a[i, column];
        return sum;
    }

    static void SwapColumns<T>(Matrix<T> a, int left, int right) where T : struct, IFloatingPointIeee754<T>
    {
        if (left == right) return;
        for (int i = 0; i < a.Rows; i++)
            (a[i, left], a[i, right]) = (a[i, right], a[i, left]);
    }

    static T Householder<T>(Matrix<T> a, int k, out T tau, out T[] v) where T : struct, IFloatingPointIeee754<T>
    {
        int m = a.Rows;
        v = new T[m - k];
        T norm = T.Zero;
        for (int i = k; i < m; i++)
        {
            v[i - k] = a[i, k];
            norm += v[i - k] * v[i - k];
        }

        norm = T.Sqrt(norm);
        T alpha = v[0];
        T beta = alpha >= T.Zero ? -norm : norm;
        v[0] -= beta;
        T vnorm = T.Zero;
        for (int i = 0; i < v.Length; i++)
            vnorm += v[i] * v[i];
        tau = vnorm <= T.Epsilon ? T.Zero : N<T>(2) / vnorm;
        for (int i = k + 1; i < m; i++)
            a[i, k] = v[i - k];
        return beta;
    }

    static void ApplyReflector<T>(Matrix<T> a, int column, int k, T[] v, T tau) where T : struct, IFloatingPointIeee754<T>
    {
        if (tau == T.Zero) return;
        T dot = T.Zero;
        for (int i = 0; i < v.Length; i++)
            dot += v[i] * a[k + i, column];
        dot *= tau;
        for (int i = 0; i < v.Length; i++)
            a[k + i, column] -= dot * v[i];
    }

    static T ComplexColumnNorm<T>(Complex<T>[,] a, int column, int start)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T sum = T.Zero;
        for (int i = start; i < a.GetLength(0); i++)
            sum += a[i, column].Real * a[i, column].Real + a[i, column].Imaginary * a[i, column].Imaginary;
        return T.Sqrt(sum);
    }

    static void ApplyComplexReflector<T>(Complex<T>[,] a, int column, int k, Complex<T>[] v, T vnorm)
        where T : struct, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        Complex<T> dot = Complex<T>.Zero;
        for (int i = 0; i < v.Length; i++)
        {
            var conj = new Complex<T>(v[i].Real, -v[i].Imaginary);
            dot += conj * a[k + i, column];
        }

        dot = dot * (N<T>(2) / vnorm);
        for (int i = 0; i < v.Length; i++)
            a[k + i, column] -= dot * v[i];
    }

    static T[][] ToJagged<T>(Matrix<T> matrix) where T : struct, IFloatingPointIeee754<T>
    {
        var h = new T[matrix.Rows][];
        for (int i = 0; i < matrix.Rows; i++)
        {
            h[i] = new T[matrix.Columns];
            for (int j = 0; j < matrix.Columns; j++)
                h[i][j] = matrix[i, j];
        }

        return h;
    }

    static T[][] IdentityJagged<T>(int n) where T : struct, IFloatingPointIeee754<T>
    {
        var v = new T[n][];
        for (int i = 0; i < n; i++)
        {
            v[i] = new T[n];
            v[i][i] = T.One;
        }

        return v;
    }

    static Matrix<T> FromJagged<T>(T[][] data) where T : struct, IFloatingPointIeee754<T>
    {
        var m = new Matrix<T>(data.Length, data[0].Length);
        for (int i = 0; i < data.Length; i++)
            for (int j = 0; j < data[i].Length; j++)
                m[i, j] = data[i][j];
        return m;
    }

    static T SchurTolerance<T>(T[][] h, int n) where T : struct, IFloatingPointIeee754<T>
    {
        T norm = T.Zero;
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                norm += T.Abs(h[i][j]);
        return T.Epsilon * (norm + T.One) * N<T>(32);
    }

    static bool IsComplexBlock<T>(T[][] h, int i, int n) where T : struct, IFloatingPointIeee754<T>
    {
        _ = n;
        return i + 1 < n && T.Abs(h[i + 1][i]) > T.Epsilon;
    }

    static void Orthes<T>(T[][] h, T[][] v, int n, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        int high = n - 1;
        var ort = new T[n];
        for (int m = 1; m <= high - 1; m++)
        {
            T scale = T.Zero;
            for (int i = m; i <= high; i++)
                scale += T.Abs(h[i][m - 1]);
            if (scale == T.Zero)
                continue;
            T hh = T.Zero;
            for (int i = high; i >= m; i--)
            {
                ort[i] = h[i][m - 1] / scale;
                hh += ort[i] * ort[i];
            }

            T g = T.Sqrt(hh);
            if (ort[m] > T.Zero)
                g = -g;
            hh -= ort[m] * g;
            ort[m] -= g;
            T columnScale = hh;
            ComputingContextExecution.ForEach(context, m, n, j =>
            {
                T f = T.Zero;
                for (int i = high; i >= m; i--)
                    f += ort[i] * h[i][j];
                f /= columnScale;
                for (int i = m; i <= high; i++)
                    h[i][j] -= f * ort[i];
            }, workPerItem: high - m + 1);

            ComputingContextExecution.ForEach(context, 0, high + 1, i =>
            {
                T f = T.Zero;
                for (int j = high; j >= m; j--)
                    f += ort[j] * h[i][j];
                f /= columnScale;
                for (int j = m; j <= high; j++)
                    h[i][j] -= f * ort[j];
            }, workPerItem: high - m + 1);

            ort[m] = scale * ort[m];
            h[m][m - 1] = scale * g;
        }

        for (int m = high - 1; m >= 1; m--)
        {
            if (h[m][m - 1] == T.Zero)
                continue;
            for (int i = m + 1; i <= high; i++)
                ort[i] = h[i][m - 1];
            ComputingContextExecution.ForEach(context, m, high + 1, j =>
            {
                T g = T.Zero;
                for (int i = m; i <= high; i++)
                    g += ort[i] * v[i][j];
                T denom = ort[m] * h[m][m - 1];
                if (denom == T.Zero)
                    return;
                g /= denom;
                for (int i = m; i <= high; i++)
                    v[i][j] += g * ort[i];
            }, workPerItem: high - m + 1);
        }
    }

    static void Hqr2<T>(T[][] h, T[][] vv, int nn, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        int n = nn - 1;
        T eps = T.Epsilon;
        T exshift = T.Zero;
        T p = T.Zero, q = T.Zero, r = T.Zero, s = T.Zero, z = T.Zero, w, x, y;
        T norm = T.Zero;
        for (int i = 0; i < nn; i++)
            for (int j = Math.Max(i - 1, 0); j < nn; j++)
                norm += T.Abs(h[i][j]);

        int iter = 0;
        int guard = 0;
        while (n >= 0)
        {
            if (++guard > 60 * nn * nn + 40)
            {
                for (int i = 0; i <= n; i++)
                    h[i][i] += exshift;
                break;
            }

            int l = n;
            while (l > 0)
            {
                s = T.Abs(h[l - 1][l - 1]) + T.Abs(h[l][l]);
                if (s == T.Zero)
                    s = norm;
                if (T.Abs(h[l][l - 1]) < eps * s)
                    break;
                l--;
            }

            if (l == n)
            {
                h[n][n] += exshift;
                n--;
                iter = 0;
            }
            else if (l == n - 1)
            {
                w = h[n][n - 1] * h[n - 1][n];
                p = (h[n - 1][n - 1] - h[n][n]) / N<T>(2);
                q = p * p + w;
                z = T.Sqrt(T.Abs(q));
                h[n][n] += exshift;
                h[n - 1][n - 1] += exshift;
                x = h[n][n];
                if (q >= T.Zero)
                {
                    z = p >= T.Zero ? p + z : p - z;
                    x = h[n][n - 1];
                    s = T.Abs(x) + T.Abs(z);
                    if (s != T.Zero)
                    {
                        p = x / s;
                        q = z / s;
                        r = T.Sqrt(p * p + q * q);
                        p /= r;
                        q /= r;
                        T pairCosine = q;
                        T pairSine = p;
                        int pairEnd = n;
                        ComputingContextExecution.ForEach(context, n - 1, nn, j =>
                        {
                            T column = h[pairEnd - 1][j];
                            h[pairEnd - 1][j] = pairCosine * column + pairSine * h[pairEnd][j];
                            h[pairEnd][j] = pairCosine * h[pairEnd][j] - pairSine * column;
                        }, workPerItem: 1);

                        ComputingContextExecution.ForEach(context, 0, n + 1, i =>
                        {
                            T row = h[i][pairEnd - 1];
                            h[i][pairEnd - 1] = pairCosine * row + pairSine * h[i][pairEnd];
                            h[i][pairEnd] = pairCosine * h[i][pairEnd] - pairSine * row;
                        }, workPerItem: 1);

                        ComputingContextExecution.ForEach(context, 0, nn, i =>
                        {
                            T row = vv[i][pairEnd - 1];
                            vv[i][pairEnd - 1] = pairCosine * row + pairSine * vv[i][pairEnd];
                            vv[i][pairEnd] = pairCosine * vv[i][pairEnd] - pairSine * row;
                        }, workPerItem: 1);
                    }
                }

                n -= 2;
                iter = 0;
            }
            else
            {
                x = h[n][n];
                y = T.Zero;
                w = T.Zero;
                if (l < n)
                {
                    y = h[n - 1][n - 1];
                    w = h[n][n - 1] * h[n - 1][n];
                }

                if (iter == 10)
                {
                    exshift += x;
                    for (int i = 0; i <= n; i++)
                        h[i][i] -= x;
                    s = T.Abs(h[n][n - 1]) + (n - 1 > 0 ? T.Abs(h[n - 1][n - 2]) : T.Zero);
                    x = y = N<T>(0.75) * s;
                    w = N<T>(-0.4375) * s * s;
                }

                if (iter == 30)
                {
                    s = (y - x) / N<T>(2);
                    s = s * s + w;
                    if (s > T.Zero)
                    {
                        s = T.Sqrt(s);
                        if (y < x)
                            s = -s;
                        T denom = (y - x) / N<T>(2) + s;
                        if (denom != T.Zero)
                            s = x - w / denom;
                        for (int i = 0; i <= n; i++)
                            h[i][i] -= s;
                        exshift += s;
                        x = y = w = N<T>(0.964);
                    }
                }

                iter++;
                int m = n - 2;
                while (m >= l)
                {
                    z = h[m][m];
                    r = x - z;
                    s = y - z;
                    if (h[m + 1][m] == T.Zero)
                        break;
                    p = (r * s - w) / h[m + 1][m] + h[m][m + 1];
                    q = h[m + 1][m + 1] - z - r - s;
                    r = h[m + 2][m + 1];
                    s = T.Abs(p) + T.Abs(q) + T.Abs(r);
                    if (s == T.Zero)
                        break;
                    p /= s;
                    q /= s;
                    r /= s;
                    if (m == l)
                        break;
                    if (T.Abs(h[m][m - 1]) * (T.Abs(q) + T.Abs(r)) <
                        eps * (T.Abs(p) * (T.Abs(h[m - 1][m - 1]) + T.Abs(z) + T.Abs(h[m + 1][m + 1]))))
                        break;
                    m--;
                }

                for (int i = m + 2; i <= n; i++)
                {
                    h[i][i - 2] = T.Zero;
                    if (i > m + 2)
                        h[i][i - 3] = T.Zero;
                }

                for (int k = m; k <= n - 1; k++)
                {
                    bool notlast = k != n - 1;
                    if (k != m)
                    {
                        p = h[k][k - 1];
                        q = h[k + 1][k - 1];
                        r = notlast ? h[k + 2][k - 1] : T.Zero;
                        x = T.Abs(p) + T.Abs(q) + T.Abs(r);
                        if (x != T.Zero)
                        {
                            p /= x;
                            q /= x;
                            r /= x;
                        }
                    }
                    else
                    {
                        x = T.Abs(p) + T.Abs(q) + T.Abs(r);
                    }

                    if (x == T.Zero)
                        break;
                    s = T.Sqrt(p * p + q * q + r * r);
                    if (p < T.Zero)
                        s = -s;
                    if (s == T.Zero)
                        continue;
                    if (k != m)
                        h[k][k - 1] = -s * x;
                    else if (l != m)
                        h[k][k - 1] = -h[k][k - 1];
                    p += s;
                    x = p / s;
                    y = q / s;
                    z = r / s;
                    q /= p;
                    r /= p;
                    T stepX = x, stepY = y, stepZ = z, stepQ = q, stepR = r;
                    bool stepLast = notlast;
                    int stepK = k;
                    ComputingContextExecution.ForEach(context, k, nn, j =>
                    {
                        T value = h[stepK][j] + stepQ * h[stepK + 1][j];
                        if (stepLast)
                        {
                            value += stepR * h[stepK + 2][j];
                            h[stepK + 2][j] -= value * stepZ;
                        }

                        h[stepK][j] -= value * stepX;
                        h[stepK + 1][j] -= value * stepY;
                    }, workPerItem: 1);

                    ComputingContextExecution.ForEach(context, 0, Math.Min(n, k + 3) + 1, i =>
                    {
                        T value = stepX * h[i][stepK] + stepY * h[i][stepK + 1];
                        if (stepLast)
                        {
                            value += stepZ * h[i][stepK + 2];
                            h[i][stepK + 2] -= value * stepR;
                        }

                        h[i][stepK] -= value;
                        h[i][stepK + 1] -= value * stepQ;
                    }, workPerItem: 1);

                    ComputingContextExecution.ForEach(context, 0, nn, i =>
                    {
                        T value = stepX * vv[i][stepK] + stepY * vv[i][stepK + 1];
                        if (stepLast)
                        {
                            value += stepZ * vv[i][stepK + 2];
                            vv[i][stepK + 2] -= value * stepR;
                        }

                        vv[i][stepK] -= value;
                        vv[i][stepK + 1] -= value * stepQ;
                    }, workPerItem: 1);
                }
            }
        }
    }

    static bool IsSchurPair<T>(Matrix<T> form, int index)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (index + 1 >= form.Rows)
            return false;
        T machine = T.One;
        T half = T.CreateChecked(0.5);
        for (int step = 0; step < 2048; step++)
        {
            T next = machine * half;
            if (T.One + next == T.One)
                break;
            machine = next;
        }

        T scale = T.One + T.Abs(form[index, index]) + T.Abs(form[index + 1, index + 1]) + T.Abs(form[index, index + 1]);
        return T.Abs(form[index + 1, index]) > machine * scale * T.CreateChecked(128);
    }

    static List<(int Start, int Size)> SchurBlocks<T>(Matrix<T> form)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = form.Rows;
        var blocks = new List<(int Start, int Size)>();
        for (int i = 0; i < n;)
        {
            bool pair = IsSchurPair(form, i);
            blocks.Add((i, pair ? 2 : 1));
            i += pair ? 2 : 1;
        }

        return blocks;
    }

    static void SwapAdjacentSchurBlocks<T>(Matrix<T> t, Matrix<T> u, int start, int leftSize, int rightSize, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int p = leftSize, q = rightSize, m = p + q;
        int unknowns = p * q;
        var system = new T[unknowns, unknowns];
        var rhs = new T[unknowns];
        for (int column = 0; column < q; column++)
        {
            for (int row = 0; row < p; row++)
            {
                int equation = column * p + row;
                rhs[equation] = -t[start + row, start + p + column];
                for (int k = 0; k < p; k++)
                    system[equation, column * p + k] += t[start + row, start + k];
                for (int k = 0; k < q; k++)
                    system[equation, k * p + row] -= t[start + p + k, start + p + column];
            }
        }

        var solution = SolveSchurSwap(system, rhs);
        if (solution == null)
            return;

        var basis = new T[m, m];
        for (int column = 0; column < q; column++)
        {
            for (int row = 0; row < p; row++)
                basis[row, column] = solution[column * p + row];
            basis[p + column, column] = T.One;
        }

        int filled = Orthonormalize(basis, m, q);
        for (int candidate = 0; candidate < m && filled < m; candidate++)
        {
            for (int row = 0; row < m; row++)
                basis[row, filled] = row == candidate ? T.One : T.Zero;
            if (AcceptColumn(basis, m, filled))
                filled++;
        }

        int n = t.Rows;
        var rows = new T[n, m];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < m; column++)
            {
                T sum = T.Zero;
                for (int k = 0; k < m; k++)
                    sum += t[row, start + k] * basis[k, column];
                rows[row, column] = sum;
            }
        }, workPerItem: m * m);

        for (int row = 0; row < n; row++)
            for (int column = 0; column < m; column++)
                t[row, start + column] = rows[row, column];

        var columns = new T[m, n];
        ComputingContextExecution.ForEach(context, 0, m, row =>
        {
            for (int column = 0; column < n; column++)
            {
                T sum = T.Zero;
                for (int k = 0; k < m; k++)
                    sum += basis[k, row] * t[start + k, column];
                columns[row, column] = sum;
            }
        }, workPerItem: n * m);

        for (int row = 0; row < m; row++)
            for (int column = 0; column < n; column++)
                t[start + row, column] = columns[row, column];

        var vectors = new T[n, m];
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            for (int column = 0; column < m; column++)
            {
                T sum = T.Zero;
                for (int k = 0; k < m; k++)
                    sum += u[row, start + k] * basis[k, column];
                vectors[row, column] = sum;
            }
        }, workPerItem: m * m);

        for (int row = 0; row < n; row++)
            for (int column = 0; column < m; column++)
                u[row, start + column] = vectors[row, column];

        for (int row = start + q; row < start + m && row < n; row++)
        {
            if (row > 0)
                t[row, row - 1] = row == start + q ? t[row, row - 1] : t[row, row - 1];
        }
    }

    static T[]? SolveSchurSwap<T>(T[,] system, T[] rhs)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = rhs.Length;
        var a = (T[,])system.Clone();
        var b = (T[])rhs.Clone();
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T best = T.Abs(a[k, k]);
            for (int row = k + 1; row < n; row++)
            {
                T value = T.Abs(a[row, k]);
                if (value > best)
                {
                    best = value;
                    pivot = row;
                }
            }

            if (best <= T.Epsilon)
                return null;
            if (pivot != k)
            {
                for (int column = 0; column < n; column++)
                    (a[k, column], a[pivot, column]) = (a[pivot, column], a[k, column]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            for (int row = k + 1; row < n; row++)
            {
                T factor = a[row, k] / a[k, k];
                for (int column = k; column < n; column++)
                    a[row, column] -= factor * a[k, column];
                b[row] -= factor * b[k];
            }
        }

        var x = new T[n];
        for (int row = n - 1; row >= 0; row--)
        {
            T sum = b[row];
            for (int column = row + 1; column < n; column++)
                sum -= a[row, column] * x[column];
            x[row] = sum / a[row, row];
        }

        return x;
    }

    static int Orthonormalize<T>(T[,] basis, int rows, int columns)
        where T : struct, IFloatingPointIeee754<T>
    {
        int filled = 0;
        for (int column = 0; column < columns; column++)
        {
            if (column != filled)
            {
                for (int row = 0; row < rows; row++)
                    basis[row, filled] = basis[row, column];
            }

            if (AcceptColumn(basis, rows, filled))
                filled++;
        }

        return filled;
    }

    static bool AcceptColumn<T>(T[,] basis, int rows, int column)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (int previous = 0; previous < column; previous++)
        {
            T dot = T.Zero;
            for (int row = 0; row < rows; row++)
                dot += basis[row, previous] * basis[row, column];
            for (int row = 0; row < rows; row++)
                basis[row, column] -= dot * basis[row, previous];
        }

        T norm = T.Zero;
        for (int row = 0; row < rows; row++)
            norm += basis[row, column] * basis[row, column];
        norm = T.Sqrt(norm);
        if (norm <= T.Epsilon * T.CreateChecked(32))
            return false;
        for (int row = 0; row < rows; row++)
            basis[row, column] /= norm;
        return true;
    }

    static void SwapSchurBlocks<T>(Matrix<T> t, Matrix<T> u, int i, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
        => SwapAdjacentSchurBlocks(t, u, i, 1, 1, context);

    static void SwapQz<T>(Matrix<T> s, Matrix<T> t, Matrix<T> q, Matrix<T> z, int i, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        SwapSchurBlocks(s, q, i, context);
        int n = t.Rows;
        // Apply the same column swap pattern to T and Z using the current off-diagonal of T.
        T b = t[i, i + 1];
        T diff = t[i, i] - t[i + 1, i + 1];
        T denom = T.Sqrt(b * b + diff * diff);
        if (denom <= T.Epsilon)
            return;
        T cs = diff / denom;
        T sn = b / denom;
        ComputingContextExecution.ForEach(context, 0, n, r =>
        {
            T x = t[r, i];
            T y = t[r, i + 1];
            t[r, i] = cs * x + sn * y;
            t[r, i + 1] = -sn * x + cs * y;
            x = z[r, i];
            y = z[r, i + 1];
            z[r, i] = cs * x + sn * y;
            z[r, i + 1] = -sn * x + cs * y;
        }, workPerItem: 1);
    }

    static void SwapSymmetric<T>(Matrix<T> a, int i, int j) where T : struct, IFloatingPointIeee754<T>
    {
        if (i == j) return;
        int n = a.Rows;
        for (int k = 0; k < n; k++)
            (a[i, k], a[j, k]) = (a[j, k], a[i, k]);
        for (int k = 0; k < n; k++)
            (a[k, i], a[k, j]) = (a[k, j], a[k, i]);
    }

    static T MaxOff<T>(Matrix<T> a, int k) where T : struct, IFloatingPointIeee754<T>
    {
        T max = T.Zero;
        for (int i = k + 1; i < a.Rows; i++)
            max = T.Max(max, T.Abs(a[i, k]));
        return max == T.Zero ? T.One : max;
    }

    static T HouseholderColumn<T>(Matrix<T> a, int row, int column, out T tau, out T[] v)
        where T : struct, IFloatingPointIeee754<T>
    {
        int m = a.Rows;
        v = new T[m - row];
        T norm = T.Zero;
        for (int i = row; i < m; i++)
        {
            v[i - row] = a[i, column];
            norm += v[i - row] * v[i - row];
        }

        norm = T.Sqrt(norm);
        T beta = v[0] >= T.Zero ? -norm : norm;
        v[0] -= beta;
        T vnorm = T.Zero;
        for (int i = 0; i < v.Length; i++)
            vnorm += v[i] * v[i];
        tau = vnorm <= T.Epsilon ? T.Zero : N<T>(2) / vnorm;
        return beta;
    }

    static void ApplyHouseholderLeft<T>(Matrix<T> a, int row, int startColumn, T[] v, T tau, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (tau == T.Zero) return;
        ComputingContextExecution.ForEach(context, startColumn, a.Columns, j =>
        {
            T dot = T.Zero;
            for (int i = 0; i < v.Length; i++)
                dot += v[i] * a[row + i, j];
            dot *= tau;
            for (int i = 0; i < v.Length; i++)
                a[row + i, j] -= dot * v[i];
        }, workPerItem: v.Length);
    }

    static void ApplyHouseholderRightVectors<T>(Matrix<T> q, int row, T[] v, T tau, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (tau == T.Zero) return;
        ComputingContextExecution.ForEach(context, 0, q.Rows, i =>
        {
            T dot = T.Zero;
            for (int k = 0; k < v.Length; k++)
                dot += q[i, row + k] * v[k];
            dot *= tau;
            for (int k = 0; k < v.Length; k++)
                q[i, row + k] -= dot * v[k];
        }, workPerItem: v.Length);
    }

    static void Givens<T>(T a, T b, out T c, out T s) where T : struct, IFloatingPointIeee754<T>
    {
        if (b == T.Zero)
        {
            c = T.One;
            s = T.Zero;
            return;
        }

        T r = T.Sqrt(a * a + b * b);
        c = a / r;
        s = b / r;
    }

    static void ApplyGivensLeft<T>(Matrix<T> a, int i, int j, T c, T s, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        ComputingContextExecution.ForEach(context, 0, a.Columns, col =>
        {
            T x = a[i, col];
            T y = a[j, col];
            a[i, col] = c * x + s * y;
            a[j, col] = -s * x + c * y;
        }, workPerItem: 1);
    }

    static void ApplyGivensRight<T>(Matrix<T> a, int i, int j, T c, T s, ComputingContext? context = null) where T : struct, IFloatingPointIeee754<T>
    {
        ComputingContextExecution.ForEach(context, 0, a.Rows, row =>
        {
            T x = a[row, i];
            T y = a[row, j];
            a[row, i] = c * x + s * y;
            a[row, j] = -s * x + c * y;
        }, workPerItem: 1);
    }

    internal static T[] MatVec<T>(Matrix<T> a, T[] x, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var y = new T[a.Rows];
        a.Multiply(x, y, context);
        return y;
    }

    internal static T Dot<T>(T[] a, T[] b) where T : struct, IFloatingPointIeee754<T>
        => VectorSpan.Dot_Simd(a, b);

    internal static T Norm2<T>(T[] a) where T : struct, IFloatingPointIeee754<T>
        => T.Sqrt(VectorSpan.Dot_Simd(a, a));

    internal static Matrix<T> Multiply<T>(Matrix<T> a, Matrix<T> b, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => Matrix<T>.Multiply(a, b, context);
}

using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

public static partial class MatrixAdvanced
{
    static (Matrix<T> L, Matrix<T> U) ThresholdLu<T>(Matrix<T> matrix, T dropTolerance, bool modified, bool pivot, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var rows = new Dictionary<int, T>[n];
        var origin = new int[n];
        var rowNorm = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            rows[i] = [];
            origin[i] = i;
            T sum = T.Zero;
            for (int j = 0; j < n; j++)
            {
                if (matrix[i, j] == T.Zero)
                    continue;
                rows[i][j] = matrix[i, j];
                sum += matrix[i, j] * matrix[i, j];
            }

            rowNorm[i] = T.Sqrt(sum);
        }, workPerItem: n);

        bool threshold = dropTolerance > T.Zero;
        for (int i = 0; i < n; i++)
        {
            if (pivot)
            {
                int best = i;
                T bestAbs = rows[i].TryGetValue(i, out T current) ? T.Abs(current) : T.Zero;
                for (int candidate = i + 1; candidate < n; candidate++)
                {
                    if (!rows[candidate].TryGetValue(i, out T entry))
                        continue;
                    if (T.Abs(entry) > bestAbs)
                    {
                        best = candidate;
                        bestAbs = T.Abs(entry);
                    }
                }

                if (best != i)
                {
                    (rows[i], rows[best]) = (rows[best], rows[i]);
                    (origin[i], origin[best]) = (origin[best], origin[i]);
                    (rowNorm[i], rowNorm[best]) = (rowNorm[best], rowNorm[i]);
                }
            }

            var row = rows[i];
            var pivots = row.Keys.Where(column => column < i).OrderBy(column => column).ToArray();
            foreach (int k in pivots)
            {
                if (!rows[k].TryGetValue(k, out T diag) || diag == T.Zero)
                    throw new InvalidOperationException("ilu encountered a zero pivot.");
                T lik = row[k] / diag;
                if (threshold && T.Abs(lik) <= dropTolerance * (T.One + rowNorm[i]))
                {
                    row.Remove(k);
                    continue;
                }

                row[k] = lik;
                foreach (var entry in rows[k].ToArray())
                {
                    if (entry.Key <= k)
                        continue;
                    if (!threshold && !row.ContainsKey(entry.Key))
                        continue;
                    T updated = row.GetValueOrDefault(entry.Key) - lik * entry.Value;
                    if (updated == T.Zero)
                        row.Remove(entry.Key);
                    else
                        row[entry.Key] = updated;
                }
            }

            if (threshold)
            {
                foreach (int key in row.Keys.ToArray())
                {
                    if (key != i && T.Abs(row[key]) <= dropTolerance * (T.One + rowNorm[i]))
                        row.Remove(key);
                }
            }

            if (!row.TryGetValue(i, out T pivotValue) || T.Abs(pivotValue) <= N<T>(1e-14) * (T.One + rowNorm[i]))
            {
                if (!threshold)
                    throw new InvalidOperationException("ilu encountered a zero pivot.");
                T replacement = T.Max(dropTolerance, N<T>(1e-12)) * (T.One + rowNorm[i]);
                row[i] = pivotValue < T.Zero && pivotValue != T.Zero ? -replacement : replacement;
            }
        }

        var l = Matrix<T>.Eye(n);
        var u = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, row =>
        {
            foreach (var entry in rows[row])
            {
                if (entry.Key < row)
                    l[row, entry.Key] = entry.Value;
                else
                    u[row, entry.Key] = entry.Value;
            }
        }, workPerItem: n);

        if (modified)
            MatchLuRowSums(l, u, matrix, origin, context);
        if (pivot)
        {
            var permutedL = new Matrix<T>(n, n);
            var permutedU = new Matrix<T>(n, n);
            ComputingContextExecution.ForEach(context, 0, n, i =>
            {
                for (int j = 0; j < n; j++)
                {
                    permutedL[origin[i], j] = l[i, j];
                    permutedU[origin[i], j] = u[i, j];
                }
            }, workPerItem: n);

            return (permutedL, permutedU);
        }

        return (l, u);
    }

    static void MatchLuRowSums<T>(Matrix<T> lower, Matrix<T> upper, Matrix<T> matrix, int[] origin, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var target = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            int source = origin[i];
            for (int j = 0; j < n; j++)
                target[i] += matrix[source, j];
        }, workPerItem: n);

        var ones = new T[n];
        Array.Fill(ones, T.One);
        var product = lower.Multiply(upper.Multiply(ones, context), context);
        var residual = new T[n];
        for (int i = 0; i < n; i++)
            residual[i] = target[i] - product[i];
        for (int j = 0; j < n; j++)
        {
            for (int i = j + 1; i < n; i++)
                residual[i] -= lower[i, j] * residual[j];
        }

        for (int i = 0; i < n; i++)
            upper[i, i] += residual[i];
    }

    static Matrix<T> ThresholdCholesky<T>(Matrix<T> matrix, T dropTolerance, bool modified, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var lower = new Dictionary<int, T>[n];
        var columnNorm = new T[n];
        bool threshold = dropTolerance > T.Zero;
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            lower[col] = [];
            T sum = T.Zero;
            for (int row = col; row < n; row++)
            {
                if (matrix[row, col] == T.Zero && row != col)
                    continue;
                lower[col][row] = matrix[row, col];
                sum += matrix[row, col] * matrix[row, col];
            }

            columnNorm[col] = T.Sqrt(sum);
        }, workPerItem: n);

        for (int k = 0; k < n; k++)
        {
            if (!lower[k].TryGetValue(k, out T diag) || !(diag > T.Zero))
                throw new InvalidOperationException("ichol requires a symmetric positive definite matrix; a pivot was not positive.");
            T root = T.Sqrt(diag);
            lower[k][k] = root;
            int[] columnKeys = lower[k].Keys.Where(row => row > k).OrderBy(row => row).ToArray();
            foreach (int i in columnKeys)
            {
                T lik = lower[k][i] / root;
                if (threshold && T.Abs(lik) <= dropTolerance * (T.One + columnNorm[k]))
                {
                    lower[k].Remove(i);
                    continue;
                }

                lower[k][i] = lik;
            }

            int pivotColumn = k;
            bool drop = threshold;
            ComputingContextExecution.ForEach(context, 0, columnKeys.Length, a =>
            {
                int i = columnKeys[a];
                if (!lower[pivotColumn].TryGetValue(i, out T lik))
                    return;
                for (int b = a; b < columnKeys.Length; b++)
                {
                    int j = columnKeys[b];
                    if (!lower[pivotColumn].ContainsKey(j))
                        continue;
                    if (!drop && !lower[i].ContainsKey(j))
                        continue;
                    T updated = lower[i].GetValueOrDefault(j) - lik * lower[pivotColumn][j];
                    if (updated == T.Zero)
                        lower[i].Remove(j);
                    else
                        lower[i][j] = updated;
                }
            }, workPerItem: columnKeys.Length);
        }

        var factor = new Matrix<T>(n, n);
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            foreach (var entry in lower[col])
                factor[entry.Key, col] = entry.Value;
        }, workPerItem: n);

        if (modified)
            MatchCholRowSums(factor, matrix, context);
        return factor;
    }

    static void MatchCholRowSums<T>(Matrix<T> lower, Matrix<T> matrix, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int n = matrix.Rows;
        var target = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                target[i] += matrix[i, j];
        }, workPerItem: n);
        var columnSum = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, col =>
        {
            for (int row = 0; row < n; row++)
                columnSum[col] += lower[row, col];
        }, workPerItem: n);
        var product = lower.Multiply(columnSum, context);
        var residual = new T[n];
        for (int i = 0; i < n; i++)
            residual[i] = target[i] - product[i];
        for (int j = 0; j < n; j++)
        {
            T diag = lower[j, j] + columnSum[j];
            if (T.Abs(diag) <= N<T>(1e-14))
                return;
            residual[j] /= diag;
            for (int i = j + 1; i < n; i++)
                residual[i] -= lower[i, j] * residual[j];
        }

        for (int i = 0; i < n; i++)
        {
            if (lower[i, i] + residual[i] <= N<T>(1e-12))
                continue;
            lower[i, i] += residual[i];
        }
    }
}

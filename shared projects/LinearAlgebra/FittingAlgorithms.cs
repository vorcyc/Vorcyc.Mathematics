using System.Numerics;

namespace Vorcyc.Mathematics.LinearAlgebra;

/// <summary>Total least squares, isotonic regression, and dynamic time warping.</summary>
public static class FittingAlgorithms
{
    /// <summary>
    /// Solves A x ≈ b in the total-least-squares sense from the smallest right singular vector of [A b].
    /// </summary>
    public static T[] TotalLeastSquares<T>(Matrix<T> design, T[] observations, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (observations.Length != design.Rows)
            throw new ArgumentException("The observation count must match the design rows.", nameof(observations));
        if (design.Rows < design.Columns + 1)
            throw new ArgumentException("Total least squares needs at least one more row than the number of unknowns.", nameof(design));
        var augmented = new Matrix<T>(design.Rows, design.Columns + 1);
        for (int row = 0; row < design.Rows; row++)
        {
            for (int column = 0; column < design.Columns; column++)
                augmented[row, column] = design[row, column];
            augmented[row, design.Columns] = observations[row];
        }

        var svd = MatrixDecomposition.SingularValueDecomposition(augmented, tolerance: null, context);
        int last = svd.VT.Rows - 1;
        T tail = svd.VT[last, design.Columns];
        if (T.Abs(tail) <= N<T>(1e-12))
            throw new InvalidOperationException("The total-least-squares problem has no finite solution.");
        var solution = new T[design.Columns];
        for (int column = 0; column < solution.Length; column++)
            solution[column] = -svd.VT[last, column] / tail;
        return solution;
    }

    /// <summary>Returns the nondecreasing sequence closest to <paramref name="values"/> in squared error.</summary>
    public static T[] Isotonic<T>(T[] values)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int count = values.Length;
        var level = new T[count];
        var weight = new int[count];
        int blocks = 0;
        for (int index = 0; index < count; index++)
        {
            level[blocks] = values[index];
            weight[blocks] = 1;
            blocks++;
            while (blocks > 1 && level[blocks - 2] > level[blocks - 1])
            {
                int merged = weight[blocks - 2] + weight[blocks - 1];
                level[blocks - 2] = (level[blocks - 2] * N<T>(weight[blocks - 2]) + level[blocks - 1] * N<T>(weight[blocks - 1])) / N<T>(merged);
                weight[blocks - 2] = merged;
                blocks--;
            }
        }

        var result = new T[count];
        int cursor = 0;
        for (int block = 0; block < blocks; block++)
        {
            for (int copy = 0; copy < weight[block]; copy++)
                result[cursor++] = level[block];
        }

        return result;
    }

    /// <summary>
    /// Aligns two series. The local cost is the squared difference. A radius limits the Sakoe–Chiba band.
    /// </summary>
    public static (T Distance, (int Left, int Right)[] Path) DynamicTimeWarping<T>(T[] left, T[] right, int? radius = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (left.Length == 0 || right.Length == 0)
            throw new ArgumentException("Both series must contain a sample.");
        int rows = left.Length;
        int columns = right.Length;
        var cost = new T[rows, columns];
        var step = new byte[rows, columns];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                if (radius is int band && Math.Abs(row - column) > band)
                {
                    cost[row, column] = T.PositiveInfinity;
                    continue;
                }

                T local = left[row] - right[column];
                local *= local;
                T best = T.PositiveInfinity;
                byte origin = 0;
                if (row > 0 && column > 0 && cost[row - 1, column - 1] < best)
                {
                    best = cost[row - 1, column - 1];
                    origin = 1;
                }

                if (row > 0 && cost[row - 1, column] < best)
                {
                    best = cost[row - 1, column];
                    origin = 2;
                }

                if (column > 0 && cost[row, column - 1] < best)
                {
                    best = cost[row, column - 1];
                    origin = 3;
                }

                if (row == 0 && column == 0)
                {
                    best = T.Zero;
                    origin = 0;
                }

                cost[row, column] = local + (T.IsPositiveInfinity(best) ? T.Zero : best);
                step[row, column] = origin;
            }
        }

        if (T.IsPositiveInfinity(cost[rows - 1, columns - 1]))
            throw new InvalidOperationException("The Sakoe–Chiba band does not connect the two series.");
        var reversed = new List<(int Left, int Right)>();
        int r = rows - 1;
        int c = columns - 1;
        reversed.Add((r, c));
        while (r > 0 || c > 0)
        {
            switch (step[r, c])
            {
                case 1:
                    r--;
                    c--;
                    break;
                case 2:
                    r--;
                    break;
                case 3:
                    c--;
                    break;
                default:
                    throw new InvalidOperationException("The warping path is broken.");
            }

            reversed.Add((r, c));
        }

        reversed.Reverse();
        return (cost[rows - 1, columns - 1], reversed.ToArray());
    }

    static TValue N<TValue>(double value) where TValue : INumberBase<TValue> => TValue.CreateTruncating(value);
}

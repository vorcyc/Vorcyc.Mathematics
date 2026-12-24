using System.Numerics;

namespace Vorcyc.Mathematics.Numerics;

internal static partial class DenseLinearAlgebra
{
    public static float[] Solve(float[,] matrix, float[] rightHandSide)
        => Solve<float>(matrix, rightHandSide);

    public static T[] Solve<T>(T[,] matrix, T[] rightHandSide)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int n = rightHandSide.Length;
        if (matrix.GetLength(0) != n || matrix.GetLength(1) != n)
            throw new ArgumentException("Matrix dimension does not match the right-hand side.");

        var a = (T[,])matrix.Clone();
        var b = (T[])rightHandSide.Clone();
        T tiny = T.CreateTruncating(1e-14);

        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            T max = T.Abs(a[k, k]);
            for (int i = k + 1; i < n; i++)
            {
                T value = T.Abs(a[i, k]);
                if (value > max)
                {
                    max = value;
                    pivot = i;
                }
            }

            if (max < tiny)
                throw new InvalidOperationException("The linear system is singular.");

            if (pivot != k)
            {
                for (int j = k; j < n; j++)
                    (a[k, j], a[pivot, j]) = (a[pivot, j], a[k, j]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            T diagonal = a[k, k];
            for (int i = k + 1; i < n; i++)
            {
                T factor = a[i, k] / diagonal;
                a[i, k] = T.Zero;
                for (int j = k + 1; j < n; j++)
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
            x[i] = sum / a[i, i];
        }

        return x;
    }

    public static float[] LeastSquares(float[,] design, float[] observations)
        => LeastSquares<float>(design, observations);

    public static T[] LeastSquares<T>(T[,] design, T[] observations)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int rows = design.GetLength(0);
        int cols = design.GetLength(1);
        var normal = new T[cols, cols];
        var rhs = new T[cols];
        for (int j = 0; j < cols; j++)
        {
            for (int i = 0; i < rows; i++)
                rhs[j] += design[i, j] * observations[i];
            for (int k = j; k < cols; k++)
            {
                T sum = T.Zero;
                for (int i = 0; i < rows; i++)
                    sum += design[i, j] * design[i, k];
                normal[j, k] = sum;
                normal[k, j] = sum;
            }
        }

        T ridge = T.CreateTruncating(1e-10);
        for (int j = 0; j < cols; j++)
            normal[j, j] += ridge * (T.One + T.Abs(normal[j, j]));
        return Solve(normal, rhs);
    }

    public static T[,] Multiply<T>(T[,] left, T[,] right)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new T[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int k = 0; k < inner; k++)
            {
                T lik = left[i, k];
                for (int j = 0; j < cols; j++)
                    result[i, j] += lik * right[k, j];
            }
        }

        return result;
    }

    public static T Dot<T>(T[] left, T[] right)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        T sum = T.Zero;
        for (int i = 0; i < left.Length; i++)
            sum += left[i] * right[i];
        return sum;
    }
}

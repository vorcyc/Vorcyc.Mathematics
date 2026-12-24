using Vorcyc.Mathematics.Extensions.Cuda;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Cuda_example;

/// <summary>
/// 1024×1024 才是这条稠密乘的使用规模，元素取很小的整数，乘积仍落在 float 里。
/// LU 用对角占优的 512 元方程组，解事先由 A x 算出。Half 矩阵乘在进入设备前抛出，示例捕获后仍返回 0。
/// </summary>
internal static class LinearDemo
{
    public static int Run()
    {
        Console.WriteLine("--- CUDA 稠密线性代数 ---");
        if (!Example.Ready("linear"))
            return 0;

        const int n = 1024;
        var leftMatrix = new MatrixFp32(n);
        var rightMatrix = new MatrixFp32(n);
        var left = new float[n * n];
        var right = new float[n * n];
        for (int row = 0; row < n; row++)
        {
            Span<float> leftRow = leftMatrix.GetRow(row);
            Span<float> rightRow = rightMatrix.GetRow(row);
            for (int column = 0; column < n; column++)
            {
                leftRow[column] = ((row + column) % 5) - 2;
                rightRow[column] = ((3 * row + column) % 5) - 2;
            }

            leftRow.CopyTo(left.AsSpan(row * n, n));
            rightRow.CopyTo(right.AsSpan(row * n, n));
        }

        var gpuProduct = new float[n * n];
        using var a = new CudaBuffer<float>(left.Length);
        using var b = new CudaBuffer<float>(right.Length);
        using var c = new CudaBuffer<float>(gpuProduct.Length);
        a.Upload(left);
        b.Upload(right);
        CudaLinear.Multiply(a, b, c, rows: n, depth: n, columns: n);
        c.Download(gpuProduct);
        MatrixFp32 cpuProduct = MatrixFp32.Multiply(leftMatrix, rightMatrix);
        double productError = 0;
        for (int row = 0; row < n; row++)
            productError = Math.Max(productError, Example.MaxAbs(gpuProduct.AsSpan(row * n, n), cpuProduct.GetRow(row)));
        Console.WriteLine($"{n}×{n} 乘 {n}×{n}: 最大差 {productError:E3}");

        var transposed = new float[left.Length];
        var transposeExpected = new float[left.Length];
        for (int row = 0; row < n; row++)
        {
            for (int column = 0; column < n; column++)
                transposeExpected[column * n + row] = left[row * n + column];
        }

        using var transposeSource = new CudaBuffer<float>(left.Length);
        using var transposeDestination = new CudaBuffer<float>(left.Length);
        transposeSource.Upload(left);
        CudaLinear.Transpose(transposeSource, transposeDestination, rows: n, columns: n);
        transposeDestination.Download(transposed);
        Example.Diff($"{n}×{n} 转置", transposed, transposeExpected);

        const int order = 512;
        var coefficients = new double[order * order];
        var known = new double[order];
        var rhs = new double[order];
        var dense = new double[order, order];
        for (int row = 0; row < order; row++)
        {
            known[row] = 1 + (row % 7);
            for (int column = 0; column < order; column++)
            {
                double value = row == column ? order : ((row + column) % 3) * 0.01;
                coefficients[row * order + column] = value;
                dense[row, column] = value;
            }
        }

        for (int row = 0; row < order; row++)
        {
            double sum = 0;
            for (int column = 0; column < order; column++)
                sum += coefficients[row * order + column] * known[column];
            rhs[row] = sum;
        }

        var solution = new double[order];
        using var matrix = new CudaBuffer<double>(coefficients.Length);
        using var pivot = new CudaBuffer<int>(order);
        using var rhsBuffer = new CudaBuffer<double>(rhs.Length);
        using var answer = new CudaBuffer<double>(rhs.Length);
        matrix.Upload(coefficients);
        rhsBuffer.Upload(rhs);
        CudaLinear.LuFactor(matrix, pivot, order);
        CudaLinear.LuSolve(matrix, pivot, rhsBuffer, answer, order, columns: 1);
        answer.Download(solution);

        double[] cpu = LinearEquationSolver.GaussianEliminationSolve(new Matrix<double>(dense), rhs);
        double knownError = 0;
        double cpuError = 0;
        for (int i = 0; i < order; i++)
        {
            knownError = Math.Max(knownError, Math.Abs(solution[i] - known[i]));
            cpuError = Math.Max(cpuError, Math.Abs(solution[i] - cpu[i]));
        }

        Console.WriteLine($"LU {order} 元: 与已知解最大差 {knownError:E3}，与 CPU 最大差 {cpuError:E3}");

        // 稠密核只接受 float 和 double，Half 在进设备之前就抛出。
        try
        {
            using var halfA = new CudaBuffer<Half>(4);
            using var halfB = new CudaBuffer<Half>(4);
            using var halfC = new CudaBuffer<Half>(4);
            CudaLinear.Multiply(halfA, halfB, halfC, 2, 2, 2);
            Console.WriteLine("Half 矩阵乘没有抛出。");
        }
        catch (NotSupportedException ex)
        {
            Console.WriteLine($"Half 矩阵乘不支持: {ex.Message}");
        }

        return 0;
    }
}

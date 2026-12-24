using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms.Dct;


/// <summary>Single-precision discrete sine transform and two-dimensional discrete cosine transform.</summary>
public static class SineCosineTransformsFp32
{
    /// <summary>Computes the type-I discrete sine transform used by the existing direct sum.</summary>
    /// <param name="input">Input samples.</param>
    /// <param name="context">Execution policy for the inner transform and independent samples. Null uses the ambient context.</param>
    /// <returns>Transform coefficients.</returns>
    public static float[] Dst(float[] input, ComputingContext? context = null)
    {
        int n = input.Length;
        if (n == 0)
            return [];
        int length = 2 * (n + 1);
        var re = new float[length];
        var im = new float[length];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            re[i + 1] = input[i];
            re[length - 1 - i] = -input[i];
        });

        ArbitraryFftFp32.Direct(re, im, context);
        var output = new float[n];
        ComputingContextExecution.ForEach(context, 0, n, k =>
        {
            output[k] = -im[k + 1] / 2f;
        });
        return output;
    }

    /// <summary>Computes the inverse type-I discrete sine transform.</summary>
    /// <param name="input">Transform coefficients.</param>
    /// <param name="context">Execution policy for the inner transform and independent samples. Null uses the ambient context.</param>
    /// <returns>Reconstructed samples.</returns>
    public static float[] Idst(float[] input, ComputingContext? context = null)
    {
        var output = Dst(input, context);
        float scale = 2f / (input.Length + 1);
        ComputingContextExecution.ForEach(context, 0, output.Length, i =>
        {
            output[i] *= scale;
        });
        return output;
    }

    /// <summary>Computes the type-II discrete cosine transform along both axes.</summary>
    /// <param name="input">Input matrix.</param>
    /// <param name="context">Execution policy for independent rows and columns. Null uses the ambient context.</param>
    /// <returns>Transform coefficients.</returns>
    public static float[,] Dct2(float[,] input, ComputingContext? context = null)
    {
        int rows = input.GetLength(0), cols = input.GetLength(1);
        var rowsDone = new float[rows, cols];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var line = new float[cols];
            for (int col = 0; col < cols; col++)
                line[col] = input[row, col];
            var transformed = DctLine(line, context);
            for (int col = 0; col < cols; col++)
                rowsDone[row, col] = transformed[col];
        }, workPerItem: cols);

        var output = new float[rows, cols];
        ComputingContextExecution.ForEach(context, 0, cols, col =>
        {
            var line = new float[rows];
            for (int row = 0; row < rows; row++)
                line[row] = rowsDone[row, col];
            var transformed = DctLine(line, context);
            for (int row = 0; row < rows; row++)
                output[row, col] = transformed[row];
        }, workPerItem: rows);

        return output;
    }

    static float[] DctLine(float[] input, ComputingContext? context)
    {
        int n = input.Length;
        var output = new float[n];
        if (n == 0)
            return output;
        if (n == 1)
        {
            output[0] = input[0];
            return output;
        }

        var re = new float[n];
        var im = new float[n];
        int half = (n + 1) / 2;
        for (int i = 0; i < half; i++)
            re[i] = input[2 * i];
        for (int i = half; i < n; i++)
            re[i] = input[2 * (n - 1 - i) + 1];
        ArbitraryFftFp32.Direct(re, im, context);
        FastDctKernels.DctLineScale(re, im, output, n);

        return output;
    }
}

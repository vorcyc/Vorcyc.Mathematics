namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>Double-precision discrete Fourier transform for any length.</summary>
public static class ArbitraryFftFp64
{
    /// <summary>Transforms the complex sequence in place.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts. The length must match <paramref name="re"/>.</param>
    /// <param name="context">Execution policy for the inner transform and independent samples. Null uses the ambient context.</param>
    public static void Direct(double[] re, double[] im, ComputingContext? context = null) => Transform(re, im, inverse: false, context);

    /// <summary>Inverse-transforms the complex sequence in place and divides by the length.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts. The length must match <paramref name="re"/>.</param>
    /// <param name="context">Execution policy for the inner transform and independent samples. Null uses the ambient context.</param>
    public static void Inverse(double[] re, double[] im, ComputingContext? context = null) => Transform(re, im, inverse: true, context);

    internal static void Transform(double[] re, double[] im, bool inverse, ComputingContext? context = null)
    {
        int n = re.Length;
        if (n <= 1)
            return;
        if ((n & (n - 1)) == 0)
        {
            var fft = new FftFp64(n);
            if (inverse)
                fft.InverseNorm(re, im, context);
            else
                fft.Direct(re, im, context);
            return;
        }

        Bluestein(re, im, inverse, context);
    }

    static void Bluestein(double[] re, double[] im, bool inverse, ComputingContext? context)
        => ArbitraryFftKernel.Bluestein(re, im, inverse, context);

    /// <summary>Transforms a rectangular complex array along rows and then columns.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="inverse">When true, applies the inverse transform.</param>
    /// <param name="context">Execution policy for independent rows and columns. Null uses the ambient context.</param>
    public static void Transform2(double[,] re, double[,] im, bool inverse = false, ComputingContext? context = null)
    {
        int rows = re.GetLength(0), cols = re.GetLength(1);
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var lineRe = new double[cols];
            var lineIm = new double[cols];
            for (int col = 0; col < cols; col++)
            {
                lineRe[col] = re[row, col];
                lineIm[col] = im[row, col];
            }

            Transform(lineRe, lineIm, inverse, context);
            for (int col = 0; col < cols; col++)
            {
                re[row, col] = lineRe[col];
                im[row, col] = lineIm[col];
            }
        }, workPerItem: cols);

        ComputingContextExecution.ForEach(context, 0, cols, col =>
        {
            var lineRe = new double[rows];
            var lineIm = new double[rows];
            for (int row = 0; row < rows; row++)
            {
                lineRe[row] = re[row, col];
                lineIm[row] = im[row, col];
            }

            Transform(lineRe, lineIm, inverse, context);
            for (int row = 0; row < rows; row++)
            {
                re[row, col] = lineRe[row];
                im[row, col] = lineIm[row];
            }
        }, workPerItem: rows);
    }

    /// <summary>Transforms a multidimensional complex array along every axis.</summary>
    /// <param name="re">Real parts.</param>
    /// <param name="im">Imaginary parts.</param>
    /// <param name="inverse">When true, applies the inverse transform.</param>
    /// <param name="context">Execution policy for independent lines. Null uses the ambient context.</param>
    public static void TransformN(Array re, Array im, bool inverse = false, ComputingContext? context = null)
    {
        if (re is not double[] && re.Rank < 1)
            throw new ArgumentException("The transform needs at least one axis.");
        TransformAlongAxes(re, im, inverse, context);
    }

    static void TransformAlongAxes(Array re, Array im, bool inverse, ComputingContext? context)
    {
        int rank = re.Rank;
        var lengths = new int[rank];
        int total = 1;
        for (int axis = 0; axis < rank; axis++)
        {
            lengths[axis] = re.GetLength(axis);
            total *= lengths[axis];
        }

        for (int axis = 0; axis < rank; axis++)
        {
            int n = lengths[axis];
            int stride = 1;
            for (int later = axis + 1; later < rank; later++)
                stride *= lengths[later];
            int groups = total / n;
            ComputingContextExecution.ForEach(context, 0, groups, group =>
            {
                int outer = group / stride;
                int inner = group % stride;
                var lineRe = new double[n];
                var lineIm = new double[n];
                for (int i = 0; i < n; i++)
                {
                    int flat = (outer * n + i) * stride + inner;
                    lineRe[i] = (double)re.GetValue(Unflatten(flat, lengths))!;
                    lineIm[i] = (double)im.GetValue(Unflatten(flat, lengths))!;
                }

                Transform(lineRe, lineIm, inverse, context);
                for (int i = 0; i < n; i++)
                {
                    int flat = (outer * n + i) * stride + inner;
                    var coords = Unflatten(flat, lengths);
                    re.SetValue(lineRe[i], coords);
                    im.SetValue(lineIm[i], coords);
                }
            }, workPerItem: n);
        }
    }

    static int[] Unflatten(int flat, int[] lengths)
    {
        var coords = new int[lengths.Length];
        for (int axis = lengths.Length - 1; axis >= 0; axis--)
        {
            coords[axis] = flat % lengths[axis];
            flat /= lengths[axis];
        }

        return coords;
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.Numerics;

/// <summary>Area of a binary image from 2-by-2 neighborhood weights.</summary>
public static class BinaryArea
{
    // Bit 0 is the north-west sample, bit 1 north-east, bit 2 south-west, bit 3 south-east.
    static readonly double[] Weights =
    [
        0, 0.25, 0.25, 0.5,
        0.25, 0.5, 0.375, 0.75,
        0.25, 0.375, 0.5, 0.75,
        0.5, 0.75, 0.75, 1,
    ];

    /// <summary>
    /// Estimates the area of nonzero samples in a row-major image.
    /// Each 2-by-2 neighborhood contributes a weight that depends on which of its four samples are nonzero.
    /// Neighborhood weights follow <paramref name="context"/>.
    /// An image with fewer than two rows or two columns has area 0.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the image samples and the area.</typeparam>
    /// <param name="rowMajor">Image samples in row-major order.</param>
    /// <param name="rows">Number of image rows.</param>
    /// <param name="cols">Number of image columns.</param>
    /// <param name="context">Execution policy for independent neighborhoods. Null uses the ambient context.</param>
    /// <returns>Estimated area of the nonzero samples.</returns>
    public static T Estimate<T>(ReadOnlySpan<T> rowMajor, int rows, int cols, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (rows < 2 || cols < 2)
            return T.Zero;

        var image = rowMajor.ToArray();
        int neighborhoods = (rows - 1) * (cols - 1);
        var partial = new T[neighborhoods];
        ComputingContextExecution.ForEach(context, 0, neighborhoods, index =>
        {
            int row = index / (cols - 1);
            int col = index - row * (cols - 1);
            int bits = 0;
            if (image[row * cols + col] != T.Zero)
                bits |= 1;
            if (image[row * cols + col + 1] != T.Zero)
                bits |= 2;
            if (image[(row + 1) * cols + col] != T.Zero)
                bits |= 4;
            if (image[(row + 1) * cols + col + 1] != T.Zero)
                bits |= 8;
            partial[index] = T.CreateTruncating(Weights[bits]);
        });

        T sum = T.Zero;
        foreach (T value in partial)
            sum += value;
        return sum;
    }
}

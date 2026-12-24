using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters;

/// <summary>
/// Represents Hilbert filter.
/// </summary>
public class HilbertFilterFp32 : FirFilterFp32
{
    /// <summary>
    /// Gets size of the filter.
    /// </summary>
    public int Size { get; }

    /// <summary>
    /// Constructs <see cref="HilbertFilterFp32"/> of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Size of the filter</param>
    public HilbertFilterFp32(int size = 128) : base(MakeKernel(size))
    {
        Size = size;
    }

    /// <summary>
    /// Generates filter kernel of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Kernel size</param>
    private static IEnumerable<float> MakeKernel(int size)
    {
        var kernel = new float[size];

        kernel[0] = 0;
        for (var i = 1; i < size; i++)
        {
            kernel[i] = 2 * MathF.Pow(MathF.Sin(ConstantsFp32.Pi * i / 2), 2) / (ConstantsFp32.Pi * i);
        }

        return kernel;
    }
}

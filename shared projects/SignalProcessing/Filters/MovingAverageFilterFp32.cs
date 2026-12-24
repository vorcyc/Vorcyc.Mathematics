using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters;

/// <summary>
/// Provides non-recursive implementation of moving-average filter.
/// </summary>
public class MovingAverageFilterFp32 : FirFilterFp32
{
    /// <summary>
    /// Gets size of the filter.
    /// </summary>
    public int Size { get; }

    /// <summary>
    /// Constructs <see cref="MovingAverageFilterFp32"/> of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Size of the filter</param>
    public MovingAverageFilterFp32(int size = 9) : base(MakeKernel(size))
    {
        Size = size;
    }

    /// <summary>
    /// Generates filter kernel of given <paramref name="size"/>.
    /// </summary>
    /// <param name="size">Kernel size</param>
    private static IEnumerable<float> MakeKernel(int size)
    {
        return Enumerable.Repeat(1f / size, size);
    }
}

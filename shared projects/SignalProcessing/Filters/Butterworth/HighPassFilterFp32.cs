using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Butterworth;

/// <summary>
/// Represents highpass Butterworth filter.
/// </summary>
public class HighPassFilterFp32 : ZiFilterFp32
{
    /// <summary>
    /// Gets cutoff frequency.
    /// </summary>
    public float Frequency { get; private set; }

    /// <summary>
    /// Gets filter order.
    /// </summary>
    public int Order => _a.Length - 1;

    /// <summary>
    /// Constructs <see cref="HighPassFilterFp32"/> of given <paramref name="order"/> with given cutoff <paramref name="frequency"/>.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    public HighPassFilterFp32(float frequency, int order) : base(MakeTf(frequency, order))
    {
        Frequency = frequency;
    }

    /// <summary>
    /// Generates transfer function.
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    private static TransferFunctionFp32 MakeTf(float frequency, int order)
    {
        return DesignFilter.IirHpTf(frequency, PrototypeButterworth.Poles(order));
    }

    /// <summary>
    /// Changes filter coefficients online (preserving the state of the filter).
    /// </summary>
    /// <param name="frequency">Normalized cutoff frequency in range (0..0.5), the end points excluded</param>
    public void Change(float frequency)
    {
        Change(MakeTf(frequency, _a.Length - 1));

        Frequency = frequency;
    }
}

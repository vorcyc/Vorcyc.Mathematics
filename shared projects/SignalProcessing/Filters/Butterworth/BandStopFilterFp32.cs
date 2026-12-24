using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Fda;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Butterworth;

/// <summary>
/// Represents bandstop Butterworth filter.
/// </summary>
public class BandStopFilterFp32 : ZiFilterFp32
{
    /// <summary>
    /// Gets low cutoff frequency.
    /// </summary>
    public float FrequencyLow { get; private set; }

    /// <summary>
    /// Gets high cutoff frequency.
    /// </summary>
    public float FrequencyHigh { get; private set; }

    /// <summary>
    /// Gets filter order.
    /// </summary>
    public int Order => (_a.Length - 1) / 2;

    /// <summary>
    /// Constructs <see cref="BandStopFilterFp32"/> of given <paramref name="order"/> 
    /// with given cutoff frequencies <paramref name="frequencyLow"/> and <paramref name="frequencyHigh"/>.
    /// </summary>
    /// <param name="frequencyLow">Normalized low cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="frequencyHigh">Normalized high cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    public BandStopFilterFp32(float frequencyLow, float frequencyHigh, int order) : base(MakeTf(frequencyLow, frequencyHigh, order))
    {
        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }

    /// <summary>
    /// Generates transfer function.
    /// </summary>
    /// <param name="frequencyLow">Normalized low cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="frequencyHigh">Normalized high cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="order">Filter order, at least 1</param>
    private static TransferFunctionFp32 MakeTf(float frequencyLow, float frequencyHigh, int order)
    {
        return DesignFilter.IirBsTf(frequencyLow, frequencyHigh, PrototypeButterworth.Poles(order));
    }

    /// <summary>
    /// Changes filter coefficients online (preserving the state of the filter).
    /// </summary>
    /// <param name="frequencyLow">Normalized low cutoff frequency in range (0..0.5), the end points excluded</param>
    /// <param name="frequencyHigh">Normalized high cutoff frequency in range (0..0.5), the end points excluded</param>
    public void Change(float frequencyLow, float frequencyHigh)
    {
        Change(MakeTf(frequencyLow, frequencyHigh, (_a.Length - 1) / 2));

        FrequencyLow = frequencyLow;
        FrequencyHigh = frequencyHigh;
    }
}

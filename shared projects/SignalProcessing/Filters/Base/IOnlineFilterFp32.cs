namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>
/// Interface for all signal processors that support online filtering.
/// </summary>
public interface IOnlineFilterFp32
{
    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    float Process(float sample);

    /// <summary>
    /// Resets filter.
    /// </summary>
    void Reset();
}

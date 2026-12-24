using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Base;

/// <summary>
/// Represents filter for processing data in interleaved stereo buffers. 
/// <see cref="StereoFilterFp32"/> is wrapped around two separate filters: 
/// filter for signal in left channel and filter for signal in right channel.
/// </summary>
public class StereoFilterFp32 : IFilterFp32, IOnlineFilterFp32
{
    /// <summary>
    /// Filter for signal in left channel.
    /// </summary>
    private readonly IOnlineFilterFp32 _filterLeft;

    /// <summary>
    /// Filter for signal in right channel.
    /// </summary>
    private readonly IOnlineFilterFp32 _filterRight;

    /// <summary>
    /// Internal flag for switching between left and right channels.
    /// </summary>
    private bool _isRight;

    /// <summary>
    /// Constructs <see cref="StereoFilterFp32"/> from two separate filters.
    /// </summary>
    /// <param name="filterLeft">Filter for signal in left channel</param>
    /// <param name="filterRight">Filter for signal in right channel</param>
    public StereoFilterFp32(IOnlineFilterFp32 filterLeft, IOnlineFilterFp32 filterRight)
    {
        _filterLeft = filterLeft;
        _filterRight = filterRight;
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample)
    {
        if (_isRight)
        {
            _isRight = false;
            return _filterRight.Process(sample);
        }
        else
        {
            _isRight = true;
            return _filterLeft.Process(sample);
        }
    }

    /// <summary>
    /// Resets filters.
    /// </summary>
    public void Reset()
    {
        _filterLeft.Reset();
        _filterRight.Reset();
    }

    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto) => this.FilterOnline(signal);
}

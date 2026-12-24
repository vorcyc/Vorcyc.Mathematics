using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Filters;

/// <summary>
/// Represents feedback comb filter:
/// <code>
///     y[n] = b0 * x[n] - am * y[n - m]
/// </code>
/// </summary>
public class CombFeedbackFilterFp32 : IirFilterFp32
{
    /// <summary>
    /// Delay (m).
    /// </summary>
    private readonly int _delay;

    /// <summary>
    /// Constructs <see cref="CombFeedbackFilterFp32"/>.
    /// </summary>
    /// <param name="m">Delay</param>
    /// <param name="b0">Coefficient b0</param>
    /// <param name="am">Coefficient am</param>
    public CombFeedbackFilterFp32(int m, float b0 = 1.0f, float am = 0.6f) : base(new float[1], new float[m + 1])
    {
        _a[0] = 1;
        _a[m] = am;
        _b[0] = b0;

        _delay = m;
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public override float Process(float sample)
    {
        var b0 = _b[0];
        var am = _a[_delay];

        var output = b0 * sample - am * _delayLineA[_delayLineOffsetA];

        _delayLineA[_delayLineOffsetA] = output;

        if (--_delayLineOffsetA < 1)
        {
            _delayLineOffsetA = _denominatorSize - 1;
        }

        return output;
    }

    /// <summary>
    /// Applies filter to entire <paramref name="signal"/> and returns new filtered signal.
    /// </summary>
    /// <param name="signal">Signal</param>
    /// <param name="method">Filtering method</param>
    public override SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
    {
        if (method != FilteringMethod.Auto)
        {
            return base.ApplyTo(signal, method);
        }

        var input = signal.Samples;
        var output = new float[input.Length];

        var b0 = _b[0];
        var am = _a[_delay];

        for (int i = 0; i < _delay; i++)
        {
            output[i] = b0 * input[i];
        }
        for (int i = _delay, j = 0; i < signal.Length; i++, j++)
        {
            output[i] = b0 * input[i] - am * output[j];
        }

        return SignalFp32.FromCopy(output, signal.SamplingRate);
    }

    /// <summary>
    /// Changes coefficients (preserving the state of the filter).
    /// </summary>
    /// <param name="b0">Coefficient b0</param>
    /// <param name="am">Coefficient am</param>
    public void Change(float b0, float am)
    {
        _b[0] = b0;
        _a[_delay] = am;
    }
}

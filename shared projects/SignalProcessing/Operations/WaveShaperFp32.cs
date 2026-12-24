using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>
/// <para>Represents wave shaper.</para>
/// <para>
/// Wave shaper is a filter that maps an input signal to the output signal 
/// by applying arbitrary mathematical function (shaping function) to the input signal.
/// </para>
/// </summary>
public class WaveShaperFp32 : IFilterFp32, IOnlineFilterFp32
{
    private readonly Func<float, float> _waveShapingFunction;

    /// <summary>
    /// Constructs <see cref="WaveShaperFp32"/> using <paramref name="waveShapingFunction"/>.
    /// </summary>
    /// <param name="waveShapingFunction">Wave shaping function</param>
    public WaveShaperFp32(Func<float, float> waveShapingFunction)
    {
        _waveShapingFunction = waveShapingFunction;
    }

    /// <summary>
    /// Processes one sample.
    /// </summary>
    /// <param name="sample">Input sample</param>
    public float Process(float sample) => _waveShapingFunction(sample);

    /// <summary>
    /// Resets wave shaper.
    /// </summary>
    public void Reset()
    {
    }

    /// <summary>
    /// Processes entire <paramref name="signal"/> and returns new wave-shaped signal.
    /// </summary>
    /// <param name="signal">Input signal</param>
    /// <param name="method">Filtering method</param>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => ApplyTo(signal, method, null);

    /// <summary>
    /// Applies the stored wave-shaping function to every sample and returns a new signal. method is not used.
    /// </summary>
    /// <param name="signal">Signal to shape.</param>
    /// <param name="method">Accepted for the effect interface. This method does not branch on it.</param>
    /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
    /// <returns>The shaped signal.</returns>
    public SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method, ComputingContext? context = null)
    {
        int n = signal.Length;
        var src = new float[n];
        signal.Samples.CopyTo(src);
        var dst = new float[n];
        var fn = _waveShapingFunction;
        ComputingContextExecution.ForEach(context, 0, n, i => dst[i] = fn(src[i]), 1);
        return SignalFp32.FromCopy(dst, signal.SamplingRate);
    }
}

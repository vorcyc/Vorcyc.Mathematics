using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Effects.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Operations.Tsm;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Effects;

/// <summary>
/// Represents offline Pitch Shift audio effect
/// based on one of the available TSM algorithms and linear interpolation.
/// <see cref="PitchShiftEffectFp32"/> does not implement online processing (method <see cref="Process(float)"/>).
/// </summary>
public class PitchShiftEffectFp32 : AudioEffectFp32
{
    /// <summary>
    /// Gets or sets the pitch-shift factor passed to the time-stretch stage.
    /// </summary>
    public float Shift { get; set; }
    /// <summary>
    /// Gets or sets the time-scale modification algorithm used before the signal is interpolated back.
    /// </summary>
    public TsmAlgorithm Tsm { get; set; }
    /// <summary>
    /// Gets or sets the analysis window length in samples. The constructor default is 1024.
    /// </summary>
    public int WindowSize { get; set; }
    /// <summary>
    /// Gets or sets the hop length in samples. The constructor default is 128.
    /// </summary>
    public int HopSize { get; set; }

    /// <summary>
    /// Stores the shift factor, window length, hop length, and time-stretch algorithm.
    /// </summary>
    /// <param name="shift">Pitch-shift factor passed to the time-stretch stage.</param>
    /// <param name="windowSize">Analysis window length in samples. The default is 1024.</param>
    /// <param name="hopSize">Hop length in samples. The default is 128.</param>
    /// <param name="tsm">Time-stretch algorithm. The default is phase-locked phase vocoder.</param>
    public PitchShiftEffectFp32(float shift,
                            int windowSize = 1024,
                            int hopSize = 128,
                            TsmAlgorithm tsm = TsmAlgorithm.PhaseVocoderPhaseLocking)
    {
        Shift = shift;
        WindowSize = windowSize;
        HopSize = hopSize;
        Tsm = tsm;
    }

    /// <summary>
    /// Time-stretches the signal by Shift, interpolates it back to the original length, mixes wet and dry, and returns a new signal at the same rate. method is not used.
    /// </summary>
    /// <param name="signal">Signal to pitch-shift.</param>
    /// <param name="method">Accepted for the effect interface. This method does not branch on it.</param>
    /// <returns>A new signal of the original length and sampling rate.</returns>
    public override SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
    {
        var stretched = Operation.TimeStretch(signal, Shift, WindowSize, HopSize, algorithm: Tsm);

        var resampled = InterpolateStretched(stretched, signal.Length, out _, out _);

        for (var i = 0; i < resampled.Length; i++)
        {
            resampled[i] = signal[i] * Dry + resampled[i] * Wet;
        }

        return SignalFp32.FromCopy(resampled, signal.SamplingRate);
    }

    /// <summary>
    /// Time-stretches the signal, interpolates it back to the original length, and writes the wet/dry mix into signal. method is not used.
    /// </summary>
    /// <param name="signal">Signal whose samples are replaced.</param>
    /// <param name="method">Accepted for the effect interface. This method does not branch on it.</param>
    public override void Apply(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
    {
        var stretched = Operation.TimeStretch(signal, Shift, WindowSize, HopSize, algorithm: Tsm);

        var resampled = InterpolateStretched(stretched, signal.Length, out _, out _);

        var samples = signal.Samples;
        for (var i = 0; i < resampled.Length; i++)
        {
            samples[i] = samples[i] * Dry + resampled[i] * Wet;
        }

        signal.NotifySamplesModified();
    }

    /// <summary>
    /// Online processing is not implemented.
    /// </summary>
    /// <param name="sample">Ignored input sample.</param>
    /// <returns>This method does not return a sample.</returns>
    /// <exception cref="NotImplementedException">This method always throws.</exception>
    public override float Process(float sample) => throw new NotImplementedException();

    /// <summary>
    /// Does nothing. The pitch shifter keeps no delay state.
    /// </summary>
    public override void Reset() { }

    private float[] InterpolateStretched(SignalFp32 stretched, int outputLength, out float[] x, out float[] xresampled)
    {
        x = new float[stretched.Length];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = i;
        }

        xresampled = new float[outputLength];
        for (var i = 0; i < outputLength; i++)
        {
            xresampled[i] = Shift * i;
        }

        var resampled = new float[outputLength];
        VMath.InterpolateLinear(x, stretched.Samples, xresampled, resampled);
        return resampled;
    }
}

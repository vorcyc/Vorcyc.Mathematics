namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>Sawtooth oscillator. The cycle length is <see cref="float"/>.</summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples.</para>
/// <para>Use <see cref="SawtoothOscillator{T}"/> of <see cref="double"/> when the index must stay exact. This path is not widened.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// </remarks>
public sealed class SawtoothOscillatorFp32 : IAmplitudeOscillatorFp32
{
    readonly SawtoothOscillator<float> _core = new();

    /// <inheritdoc />
    public float SamplingRate { get => _core.SamplingRate; set => _core.SamplingRate = value; }

    /// <inheritdoc />
    public float Frequency { get => _core.Frequency; set => _core.Frequency = value; }

    /// <inheritdoc />
    public float Min { get => _core.Min; set => _core.Min = value; }

    /// <inheritdoc />
    public float Max { get => _core.Max; set => _core.Max = value; }

    /// <inheritdoc />
    public float Phase { get => _core.Phase; set => _core.Phase = value; }

    /// <inheritdoc />
    public float NextSample() => _core.NextSample();

    /// <inheritdoc />
    public void Reset() => _core.Reset();
}

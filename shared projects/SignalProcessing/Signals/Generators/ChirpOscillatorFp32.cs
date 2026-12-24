namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Linear frequency chirp oscillator. When <see cref="Length"/> &gt; 0, wraps at the end of the cycle.
/// </summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples.</para>
/// <para>Use <see cref="ChirpOscillator{T}"/> of <see cref="double"/> for a wider phase.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// </remarks>
public sealed class ChirpOscillatorFp32 : ISampleGeneratorFp32
{
    readonly ChirpOscillator<float> _core = new();

    /// <summary>Sampling rate in Hz.</summary>
    public float SamplingRate { get => _core.SamplingRate; set => _core.SamplingRate = value; }

    /// <summary>Number of samples per chirp cycle (0 = no wrap).</summary>
    public int Length { get => _core.Length; set => _core.Length = value; }

    /// <summary>Lower output level.</summary>
    public float Min { get => _core.Min; set => _core.Min = value; }

    /// <summary>Upper output level.</summary>
    public float Max { get => _core.Max; set => _core.Max = value; }

    /// <summary>Start frequency in Hz.</summary>
    public float StartFrequency { get => _core.StartFrequency; set => _core.StartFrequency = value; }

    /// <summary>End frequency in Hz.</summary>
    public float EndFrequency { get => _core.EndFrequency; set => _core.EndFrequency = value; }

    /// <inheritdoc />
    public float NextSample() => _core.NextSample();

    /// <inheritdoc />
    public void Reset() => _core.Reset();
}

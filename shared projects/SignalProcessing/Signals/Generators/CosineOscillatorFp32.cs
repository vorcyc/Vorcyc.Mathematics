namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Cosinusoidal oscillator with amplitude mapping to [<see cref="Min"/>, <see cref="Max"/>].
/// </summary>
/// <remarks>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation, and Kalman covariance stay in <c>float</c>.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// </remarks>
public sealed class CosineOscillatorFp32 : IAmplitudeOscillatorFp32
{
    readonly CosineOscillator<float> _core = new();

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

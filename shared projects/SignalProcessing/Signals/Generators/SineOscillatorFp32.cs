namespace Vorcyc.Mathematics.SignalProcessing.Signals.Generators;

/// <summary>
/// Sinusoidal oscillator with amplitude mapping to [<see cref="Min"/>, <see cref="Max"/>].
/// </summary>
/// <remarks>
/// <para>Forwards to <see cref="SineOscillator{T}"/> of <see cref="float"/>.</para>
/// <para><c>float</c> phase loses its fraction after about 2^24 samples. Power sums, least squares, inverse correlation matrices, and Kalman covariances on the <c>float</c> path stay in <c>float</c>, unlike the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class SineOscillatorFp32 : IAmplitudeOscillatorFp32
{
    readonly SineOscillator<float> _core = new();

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

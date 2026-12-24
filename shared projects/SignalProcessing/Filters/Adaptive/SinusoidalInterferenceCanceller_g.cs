namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>Sinusoidal interference canceller in <typeparamref name="T"/>. Weights, phase, and frequency stay in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class SinusoidalInterferenceCanceller<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _harmonics;
    private readonly T _mu;
    private readonly T[] _weights;
    private T _frequency;
    private T _phase;

    /// <summary>Constructs a canceller. The frequency is set afterwards so the same validation runs.</summary>
    public SinusoidalInterferenceCanceller(int harmonics, T mu)
    {
        Guard.AgainstNonPositive(harmonics, nameof(harmonics));
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Count(2L * harmonics, nameof(harmonics));
        _harmonics = harmonics;
        _mu = mu;
        _weights = new T[2 * harmonics];
    }

    /// <summary>Gets or sets the interference frequency in cycles per sample.</summary>
    public T Frequency
    {
        get => _frequency;
        set
        {
            if (!(value > T.Zero && value * T.CreateTruncating(_harmonics) < T.CreateTruncating(0.5)))
                throw new ArgumentOutOfRangeException(nameof(value), "All harmonics must be below the Nyquist frequency: frequency · harmonics must be in (0, 0.5).");
            _frequency = value;
        }
    }

    /// <summary>Gets the number of harmonics.</summary>
    public int Harmonics => _harmonics;

    /// <summary>Gets the amplitude of harmonic <paramref name="harmonic"/> (1 is the fundamental).</summary>
    public T Amplitude(int harmonic)
    {
        if (harmonic < 1 || harmonic > _harmonics)
            throw new ArgumentOutOfRangeException(nameof(harmonic));
        var c = _weights[2 * (harmonic - 1)];
        var s = _weights[2 * (harmonic - 1) + 1];
        return T.Sqrt(c * c + s * s);
    }

    /// <summary>Processes one sample.</summary>
    public T Process(T input) => Process(input, out _);

    /// <summary>Processes one sample and returns the estimated interference.</summary>
    public T Process(T input, out T interference)
    {
        var estimate = T.Zero;
        for (var k = 1; k <= _harmonics; k++)
        {
            var angle = T.CreateTruncating(k) * _phase;
            estimate += _weights[2 * (k - 1)] * T.Cos(angle) + _weights[2 * (k - 1) + 1] * T.Sin(angle);
        }

        var error = input - estimate;
        if (T.IsFinite(error))
        {
            var step = _mu * error / T.CreateTruncating(_harmonics);
            for (var k = 1; k <= _harmonics; k++)
            {
                var angle = T.CreateTruncating(k) * _phase;
                _weights[2 * (k - 1)] += step * T.Cos(angle);
                _weights[2 * (k - 1) + 1] += step * T.Sin(angle);
            }
        }

        _phase += T.Tau * _frequency;
        if (_phase > T.Tau)
            _phase -= T.Tau;

        interference = estimate;
        return error;
    }

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<T> input, Span<T> output)
    {
        if (output.Length < input.Length)
            throw new ArgumentException("Output buffer is too short.", nameof(output));
        for (var i = 0; i < input.Length; i++)
            output[i] = Process(input[i]);
    }

    /// <summary>Clears the weights and the oscillator phase. The frequency is kept.</summary>
    public void Reset()
    {
        Array.Clear(_weights);
        _phase = T.Zero;
    }
}

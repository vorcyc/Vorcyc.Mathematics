namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>Adaptive notch in <typeparamref name="T"/>. The coefficient, delays, and power stay in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class AdaptiveNotchFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _radius;
    private readonly T _mu;
    private readonly T _beta;
    private readonly T _initialA;
    private readonly T _powerFloor;
    private readonly T _two;
    private T _a;
    private T _x1, _x2, _y1, _y2, _s1, _s2;
    private T _power;
    private T _powerWeight;
    private bool _started;

    /// <summary>Constructs an adaptive notch.</summary>
    public AdaptiveNotchFilter(T initialFrequency, T poleRadius, T mu, T averaging)
    {
        var half = T.CreateTruncating(0.5);
        if (!(initialFrequency > T.Zero && initialFrequency < half))
            throw new ArgumentOutOfRangeException(nameof(initialFrequency), "initialFrequency must be in (0, 0.5).");
        if (!(poleRadius > T.Zero && poleRadius < T.One))
            throw new ArgumentOutOfRangeException(nameof(poleRadius), "poleRadius must be in (0, 1).");
        if (!(mu > T.Zero && T.IsFinite(mu)))
            throw new ArgumentOutOfRangeException(nameof(mu), mu, "mu must be a positive finite number.");
        if (!(averaging >= T.Zero && averaging < T.One))
            throw new ArgumentOutOfRangeException(nameof(averaging), "averaging must be in [0, 1).");

        _two = T.CreateTruncating(2);
        _radius = poleRadius;
        _mu = mu;
        _beta = averaging;
        _initialA = -_two * T.Cos(_two * T.Pi * initialFrequency);
        _a = _initialA;
        _powerFloor = AdaptiveArgument.Representable<T>(1e-300);
    }

    /// <summary>Gets the current notch frequency in cycles per sample.</summary>
    public T Frequency => T.Acos(T.Clamp(-_a / _two, -T.One, T.One)) / (_two * T.Pi);

    /// <summary>Gets the notch coefficient. Equal to <see cref="InitialCoefficient"/> until the filter adapts.</summary>
    public T Coefficient => _a;

    /// <summary>Gets the coefficient of the frequency passed to the constructor.</summary>
    public T InitialCoefficient => _initialA;

    /// <summary>Gets the pole radius.</summary>
    public T PoleRadius => _radius;

    /// <summary>Processes one sample.</summary>
    public T Process(T input)
    {
        if (!T.IsFinite(input))
            return input;

        var r = _radius;
        var y = input + _a * _x1 + _x2 - r * _a * _y1 - r * r * _y2;
        var s = _x1 - r * _y1 - r * _a * _s1 - r * r * _s2;
        if (_started)
        {
            var oneMinus = T.One - _beta;
            _power = _beta * _power + oneMinus * s * s;
            _powerWeight = _beta * _powerWeight + oneMinus;
            var power = _power / _powerWeight;
            if (power > _powerFloor)
            {
                var next = _a - _mu * y * s / power;
                if (T.IsFinite(next))
                    _a = T.Clamp(next, -_two, _two);
            }
        }
        _started = true;
        _x2 = _x1;
        _x1 = input;
        _y2 = _y1;
        _y1 = y;
        _s2 = _s1;
        _s1 = s;
        return y;
    }

    /// <summary>Processes a whole buffer. The recursion is serial in time.</summary>
    public void ProcessAll(ReadOnlySpan<T> input, Span<T> output)
    {
        if (output.Length < input.Length)
            throw new ArgumentException("Output buffer is too short.", nameof(output));
        for (var i = 0; i < input.Length; i++)
            output[i] = Process(input[i]);
    }

    /// <summary>Restores the starting frequency and clears the signal history.</summary>
    public void Reset()
    {
        _a = _initialA;
        _x1 = _x2 = _y1 = _y2 = _s1 = _s2 = T.Zero;
        _power = T.Zero;
        _powerWeight = T.Zero;
        _started = false;
    }
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>Gradient adaptive lattice in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class GalLatticeFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _stages;
    private readonly T _muLattice;
    private readonly T _muLadder;
    private readonly T _beta;
    private readonly T _oneMinusBeta;
    private readonly T _eps;
    private readonly T _reflectionLimit;
    private readonly T[] _reflection;
    private readonly T[] _ladder;
    private readonly T[] _forward;
    private readonly T[] _backward;
    private readonly T[] _backwardPrevious;
    private readonly T[] _latticeEnergy;
    private readonly T[] _ladderEnergy;
    private T _betaPower;

    /// <summary>Constructs a gradient adaptive lattice.</summary>
    public GalLatticeFilter(int stages, T muLattice, T muLadder, T beta, T eps)
    {
        Guard.AgainstNonPositive(stages, nameof(stages));
        AdaptiveArgument.Positive(muLattice, nameof(muLattice));
        if (muLattice >= T.One)
            throw new ArgumentOutOfRangeException(nameof(muLattice), "muLattice must be in (0, 1).");
        AdaptiveArgument.Positive(muLadder, nameof(muLadder));
        AdaptiveArgument.InRange(beta, T.Zero, T.CreateTruncating(0.999999), nameof(beta));
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        var taps = AdaptiveArgument.Count(stages + 1L, nameof(stages));
        _stages = stages;
        _muLattice = muLattice;
        _muLadder = muLadder;
        _beta = beta;
        _oneMinusBeta = T.One - beta;
        _eps = eps;
        _reflectionLimit = T.CreateTruncating(0.9999);
        _reflection = new T[stages];
        _ladder = new T[taps];
        _forward = new T[taps];
        _backward = new T[taps];
        _backwardPrevious = new T[taps];
        _latticeEnergy = new T[stages];
        _ladderEnergy = new T[taps];
        _betaPower = T.One;
    }

    /// <summary>Gets the number of lattice stages.</summary>
    public int Stages => _stages;

    /// <summary>Gets a copy of the reflection coefficients.</summary>
    public T[] ReflectionCoefficients => (T[])_reflection.Clone();

    /// <summary>Gets a copy of the ladder coefficients.</summary>
    public T[] LadderCoefficients => (T[])_ladder.Clone();

    /// <summary>Restarts the filter.</summary>
    public void Reset()
    {
        Array.Clear(_reflection);
        Array.Clear(_ladder);
        Array.Clear(_forward);
        Array.Clear(_backward);
        Array.Clear(_backwardPrevious);
        Array.Clear(_latticeEnergy);
        Array.Clear(_ladderEnergy);
        _betaPower = T.One;
    }

    /// <summary>Processes one sample and adapts the coefficients. Returns NaN when the sample is skipped.</summary>
    public T Process(T input, T desired)
    {
        if (!T.IsFinite(input) || !T.IsFinite(desired))
            return T.NaN;

        _forward[0] = input;
        _backward[0] = input;
        for (var m = 1; m <= _stages; m++)
        {
            var k = _reflection[m - 1];
            _forward[m] = _forward[m - 1] - k * _backwardPrevious[m - 1];
            _backward[m] = _backwardPrevious[m - 1] - k * _forward[m - 1];
        }

        var y = T.Zero;
        for (var m = 0; m <= _stages; m++)
            y += _ladder[m] * _backward[m];

        var e = desired - y;
        _betaPower *= _beta;
        var unbias = T.One / (T.One - _betaPower);

        for (var m = 1; m <= _stages; m++)
        {
            var energy = _beta * _latticeEnergy[m - 1] +
                         _oneMinusBeta * (_forward[m - 1] * _forward[m - 1] + _backwardPrevious[m - 1] * _backwardPrevious[m - 1]);
            _latticeEnergy[m - 1] = energy;
            var gradient = _forward[m] * _backwardPrevious[m - 1] + _backward[m] * _forward[m - 1];
            var denominator = _eps + energy * unbias;
            if (denominator > T.Zero)
            {
                var k = _reflection[m - 1] + _muLattice * gradient / denominator;
                _reflection[m - 1] = T.Clamp(k, -_reflectionLimit, _reflectionLimit);
            }
        }

        var ladderStep = _muLadder / T.CreateTruncating(_stages + 1);
        for (var m = 0; m <= _stages; m++)
        {
            var energy = _beta * _ladderEnergy[m] + _oneMinusBeta * _backward[m] * _backward[m];
            _ladderEnergy[m] = energy;
            var denominator = _eps + energy * unbias;
            if (denominator > T.Zero)
                _ladder[m] += ladderStep * e * _backward[m] / denominator;
        }

        Array.Copy(_backward, _backwardPrevious, _backward.Length);
        return y;
    }
}

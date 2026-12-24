namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>Least-squares lattice in <typeparamref name="T"/>. Every recursion stays in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class LslLatticeFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly int _stages;
    private readonly T _lambda;
    private readonly T _initialEnergy;
    private readonly T _energyFloor;
    private readonly T _gammaFloor;
    private readonly T[] _f;
    private readonly T[] _b;
    private readonly T[] _forwardEnergy;
    private readonly T[] _backwardEnergy;
    private readonly T[] _gamma;
    private readonly T[] _bPrevious;
    private readonly T[] _backwardEnergyPrevious;
    private readonly T[] _gammaPrevious;
    private readonly T[] _correlation;
    private readonly T[] _reflectionForward;
    private readonly T[] _reflectionBackward;
    private readonly T[] _ladderCorrelation;
    private readonly T[] _ladder;
    private readonly T[] _historyForward;
    private readonly T[] _historyBackward;
    private T _energy0;
    private T _gammaFinal;
    private int _zeros;
    private int _head;

    /// <summary>Constructs a least-squares lattice.</summary>
    public LslLatticeFilter(int stages, T lambda, T initialEnergy)
    {
        Guard.AgainstNonPositive(stages, nameof(stages));
        AdaptiveArgument.Positive(lambda, nameof(lambda));
        AdaptiveArgument.InRange(lambda, T.Zero, T.One, nameof(lambda));
        AdaptiveArgument.Positive(initialEnergy, nameof(initialEnergy));
        var n = AdaptiveArgument.Count(stages + 1L, nameof(stages));
        var historyLength = AdaptiveArgument.Count((long)stages * stages, nameof(stages));
        _stages = stages;
        _lambda = lambda;
        _initialEnergy = initialEnergy;
        _energyFloor = AdaptiveArgument.Representable<T>(1e-12);
        _gammaFloor = AdaptiveArgument.Representable<T>(1e-12);
        _f = new T[n];
        _b = new T[n];
        _forwardEnergy = new T[n];
        _backwardEnergy = new T[n];
        _gamma = new T[n];
        _bPrevious = new T[n];
        _backwardEnergyPrevious = new T[n];
        _gammaPrevious = new T[n];
        _correlation = new T[n];
        _reflectionForward = new T[stages];
        _reflectionBackward = new T[stages];
        _ladderCorrelation = new T[n];
        _ladder = new T[n];
        _historyForward = new T[historyLength];
        _historyBackward = new T[historyLength];
        Reset();
    }

    /// <summary>Gets the number of lattice stages.</summary>
    public int Stages => _stages;

    /// <summary>Gets the number of taps of the equivalent transversal filter.</summary>
    public int Order => _stages + 1;

    /// <summary>Restarts the filter from scratch.</summary>
    public void Reset()
    {
        Array.Clear(_f);
        Array.Clear(_b);
        Array.Clear(_bPrevious);
        Array.Clear(_correlation);
        Array.Clear(_reflectionForward);
        Array.Clear(_reflectionBackward);
        Array.Clear(_ladderCorrelation);
        Array.Clear(_ladder);
        Array.Clear(_historyForward);
        Array.Clear(_historyBackward);
        _head = 0;
        Array.Fill(_forwardEnergy, _initialEnergy);
        Array.Fill(_backwardEnergy, _initialEnergy);
        Array.Fill(_backwardEnergyPrevious, _initialEnergy);
        Array.Fill(_gamma, T.One);
        Array.Fill(_gammaPrevious, T.One);
        _energy0 = _initialEnergy;
        _gammaFinal = T.One;
        _zeros = _stages + 1;
    }

    /// <summary>Gets the weights of the equivalent transversal filter, in <typeparamref name="T"/>.</summary>
    public T[] GetKernel()
    {
        var m = _stages;
        var older = new T[m + 1][];
        older[0] = [T.One];

        for (var age = m - 1; age >= 0; age--)
        {
            var top = m - age;
            var a = new T[top + 1][];
            var c = new T[top + 1][];
            a[0] = [T.One];
            c[0] = [T.One];
            var slot = (_head - age + m) % m;
            for (var j = 1; j <= top; j++)
            {
                var gf = _historyForward[slot * m + j - 1];
                var gb = _historyBackward[slot * m + j - 1];
                var cOlder = older[j - 1];
                var aSame = a[j - 1];
                var aj = new T[j + 1];
                var cj = new T[j + 1];
                for (var k = 0; k <= j; k++)
                {
                    var shifted = k >= 1 ? cOlder[k - 1] : T.Zero;
                    var same = k <= j - 1 ? aSame[k] : T.Zero;
                    aj[k] = same + gf * shifted;
                    cj[k] = shifted + gb * same;
                }
                a[j] = aj;
                c[j] = cj;
            }
            older = c;
        }

        var kernel = new T[m + 1];
        for (var j = 0; j <= m; j++)
        {
            var cj = older[j];
            for (var k = 0; k <= j; k++)
                kernel[k] += _ladder[j] * cj[k];
        }
        return kernel;
    }

    /// <summary>Processes one sample. Returns <see cref="IFloatingPointIeee754{T}.NaN"/> when the sample is not finite.</summary>
    public T Process(T input, T desired)
    {
        if (!T.IsFinite(input) || !T.IsFinite(desired))
            return T.NaN;

        var m1 = _stages;
        if (input == T.Zero)
        {
            if (_zeros <= m1)
                _zeros++;
        }
        else
            _zeros = 0;

        if (_zeros > m1)
            return T.Zero;

        _f[0] = input;
        _b[0] = input;
        _energy0 = _lambda * _energy0 + input * input;
        _forwardEnergy[0] = _energy0;
        _backwardEnergy[0] = _energy0;
        var floor = _energyFloor * _energy0;

        for (var m = 1; m <= m1; m++)
        {
            var delta = _lambda * _correlation[m - 1] + _bPrevious[m - 1] * _f[m - 1] / _gammaPrevious[m - 1];
            _correlation[m - 1] = delta;
            var gammaF = -delta / _backwardEnergyPrevious[m - 1];
            var gammaB = -delta / _forwardEnergy[m - 1];
            _reflectionForward[m - 1] = gammaF;
            _reflectionBackward[m - 1] = gammaB;
            _f[m] = _f[m - 1] + gammaF * _bPrevious[m - 1];
            _b[m] = _bPrevious[m - 1] + gammaB * _f[m - 1];
            var deltaSquare = delta * delta;
            _forwardEnergy[m] = T.Max(_forwardEnergy[m - 1] - deltaSquare / _backwardEnergyPrevious[m - 1], floor);
            _backwardEnergy[m] = T.Max(_backwardEnergyPrevious[m - 1] - deltaSquare / _forwardEnergy[m - 1], floor);
        }

        _gamma[0] = T.One;
        for (var m = 1; m <= m1 + 1; m++)
        {
            var next = T.Max(_gamma[m - 1] - _b[m - 1] * _b[m - 1] / _backwardEnergy[m - 1], _gammaFloor);
            if (m <= m1)
                _gamma[m] = next;
            else
                _gammaFinal = next;
        }

        var e = desired;
        for (var m = 0; m <= m1; m++)
        {
            _ladderCorrelation[m] = _lambda * _ladderCorrelation[m] + _b[m] * e / _gamma[m];
            _ladder[m] = _ladderCorrelation[m] / _backwardEnergy[m];
            e -= _ladder[m] * _b[m];
        }

        var priorError = _gammaFinal > T.Zero ? e / _gammaFinal : T.Zero;
        _head = (_head + 1) % m1;
        Array.Copy(_reflectionForward, 0, _historyForward, _head * m1, m1);
        Array.Copy(_reflectionBackward, 0, _historyBackward, _head * m1, m1);
        Array.Copy(_b, _bPrevious, _b.Length);
        Array.Copy(_backwardEnergy, _backwardEnergyPrevious, _backwardEnergy.Length);
        Array.Copy(_gamma, _gammaPrevious, _gamma.Length);
        return desired - priorError;
    }

    /// <summary>Processes one sample and returns the a priori error.</summary>
    public T Process(T input, T desired, out T error)
    {
        var y = Process(input, desired);
        error = desired - y;
        return y;
    }
}

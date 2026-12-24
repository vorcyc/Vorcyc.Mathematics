namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>Gradient adaptive step-size LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class GassLmsFilter<T> : AdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly GassVariant _variant;
    private readonly T _muInitial;
    private readonly T _rho;
    private readonly T _alpha;
    private readonly T _muMin;
    private readonly T _muMax;
    private readonly T _leakage;
    private readonly T[] _psi;
    private T _mu;

    /// <summary>Constructs a GASS-LMS filter from already resolved bounds.</summary>
    public GassLmsFilter(int order, GassVariant variant, T mu, T rho, T alpha, T muMin, T muMax, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(muMax, nameof(muMax));
        AdaptiveArgument.Positive(muMin, nameof(muMin));
        if (!(alpha >= T.Zero && alpha < T.One))
            throw new ArgumentOutOfRangeException(nameof(alpha), "alpha must be in [0, 1).");
        AdaptiveArgument.Finite(mu, nameof(mu));
        AdaptiveArgument.Finite(rho, nameof(rho));
        if (muMin > muMax)
            throw new ArgumentOutOfRangeException(nameof(muMin));
        AdaptiveArgument.Leakage(leakage, muMax);
        _variant = variant;
        _muInitial = T.Clamp(mu, muMin, muMax);
        _rho = rho;
        _alpha = alpha;
        _muMin = muMin;
        _muMax = muMax;
        _leakage = leakage;
        _psi = new T[_kernelSize];
        _mu = _muInitial;
    }

    /// <summary>Gets the current step size.</summary>
    public T Mu => _mu;

    /// <inheritdoc />
    protected override void ResetState()
    {
        _mu = _muInitial;
        Array.Clear(_psi);
    }

    /// <inheritdoc />
    public override T Process(T input, T desired, ComputingContext? context = null)
    {
        var y = Push(input, out var offset);
        var e = desired - y;
        if (!T.IsFinite(e))
            return y;

        var x = Regressor(offset);
        T xPsi;
        if (AdaptiveArgument.Vectorized<T>(Order, context))
        {
            var psi = _psi;
            xPsi = SampleKernels.Dot(_samplesView(x), 0, psi, 0, Order, context);
        }
        else
        {
            xPsi = T.Zero;
            for (var i = 0; i < x.Length; i++)
                xPsi += x[i] * _psi[i];
        }

        var next = _mu + _rho * e * xPsi;
        _mu = T.Clamp(next, _muMin, _muMax);
        var decay = T.One - _leakage * _mu;
        var step = _mu * e;
        for (var i = 0; i < x.Length; i++)
        {
            SetWeight(i, decay * _b[i] + step * x[i]);
            _psi[i] = _variant switch
            {
                GassVariant.Benveniste => _psi[i] - _mu * x[i] * xPsi + e * x[i],
                GassVariant.Ang => _alpha * _psi[i] + e * x[i],
                _ => e * x[i],
            };
        }
        return y;
    }

    private static T[] _samplesView(ReadOnlySpan<T> x)
    {
        var copy = new T[x.Length];
        x.CopyTo(copy);
        return copy;
    }
}

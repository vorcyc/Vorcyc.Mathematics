namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.Numerics;


/// <summary>Complex LMS in <typeparamref name="T"/>.</summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class ComplexLmsFilter<T> : ComplexAdaptiveFilter<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    private readonly T _mu;
    private readonly T _keep;

    /// <summary>Constructs a complex LMS filter.</summary>
    public ComplexLmsFilter(int order, T mu, T leakage = default) : base(order)
    {
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Leakage(leakage, mu);
        _mu = mu;
        _keep = T.One - leakage * mu;
    }

    /// <inheritdoc />
    public override Complex<T> Process(Complex<T> input, Complex<T> desired, ComputingContext? context = null)
    {
        var offset = Push(input);
        var y = Output(offset, context);
        var er = desired.Real - y.Real;
        var ei = desired.Imaginary - y.Imaginary;
        if (!T.IsFinite(er) || !T.IsFinite(ei))
            return y;
        AdaptTaps(offset, _keep, _mu * er, _mu * ei, context);
        return y;
    }
}

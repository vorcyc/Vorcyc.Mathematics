namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;


/// <summary>
/// Represents the second-order Volterra NLMS Adaptive filter: a truncated Volterra series, i.e. a linear FIR part and a quadratic part,
/// y(n) = Σ<sub>i</sub> h[i]·x(n−i) + Σ<sub>i≤j</sub> q[i,j]·x(n−i)·x(n−j),
/// so it can learn weakly nonlinear systems (loudspeaker and amplifier distortion, nonlinear channels) that a linear filter cannot.
/// The filter is linear in its coefficients: both blocks are adapted by the NLMS algorithm, each normalized by the power of its own regressor.
/// </summary>
/// <remarks>
/// <para>
/// The linear part has <see cref="AdaptiveFilterFp32.Order"/> taps (<c>Kernel</c>), the quadratic part uses the newest <see cref="QuadraticOrder"/> samples and has
/// QuadraticOrder·(QuadraticOrder + 1)/2 coefficients (<see cref="QuadraticKernel"/>, see <see cref="QuadraticIndex(int, int)"/> for the layout).
/// After an adaptation step the a posteriori error is e·(1 − μ − μ<sub>q</sub>), so the algorithm is stable for μ + μ<sub>q</sub> &lt; 2.
/// </para>
/// <para>
/// The quadratic coefficients are part of the filter output, but the inherited <c>Tf</c> and frequency response describe the linear part only.
/// The quadratic coefficients are not touched by <see cref="AdaptiveFilterFp32.Reset"/> or by <see cref="AdaptiveFilterFp32.Init(float[])"/>, use <see cref="InitQuadratic(ReadOnlySpan{float})"/>.
/// The quadratic regressor is the product of the input samples, so its power depends on the 4th power of the level of the input:
/// for a nearly constant (DC) input the quadratic and linear parts cannot be told apart and the quadratic block is not identifiable.
/// </para>
/// <para>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// </para>
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public class VolterraNlmsFilterFp32 : AdaptiveFilterFp32
{
    private readonly VolterraNlmsFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="VolterraNlmsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    public VolterraNlmsFilterFp32(int order, int quadraticOrder, float mu = 0.3f, float quadraticMu = 0.3f, float eps = 1e-3f) : base(order)
    {
        Guard.AgainstNonPositive(quadraticOrder, nameof(quadraticOrder));
        if (quadraticOrder > order)
            throw new ArgumentOutOfRangeException(nameof(quadraticOrder), "quadraticOrder must not exceed the order of the linear part.");
        AdaptiveArgument.Positive(mu, nameof(mu));
        AdaptiveArgument.Positive(quadraticMu, nameof(quadraticMu));
        if (!(mu + quadraticMu < 2))
            throw new ArgumentOutOfRangeException(nameof(quadraticMu), "mu + quadraticMu must be less than 2.");
        AdaptiveArgument.NonNegative(eps, nameof(eps));
        _impl = new VolterraNlmsFilter<float>(order, quadraticOrder, mu, quadraticMu, eps);
        Bind(_impl);
    }

    /// <summary>Gets the memory of the quadratic part.</summary>
    public int QuadraticOrder => _impl.QuadraticOrder;

    /// <summary>Gets a copy of the quadratic coefficients.</summary>
    public float[] QuadraticKernel => _impl.QuadraticKernel;

    /// <summary>Gets the position of the coefficient of x(n−i)·x(n−j).</summary>
    public int QuadraticIndex(int i, int j) => _impl.QuadraticIndex(i, j);

    /// <summary>Inits the quadratic coefficients. The linear part uses <see cref="AdaptiveFilterFp32.Init(float[])"/>.</summary>
    public void InitQuadratic(ReadOnlySpan<float> weights) => _impl.InitQuadratic(weights);

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);

    /// <summary>
    /// Applies the filter with its current coefficients (no adaptation). The quadratic part is not an FIR filter,
    /// so the samples always go through <see cref="Process(float)"/> and <paramref name="method"/> is ignored.
    /// </summary>
    public override SignalFp32 ApplyTo(SignalFp32 signal, FilteringMethod method = FilteringMethod.Auto)
        => SignalFp32.FromCopy(ProcessAllSamples(signal.Samples), signal.SamplingRate);
}

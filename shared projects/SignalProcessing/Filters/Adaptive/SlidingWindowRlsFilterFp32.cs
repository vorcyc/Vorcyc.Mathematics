namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;
using Vorcyc.Mathematics;

using System.Numerics;


/// <summary>
/// Represents the sliding-window RLS Adaptive filter: after every adapted sample the weights are the exact least-squares solution over the last
/// <c>window</c> adapted samples only (a rectangular window, no exponential forgetting):
/// w = argmin Σ (d(i) − wT x(i))² + delta · ‖w − w<sub>0</sub>‖².
/// A sample that leaves the window is removed from the solution again (a rank-one downdate), so a change of the system is tracked exactly
/// <c>window</c> samples later and a burst of outliers disappears completely once it has left the window; with an exponential
/// window (<see cref="RlsFilterFp32"/>) it fades out only gradually.
/// </summary>
/// <remarks>
/// <para>
/// The inverse correlation matrix is updated in <c>T</c> in O(order²) per sample; the window of the last <c>window</c> regressors and
/// targets is stored (<c>window · order</c> values). A downdate is numerically delicate (it is the inverse of an update),
/// so the matrix and the weights are recomputed from the window every <c>refreshInterval</c> samples (a Cholesky solve, O(window · order² + order³)).
/// <c>w<sub>0</sub></c> are the weights at the last <see cref="AdaptiveFilterFp32.Init(float[])"/> or <see cref="AdaptiveFilterFp32.Reset"/> (zero for a new filter): the small regularization <c>delta</c> pulls the solution
/// towards them when the window does not excite all directions.
/// </para>
/// <para>
/// Only adapted samples enter the window. Frozen filtering (<see cref="AdaptiveFilterFp32.Process(float)"/>, <c>ProcessAllSamples</c>) does not change the weights
/// and the window, it only extends the signal history.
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
public class SlidingWindowRlsFilterFp32 : AdaptiveFilterFp32
{
    private readonly SlidingWindowRlsFilter<float> _impl;

    // live storage: reflection tests mutate these and the next Process must see the change
    private readonly float[] _windowRegressors;
    private int _head;
    private long _sinceRefresh;

    /// <summary>
    /// Constructs <see cref="SlidingWindowRlsFilterFp32"/> of given <paramref name="order"/>.
    /// </summary>
    /// <param name="order">Filter order</param>
    /// <param name="window">Length of the window in samples; at least <paramref name="order"/> to determine all weights</param>
    /// <param name="delta">Regularization: the matrix is initialized with delta · I and keeps this share, a small positive value compared to the energy of the regressor over the window</param>
    /// <param name="refreshInterval">The matrix and the weights are recomputed from the window every this number of samples (0 for never); <paramref name="window"/> if omitted</param>
    public SlidingWindowRlsFilterFp32(int order, int window, float delta = 1e-3f, int? refreshInterval = null) : base(order)
    {
        Guard.AgainstNonPositive(window, nameof(window));
        AdaptiveArgument.Positive(delta, nameof(delta));
        if (window < order)
            throw new ArgumentOutOfRangeException(nameof(window), "window must not be shorter than order.");
        if (refreshInterval is < 0)
            throw new ArgumentOutOfRangeException(nameof(refreshInterval), "refreshInterval must not be negative.");
        var windowLength = AdaptiveArgument.Count((long)window * order, nameof(window));

        _windowRegressors = new float[windowLength];
        _impl = new SlidingWindowRlsFilter<float>(order, window, delta, refreshInterval ?? window, _windowRegressors);
        Bind(_impl);
    }

    /// <summary>Gets the length of the window in samples.</summary>
    public int Window => _impl.Window;

    /// <inheritdoc />
    public override void Reset()
    {
        base.Reset();
        PullCursor();
    }

    /// <inheritdoc />
    protected override void ResetState()
    {
        base.ResetState();
        PullCursor();
    }

    /// <inheritdoc />
    public override float Process(float input, float desired) => Process(input, desired, null);

    /// <inheritdoc />
    public override float Process(float input, float desired, ComputingContext? context = null)
        => Adapt(input, desired, context, stepContext => SlidingWindowRlsFilter<float>.Step(_impl, ref _head, ref _sinceRefresh, _windowRegressors, input, desired, stepContext));

    private void PullCursor()
    {
        _head = _impl.Head;
        _sinceRefresh = _impl.SinceRefresh;
    }
}

namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System.Numerics;

/// <summary>
/// Mean and covariance of the state (level, slope) in <typeparamref name="T"/>. The slope parts are not used by <see cref="KalmanTrendModel.LocalLevel"/>.
/// </summary>
internal struct KalmanTrendMoments<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    public T Level;
    public T Slope;

    /// <summary>Variance of the level.</summary>
    public T P00;

    /// <summary>Covariance of the level and the slope.</summary>
    public T P01;

    /// <summary>Variance of the slope.</summary>
    public T P11;
}

/// <summary>
/// State of the forward recursion after a sample. Copying it gives a checkpoint the recursion can be replayed from.
/// </summary>
internal struct KalmanTrendState<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    public KalmanTrendMoments<T> X;

    /// <summary>Number of samples in a row that the gate has rejected.</summary>
    public int Rejected;
}

[Flags]
internal enum KalmanTrendStepFlags : byte
{
    None = 0,
    Missing = 1,
    Rejected = 2,
    Break = 4,
}

/// <summary>What one step of the forward recursion saw.</summary>
internal struct KalmanTrendStep<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>The state predicted for this sample, after the inflation of a break, before the measurement is used.</summary>
    public KalmanTrendMoments<T> Predicted;

    /// <summary>Measurement minus prediction. NaN for a missing sample.</summary>
    public T Innovation;

    /// <summary>Variance of the innovation. NaN for a missing sample.</summary>
    public T Variance;

    public KalmanTrendStepFlags Flags;
}

/// <summary>
/// The recursion of the Kalman filter and of the Rauch-Tung-Striebel smoother for <see cref="KalmanTrendModel"/>,
/// in <typeparamref name="T"/>, with the closed 1×1 and 2×2 formulas. Samples that are not finite are missing:
/// the state is predicted and no measurement is used. The 2×2 update stays scalar.
/// </summary>
/// <remarks>
/// <para>
/// <b>Gate.</b> With a gate of <c>g</c> sigmas a measurement whose innovation exceeds <c>g</c> times its standard deviation is rejected like a missing
/// one (the filter coasts). A step of the signal would be rejected for ever, so after <see cref="Patience"/> rejections in a row the next measurement is
/// taken for a break: the variance of the state is inflated and the measurement is used.
/// </para>
/// <para>
/// <b>Start.</b> The state starts at the first finite sample with a very large variance (<see cref="DiffuseFactor"/> times the measurement
/// variance).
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
internal sealed class KalmanTrendCore<T>
    where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
{
    /// <summary>Variance of the initial state, in units of the measurement variance.</summary>
    internal const double DiffuseFactor = 1e4;

    /// <summary>Measurements rejected in a row before the next one is a break.</summary>
    internal const int Patience = 3;

    private readonly bool _trend;
    private readonly T _r;
    private readonly T _q;
    private readonly T _gate2;
    private readonly T _diffuse;
    private readonly T _two;

    /// <param name="model">Model</param>
    /// <param name="ratio">Process noise variance over the measurement noise variance</param>
    /// <param name="measurementVariance">Measurement noise variance, positive</param>
    /// <param name="gateSigma">Gate in standard deviations of the innovation, 0 for no gate</param>
    public KalmanTrendCore(KalmanTrendModel model, T ratio, T measurementVariance, T gateSigma)
    {
        _trend = model == KalmanTrendModel.LocalTrend;
        _r = measurementVariance;
        _q = ratio * measurementVariance;
        _gate2 = gateSigma * gateSigma;
        _two = T.CreateTruncating(2);
        _diffuse = T.CreateTruncating(DiffuseFactor) * measurementVariance;
    }

    public bool IsTrend => _trend;

    /// <summary>Starts the recursion at <paramref name="level"/>.</summary>
    public void Init(ref KalmanTrendState<T> state, T level)
    {
        state.X.Level = level;
        state.X.Slope = T.Zero;
        state.X.P00 = _diffuse;
        state.X.P01 = T.Zero;
        state.X.P11 = _trend ? _diffuse : T.Zero;
        state.Rejected = 0;
    }

    /// <summary>One sample: predicts the state and, if the sample is finite and passes the gate, corrects it.</summary>
    public void Step(ref KalmanTrendState<T> state, T z, bool finite, out KalmanTrendStep<T> step)
    {
        KalmanTrendMoments<T> p;
        if (_trend)
        {
            p.Level = state.X.Level + state.X.Slope;
            p.Slope = state.X.Slope;
            p.P00 = state.X.P00 + _two * state.X.P01 + state.X.P11;
            p.P01 = state.X.P01 + state.X.P11;
            p.P11 = state.X.P11 + _q;
        }
        else
        {
            p.Level = state.X.Level;
            p.Slope = T.Zero;
            p.P00 = state.X.P00 + _q;
            p.P01 = T.Zero;
            p.P11 = T.Zero;
        }

        step = default;
        var update = false;
        var innovation = T.NaN;
        var variance = T.NaN;

        if (finite)
        {
            innovation = z - p.Level;
            variance = p.P00 + _r;
            update = true;

            if (_gate2 > T.Zero && innovation * innovation > _gate2 * variance)
            {
                if (state.Rejected < Patience)
                {
                    update = false;
                    state.Rejected++;
                    step.Flags |= KalmanTrendStepFlags.Rejected;
                }
                else
                {
                    p.P00 += _diffuse;
                    if (_trend)
                        p.P11 += _diffuse;

                    variance = p.P00 + _r;
                    state.Rejected = 0;
                    step.Flags |= KalmanTrendStepFlags.Break;
                }
            }
            else
            {
                state.Rejected = 0;
            }
        }
        else
        {
            step.Flags |= KalmanTrendStepFlags.Missing;
        }

        step.Predicted = p;
        step.Innovation = innovation;
        step.Variance = variance;

        if (!update)
        {
            state.X = p;
            return;
        }

        var shrink = _r / variance;
        if (_trend)
        {
            var k1 = p.P01 / variance;
            state.X.Level = p.Level + p.P00 / variance * innovation;
            state.X.Slope = p.Slope + k1 * innovation;
            state.X.P00 = p.P00 * shrink;
            state.X.P01 = p.P01 * shrink;
            var p11 = p.P11 - p.P01 * k1;
            state.X.P11 = p11 > T.Zero ? p11 : T.Zero;
        }
        else
        {
            state.X.Level = p.Level + p.P00 / variance * innovation;
            state.X.Slope = T.Zero;
            state.X.P00 = p.P00 * shrink;
            state.X.P01 = T.Zero;
            state.X.P11 = T.Zero;
        }
    }

    /// <summary>One Rauch-Tung-Striebel step backwards. The 2×2 gain stays scalar.</summary>
    public void Smooth(
        in KalmanTrendMoments<T> filtered,
        in KalmanTrendMoments<T> predictedNext,
        in KalmanTrendMoments<T> smoothedNext,
        bool covariance,
        out KalmanTrendMoments<T> smoothed)
    {
        smoothed = default;

        if (!_trend)
        {
            var c = predictedNext.P00 > T.Zero ? filtered.P00 / predictedNext.P00 : T.Zero;
            smoothed.Level = filtered.Level + c * (smoothedNext.Level - predictedNext.Level);
            if (covariance)
                smoothed.P00 = filtered.P00 + c * c * (smoothedNext.P00 - predictedNext.P00);
            return;
        }

        var a = predictedNext.P00;
        var b = predictedNext.P01;
        var d = predictedNext.P11;
        var det = a * d - b * b;

        var c00 = T.Zero;
        var c01 = T.Zero;
        var c10 = T.Zero;
        var c11 = T.Zero;
        if (det > T.Zero && T.IsFinite(det))
        {
            var m00 = filtered.P00 + filtered.P01;
            var m01 = filtered.P01;
            var m10 = filtered.P01 + filtered.P11;
            var m11 = filtered.P11;
            var inv = T.One / det;
            c00 = (m00 * d - m01 * b) * inv;
            c01 = (m01 * a - m00 * b) * inv;
            c10 = (m10 * d - m11 * b) * inv;
            c11 = (m11 * a - m10 * b) * inv;
        }

        var dl = smoothedNext.Level - predictedNext.Level;
        var ds = smoothedNext.Slope - predictedNext.Slope;
        smoothed.Level = filtered.Level + c00 * dl + c01 * ds;
        smoothed.Slope = filtered.Slope + c10 * dl + c11 * ds;

        if (covariance)
        {
            var d00 = smoothedNext.P00 - predictedNext.P00;
            var d01 = smoothedNext.P01 - predictedNext.P01;
            var d11 = smoothedNext.P11 - predictedNext.P11;
            var t00 = c00 * d00 + c01 * d01;
            var t01 = c00 * d01 + c01 * d11;
            var t10 = c10 * d00 + c11 * d01;
            var t11 = c10 * d01 + c11 * d11;
            smoothed.P00 = filtered.P00 + t00 * c00 + t01 * c01;
            smoothed.P01 = filtered.P01 + t00 * c10 + t01 * c11;
            smoothed.P11 = filtered.P11 + t10 * c10 + t11 * c11;
        }
    }
}

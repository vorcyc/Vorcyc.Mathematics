using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

public static partial class SystemIdentification
{
    /// <summary>ARX model. One least-squares pass.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Arx<T>(IdData<T> data, int na, int nb, int nk = 1, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => PolynomialModel<T>.Arx(data, na, nb, nk, context);

    /// <summary>ARMAX model. Extended least squares, eight iterations.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Armax<T>(IdData<T> data, int na, int nb, int nc, int nk = 1, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => PolynomialModel<T>.Armax(data, na, nb, nc, nk, context);

    /// <summary>Output-error model. Seeded from ARX, then twelve simulation iterations.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Oe<T>(IdData<T> data, int nb, int nf, int nk = 1, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => PolynomialModel<T>.Oe(data, nb, nf, nk, context);

    /// <summary>Box–Jenkins model. Output-error plant, then an ARMA fit of the simulation residual.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModel<T> Bj<T>(IdData<T> data, int nb, int nc, int nd, int nf, int nk = 1, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => PolynomialModel<T>.Bj(data, nb, nc, nd, nf, nk, context);

    /// <summary>Subspace state-space estimate.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModel<T> N4Sid<T>(IdData<T> data, int order, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
        => StateSpaceModel<T>.N4Sid(data, order, context);

    /// <summary>
    /// Prediction-error state-space estimate. Starts from <see cref="N4Sid{T}"/> and keeps an output-error polynomial realization when that simulates better.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModel<T> Ssest<T>(IdData<T> data, int order, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        var subspace = N4Sid<T>(data, order, context);
        int numerator = order > 1 ? order : 1;
        var outputError = Oe<T>(data, nb: numerator, nf: order, nk: 0, context);
        if (Compare<T>(outputError, data) > Compare<T>(subspace, data))
            return StateSpaceModel<T>.FromPlant(outputError.B, outputError.F, outputError.Delay);
        return subspace;
    }

    /// <summary>
    /// Discrete transfer function with <paramref name="poles"/> poles and <paramref name="zeros"/> zeros, estimated as an output-error model.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static TransferFunction<T> Tfest<T>(IdData<T> data, int poles, int zeros, int delay = 0, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        if (poles < 1 || zeros < 0 || delay < 0)
            throw new ArgumentOutOfRangeException(nameof(poles));
        var model = Oe<T>(data, nb: zeros + 1, nf: poles, nk: delay, context);
        var numerator = new T[delay + model.B.Length];
        model.B.CopyTo(numerator, delay);
        var denominator = new T[model.F.Length];
        model.F.CopyTo(denominator, 0);
        return new TransferFunction<T>(numerator, denominator);
    }

    /// <summary>Simulates <paramref name="model"/> on <paramref name="data"/>.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T[] Sim<T>(IIdentifiedModel<T> model, IdData<T> data)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(model);
        return model.Simulate(data);
    }

    /// <summary>Measured output minus the simulation.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T[] Resid<T>(IIdentifiedModel<T> model, IdData<T> data)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        ArgumentNullException.ThrowIfNull(data);
        T[] simulated = Sim<T>(model, data);
        var residuals = new T[data.Output.Length];
        for (int i = 0; i < residuals.Length; i++)
            residuals[i] = data.Output[i] - simulated[i];
        return residuals;
    }

    /// <summary>
    /// Percent fit <c>100 * (1 - ||y - ŷ|| / ||y - mean(y)||)</c> on the simulated output.
    /// The result is <typeparamref name="T"/>, the same type as the samples.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static T Compare<T>(IIdentifiedModel<T> model, IdData<T> data)
        where T : unmanaged, IFloatingPointIeee754<T>, IMinMaxValue<T>
    {
        T[] residual = Resid<T>(model, data);
        int n = data.Output.Length;
        T mean = T.Zero;
        for (int i = 0; i < n; i++)
            mean += data.Output[i];
        mean /= T.CreateTruncating(n);

        T error = T.Zero;
        T scale = T.Zero;
        for (int i = 0; i < n; i++)
        {
            error += residual[i] * residual[i];
            T centered = data.Output[i] - mean;
            scale += centered * centered;
        }

        if (scale == T.Zero)
            return error == T.Zero ? T.CreateTruncating(100) : T.Zero;
        return T.CreateTruncating(100) * (T.One - T.Sqrt(error / scale));
    }
}

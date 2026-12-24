using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// System-identification entry points: polynomial and state-space estimators, plus simulation, residuals, and fit.
/// </summary>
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
    public static PolynomialModelFp32 Arx(IdDataFp32 data, int na, int nb, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return PolynomialModelFp32.FromGeneric(Arx<float>(data.ToGeneric(), na, nb, nk, context));
    }

    /// <summary>ARMAX model. Extended least squares, eight iterations.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModelFp32 Armax(IdDataFp32 data, int na, int nb, int nc, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return PolynomialModelFp32.FromGeneric(Armax<float>(data.ToGeneric(), na, nb, nc, nk, context));
    }

    /// <summary>Output-error model. Seeded from ARX, then twelve simulation iterations.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModelFp32 Oe(IdDataFp32 data, int nb, int nf, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return PolynomialModelFp32.FromGeneric(Oe<float>(data.ToGeneric(), nb, nf, nk, context));
    }

    /// <summary>Box–Jenkins model. Output-error plant, then an ARMA fit of the simulation residual.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static PolynomialModelFp32 Bj(IdDataFp32 data, int nb, int nc, int nd, int nf, int nk = 1, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return PolynomialModelFp32.FromGeneric(Bj<float>(data.ToGeneric(), nb, nc, nd, nf, nk, context));
    }

    /// <summary>Subspace state-space estimate.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModelFp32 N4Sid(IdDataFp32 data, int order, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return StateSpaceModelFp32.FromGeneric(N4Sid<float>(data.ToGeneric(), order, context));
    }

    /// <summary>
    /// Prediction-error state-space estimate. Starts from <see cref="N4Sid"/> and keeps an output-error polynomial realization when that simulates better.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static StateSpaceModelFp32 Ssest(IdDataFp32 data, int order, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return StateSpaceModelFp32.FromGeneric(Ssest<float>(data.ToGeneric(), order, context));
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
    public static TransferFunctionFp32 Tfest(IdDataFp32 data, int poles, int zeros, int delay = 0, ComputingContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        TransferFunction<float> transfer = Tfest<float>(data.ToGeneric(), poles, zeros, delay, context);
        return new TransferFunctionFp32((float[])transfer.Numerator.Clone(), (float[])transfer.Denominator.Clone());
    }

    /// <summary>Simulates <paramref name="model"/> on <paramref name="data"/>.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static float[] Sim(IIdentifiedModelFp32 model, IdDataFp32 data)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(data);
        return Sim<float>(AsGeneric(model), data.ToGeneric());
    }

    /// <summary>Measured output minus the simulation.</summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static float[] Resid(IIdentifiedModelFp32 model, IdDataFp32 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Resid<float>(AsGeneric(model), data.ToGeneric());
    }

    /// <summary>
    /// Percent fit <c>100 * (1 - ||y - ŷ|| / ||y - mean(y)||)</c> on the simulated output.
    /// </summary>
    /// <remarks>
    /// <para><c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>. That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.</para>
    /// Precision is the type argument written by the caller.
    /// A wider computation writes <c>&lt;double&gt;</c>.
    /// The library does not widen a <c>float</c> path.
    /// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
    /// </remarks>
    public static double Compare(IIdentifiedModelFp32 model, IdDataFp32 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        float fit = Compare<float>(AsGeneric(model), data.ToGeneric());
        return (double)fit;
    }

    static IIdentifiedModel<float> AsGeneric(IIdentifiedModelFp32 model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (model is PolynomialModelFp32 polynomial)
            return polynomial.ToGeneric();
        if (model is StateSpaceModelFp32 stateSpace)
            return stateSpace.ToGeneric();
        return new LegacyIdentifiedModel(model);
    }

    sealed class LegacyIdentifiedModel : IIdentifiedModel<float>
    {
        private readonly IIdentifiedModelFp32 _model;

        public LegacyIdentifiedModel(IIdentifiedModelFp32 model) => _model = model;

        public float[] Simulate(IdData<float> data)
        {
            var legacy = new IdDataFp32(data.Output, data.Input, (float)data.SampleTime);
            return _model.Simulate(legacy);
        }
    }
}

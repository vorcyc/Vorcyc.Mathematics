using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Identification;

/// <summary>
/// Polynomial plant <c>A y = B/F u + C/D e</c>. Coefficients use the monic left-side convention:
/// <c>A = [1, a1, …]</c> means <c>y + a1 y(t-1) + …</c>.
/// </summary>
public sealed class PolynomialModelFp32 : IIdentifiedModelFp32
{
    private PolynomialModelFp32(string kind, float[] a, float[] b, float[] c, float[] d, float[] f, int delay)
    {
        Kind = kind;
        A = a;
        B = b;
        C = c;
        D = d;
        F = f;
        Delay = delay;
    }

    /// <summary>
    /// Gets the polynomial structure name stored with the coefficients.
    /// </summary>
    public string Kind { get; }
    /// <summary>
    /// Gets the A polynomial coefficients. The leading coefficient is 1.
    /// </summary>
    public float[] A { get; }
    /// <summary>
    /// Gets the B polynomial coefficients.
    /// </summary>
    public float[] B { get; }
    /// <summary>
    /// Gets the C noise-numerator coefficients.
    /// </summary>
    public float[] C { get; }
    /// <summary>
    /// Gets the D disturbance coefficients.
    /// </summary>
    public float[] D { get; }
    /// <summary>
    /// Gets the F polynomial coefficients.
    /// </summary>
    public float[] F { get; }
    /// <summary>
    /// Gets the input delay in samples.
    /// </summary>
    public int Delay { get; }

    /// <summary>ARX model. One least-squares pass, <c>C = D = F = 1</c>.</summary>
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
        return FromGeneric(PolynomialModel<float>.Arx(data.ToGeneric(), na, nb, nk, context));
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
        return FromGeneric(PolynomialModel<float>.Armax(data.ToGeneric(), na, nb, nc, nk, context));
    }

    /// <summary>Output-error model. Seeded from ARX, then twelve simulation iterations. The lowest simulation error is kept.</summary>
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
        return FromGeneric(PolynomialModel<float>.Oe(data.ToGeneric(), nb, nf, nk, context));
    }

    /// <summary>Box–Jenkins model. Output-error plant, then an ARMA fit of the simulation residual for <c>C</c> and <c>D</c>.</summary>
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
        return FromGeneric(PolynomialModel<float>.Bj(data.ToGeneric(), nb, nc, nd, nf, nk, context));
    }

    /// <summary>Noise-free simulation. The denominator is <see cref="F"/> when it has more than one coefficient, otherwise <see cref="A"/>.</summary>
    public float[] Simulate(IdDataFp32 data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return ToGeneric().Simulate(data.ToGeneric());
    }

    /// <summary>Noise-free plant simulation. Delegates to <see cref="PolynomialModel{T}.SimulatePlant"/>.</summary>
    public static float[] SimulatePlant(float[] b, float[] denominator, int delay, float[] input, float[]? measured)
        => PolynomialModel<float>.SimulatePlant(b, denominator, delay, input, measured);

    internal static PolynomialModelFp32 FromGeneric(PolynomialModel<float> model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return new PolynomialModelFp32(
            model.Kind,
            (float[])model.A.Clone(),
            (float[])model.B.Clone(),
            (float[])model.C.Clone(),
            (float[])model.D.Clone(),
            (float[])model.F.Clone(),
            model.Delay);
    }

    internal PolynomialModel<float> ToGeneric()
        => PolynomialModel<float>.Adopt(Kind, A, B, C, D, F, Delay);
}

/// <summary>Model that can simulate an output record from <see cref="IdDataFp32"/>.</summary>
public interface IIdentifiedModelFp32
{
    /// <summary>
    /// Simulates the model output for the identification record.
    /// </summary>
    /// <param name="data">Input and output record to simulate.</param>
    /// <returns>The simulated output samples.</returns>
    /// <exception cref="ArgumentNullException">Implementations throw when data is null.</exception>
    float[] Simulate(IdDataFp32 data);
}

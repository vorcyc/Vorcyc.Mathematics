namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>
/// Represents the least-squares lattice (LSL) Adaptive filter in the joint-process form, the recursive least-squares lattice algorithm with
/// a posteriori errors (Haykin): the lattice computes the exact exponentially weighted least-squares forward and backward predictions of
/// every order, and a ladder of the cross-correlations of the backward errors with the desired signal gives the least-squares estimate of the desired signal.
/// It solves the same problem as <see cref="RlsFilterFp32"/> with the same convergence, but needs only O(stages) operations per sample (RLS: O(order²))
/// and no matrix; the equivalent transversal filter has <c>stages + 1</c> taps.
/// </summary>
/// <remarks>
/// <para>
/// All recursions run in <c>T</c>. A regressor of zeros (digital silence, the last <c>stages + 1</c> input samples are zero) is skipped, so a gap leaves the
/// filter untouched, like <see cref="RlsFilterFp32"/>; the prediction error energies are kept above a tiny share (1e-12) of the input energy, so a constant or
/// noise-free sinusoidal input (whose higher-order errors decay below the rounding noise) cannot turn the recursions into NaN.
/// The initial energies <c>initialEnergy</c> play the role of the regularization of RLS and fade with the forgetting.
/// </para>
/// <para>
/// This class is not an <see cref="AdaptiveFilterFp32"/>: the weights of the transversal form are not stored, call <see cref="GetKernel"/> to compute them
/// (O(stages³), for inspection and system identification, not for every sample). It needs the reflection coefficients of the last <c>stages</c> samples,
/// 2 · stages² values of memory.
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
public sealed class LslLatticeFilterFp32
{
    private readonly LslLatticeFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="LslLatticeFilterFp32"/> of given number of lattice stages; the equivalent transversal filter has <paramref name="stages"/> + 1 taps.
    /// </summary>
    /// <param name="stages">Number of lattice stages</param>
    /// <param name="lambda">Forgetting factor in (0, 1]</param>
    /// <param name="initialEnergy">Initial value of the prediction error energies (the regularization), a small positive value compared to the energy of the input</param>
    public LslLatticeFilterFp32(int stages, float lambda = 0.99f, float initialEnergy = 1e-2f)
    {
        _impl = new LslLatticeFilter<float>(stages, lambda, initialEnergy);
    }

    /// <summary>Gets the number of lattice stages.</summary>
    public int Stages => _impl.Stages;

    /// <summary>Gets the number of taps of the equivalent transversal filter.</summary>
    public int Order => _impl.Order;

    /// <summary>Restarts the filter from scratch.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>Gets the weights of the equivalent transversal filter.</summary>
    public float[] GetKernel() => _impl.GetKernel();

    /// <summary>
    /// Processes one sample of input and desired signals and adapts the coefficients.
    /// </summary>
    /// <param name="input">Sample of input signal</param>
    /// <param name="desired">Sample of desired signal</param>
    /// <returns>A priori filter output; NaN when the input or the desired sample is not finite</returns>
    public float Process(float input, float desired) => _impl.Process(input, desired);

    /// <summary>
    /// Processes one sample of input and desired signals, adapts the coefficients and returns the error as well.
    /// </summary>
    public float Process(float input, float desired, out float error)
    {
        var y = Process(input, desired);
        error = desired - y;
        return y;
    }
}

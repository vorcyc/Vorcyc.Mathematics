namespace Vorcyc.Mathematics.SignalProcessing.Filters.Adaptive;

using System.Numerics;


/// <summary>
/// Represents the gradient adaptive lattice (GAL) Adaptive filter in the lattice-ladder form (joint-process estimator):
/// a lattice of <c>stages</c> stages decorrelates the input into the backward prediction errors, and an
/// adaptive ladder combines them to estimate the desired signal. The reflection coefficients and the ladder coefficients are
/// adapted by normalized gradient steps. Because the backward errors are (nearly) uncorrelated, the convergence does not depend on the
/// eigenvalue spread of the input, so it converges much faster than <see cref="LmsFilterFp32"/> for colored input at O(stages) cost per sample.
/// The noise of the gradient steps of the reflection coefficients limits the accuracy: for very clean (high SNR) system identification
/// prefer <see cref="RlsFilterFp32"/> or <see cref="QrdRlsFilterFp32"/>.
/// </summary>
/// <remarks>
/// <c>float</c> phase loses its fraction after about 2^24 samples. <c>float</c> power sums, least squares, inverse correlation matrices, and Kalman covariances stay in <c>float</c>.
/// That differs from the previous double-then-cast results. Under weak excitation a <c>float</c> inverse correlation matrix hits its growth limit sooner.
/// Precision is the type argument written by the caller.
/// A wider computation writes <c>&lt;double&gt;</c>.
/// The library does not widen a <c>float</c> path.
/// FFT for a type other than <see cref="float"/> or <see cref="double"/> needs <c>FftBackend&lt;T&gt;.Register</c>.
/// </remarks>
public sealed class GalLatticeFilterFp32
{
    private readonly GalLatticeFilter<float> _impl;

    /// <summary>
    /// Constructs <see cref="GalLatticeFilterFp32"/> of given number of lattice stages; the equivalent transversal filter has <paramref name="stages"/> + 1 taps.
    /// </summary>
    public GalLatticeFilterFp32(int stages, float muLattice = 0.001f, float muLadder = 0.3f, float beta = 0.99f, float eps = 1e-6f)
    {
        _impl = new GalLatticeFilter<float>(stages, muLattice, muLadder, beta, eps);
    }

    /// <summary>Gets the number of lattice stages.</summary>
    public int Stages => _impl.Stages;

    /// <summary>Gets a copy of the reflection coefficients.</summary>
    public float[] ReflectionCoefficients => _impl.ReflectionCoefficients;

    /// <summary>Gets a copy of the ladder coefficients.</summary>
    public float[] LadderCoefficients => _impl.LadderCoefficients;

    /// <summary>Restarts the filter.</summary>
    public void Reset() => _impl.Reset();

    /// <summary>Processes one sample and adapts the coefficients.</summary>
    public float Process(float input, float desired) => _impl.Process(input, desired);
}

using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms.ModeDecomposition;

/// <summary>
/// Unified entry points for mode-decomposition algorithms (Signal Studio / apps).
/// </summary>
public static class ModeDecomposer
{
    /// <summary>
    /// Decomposes signal into intrinsic mode functions by calling EmpiricalModeDecomposition.Decompose.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">EMD options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>EmdResult of T.</returns>
    public static EmdResult<T> Emd<T>(
        ReadOnlySpan<T> signal,
        EmdOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => EmpiricalModeDecomposition.Decompose(signal, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes signal with ensemble empirical mode decomposition.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">Ensemble options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>EmdResult of T.</returns>
    public static EmdResult<T> Eemd<T>(
        ReadOnlySpan<T> signal,
        EemdOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => EnsembleEmpiricalModeDecomposition.Decompose(signal, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes signal with complete ensemble empirical mode decomposition.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">CEEMDAN options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>EmdResult of T.</returns>
    public static EmdResult<T> Ceemdan<T>(
        ReadOnlySpan<T> signal,
        CeemdanOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => CompleteEnsembleEmd.Decompose(signal, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes signal with variational mode decomposition.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">VMD options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>VmdResult of T.</returns>
    public static VmdResult<T> Vmd<T>(
        ReadOnlySpan<T> signal,
        VmdOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => VariationalModeDecomposition.Decompose(signal, options, cancellationToken, progress);

    /// <summary>
    /// Computes the Hilbert-Huang transform of signal at samplingRate.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to analyze.</param>
    /// <param name="samplingRate">Sampling rate in hertz, used to report frequency.</param>
    /// <param name="options">Hilbert-Huang options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>HhtResult of T.</returns>
    public static HhtResult<T> Hht<T>(
        ReadOnlySpan<T> signal,
        float samplingRate,
        HhtOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => HilbertHuangTransform.Analyze(signal, samplingRate, options, cancellationToken, progress);

    /// <summary>
    /// Computes instantaneous amplitude and frequency for modes that have already been extracted.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="modes">Mode waveforms.</param>
    /// <param name="samplingRate">Sampling rate in hertz.</param>
    /// <param name="residual">Optional residual. Null omits it.</param>
    /// <param name="options">Hilbert-Huang options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>HhtResult of T.</returns>
    public static HhtResult<T> Instantaneous<T>(
        IReadOnlyList<T[]> modes,
        float samplingRate,
        T[]? residual = null,
        HhtOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => HilbertHuangTransform.AnalyzeModes(modes, samplingRate, residual, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes multivariate channels with multivariate empirical mode decomposition.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="channels">One array per channel.</param>
    /// <param name="options">MEMD options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>MemdResult of T.</returns>
    public static MemdResult<T> Memd<T>(
        IReadOnlyList<T[]> channels,
        MemdOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => MultivariateEmpiricalModeDecomposition.Decompose(channels, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes multivariate channels with multivariate variational mode decomposition.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="channels">One array per channel.</param>
    /// <param name="options">MVMD options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>MvmdResult of T.</returns>
    public static MvmdResult<T> Mvmd<T>(
        IReadOnlyList<T[]> channels,
        MvmdOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => MultivariateVariationalModeDecomposition.Decompose(channels, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes signal with singular spectrum analysis.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">SSA options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>SsaResult of T.</returns>
    public static SsaResult<T> Ssa<T>(
        ReadOnlySpan<T> signal,
        SsaOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => SingularSpectrumAnalysis.Decompose(signal, options, cancellationToken, progress);

    /// <summary>
    /// Decomposes signal with the empirical wavelet transform.
    /// </summary>
    /// <typeparam name="T">Sample type. It must be an unmanaged IEEE-754 floating-point type.</typeparam>
    /// <param name="signal">Samples to decompose.</param>
    /// <param name="options">EWT options. Null uses the algorithm defaults.</param>
    /// <param name="cancellationToken">Token observed by the decomposition. The default is none.</param>
    /// <param name="progress">Optional progress reporter. Null reports nothing.</param>
    /// <returns>EwtResult of T.</returns>
    public static EwtResult<T> Ewt<T>(
        ReadOnlySpan<T> signal,
        EwtOptions? options = null,
        CancellationToken cancellationToken = default,
        IProgress<ModeDecompositionProgress>? progress = null)
        where T : unmanaged, IFloatingPointIeee754<T>
        => EmpiricalWaveletTransform.Decompose(signal, options, cancellationToken, progress);
}

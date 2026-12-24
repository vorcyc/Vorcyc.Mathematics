namespace Vorcyc.Mathematics.Dispatch;

/// <summary>SIMD and parallel size lines for one benchmarked entry.</summary>
/// <param name="SimdMin">Specifies the minimum length at which SIMD execution is eligible.</param>
/// <param name="ParallelMin">Specifies the minimum problem size at which parallel execution is eligible when the caller has not already requested it.</param>
public readonly record struct DispatchCut(int SimdMin, int ParallelMin)
{
    /// <summary>Built-in lines for FFT-style transforms.</summary>
    public static DispatchCut Transform { get; } = new(8_192, 16_384);

    /// <summary>Built-in lines for reductions, windows, statistics, and vector spans.</summary>
    public static DispatchCut Reduction { get; } = new(1_024, 65_536);

    /// <summary>Built-in parallel line for matrix multiply, measured in floating-point operations.</summary>
    public static DispatchCut Matrix { get; } = new(0, 262_144);
}

/// <summary>
/// Stable identifiers for per-entry cut points.
/// Entries missing from a loaded profile keep their built-in constants.
/// </summary>
public static class DispatchKeys
{
    /// <summary>Shared key for two-tier kernels that are not in the three-column profile.</summary>
    public const string Reduction = "reduction";
    /// <summary>Shared parallel line for <see cref="ComputingContextExecution.ForEach"/>.</summary>
    public const string Foreach = "foreach";
    /// <summary>Parallel line for matrix multiply, measured in floating-point operations.</summary>
    public const string MatrixMultiply = "matrix.multiply";
    /// <summary>
    /// Identifies the complex FFT cut point.
    /// </summary>
    public const string FftComplex = "fft.complex";
    /// <summary>
    /// Identifies the real FFT cut point.
    /// </summary>
    public const string FftReal = "fft.real";
    /// <summary>
    /// Identifies the vector dot-product cut point.
    /// </summary>
    public const string VectorDot = "vector.dot";
    /// <summary>
    /// Identifies the vector sum cut point.
    /// </summary>
    public const string VectorSum = "vector.sum";
    /// <summary>
    /// Identifies the vector addition cut point.
    /// </summary>
    public const string VectorAdd = "vector.add";
    /// <summary>
    /// Identifies the vector subtraction cut point.
    /// </summary>
    public const string VectorSubtract = "vector.subtract";
    /// <summary>
    /// Identifies the vector axpy cut point.
    /// </summary>
    public const string VectorAxpy = "vector.axpy";
    /// <summary>
    /// Identifies the vector scaling cut point.
    /// </summary>
    public const string VectorScale = "vector.scale";
    /// <summary>
    /// Identifies the vector exponential cut point.
    /// </summary>
    public const string VectorExp = "vector.exp";
    /// <summary>
    /// Identifies the statistical sum cut point.
    /// </summary>
    public const string StatsSum = "stats.sum";
    /// <summary>
    /// Identifies the statistical average cut point.
    /// </summary>
    public const string StatsAverage = "stats.average";
    /// <summary>
    /// Identifies the statistical variance cut point.
    /// </summary>
    public const string StatsVariance = "stats.variance";
    /// <summary>
    /// Identifies the time-domain amplitude cut point.
    /// </summary>
    public const string TimeAmplitude = "time.amplitude";
    /// <summary>
    /// Identifies the time-domain power cut point.
    /// </summary>
    public const string TimePower = "time.power";
    /// <summary>
    /// Identifies the time-domain zero-crossing cut point.
    /// </summary>
    public const string TimeZeroCrossing = "time.zerocrossing";
    /// <summary>
    /// Identifies the time-domain entropy cut point.
    /// </summary>
    public const string TimeEntropy = "time.entropy";
    /// <summary>
    /// Identifies the spectral-centroid cut point.
    /// </summary>
    public const string FreqCentroid = "freq.centroid";
    /// <summary>
    /// Identifies the spectral-spread cut point.
    /// </summary>
    public const string FreqSpread = "freq.spread";
    /// <summary>
    /// Identifies the spectral-rolloff cut point.
    /// </summary>
    public const string FreqRolloff = "freq.rolloff";
    /// <summary>
    /// Identifies the window-application cut point.
    /// </summary>
    public const string Window = "window.apply";
    /// <summary>
    /// Identifies the linear-fit cut point.
    /// </summary>
    public const string FitLinear = "fit.linear";
    /// <summary>
    /// Identifies the polynomial-fit cut point.
    /// </summary>
    public const string FitPolynomial = "fit.polynomial";
    /// <summary>
    /// Identifies the exponential-fit cut point.
    /// </summary>
    public const string FitExponential = "fit.exponential";
    /// <summary>
    /// Identifies the logarithmic-fit cut point.
    /// </summary>
    public const string FitLogarithmic = "fit.logarithmic";
    /// <summary>
    /// Identifies the power-fit cut point.
    /// </summary>
    public const string FitPower = "fit.power";
    /// <summary>
    /// Identifies the sinusoidal-fit cut point.
    /// </summary>
    public const string FitSinusoidal = "fit.sinusoidal";
    /// <summary>
    /// Identifies the LOWESS-fit cut point.
    /// </summary>
    public const string FitLowess = "fit.lowess";
    /// <summary>
    /// Identifies the moving-average fit cut point.
    /// </summary>
    public const string FitMovingAverage = "fit.movingaverage";
    /// <summary>
    /// Identifies the Gaussian-process regression cut point.
    /// </summary>
    public const string FitGaussianProcess = "fit.gpr";
}

/// <summary>
/// Process-wide cut points. <see cref="UseProfile"/> replaces the whole table.
/// Readers observe either the previous table or the new one.
/// </summary>
public static class DispatchCuts
{
    private static DispatchProfile _profile = DispatchProfile.Builtin;

    /// <summary>Restores built-in cut points.</summary>
    public static void UseBuiltin()
        => Volatile.Write(ref _profile, DispatchProfile.Builtin);

    /// <summary>
    /// Installs cut points measured on this machine.
    /// Does not change <see cref="ComputingContext.Configure"/>.
    /// Unknown keys in <paramref name="profile"/> are ignored.
    /// </summary>
    public static void UseProfile(DispatchProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (!profile.Installable)
            throw new ArgumentException("A profile that is missing a timing column cannot be installed.", nameof(profile));
        Volatile.Write(ref _profile, profile);
    }

    internal static DispatchProfile Current => Volatile.Read(ref _profile);

    internal static DispatchCut Resolve(string key, DispatchCut builtin, string? precision = null)
    {
        var profile = Current;
        if (!string.IsNullOrEmpty(precision) && profile.TryGet(key + "." + precision, out DispatchCut precise))
            return precise;
        return profile.TryGet(key, out DispatchCut cut) ? cut : builtin;
    }
}

/// <summary>Host-installed cut points. Vorcyc.Mathematics does not write this to disk.</summary>
public sealed class DispatchProfile
{
    private readonly Dictionary<string, DispatchCut> _entries;
    private readonly bool _installable;

    private DispatchProfile(Dictionary<string, DispatchCut> entries, bool installable = true)
    {
        _entries = entries;
        _installable = installable;
    }

    internal bool Installable => _installable;

    /// <summary>No overrides. Every entry keeps its built-in line.</summary>
    public static DispatchProfile Builtin { get; } = new(new Dictionary<string, DispatchCut>(StringComparer.Ordinal));

    /// <summary>Copies <paramref name="entries"/>. Keys that are null or empty are skipped.</summary>
    public static DispatchProfile FromEntries(IReadOnlyDictionary<string, DispatchCut> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var copy = new Dictionary<string, DispatchCut>(StringComparer.Ordinal);
        foreach (var pair in entries)
        {
            if (!string.IsNullOrEmpty(pair.Key))
                copy[pair.Key] = pair.Value;
        }

        return new DispatchProfile(copy, installable: true);
    }

    /// <summary>The entries stored in this profile.</summary>
    public IReadOnlyDictionary<string, DispatchCut> Entries => _entries;

    internal bool TryGet(string key, out DispatchCut cut) => _entries.TryGetValue(key, out cut);

    internal static DispatchProfile FromMeasured(Dictionary<string, DispatchCut> entries, bool installable)
        => new(entries, installable);
}

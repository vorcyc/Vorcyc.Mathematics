namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Chooses how a numerical call picks a kernel.
/// </summary>
public enum DispatchPreference
{
    /// <summary>
    /// Use this method's cut points. Serial work is SIMD, with a scalar fallback below the SIMD line.
    /// Parallel runs only past the parallel line when that method has a parallel kernel.
    /// </summary>
    Auto,

    /// <summary>
    /// Stay on the scalar kernel. Does not start threads and does not use SIMD.
    /// </summary>
    Scalar,

    /// <summary>
    /// Stay on the serial SIMD path, including its scalar fallback. Worker limits are ignored.
    /// </summary>
    PreferSimd,

    /// <summary>
    /// Use the parallel kernel when one exists and there are at least two items.
    /// The size line is ignored. The parallel sub-configuration is read only after that choice.
    /// </summary>
    PreferParallel
}

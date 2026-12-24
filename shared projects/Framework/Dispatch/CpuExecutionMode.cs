namespace Vorcyc.Mathematics.Dispatch;

/// <summary>
/// Kernel selected for one numerical call. Not part of the public preference surface.
/// </summary>
internal enum CpuExecutionMode
{
    /// <summary>Scalar loop.</summary>
    Normal,

    /// <summary>Hardware SIMD.</summary>
    Simd,

    /// <summary>Multi-threaded kernel.</summary>
    Parallel
}

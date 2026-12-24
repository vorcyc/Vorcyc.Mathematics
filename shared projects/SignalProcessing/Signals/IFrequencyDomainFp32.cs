using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Signals;

/// <summary>
/// Represents a frequency-domain signal interface.
/// </summary>
public interface IFrequencyDomainFp32 : IFrequencyDomainCharacteristicsFp32
{
    /// <summary>
    /// Gets the start index, in the associated time signal, of the transformed segment.
    /// </summary>
    int Offset { get; }

    /// <summary>
    /// Gets the FFT length.
    /// </summary>
    int TransformLength { get; }

    /// <summary>
    /// Gets the number of unpadded time samples represented by this spectrum.
    /// </summary>
    int ActualLength { get; }

    /// <summary>
    /// Gets the frequency spacing in hertz.
    /// </summary>
    float Resolution { get; }

    /// <summary>
    /// Gets the window applied before the transform, or null when none was applied.
    /// </summary>
    WindowType? WindowApplied { get; }

    /// <summary>
    /// Gets the complex spectrum bins.
    /// </summary>
    ComplexFp32[] Result { get; }

    /// <summary>
    /// Gets the time-domain signal associated with this spectrum.
    /// </summary>
    ITimeDomainSignalFp32 SignalFp32 { get; }

    /// <summary>
    /// Inverts the spectrum and writes each recovered bin's magnitude into the associated time signal, from Offset for ActualLength samples.
    /// </summary>
    void Inverse();
}

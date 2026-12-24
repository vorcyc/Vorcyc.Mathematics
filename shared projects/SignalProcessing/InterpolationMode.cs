namespace Vorcyc.Mathematics.SignalProcessing;

/// <summary>
/// Selects how a fractional delay line reads between stored samples.
/// </summary>
public enum InterpolationMode
{
    /// <summary>
    /// Blends the two neighboring delay samples by the fractional part.
    /// </summary>
    Linear,
    /// <summary>
    /// Uses a Catmull-Rom cubic on two samples to each side of the delay.
    /// </summary>
    Cubic,
    /// <summary>
    /// Uses a first-order Thiran allpass. The fraction is kept near the golden ratio and the previous output is remembered.
    /// </summary>
    Thiran,
    /// <summary>
    /// Returns the delay sample at the integer position and ignores the fraction.
    /// </summary>
    Nearest
}
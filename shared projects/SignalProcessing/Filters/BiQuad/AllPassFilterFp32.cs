using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.BiQuad;

/// <summary>
/// Represents BiQuad allpass filter.
/// </summary>
public class AllPassFilterFp32 : BiQuadFilterFp32
{
    /// <summary>
    /// Gets center frequency.
    /// </summary>
    public float Frequency { get; protected set; }

    /// <summary>
    /// Gets Q factor.
    /// </summary>
    public float Q { get; protected set; }

    /// <summary>
    /// Constructs <see cref="AllPassFilterFp32"/>.
    /// </summary>
    /// <param name="frequency">Normalized center frequency in range [0..0.5]</param>
    /// <param name="q">Q factor</param>
    public AllPassFilterFp32(float frequency, float q = 1)
    {
        SetCoefficients(frequency, q);
    }

    /// <summary>
    /// Sets filter coefficients.
    /// </summary>
    /// <param name="frequency">Normalized center frequency in range [0..0.5]</param>
    /// <param name="q">Q factor</param>
    private void SetCoefficients(float frequency, float q)
    {
        // The coefficients are calculated according to 
        // audio-eq-cookbook by R.Bristow-Johnson and WebAudio API.

        Frequency = frequency;
        Q = q;

        var omega = 2 * ConstantsFp32.Pi * frequency;
        var alpha = MathF.Sin(omega) / (2 * q);
        var cosw = MathF.Cos(omega);

        _b[0] = 1 - alpha;
        _b[1] = -2 * cosw;
        _b[2] = 1 + alpha;

        _a[0] = _b[2];
        _a[1] = _b[1];
        _a[2] = _b[0];

        Normalize();
    }

    /// <summary>
    /// Changes filter coefficients online (preserving the state of the filter).
    /// </summary>
    /// <param name="frequency">Normalized center frequency in range [0..0.5]</param>
    /// <param name="q">Q factor</param>
    public void Change(float frequency, float q = 1)
    {
        SetCoefficients(frequency, q);
    }
}

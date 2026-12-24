namespace Vorcyc.Mathematics.Framework;

/// <summary>
/// Specifies a filter by the shape of its frequency response.
/// </summary>
public enum FilterResponseType
{
    /// <summary>
    /// A low-pass filter, which passes low frequencies and stops high frequencies.
    /// </summary>
    LowPass,
    /// <summary>
    /// A high-pass filter, which passes high frequencies and stops low frequencies.
    /// </summary>
    HighPass,
    /// <summary>
    /// A band-stop filter, which stops a band of frequencies and passes the others.
    /// </summary>
    BandStop,
    /// <summary>
    /// A band-pass filter, which passes a band of frequencies and stops the others.
    /// </summary>
    BandPass,
    /// <summary>
    /// An all-pass filter, which passes every frequency and changes the phase.
    /// </summary>
    AllPass,
    /// <summary>
    /// A notch filter, which attenuates a narrow band of frequencies and passes the others.
    /// </summary>
    Notch,
    /// <summary>
    /// A peak filter, which boosts or cuts a narrow band of frequencies.
    /// </summary>
    Peak,
    /// <summary>
    /// A low-shelf filter, which boosts or cuts frequencies below a cutoff.
    /// </summary>
    LowShelf,
    /// <summary>
    /// A high-shelf filter, which boosts or cuts frequencies above a cutoff.
    /// </summary>
    HighShelf
}

/// <summary>
/// Specifies a filter design method.
/// </summary>
public enum FilterDesignMethod
{
    /// <summary>
    /// An adaptive filter, which adjusts its parameters from the input signal.
    /// </summary>
    Adaptive,
    /// <summary>
    /// A biquad filter formed by cascading two second-order sections.
    /// </summary>
    BiQuad,
    /// <summary>
    /// A simple filter that uses one pole.
    /// </summary>
    OnePole,
    /// <summary>
    /// A polyphase filter used to process a signal in multiple phases and reduce computation.
    /// </summary>
    Polyphase,
    /// <summary>
    /// A standard Kalman filter for linear systems.
    /// </summary>
    StandardKalman,
    /// <summary>
    /// An extended Kalman filter for nonlinear systems.
    /// </summary>
    ExtendedKalman,
    /// <summary>
    /// An unscented Kalman filter for nonlinear systems.
    /// </summary>
    UnscentedKalman,
    /// <summary>
    /// A square-root Kalman filter, which improves numerical stability and computational efficiency.
    /// </summary>
    SquareRootKalman,
    /// <summary>
    /// An information filter, which represents uncertainty with the information matrix.
    /// </summary>
    InformationFilter,
    /// <summary>
    /// A particle filter for systems that are highly nonlinear or non-Gaussian.
    /// </summary>
    ParticleFilter
}

/// <summary>
/// Specifies a filter characteristic.
/// </summary>
public enum FilterCharacteristic
{
    /// <summary>
    /// A Bessel filter, which has a linear phase response and preserves wave shape.
    /// </summary>
    Bessel,
    /// <summary>
    /// A Butterworth filter, which has a flat frequency response and no ripple.
    /// </summary>
    Butterworth,
    /// <summary>
    /// A Chebyshev type I filter, which has ripple in the passband and a steeper stopband.
    /// </summary>
    ChebyshevI,
    /// <summary>
    /// A Chebyshev type II filter, which has ripple in the stopband and a flatter passband.
    /// </summary>
    ChebyshevII,
    /// <summary>
    /// An elliptic filter, which has ripple in both the passband and the stopband and the steepest transition band.
    /// </summary>
    Elliptic,
    /// <summary>
    /// A Legendre filter, which is based on Legendre polynomials and has a flat passband.
    /// </summary>
    Legendre,
    /// <summary>
    /// A Kalman filter, which estimates the state of a dynamic system.
    /// </summary>
    Kalman
}

/// <summary>
/// Marks a filter class with its response type, design method, and characteristic.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public class FilterAttribute : Attribute
{
    /// <summary>
    /// Gets the filter response type.
    /// </summary>
    public FilterResponseType ResponseType { get; }

    /// <summary>
    /// Gets the filter design method.
    /// </summary>
    public FilterDesignMethod Design { get; }

    /// <summary>
    /// Gets the filter characteristic.
    /// </summary>
    public FilterCharacteristic Characteristic { get; }

    /// <summary>
    /// Gets the filter description.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="FilterAttribute"/> class.
    /// </summary>
    /// <param name="responseType">The filter response type.</param>
    /// <param name="design">The filter design method.</param>
    /// <param name="characteristic">The filter characteristic.</param>
    /// <param name="description">The filter description. The default is an empty string.</param>
    public FilterAttribute(FilterResponseType responseType , FilterDesignMethod design , FilterCharacteristic characteristic, string description = "")
    {
        ResponseType = responseType;
        Design = design;
        Characteristic = characteristic;
        Description = description;
    }
}

using System.Runtime.Serialization;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;

/// <summary>
/// Defines properties for configuring <see cref="PnccExtractorFp32"/>. 
/// General contracts are:
/// <list type="bullet">
///     <item>Sampling rate must be positive number</item>
///     <item>Frame duration must be positive number</item>
///     <item>Hop duration must be positive number</item>
/// </list>
/// Specific contracts are:
/// <list type="bullet">
///     <item>FeatureCount must be positive mumber</item>
///     <item>Filter bank size must be positive number or the entire filter bank must be specified (not null)</item>
/// </list>
/// <para>
/// Default values:
/// <list type="bullet">
///     <item>FrameDuration = 0.025</item>
///     <item>HopDuration = 0.01</item>
///     <item>Window = WindowType.Hamming</item>
///     <item>FilterbankSize = 40</item>
///     <item>LowFrequency = 100</item>
///     <item>HighFrequency = 6800</item>
///     <item>Power = 15</item>
///     <item>SpectrumType = SpectrumType.Power</item>
///     <item>LifterSize = 0 (no liftering)</item>
///     <item>LogFloor = 1.4e-45 (float epsilon)</item>
///     <item>LogEnergyFloor = 1.4e-45 (float epsilon)</item>
/// </list>
/// </para>
/// </summary>
[DataContract]
public class PnccOptions : FilterbankOptions
{
    /// <summary>
    /// Gets or sets the power-law exponent. The default is 15.
    /// </summary>
    [DataMember]
    public int Power { get; set; } = 15;
    /// <summary>
    /// Gets or sets whether log energy is included. The default is false.
    /// </summary>
    [DataMember]
    public bool IncludeEnergy { get; set; }
    /// <summary>
    /// Gets or sets the floor used for log energy. The default is float.Epsilon.
    /// </summary>
    [DataMember]
    public float LogEnergyFloor { get; set; } = float.Epsilon;

    /// <summary>
    /// Sets the frequency range to 100 through 6800 hertz, FilterBankSize to 40, and the window to Hamming.
    /// </summary>
    public PnccOptions()
    {
        LowFrequency = 100;
        HighFrequency = 6800;
        FilterBankSize = 40;
        Window = WindowType.Hamming;
    }

    /// <summary>
    /// Gets the base errors plus a message when FeatureCount is not positive.
    /// </summary>
    public override List<string> Errors
    {
        get
        {
            var errors = base.Errors;
            if (FeatureCount <= 0) errors.Add("Positive number of PNCC coefficients must be specified");
            return errors;
        }
    }
}

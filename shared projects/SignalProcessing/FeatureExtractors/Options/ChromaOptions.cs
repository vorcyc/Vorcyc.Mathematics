using System.Runtime.Serialization;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options;

/// <summary>
/// Defines properties for configuring <see cref="ChromaExtractorFp32"/>. 
/// General contracts are:
/// <list type="bullet">
///     <item>Sampling rate must be positive number</item>
///     <item>Frame duration must be positive number</item>
///     <item>Hop duration must be positive number</item>
/// </list>
/// Specific contracts are:
/// <list type="bullet">
///     <item>Number of chroma coefficients must be positive</item>
///     <item>Norm must be positive</item>
///     <item>Octave width must be positive</item>
/// </list>
/// <para>
/// Default values:
/// <list type="bullet">
///     <item>FrameDuration = 0.025</item>
///     <item>HopDuration = 0.01</item>
///     <item>FeatureCount = 12</item>
///     <item>Window = WindowType.Hann</item>
///     <item>OctaveWidth = 2</item>
///     <item>CenterOctave = 5.0</item>
///     <item>Norm = 2</item>
///     <item>BaseC = true</item>
/// </list>
/// </para>
/// </summary>
[DataContract]
public class ChromaOptions : FeatureExtractorOptions
{
    /// <summary>
    /// Gets or sets the FFT length used to build the chroma filter bank.
    /// </summary>
    [DataMember]
    public int FftSize { get; set; }
    /// <summary>
    /// Gets or sets the pitch offset, in fractions of a bin, applied before the chroma mapping.
    /// </summary>
    [DataMember]
    public float Tuning { get; set; }
    /// <summary>
    /// Gets or sets the center octave of the chroma filter bank. The default is 5.
    /// </summary>
    [DataMember]
    public float CenterOctave { get; set; } = 5.0f;
    /// <summary>
    /// Gets or sets how many octaves the chroma filter bank spans. The default is 2.
    /// </summary>
    [DataMember]
    public float OctaveWidth { get; set; } = 2;
    /// <summary>
    /// Gets or sets the p-norm applied to each chroma vector. The default is 2, and a negative value is reported by Errors.
    /// </summary>
    [DataMember]
    public int Norm { get; set; } = 2;
    /// <summary>
    /// Gets or sets whether chroma bin 0 is C. The default is true.
    /// </summary>
    [DataMember]
    public bool BaseC { get; set; } = true;

    /// <summary>
    /// Sets FeatureCount to 12 and the window to Hann.
    /// </summary>
    public ChromaOptions()
    {
        FeatureCount = 12;
        Window = WindowType.Hann;
    }

    /// <summary>
    /// Gets the base errors plus a message when FeatureCount is not positive, Norm is negative, or OctaveWidth is negative.
    /// </summary>
    public override List<string> Errors
    {
        get
        {
            var errors = base.Errors;

            if (FeatureCount <= 0)
            {
                errors.Add("Positive number of chroma coefficients must be specified");
            }
            if (Norm < 0)
            {
                errors.Add("Positive Norm must be specified");
            }
            if (OctaveWidth < 0)
            {
                errors.Add("Positive octave width must be specified");
            }

            return errors;
        }
    }
}

using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring multi-feature extractors. 
    /// General contracts are:
    /// <list type="bullet">
    ///     <item>Sampling rate must be positive number</item>
    ///     <item>Frame duration must be positive number</item>
    ///     <item>Hop duration must be positive number</item>
    /// </list>
    /// <para>
    /// Default values:
    /// <list type="bullet">
    ///     <item>FrameDuration = 0.025</item>
    ///     <item>HopDuration = 0.01</item>
    ///     <item>Window = WindowType.Rectangular</item>
    ///     <item>FeatureList = "all"</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class MultiFeatureOptions : FeatureExtractorOptions
    {
        /// <summary>
        /// Gets or sets the feature names to compute. The default is "all".
        /// </summary>
        [DataMember]
        public string FeatureList { get; set; } = "all";
        /// <summary>
        /// Gets or sets the FFT length used by the spectral features.
        /// </summary>
        [DataMember]
        public int FftSize { get; set; }
        /// <summary>
        /// Gets or sets the frequency list, in hertz, used by the selected features.
        /// </summary>
        [DataMember]
        public float[] Frequencies { get; set; }
        /// <summary>
        /// Gets or sets octave-style bands. Each triple holds three frequencies in hertz that bound one band.
        /// </summary>
        [DataMember]
        public (float, float, float)[] FrequencyBands { get; set; }
        /// <summary>
        /// Gets or sets extra named parameters read by the selected features.
        /// </summary>
        [DataMember]
        public Dictionary<string, object> Parameters { get; set; }
    }
}

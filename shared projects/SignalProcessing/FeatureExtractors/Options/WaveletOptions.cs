using System.Runtime.Serialization;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring <see cref="WaveletExtractorFp32"/>. 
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
    ///     <item>WaveletName = "haar"</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class WaveletOptions : FeatureExtractorOptions
    {
        /// <summary>
        /// Gets or sets the wavelet name. The default is "haar".
        /// </summary>
        [DataMember]
        public string WaveletName { get; set; } = "haar";
        /// <summary>
        /// Gets or sets the fast wavelet transform length.
        /// </summary>
        [DataMember]
        public int FwtSize { get; set; }
        /// <summary>
        /// Gets or sets the wavelet decomposition level.
        /// </summary>
        [DataMember]
        public int FwtLevel { get; set; }
    }
}

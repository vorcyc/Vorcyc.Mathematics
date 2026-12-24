using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring <see cref="AmsExtractorFp32"/>. 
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
    ///     <item>ModulationFftSize = 64</item>
    ///     <item>ModulationHopSize = 4</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class AmsOptions : FeatureExtractorOptions
    {
        /// <summary>
        /// Gets or sets the FFT length of each modulation envelope. The default is 64.
        /// </summary>
        [DataMember]
        public int ModulationFftSize { get; set; } = 64;
        /// <summary>
        /// Gets or sets the hop, in modulation frames, between modulation spectra. The default is 4.
        /// </summary>
        [DataMember]
        public int ModulationHopSize { get; set; } = 4;
        /// <summary>
        /// Gets or sets the acoustic FFT length used to form the modulation envelopes.
        /// </summary>
        [DataMember]
        public int FftSize { get; set; }
        /// <summary>
        /// Gets or sets an optional precomputed sequence of feature vectors.
        /// </summary>
        [DataMember]
        public IEnumerable<float[]> Featuregram { get; set; }
        /// <summary>
        /// Gets or sets the filter-bank weights applied to each acoustic spectrum.
        /// </summary>
        [DataMember]
        public float[][] FilterBank { get; set; }
    }
}

using System.Runtime.Serialization;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring <see cref="PlpExtractorFp32"/>. 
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
    ///     <item>FilterbankSize = 24</item>
    ///     <item>LowFrequency = 0</item>
    ///     <item>HighFrequency = 0 (i.e. it will be auto-computed as SamplingRate/2)</item>
    ///     <item>LpcOrder = 0 (i.e. it will be autocomputed as FeatureCount-1)</item>
    ///     <item>NonLinearity = NonLineriatyType.Log10</item>
    ///     <item>SpectrumType = SpectrumType.Power</item>
    ///     <item>LifterSize = 0 (no liftering)</item>
    ///     <item>Rasta = 0 (no RASTA-filtering)</item>
    ///     <item>LogFloor = 1.4e-45 (float epsilon)</item>
    ///     <item>LogEnergyFloor = 1.4e-45 (float epsilon)</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class PlpOptions : FilterbankOptions
    {
        /// <summary>
        /// Gets or sets order of LPC (0, by default, i.e. it will be autocomputed as FeatureCount-1).
        /// </summary>
        [DataMember]
        public int LpcOrder { get; set; }

        /// <summary>
        /// Gets or sets coefficient of RASTA-filter (0, by default, i.e. there will be no RASTA-filtering).
        /// </summary>
        [DataMember]
        public float Rasta { get; set; }

        /// <summary>
        /// Gets or sets number of liftered coefficients (0, by default, i.e. there will be no liftering).
        /// </summary>
        [DataMember]
        public int LifterSize { get; set; }
        
        /// <summary>
        /// Gets or sets the center frequencies, in hertz, of the PLP filter bank.
        /// </summary>
        [DataMember]
        public float[] CenterFrequencies { get; set; }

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
        /// Sets FilterBankSize to 24 and the window to Hamming.
        /// </summary>
        public PlpOptions()
        {
            FilterBankSize = 24;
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
                if (FeatureCount <= 0) errors.Add("Positive number of PLP coefficients must be specified");
                return errors;
            }
        }
    }
}

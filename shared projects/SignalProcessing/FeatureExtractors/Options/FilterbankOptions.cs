using System.Runtime.Serialization;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring filterbank-based extractors (including MFCC, PLP, etc.). 
    /// General contracts are:
    /// <list type="bullet">
    ///     <item>Sampling rate must be positive number</item>
    ///     <item>Frame duration must be positive number</item>
    ///     <item>Hop duration must be positive number</item>
    /// </list>
    /// Specific contracts are:
    /// <list type="bullet">
    ///     <item>Filter bank size must be positive number or the entire filter bank must be specified (not null)</item>
    /// </list>
    /// <para>
    /// Default values:
    /// <list type="bullet">
    ///     <item>FrameDuration = 0.025</item>
    ///     <item>HopDuration = 0.01</item>
    ///     <item>Window = WindowType.Hamming</item>
    ///     <item>FilterbankSize = 12 (acts as FeatureCount)</item>
    ///     <item>LowFrequency = 0</item>
    ///     <item>HighFrequency = 0 (i.e. it will be auto-computed as SamplingRate/2)</item>
    ///     <item>NonLinearity = NonLineriatyType.None</item>
    ///     <item>SpectrumType = SpectrumType.Power</item>
    ///     <item>LogFloor = 1.4e-45 (float epsilon)</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class FilterbankOptions : FeatureExtractorOptions
    {
        /// <summary>
        /// Gets or sets the filter-bank weights. Null means the bank is built from FilterBankSize.
        /// </summary>
        [DataMember]
        public float[][] FilterBank { get; set; }
        /// <summary>
        /// Gets or sets the number of filters. The default is 12.
        /// </summary>
        [DataMember]
        public int FilterBankSize { get; set; } = 12;
        /// <summary>
        /// Gets or sets the lowest filter frequency in hertz. The default is 0.
        /// </summary>
        [DataMember]
        public float LowFrequency { get; set; }
        /// <summary>
        /// Gets or sets the highest filter frequency in hertz. Zero means the Nyquist frequency.
        /// </summary>
        [DataMember]
        public float HighFrequency { get; set; }
        /// <summary>
        /// Gets or sets the FFT length used to sample the filter bank.
        /// </summary>
        [DataMember]
        public int FftSize { get; set; }
        /// <summary>
        /// Gets or sets the nonlinearity applied to the filter-bank energies. The default is None.
        /// </summary>
        [DataMember]
        public NonLinearityType NonLinearity { get; set; } = NonLinearityType.None;
        /// <summary>
        /// Gets or sets whether the bank is applied to a power spectrum or a magnitude spectrum. The default is power.
        /// </summary>
        [DataMember]
        public SpectrumType SpectrumType { get; set; } = SpectrumType.Power;
        /// <summary>
        /// Gets or sets the floor used before a logarithm. The default is float.Epsilon.
        /// </summary>
        [DataMember]
        public float LogFloor { get; set; } = float.Epsilon;

        /// <summary>
        /// Sets the window to Hamming.
        /// </summary>
        public FilterbankOptions() => Window = WindowType.Hamming;

        /// <summary>
        /// Gets the base errors plus a message when FilterBank is null and FilterBankSize is not positive.
        /// </summary>
        public override List<string> Errors
        {
            get
            {
                var errors = base.Errors;

                if (FilterBank is null && FilterBankSize <= 0)
                {
                    errors.Add("Positive number of filters must be specified");
                }

                return errors;
            }
        }
    }
}

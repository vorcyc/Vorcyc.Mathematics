using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines properties for configuring <see cref="PitchExtractorFp32"/>. 
    /// General contracts are:
    /// <list type="bullet">
    ///     <item>Sampling rate must be positive number</item>
    ///     <item>Frame duration must be positive number</item>
    ///     <item>Hop duration must be positive number</item>
    /// </list>
    /// Specific contracts are:
    /// <list type="bullet">
    ///     <item>HighFrequency must be greater than LowFrequency</item>
    /// </list>
    /// <para>
    /// Default values:
    /// <list type="bullet">
    ///     <item>LowFrequency = 80 (Hz)</item>
    ///     <item>HighFrequency = 400 (Hz)</item>
    /// </list>
    /// </para>
    /// </summary>
    [DataContract]
    public class PitchOptions : FeatureExtractorOptions
    {
        /// <summary>
        /// Gets or sets the lowest expected pitch in hertz. The default is 80.
        /// </summary>
        [DataMember]
        public float LowFrequency { get; set; } = 80f;/*Hz*/
        /// <summary>
        /// Gets or sets the highest expected pitch in hertz. The default is 400.
        /// </summary>
        [DataMember]
        public float HighFrequency { get; set; } = 400f;/*Hz*/

        /// <summary>
        /// Gets the base errors plus a message when LowFrequency is not lower than HighFrequency.
        /// </summary>
        public override List<string> Errors
        {
            get
            {
                var errors = base.Errors;
                if (LowFrequency >= HighFrequency) errors.Add("Upper frequency must be greater than lower frequency");
                return errors;
            }
        }
    }
}

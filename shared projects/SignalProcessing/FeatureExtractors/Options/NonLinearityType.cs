namespace Vorcyc.Mathematics.SignalProcessing.FeatureExtractors.Options
{
    /// <summary>
    /// Defines non-linear post-processing schemes.
    /// </summary>
    public enum NonLinearityType
    {
        /// <summary>
        /// Takes the natural log of the filter-bank energies, using the configured floor.
        /// </summary>
        LogE,
        /// <summary>
        /// Takes the base-10 log of the filter-bank energies, using the configured floor.
        /// </summary>
        Log10,
        /// <summary>
        /// Converts the filter-bank energies to decibels, using the configured floor.
        /// </summary>
        ToDecibel,
        /// <summary>
        /// Raises the filter-bank energies to the power 0.33.
        /// </summary>
        CubicRoot,
        /// <summary>
        /// Leaves the filter-bank energies unchanged.
        /// </summary>
        None
    }
}

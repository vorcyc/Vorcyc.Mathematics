namespace Vorcyc.Mathematics.SignalProcessing.Effects
{
    /// <summary>
    /// Selects the sample curve used by the distortion effect.
    /// </summary>
    public enum DistortionMode
    {
        /// <summary>
        /// Cubic soft clip with breakpoints at 1/3 and 2/3, saturating at plus or minus 1. This is the default.
        /// </summary>
        SoftClipping,
        /// <summary>
        /// Clips the sample to the range from -0.5 to 0.5.
        /// </summary>
        HardClipping,
        /// <summary>
        /// Applies sign-preserving 1 - exp(-absolute value), the exponential curve from the DAFX book.
        /// </summary>
        Exponential,
        /// <summary>
        /// Replaces the sample with its absolute value.
        /// </summary>
        FullWaveRectify,
        /// <summary>
        /// Keeps a positive sample and replaces a negative sample with 0.
        /// </summary>
        HalfWaveRectify
    }
}

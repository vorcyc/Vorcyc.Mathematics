namespace Vorcyc.Mathematics.SignalProcessing.Transforms.Wavelets
{
    /// <summary>
    /// Names a discrete wavelet family that the wavelet builder can construct.
    /// </summary>
    public enum WaveletFamily
    {
        /// <summary>
        /// Haar wavelet. It is also the family used when the requested family is not one of the other values.
        /// </summary>
        Haar,
        /// <summary>
        /// Daubechies wavelet with the caller-chosen number of taps.
        /// </summary>
        Daubechies,
        /// <summary>
        /// Coiflet wavelet with the caller-chosen number of taps.
        /// </summary>
        Coiflet,
        /// <summary>
        /// Least-asymmetric Daubechies wavelet with the caller-chosen number of taps.
        /// </summary>
        Symlet,
        /// <summary>
        /// Biorthogonal spline wavelet with the caller-chosen number of taps.
        /// </summary>
        Biorthogonal,
        /// <summary>
        /// Reverse biorthogonal spline wavelet with the caller-chosen number of taps.
        /// </summary>
        ReverseBiorthogonal,
        /// <summary>
        /// Discrete approximation of the Meyer wavelet. The tap count is not used.
        /// </summary>
        DiscreteMeyer
    }
}

namespace Vorcyc.Mathematics.SignalProcessing.Operations.Tsm
{
    /// <summary>
    /// Defines time scale modification algorithms.
    /// </summary>
    public enum TsmAlgorithm
    {
        /// <summary>
        /// Phase vocoder.
        /// </summary>
        PhaseVocoderFp32 = 0,

        /// <summary>
        /// Phase vocoder with phase-locking.
        /// </summary>
        PhaseVocoderPhaseLocking = 1,

        /// <summary>
        /// Waveform similarity-based Synchrnoized Overlap-Add.
        /// </summary>
        WsolaFp32 = 2,

        /// <summary>
        /// Paul stretch.
        /// </summary>
        PaulStretchFp32 = 3
    }
}
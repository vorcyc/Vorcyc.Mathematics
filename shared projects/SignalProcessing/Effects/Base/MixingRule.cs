namespace Vorcyc.Mathematics.SignalProcessing.Effects.Base
{
    /// <summary>
    /// Defines wet/dry mixing rules.
    /// </summary>
    public enum MixingRule
    {
        /// <summary>
        /// Dry gain is 1 minus mix and wet gain is mix.
        /// </summary>
        Linear,
        /// <summary>
        /// Each side stays at full scale until mix passes one half, then falls linearly, and both gains are doubled.
        /// </summary>
        Balanced,
        /// <summary>
        /// Dry gain is cos(pi * mix / 2) and wet gain is sin(pi * mix / 2).
        /// </summary>
        Sin3Db,
        /// <summary>
        /// Raises the sine-law gains to the power 1.5, about 4.5 dB down at the center.
        /// </summary>
        Sin4_5Db,
        /// <summary>
        /// Squares the sine-law gains, 6 dB down at the center.
        /// </summary>
        Sin6Db,
        /// <summary>
        /// Dry gain is the square root of 1 minus mix and wet gain is the square root of mix.
        /// </summary>
        SqRoot3Db,
        /// <summary>
        /// Raises (1 - mix) and mix to the power 1.5.
        /// </summary>
        SqRoot4_5Db
    }
}

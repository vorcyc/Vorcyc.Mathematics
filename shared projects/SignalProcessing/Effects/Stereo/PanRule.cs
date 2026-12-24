namespace Vorcyc.Mathematics.SignalProcessing.Effects.Stereo
{
    /// <summary>
    /// Defines pan rules (pan laws).
    /// </summary>
    public enum PanRule
    {
        /// <summary>
        /// Left gain is 2 * (1 - pan) and right gain is 2 * pan.
        /// </summary>
        Linear,
        /// <summary>
        /// Left gain is 2 * min(0.5, 1 - pan) and right gain is 2 * min(0.5, pan).
        /// </summary>
        Balanced,
        /// <summary>
        /// Left gain is the cosine of the mapped pan angle and right gain is the sine.
        /// </summary>
        ConstantPower,
        /// <summary>
        /// Sine law multiplied by sqrt(2), about 3 dB down at the center relative to a hard pan.
        /// </summary>
        Sin3Db,
        /// <summary>
        /// Sine law raised to 1.5, with a center gain of 2 to the power 0.75.
        /// </summary>
        Sin4_5Db,
        /// <summary>
        /// Sine law squared, with a center gain of 2.
        /// </summary>
        Sin6Db,
        /// <summary>
        /// Square-root law multiplied by sqrt(2).
        /// </summary>
        SqRoot3Db,
        /// <summary>
        /// Square-root law raised to 1.5, with a center gain of 2 to the power 0.75.
        /// </summary>
        SqRoot4_5Db
    }
}

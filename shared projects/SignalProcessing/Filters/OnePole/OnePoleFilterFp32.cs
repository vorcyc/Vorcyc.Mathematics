using Vorcyc.Mathematics.SignalProcessing.Filters.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.OnePole
{
    /// <summary>
    /// Represents one-pole IIR filter.
    /// </summary>
    public class OnePoleFilterFp32 : IirFilterFp32
    {
        /// <summary>
        /// Delay line.
        /// </summary>
        private float _prev;

        /// <summary>
        /// Constructs <see cref="OnePoleFilterFp32"/>.
        /// </summary>
        protected OnePoleFilterFp32() : base(new[] { 1.0 }, new[] { 1.0, 0 })
        {
        }

        /// <summary>
        /// Constructs <see cref="OnePoleFilterFp32"/> from filter coefficients.
        /// </summary>
        /// <param name="b">Numerator coefficient</param>
        /// <param name="a">Pole</param>
        public OnePoleFilterFp32(float b, float a) : base(new[] { b }, new [] { 1.0f, a })
        {
        }

        /// <summary>
        /// Processes one sample.
        /// </summary>
        /// <param name="sample">Input sample</param>
        public override float Process(float sample)
        {
            var output = _b[0] * sample - _a[1] * _prev;
            _prev = output;

            return output;
        }

        /// <summary>
        /// Resets filter.
        /// </summary>
        public override void Reset()
        {
            _prev = 0;
        }
    }
}

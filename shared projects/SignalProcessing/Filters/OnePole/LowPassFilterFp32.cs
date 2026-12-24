using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Filters.OnePole
{
    /// <summary>
    /// Represents one-pole lowpass filter.
    /// </summary>
    public class LowPassFilterFp32 : OnePoleFilterFp32
    {
        /// <summary>
        /// Gets cutoff frequency.
        /// </summary>
        public float Frequency { get; protected set; }

        /// <summary>
        /// Constructs <see cref="LowPassFilterFp32"/> with given cutoff <paramref name="frequency"/>.
        /// </summary>
        /// <param name="frequency">Cutoff frequency</param>
        public LowPassFilterFp32(float frequency)
        {
            SetCoefficients(frequency);
        }

        /// <summary>
        /// Sets filter coefficients based on given cutoff <paramref name="frequency"/>.
        /// </summary>
        /// <param name="frequency">Cutoff frequency</param>
        private void SetCoefficients(float frequency)
        {
            Frequency = frequency;

            _a[0] = 1;
            _a[1] = -MathF.Exp(-2 * ConstantsFp32.Pi * frequency);

            _b[0] = 1 + _a[1];
        }

        /// <summary>
        /// Changes filter coefficients (preserving the state of the filter).
        /// </summary>
        /// <param name="frequency">Cutoff frequency</param>
        public void Change(float frequency)
        {
            SetCoefficients(frequency);
        }
    }
}

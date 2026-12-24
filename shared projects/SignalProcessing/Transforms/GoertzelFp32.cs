using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Provides implementation of GoertzelFp32 algorithm.
    /// </summary>
    public class GoertzelFp32
    {
        /// <summary>
        /// FFT size.
        /// </summary>
        private readonly int _fftSize;

        /// <summary>
        /// Constructs <see cref="GoertzelFp32"/>.
        /// </summary>
        /// <param name="fftSize">FFT size</param>
        public GoertzelFp32(int fftSize)
        {
            _fftSize = fftSize;
        }

        /// <summary>
        /// Computes <paramref name="n"/>-th component of a spectrum using GoertzelFp32 algorithm.
        /// </summary>
        /// <param name="input">Input array of samples</param>
        /// <param name="n">Number of the frequency component</param>
        public Complex Direct(double[] input, int n)
        {
            var f = (2 * Math.Cos(2 * Math.PI * n / _fftSize));

            double s1 = 0, s2 = 0, s = 0;

            for (var i = 0; i < _fftSize; i++)
            {
                s = input[i] + s1 * f - s2;

                s2 = s1;
                s1 = s;
            }

            var c = Complex.FromPolarCoordinates(1, 2 * Math.PI * n / _fftSize);

            c *= s;
            c -= s2; // X[k] = e^{jw} * s[N-1] - s[N-2]; s1 == s here, s2 holds s[N-2]

            return c;
        }


        /// <summary>
        /// Computes <paramref name="n"/>-th component of a spectrum using GoertzelFp32 algorithm.
        /// </summary>
        /// <param name="input">Input array of samples</param>
        /// <param name="n">Number of the frequency component</param>
        public ComplexFp32 Direct(float[] input, int n) => Direct(input.AsSpan(), n);

        /// <summary>
        /// Computes <paramref name="n"/>-th component of a spectrum using GoertzelFp32 algorithm.
        /// </summary>
        /// <summary>
        /// One bin. The sample recurrence stays serial.
        /// </summary>
        public ComplexFp32 Direct(ReadOnlySpan<float> input, int n)
        {
            var f = (2 * MathF.Cos(2 * ConstantsFp32.Pi * n / _fftSize));

            float s1 = 0, s2 = 0, s = 0;

            for (var i = 0; i < _fftSize; i++)
            {
                var sample = i < input.Length ? input[i] : 0f;
                s = sample + s1 * f - s2;

                s2 = s1;
                s1 = s;
            }

            var c = ComplexFp32.FromPolarCoordinates(1, 2 * ConstantsFp32.Pi * n / _fftSize);

            c *= s;
            c -= s2;

            return c;
        }

        /// <summary>
        /// Independent bins. Each bin's recurrence stays serial. <paramref name="context"/> selects <see cref="ComputingContextExecution.ForEach"/> across bins.
        /// </summary>
        public ComplexFp32[] Direct(ReadOnlySpan<float> input, ReadOnlySpan<int> bins, ComputingContext? context = null)
        {
            var result = new ComplexFp32[bins.Length];
            int[] binCopy = bins.ToArray();
            float[] samples = input.ToArray();
            ComputingContextExecution.ForEach(context, 0, result.Length, i =>
            {
                result[i] = Direct(samples, binCopy[i]);
            }, _fftSize);
            return result;
        }

        /// <summary>
        /// Computes <paramref name="n"/>-th component of a spectrum using GoertzelFp32 algorithm.
        /// </summary>
        /// <param name="input">Input signal</param>
        /// <param name="n">Number of the frequency component</param>
        public ComplexFp32 Direct(SignalFp32 input, int n) => Direct(input.Samples, n);
    }
}

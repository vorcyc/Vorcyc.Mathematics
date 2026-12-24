using System;
using Vorcyc.Mathematics;

using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-II. 
    /// This FFT-based implementation of DCT-II is faster for bigger DCT sizes.
    /// </summary>
    public class FastDct2Fp32 : IDctFp32
    {
        /// <summary>
        /// Internal FFT transformer.
        /// </summary>
        private readonly FftFp32 _fft;

        /// <summary>
        /// Internal temporary buffer.
        /// </summary>
        private readonly float[] _temp;

        /// <summary>
        /// Gets size of DCT-II.
        /// </summary>
        public int Size => _fft.Size;

        /// <summary>
        /// Constructs <see cref="FastDct2Fp32"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of DCT-II</param>
        public FastDct2Fp32(int dctSize)
        {
            _fft = new FftFp32(dctSize);
            _temp = new float[dctSize];
        }

        /// <summary>
        /// Does DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(float[] input, float[] output)
        {
            Array.Clear(output, 0, output.Length);

            FastDctKernels.Interleave(input, _temp);
            _fft.Direct(_temp, output);
            FastDctKernels.PhaseScale(_temp, output, output, _fft.Size);
        }

        /// <summary>
        /// Does normalized DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(float[] input, float[] output)
        {
            Array.Clear(output, 0, output.Length);

            FastDctKernels.Interleave(input, _temp);
            _fft.Direct(_temp, output);
            int N = _fft.Size;
            FastDctKernels.PhaseScale(_temp, output, output, N);
            float norm = MathF.Sqrt(0.5f / N);
            for (int i = 0; i < N; i++)
                output[i] *= norm;
            
            output[0] *= MathF.Sqrt(0.5f);
        }

        /// <summary>
        /// Does Inverse DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(float[] input, float[] output)
        {
            // multiply by exp(j * pi * n / 2N):

            int N = _fft.Size;
            FastDctKernels.InversePhase(input, _temp, output, N);
            _fft.Inverse(_temp, output);
            FastDctKernels.Deinterleave(_temp, output, N);
        }

        /// <summary>
        /// Does normalized Inverse DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(float[] input, float[] output)
        {
            Inverse(input, output);

            var norm0 = (1 / MathF.Sqrt(_fft.Size));
            var norm = MathF.Sqrt(0.5f / _fft.Size);

            for (var i = 0; i < output.Length; i++)
            {
                output[i] = (output[i] - input[0]) * norm + input[0] * norm0;
            }
        }
    }
}

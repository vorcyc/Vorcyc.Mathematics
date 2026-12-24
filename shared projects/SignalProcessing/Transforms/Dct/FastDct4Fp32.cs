using System;
using Vorcyc.Mathematics;

using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-IV. 
    /// This FFT-based implementation of DCT-IV is faster for bigger DCT sizes.
    /// </summary>
    public class FastDct4Fp32 : IDctFp32
    {
        /// <summary>
        /// Internal FFT transformer.
        /// </summary>
        private readonly FftFp32 _fft;

        // Internal temporary buffers:

        private readonly float[] _temp;
        private readonly float[] _tempRe;
        private readonly float[] _tempIm;

        /// <summary>
        /// Gets size of DCT-IV.
        /// </summary>
        public int Size => 2 * _fft.Size;

        /// <summary>
        /// Constructs <see cref="FastDct4Fp32"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of DCT-IV</param>
        public FastDct4Fp32(int dctSize)
        {
            var halfSize = dctSize / 2;
            _fft = new FftFp32(halfSize);
            _temp = new float[halfSize];
            _tempRe = new float[halfSize];
            _tempIm = new float[halfSize];
        }

        /// <summary>
        /// Does DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(float[] input, float[] output)
        {
            Array.Clear(output, 0, output.Length);

            var N = Size;

            // mutiply by exp(-j * pi * n / N):

            FastDctKernels.Dct4PreRotate(input, _temp, output, N);
            _fft.Direct(_temp, output);
            FastDctKernels.Dct4PostRotate(_temp, output, _tempRe, _tempIm, N);

            for (int m = 0, k = 0; m < N; m += 2, k++)
            {
                output[m] = _tempRe[k];
            }
            for (int m = 1, k = (N - 2) / 2; m < N; m += 2, k--)
            {
                output[m] = -_tempIm[k];
            }
        }

        /// <summary>
        /// Does normalized DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(float[] input, float[] output)
        {
            Direct(input, output);

            var norm = (0.5f * MathF.Sqrt(2.0f / Size));

            for (var i = 0; i < Size; output[i++] *= norm) ;
        }

        /// <summary>
        /// Does Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(float[] input, float[] output)
        {
            Direct(input, output);
        }

        /// <summary>
        /// Does normalized Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(float[] input, float[] output)
        {
            DirectNorm(input, output);
        }
    }
}

using System;
using Vorcyc.Mathematics;

using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-IV. 
    /// This FFT-based implementation of DCT-IV is faster for bigger DCT sizes.
    /// </summary>
    public class FastDct4Fp64 : IDctFp64
    {
        /// <summary>
        /// Internal FFT transformer.
        /// </summary>
        private readonly FftFp64 _fft;

        // Internal temporary buffers:

        private readonly double[] _temp;
        private readonly double[] _tempRe;
        private readonly double[] _tempIm;

        /// <summary>
        /// Gets size of DCT-IV.
        /// </summary>
        public int Size => 2 * _fft.Size;

        /// <summary>
        /// Constructs <see cref="FastDct4Fp64"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of DCT-IV</param>
        public FastDct4Fp64(int dctSize)
        {
            var halfSize = dctSize / 2;
            _fft = new FftFp64(halfSize);
            _temp = new double[halfSize];
            _tempRe = new double[halfSize];
            _tempIm = new double[halfSize];
        }

        /// <summary>
        /// Does DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output)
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
        public void DirectNorm(double[] input, double[] output)
        {
            Direct(input, output);

            var norm = (0.5 * Math.Sqrt(2.0 / Size));

            for (var i = 0; i < Size; output[i++] *= norm) ;
        }

        /// <summary>
        /// Does Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output)
        {
            Direct(input, output);
        }

        /// <summary>
        /// Does normalized Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output)
        {
            DirectNorm(input, output);
        }
    }
}

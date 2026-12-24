using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-II.
    /// </summary>
    public class Dct2Fp64 : IDctFp64
    {
        /// <summary>
        /// DCT-II precalculated cosine matrix. 
        /// </summary>
        private readonly double[][] _dctMtx;

        /// <summary>
        /// IDCT-II precalculated cosine matrix.
        /// </summary>
        private readonly double[][] _dctMtxInv;

        /// <summary>
        /// Gets size of DCT-II.
        /// </summary>
        public int Size => _dctSize;
        private readonly int _dctSize;

        /// <summary>
        /// Constructs <see cref="Dct2Fp64"/> of given <paramref name="dctSize"/> and precalculates DCT matrices.
        /// </summary>
        /// <param name="dctSize">Size of DCT-II</param>
        public Dct2Fp64(int dctSize)
        {
            _dctSize = dctSize;
            _dctMtx = new double[dctSize][];
            _dctMtxInv = new double[dctSize][];

            // Precalculate dct and idct matrices

            var m = Constants<double>.Pi / (dctSize << 1);

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtx[k] = new double[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtx[k][n] = 2 * Math.Cos(((n << 1) + 1) * k * m);
                }
            }

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtxInv[k] = new double[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtxInv[k][n] = 2 * Math.Cos(((k << 1) + 1) * n * m);
                }
            }
        }

        /// <summary>
        /// Does DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtx[k], context);
                output[k] = sum;
            }, input.Length);
        }

        /// <summary>
        /// Does normalized DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(double[] input, double[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the normalized DCT-II. Every bin is scaled by sqrt(0.5 / N), and the first bin is then scaled by an extra sqrt(0.5). context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            var norm0 = Math.Sqrt(0.5);
            var norm = Math.Sqrt(0.5 / _dctSize);

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtx[k], context);
                output[k] = sum * norm;
            }, input.Length);

            output[0] *= norm0;
        }

        /// <summary>
        /// Does Inverse DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                output[k] = DctDot.Tail(input, _dctMtxInv[k], context);
            }, input.Length);
        }

        /// <summary>
        /// Does normalized Inverse DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            var norm0 = Math.Sqrt(0.5);
            var norm = Math.Sqrt(0.5 / _dctSize);

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = DctDot.Row(input, _dctMtxInv[k], context) - input[0] * _dctMtxInv[k][0] + input[0] * _dctMtxInv[k][0] * norm0;
                output[k] = sum * norm;
            }, input.Length);
        }
    }
}

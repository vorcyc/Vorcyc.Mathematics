using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-II.
    /// </summary>
    public class Dct2Fp32 : IDctFp32
    {
        /// <summary>
        /// DCT-II precalculated cosine matrix. 
        /// </summary>
        private readonly float[][] _dctMtx;

        /// <summary>
        /// IDCT-II precalculated cosine matrix.
        /// </summary>
        private readonly float[][] _dctMtxInv;

        /// <summary>
        /// Gets size of DCT-II.
        /// </summary>
        public int Size => _dctSize;
        private readonly int _dctSize;

        /// <summary>
        /// Constructs <see cref="Dct2Fp32"/> of given <paramref name="dctSize"/> and precalculates DCT matrices.
        /// </summary>
        /// <param name="dctSize">Size of DCT-II</param>
        public Dct2Fp32(int dctSize)
        {
            _dctSize = dctSize;
            _dctMtx = new float[dctSize][];
            _dctMtxInv = new float[dctSize][];

            // Precalculate dct and idct matrices

            var m = ConstantsFp32.Pi / (dctSize << 1);

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtx[k] = new float[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtx[k][n] = 2 * MathF.Cos(((n << 1) + 1) * k * m);
                }
            }

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtxInv[k] = new float[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtxInv[k][n] = 2 * MathF.Cos(((k << 1) + 1) * n * m);
                }
            }
        }

        /// <summary>
        /// Does DCT-II.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(float[] input, float[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(float[] input, float[] output, ComputingContext? context = null)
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
        public void DirectNorm(float[] input, float[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the normalized DCT-II. Every bin is scaled by sqrt(0.5 / N), and the first bin is then scaled by an extra sqrt(0.5). context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            var norm0 = MathF.Sqrt(0.5f);
            var norm = MathF.Sqrt(0.5f / _dctSize);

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
        public void Inverse(float[] input, float[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(float[] input, float[] output, ComputingContext? context = null)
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
        public void InverseNorm(float[] input, float[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse DCT-II of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            var norm0 = MathF.Sqrt(0.5f);
            var norm = MathF.Sqrt(0.5f / _dctSize);

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                float sum = DctDot.Row(input, _dctMtxInv[k], context) - input[0] * _dctMtxInv[k][0] + input[0] * _dctMtxInv[k][0] * norm0;
                output[k] = sum * norm;
            }, input.Length);
        }
    }
}

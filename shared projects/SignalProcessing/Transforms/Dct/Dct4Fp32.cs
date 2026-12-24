using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-IV.
    /// </summary>
    public class Dct4Fp32 : IDctFp32
    {
        /// <summary>
        /// DCT-IV precalculated cosine matrix.
        /// </summary>
        private readonly float[][] _dctMtx;

        /// <summary>
        /// Gets size of DCT-IV.
        /// </summary>
        public int Size => _dctSize;
        private readonly int _dctSize;

        /// <summary>
        /// Constructs <see cref="Dct4Fp32"/> of given <paramref name="dctSize"/> and precalculates DCT matrices.
        /// </summary>
        /// <param name="dctSize">Size of DCT-IV</param>
        public Dct4Fp32(int dctSize)
        {
            _dctSize = dctSize;
            _dctMtx = new float[dctSize][];

            // Precalculate dct matrix

            var m = ConstantsFp32.Pi / (dctSize << 2);

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtx[k] = new float[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtx[k][n] = 2 * MathF.Cos(((k << 1) + 1) * ((n << 1) + 1) * m);
                }
            }
        }

        /// <summary>
        /// Does DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(float[] input, float[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the DCT-IV of input into output. context chooses how the output bins are evaluated.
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
        /// Does normalized DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(float[] input, float[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the normalized DCT-IV. Every bin is scaled by 0.5 * sqrt(2 / N). context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            var norm = (0.5f * MathF.Sqrt(2.0f / _dctSize));

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtx[k], context);
                output[k] = sum * norm;
            }, input.Length);
        }

        /// <summary>
        /// Does Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(float[] input, float[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse DCT-IV of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(float[] input, float[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtx[k], context);
                output[k] = sum;
            }, input.Length);
        }

        /// <summary>
        /// Does normalized Inverse DCT-IV.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(float[] input, float[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse DCT-IV of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            var norm = (0.5f * MathF.Sqrt(2.0f / _dctSize));

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtx[k], context);
                output[k] = sum * norm;
            }, input.Length);
        }
    }
}

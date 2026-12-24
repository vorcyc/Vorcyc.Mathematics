using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-III.
    /// </summary>
    public class Dct3Fp64 : IDctFp64
    {
        /// <summary>
        /// DCT-III precalculated cosine matrix.
        /// </summary>
        private readonly double[][] _dctMtx;

        /// <summary>
        /// IDCT-III precalculated cosine matrix.
        /// </summary>
        private readonly double[][] _dctMtxInv;

        /// <summary>
        /// Gets size of DCT-III.
        /// </summary>
        public int Size => _dctSize;
        private readonly int _dctSize;

        /// <summary>
        /// Constructs <see cref="Dct3Fp64"/> of given <paramref name="dctSize"/> and precalculates DCT matrices.
        /// </summary>
        /// <param name="dctSize">Size of DCT-III</param>
        public Dct3Fp64(int dctSize)
        {
            _dctSize = dctSize;
            _dctMtx = new double[dctSize][];
            _dctMtxInv = new double[dctSize][];
            
            var m = Constants<double>.Pi / (dctSize << 1);

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtx[k] = new double[dctSize];

                for (var n = 1; n < dctSize; n++)
                {
                    _dctMtx[k][n] = 2 * Math.Cos(((k << 1) + 1) * n * m);
                }
            }

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtxInv[k] = new double[dctSize];

                for (var n = 0; n < dctSize; n++)
                {
                    _dctMtxInv[k][n] = 2 * Math.Cos(((n << 1) + 1) * k * m);
                }
            }
        }

        /// <summary>
        /// Does DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the DCT-III of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                output[k] = DctDot.Tail(input, _dctMtx[k], context);
            }, input.Length);
        }

        /// <summary>
        /// Does normalized DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(double[] input, double[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the normalized DCT-III. The first input sample is scaled separately from the remaining samples. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            var norm0 = (1 / Math.Sqrt(_dctSize));
            var norm = Math.Sqrt(0.5 / _dctSize);

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = SampleKernels.Dot(input, 1, _dctMtx[k], 1, input.Length - 1, SampleKernels.Nested(context, true));
                output[k] = sum * norm + input[0] * norm0;
            }, input.Length);
        }

        /// <summary>
        /// Does Inverse DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse DCT-III of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                var sum = DctDot.Row(input, _dctMtxInv[k], context);
                output[k] = sum;
            }, input.Length);
        }

        /// <summary>
        /// Does normalized Inverse DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse DCT-III of input into output. context chooses how the output bins are evaluated.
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
                var sum = DctDot.Row(input, _dctMtxInv[k], context);
                output[k] = sum * norm;
            }, input.Length);

            output[0] *= norm0;
        }
    }
}

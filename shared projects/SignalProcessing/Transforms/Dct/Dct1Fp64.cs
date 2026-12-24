using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-I.
    /// </summary>
    public class Dct1Fp64 : IDctFp64
    {
        /// <summary>
        /// DCT-I precalculated cosine matrix. 
        /// </summary>
        private readonly double[][] _dctMtx;

        /// <summary>
        /// Gets size of DCT-I.
        /// </summary>
        public int Size => _dctSize;
        private readonly int _dctSize;

        /// <summary>
        /// Constructs <see cref="Dct1Fp64"/> of given <paramref name="dctSize"/> and precalculates DCT matrices.
        /// </summary>
         /// <param name="dctSize">Size of DCT-I</param>
        public Dct1Fp64(int dctSize)
        {
            _dctSize = dctSize;
            _dctMtx = new double[dctSize][];

            // Precalculate dct matrix

            var m = Math.PI / (dctSize - 1);

            for (var k = 0; k < dctSize; k++)
            {
                _dctMtx[k] = new double[dctSize];

                for (var n = 1; n < dctSize - 1; n++)
                {
                    _dctMtx[k][n] = 2 * (double)Math.Cos(m * n * k);
                }
            }
        }

        /// <summary>
        /// Does DCT-I.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the DCT-I of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = (k & 1) == 0
                    ? input[0] + input[input.Length - 1]
                    : input[0] - input[input.Length - 1];
                sum += SampleKernels.Dot(input, 1, _dctMtx[k], 1, input.Length - 2, SampleKernels.Nested(context, outerParallel: true));
                output[k] = sum;
            }, input.Length);
        }

        /// <summary>
        /// Does normalized DCT-I.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(double[] input, double[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the normalized DCT-I. Endpoint bins and interior bins use different scales. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            var sqrt2 = Math.Sqrt(2);
            var norm0 = 0.5 * (Math.Sqrt(1.0 / (_dctSize - 1)));
            var norm = norm0 * sqrt2;

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = (k & 1) == 0
                    ? (input[0] + input[input.Length - 1]) * sqrt2
                    : (input[0] - input[input.Length - 1]) * sqrt2;
                sum += SampleKernels.Dot(input, 1, _dctMtx[k], 1, input.Length - 2, SampleKernels.Nested(context, outerParallel: true));
                if (k > 0 && k < _dctSize - 1)
                    sum *= norm;
                output[k] = sum;
            }, input.Length);

            output[0] *= norm0;
            if (output.Length >= _dctSize) output[_dctSize - 1] *= norm0;
        }

        /// <summary>
        /// Does Inverse DCT-I.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse DCT-I with the same unnormalized sum as the forward transform. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(double[] input, double[] output, ComputingContext? context = null)
        {
            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = (k & 1) == 0
                    ? input[0] + input[input.Length - 1]
                    : input[0] - input[input.Length - 1];
                sum += SampleKernels.Dot(input, 1, _dctMtx[k], 1, input.Length - 2, SampleKernels.Nested(context, outerParallel: true));
                output[k] = sum;
            }, input.Length);
        }

        /// <summary>
        /// Does normalized Inverse DCT-I.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse DCT-I of input into output. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            var sqrt2 = Math.Sqrt(2);
            var norm0 = 0.5 * (Math.Sqrt(1.0 / (_dctSize - 1)));
            var norm = norm0 * sqrt2;

            ComputingContextExecution.ForEach(context, 0, output.Length, k =>
            {
                double sum = (k & 1) == 0
                    ? (input[0] + input[input.Length - 1]) * sqrt2
                    : (input[0] - input[input.Length - 1]) * sqrt2;
                sum += SampleKernels.Dot(input, 1, _dctMtx[k], 1, input.Length - 2, SampleKernels.Nested(context, outerParallel: true));
                if (k > 0 && k < _dctSize - 1)
                    sum *= norm;
                output[k] = sum;
            }, input.Length);

            output[0] *= norm0;
            if (output.Length >= _dctSize) output[_dctSize - 1] *= norm0;
        }
    }
}

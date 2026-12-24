using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Modified Discrete Cosine Transform (MDCT).
    /// </summary>
    public class MdctFp64 : IDctFp64
    {
        /// <summary>
        /// Internal DCT-IV transformer.
        /// </summary>
        private readonly IDctFp64 _dct;
        
        /// <summary>
        /// Internal temporary buffer.
        /// </summary>
        private readonly double[] _temp;

        /// <summary>
        /// Gets size of MDCT.
        /// </summary>
        public int Size => _dct.Size;

        /// <summary>
        /// Constructs <see cref="MdctFp64"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of MDCT</param>
        /// <param name="dct">Internal DCT transformer (by default, <see cref="Dct4Fp64"/>)</param>
        public MdctFp64(int dctSize, IDctFp64 dct = null)
        {
            _dct = dct ?? new Dct4Fp64(dctSize);
            _temp = new double[dctSize];
        }

        /// <summary>
        /// Does MDCT. 
        /// Length of <paramref name="input"/> must be equal to 2*<see cref="MdctFp64.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to <see cref="MdctFp64.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the forward MDCT. The input length is 2 * Size and the output length is Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(double[] input, double[] output, ComputingContext? context = null)
        {
            int N = _dct.Size;

            ComputingContextExecution.ForEach(context, 0, N / 2, n =>
            {
                _temp[n] = -input[3 * N / 2 - 1 - n] - input[3 * N / 2 + n];
            });
            ComputingContextExecution.ForEach(context, N / 2, N, n =>
            {
                _temp[n] = input[n - N / 2] - input[3 * N / 2 - 1 - n];
            });

            DctContext64.Direct(_dct, _temp, output, context);
        }

        /// <summary>
        /// Does normalized MDCT.
        /// Length of <paramref name="input"/> must be equal to 2*<see cref="MdctFp64.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to <see cref="MdctFp64.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(double[] input, double[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the MDCT and divides each bin by 2 * sqrt(2 * Size). context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            Direct(input, output, context);

            var norm = 2 * Math.Sqrt(2 * _dct.Size);
            ComputingContextExecution.ForEach(context, 0, output.Length, i => output[i] /= norm);
        }

        /// <summary>
        /// Does Inverse MDCT.
        /// Length of <paramref name="input"/> must be equal to <see cref="MdctFp64.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to 2*<see cref="MdctFp64.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse MDCT into an output whose length is 2 * Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(double[] input, double[] output, ComputingContext? context = null)
        {
            int N = _dct.Size;

            DctContext64.Direct(_dct, input, _temp, context);

            ComputingContextExecution.ForEach(context, 0, N / 2, n =>
            {
                int k = N / 2 - 1 - n;
                output[N + n] = -_temp[k];
            });
            ComputingContextExecution.ForEach(context, 0, N / 2, k =>
            {
                output[3 * N / 2 + k] = -_temp[k];
            });
            ComputingContextExecution.ForEach(context, 0, N / 2, i =>
            {
                output[i] = _temp[N / 2 + i];
            });
            ComputingContextExecution.ForEach(context, 0, N / 2, n =>
            {
                int i = N / 2 + n;
                int k = N / 2 - 1 - n;
                output[i] = -output[k];
            });
        }

        /// <summary>
        /// Does normalized Inverse MDCT.
        /// Length of <paramref name="input"/> must be equal to <see cref="MdctFp64.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to 2*<see cref="MdctFp64.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse MDCT into an output whose length is 2 * Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(double[] input, double[] output, ComputingContext? context = null)
        {
            Inverse(input, output, context);

            var norm = Math.Sqrt(2 * _dct.Size);
            ComputingContextExecution.ForEach(context, 0, output.Length, i => output[i] /= norm);
        }
    }
}

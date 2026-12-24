using System;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Modified Discrete Cosine Transform (MDCT).
    /// </summary>
    public class MdctFp32 : IDctFp32
    {
        /// <summary>
        /// Internal DCT-IV transformer.
        /// </summary>
        private readonly IDctFp32 _dct;
        
        /// <summary>
        /// Internal temporary buffer.
        /// </summary>
        private readonly float[] _temp;

        /// <summary>
        /// Gets size of MDCT.
        /// </summary>
        public int Size => _dct.Size;

        /// <summary>
        /// Constructs <see cref="MdctFp32"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of MDCT</param>
        /// <param name="dct">Internal DCT transformer (by default, <see cref="Dct4Fp32"/>)</param>
        public MdctFp32(int dctSize, IDctFp32 dct = null)
        {
            _dct = dct ?? new Dct4Fp32(dctSize);
            _temp = new float[dctSize];
        }

        /// <summary>
        /// Does MDCT. 
        /// Length of <paramref name="input"/> must be equal to 2*<see cref="MdctFp32.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to <see cref="MdctFp32.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(float[] input, float[] output) => Direct(input, output, null);

        /// <summary>
        /// Computes the forward MDCT. The input length is 2 * Size and the output length is Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Direct(float[] input, float[] output, ComputingContext? context = null)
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

            DctContext.Direct(_dct, _temp, output, context);
        }

        /// <summary>
        /// Does normalized MDCT.
        /// Length of <paramref name="input"/> must be equal to 2*<see cref="MdctFp32.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to <see cref="MdctFp32.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(float[] input, float[] output) => DirectNorm(input, output, null);

        /// <summary>
        /// Computes the MDCT and divides each bin by 2 * sqrt(2 * Size). context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void DirectNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            Direct(input, output, context);

            var norm = 2 * MathF.Sqrt(2 * _dct.Size);
            ComputingContextExecution.ForEach(context, 0, output.Length, i => output[i] /= norm);
        }

        /// <summary>
        /// Does Inverse MDCT.
        /// Length of <paramref name="input"/> must be equal to <see cref="MdctFp32.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to 2*<see cref="MdctFp32.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(float[] input, float[] output) => Inverse(input, output, null);

        /// <summary>
        /// Computes the inverse MDCT into an output whose length is 2 * Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void Inverse(float[] input, float[] output, ComputingContext? context = null)
        {
            int N = _dct.Size;

            DctContext.Direct(_dct, input, _temp, context);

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
        /// Length of <paramref name="input"/> must be equal to <see cref="MdctFp32.Size"/>. 
        /// Length of <paramref name="output"/> must be equal to 2*<see cref="MdctFp32.Size"/>. 
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(float[] input, float[] output) => InverseNorm(input, output, null);

        /// <summary>
        /// Computes the normalized inverse MDCT into an output whose length is 2 * Size. context chooses how the output bins are evaluated.
        /// </summary>
        /// <param name="input">Input samples.</param>
        /// <param name="output">Destination bins.</param>
        /// <param name="context">Execution context for this call. Null follows the ambient scope.</param>
        public void InverseNorm(float[] input, float[] output, ComputingContext? context = null)
        {
            Inverse(input, output, context);

            var norm = MathF.Sqrt(2 * _dct.Size);
            ComputingContextExecution.ForEach(context, 0, output.Length, i => output[i] /= norm);
        }
    }
}

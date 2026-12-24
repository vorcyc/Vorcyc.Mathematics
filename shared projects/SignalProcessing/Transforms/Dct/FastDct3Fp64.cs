namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Discrete Cosine Transform of Type-III. 
    /// This FFT-based implementation of DCT-III is faster for bigger DCT sizes.
    /// </summary>
    public class FastDct3Fp64 : IDctFp64
    {
        /// <summary>
        /// Internal fast DCT-II transformer.
        /// </summary>
        private readonly FastDct2Fp64 _dct2;

        /// <summary>
        /// Gets size of DCT-III.
        /// </summary>
        public int Size => _dct2.Size;

        /// <summary>
        /// Constructs <see cref="FastDct3Fp64"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of DCT-III</param>
        public FastDct3Fp64(int dctSize) => _dct2 = new FastDct2Fp64(dctSize);

        /// <summary>
        /// Does DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Direct(double[] input, double[] output) => _dct2.Inverse(input, output);

        /// <summary>
        /// Does normalized DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void DirectNorm(double[] input, double[] output) => _dct2.InverseNorm(input, output);

        /// <summary>
        /// Does Inverse DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void Inverse(double[] input, double[] output) => _dct2.Direct(input, output);

        /// <summary>
        /// Does normalized Inverse DCT-III.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="output">Output data</param>
        public void InverseNorm(double[] input, double[] output) => _dct2.DirectNorm(input, output);
    }
}

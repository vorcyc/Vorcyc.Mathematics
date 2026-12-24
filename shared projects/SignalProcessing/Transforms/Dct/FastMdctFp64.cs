namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Represents Modified Discrete Cosine Transform (MDCT). 
    /// This FFT-based implementation of MDCT is faster for bigger DCT sizes.
    /// </summary>
    public class FastMdctFp64 : MdctFp64
    {
        /// <summary>
        /// Constructs <see cref="FastMdctFp64"/> of given <paramref name="dctSize"/>.
        /// </summary>
        /// <param name="dctSize">Size of MDCT</param>
        public FastMdctFp64(int dctSize) : base(dctSize, new FastDct4Fp64(dctSize))
        {
        }
    }
}

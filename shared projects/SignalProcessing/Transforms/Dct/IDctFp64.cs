using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Separate interface for DCT transforms.
    /// </summary>
    public interface IDctFp64 : ITransformFp64
    {
    }

    /// <summary>Dispatches a context-aware DCT call through the concrete type.</summary>
    internal static class DctContext64
    {
        public static void Direct(IDctFp64 dct, double[] input, double[] output, ComputingContext? context = null)
        {
            switch (dct)
            {
                case Dct1Fp64 d: d.Direct(input, output, context); break;
                case Dct2Fp64 d: d.Direct(input, output, context); break;
                case Dct3Fp64 d: d.Direct(input, output, context); break;
                case Dct4Fp64 d: d.Direct(input, output, context); break;
                default: dct.Direct(input, output); break;
            }
        }

        public static void DirectNorm(IDctFp64 dct, double[] input, double[] output, ComputingContext? context = null)
        {
            switch (dct)
            {
                case Dct1Fp64 d: d.DirectNorm(input, output, context); break;
                case Dct2Fp64 d: d.DirectNorm(input, output, context); break;
                case Dct3Fp64 d: d.DirectNorm(input, output, context); break;
                case Dct4Fp64 d: d.DirectNorm(input, output, context); break;
                default: dct.DirectNorm(input, output); break;
            }
        }
    }
}

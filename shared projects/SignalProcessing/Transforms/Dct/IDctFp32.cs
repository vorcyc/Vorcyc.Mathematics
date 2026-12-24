using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms
{
    /// <summary>
    /// Separate interface for DCT transforms.
    /// </summary>
    public interface IDctFp32 : ITransformFp32
    {
    }

    /// <summary>Dispatches a context-aware DCT call through the concrete type.</summary>
    internal static class DctContext
    {
        public static void Direct(IDctFp32 dct, float[] input, float[] output, ComputingContext? context = null)
        {
            switch (dct)
            {
                case Dct1Fp32 d: d.Direct(input, output, context); break;
                case Dct2Fp32 d: d.Direct(input, output, context); break;
                case Dct3Fp32 d: d.Direct(input, output, context); break;
                case Dct4Fp32 d: d.Direct(input, output, context); break;
                default: dct.Direct(input, output); break;
            }
        }

        public static void DirectNorm(IDctFp32 dct, float[] input, float[] output, ComputingContext? context = null)
        {
            switch (dct)
            {
                case Dct1Fp32 d: d.DirectNorm(input, output, context); break;
                case Dct2Fp32 d: d.DirectNorm(input, output, context); break;
                case Dct3Fp32 d: d.DirectNorm(input, output, context); break;
                case Dct4Fp32 d: d.DirectNorm(input, output, context); break;
                default: dct.DirectNorm(input, output); break;
            }
        }
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms.ModeDecomposition;

internal static class ModeDecompositionSupport
{
    public static void EnsureFloatOrDouble<T>()
    {
        if (typeof(T) != typeof(float) && typeof(T) != typeof(double))
            throw new NotSupportedException("Only float and double are supported.");
    }

    public static int NextPow2(int n) => n <= 1 ? 1 : n.NextPowerOf2;

    public static void FftShiftInPlace<T>(T[] re, T[] im)
        where T : unmanaged
    {
        Vorcyc.Mathematics.SignalProcessing.Operations.SignalGap.FftShift(re);
        Vorcyc.Mathematics.SignalProcessing.Operations.SignalGap.FftShift(im);
    }
}

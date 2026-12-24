namespace Vorcyc.Mathematics.SignalProcessing.Transforms;

/// <summary>Row dots used by the direct DCT kernels.</summary>
internal static class DctDot
{
    public static float Row(float[] input, float[] row, ComputingContext? context)
        => SampleKernels.Dot(input, row, SampleKernels.Nested(context, outerParallel: true));

    public static double Row(double[] input, double[] row, ComputingContext? context)
        => SampleKernels.Dot(input, row, SampleKernels.Nested(context, outerParallel: true));

    public static float Tail(float[] input, float[] row, ComputingContext? context)
        => input[0] + SampleKernels.Dot(input, 1, row, 1, input.Length - 1, SampleKernels.Nested(context, outerParallel: true));

    public static double Tail(double[] input, double[] row, ComputingContext? context)
        => input[0] + SampleKernels.Dot(input, 1, row, 1, input.Length - 1, SampleKernels.Nested(context, outerParallel: true));
}

using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.DeepLearning;

/// <summary>
/// Batch loops for neural layers. Parallelism follows the shared work threshold and stays serial inside an existing parallel loop.
/// </summary>
internal static class NeuralParallel
{
    const int Threshold = 65536;

    public static bool ShouldParallelize(int count, long workPerItem)
    {
        if (ComputingContextExecution.InParallelRegion || count < 2 || Environment.ProcessorCount <= 1)
            return false;
        long work = workPerItem < 1 ? count : workPerItem * count;
        return work >= Threshold;
    }

    public static void ForEach(int fromInclusive, int toExclusive, Action<int> body, long workPerItem = 1)
    {
        int count = toExclusive - fromInclusive;
        if (count <= 0)
            return;
        if (!ShouldParallelize(count, workPerItem))
        {
            for (int index = fromInclusive; index < toExclusive; index++)
                body(index);
            return;
        }

        ComputingContextExecution.RunParallel(
            fromInclusive,
            toExclusive,
            new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
            body);
    }
}

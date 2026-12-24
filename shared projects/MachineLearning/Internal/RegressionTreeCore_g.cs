using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning.Internal;

/// <summary>Shared regression-tree split used by gradient boosting and public regression trees.</summary>
internal sealed class RegressionTreeCore<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private Node? _root;

    public static RegressionTreeCore<T> Fit(
        T[,] x,
        T[] targets,
        int maxDepth,
        int minSamplesSplit,
        int[]? indices = null,
        HashSet<int>? allowedFeatures = null,
        ComputingContext? context = null)
    {
        int rows = x.GetLength(0);
        var used = indices ?? Enumerable.Range(0, rows).ToArray();
        var tree = new RegressionTreeCore<T>();
        tree._root = BuildNode(x, targets, used, depth: 0, maxDepth, minSamplesSplit, allowedFeatures, context);
        return tree;
    }

    public T Predict(T[] sample)
    {
        var node = _root ?? throw new InvalidOperationException("The tree has not been built.");
        while (!node.IsLeaf)
            node = sample[node.FeatureIndex] <= node.Threshold ? node.Left! : node.Right!;
        return node.Value;
    }

    private static Node BuildNode(
        T[,] x,
        T[] targets,
        int[] indices,
        int depth,
        int maxDepth,
        int minSamplesSplit,
        HashSet<int>? allowedFeatures,
        ComputingContext? context)
    {
        T mean = Mean(targets, indices);
        if (depth >= maxDepth || indices.Length < minSamplesSplit)
            return Node.Leaf(mean);

        if (!TryFindBestSplit(x, targets, indices, allowedFeatures, context, out int feature, out T threshold, out int[] left, out int[] right))
            return Node.Leaf(mean);

        if (left.Length == 0 || right.Length == 0)
            return Node.Leaf(mean);

        return new Node
        {
            IsLeaf = false,
            FeatureIndex = feature,
            Threshold = threshold,
            Left = BuildNode(x, targets, left, depth + 1, maxDepth, minSamplesSplit, allowedFeatures, context),
            Right = BuildNode(x, targets, right, depth + 1, maxDepth, minSamplesSplit, allowedFeatures, context)
        };
    }

    private static bool TryFindBestSplit(
        T[,] x,
        T[] targets,
        int[] indices,
        HashSet<int>? allowedFeatures,
        ComputingContext? context,
        out int bestFeature,
        out T bestThreshold,
        out int[] leftIndices,
        out int[] rightIndices) =>
        CartThresholdSearch.TryFindBestSplit(
            x,
            indices,
            allowedFeatures,
            (_, _, left, right) => WeightedVariance(targets, left) + WeightedVariance(targets, right),
            out bestFeature,
            out bestThreshold,
            out leftIndices,
            out rightIndices,
            context,
            honorContext: true);

    private static T WeightedVariance(T[] targets, ReadOnlySpan<int> indices)
    {
        if (indices.Length == 0)
            return T.Zero;

        T mean = Mean(targets, indices);
        T variance = T.Zero;
        foreach (int i in indices)
        {
            T diff = targets[i] - mean;
            variance += diff * diff;
        }

        return variance;
    }

    private static T Mean(T[] targets, ReadOnlySpan<int> indices)
    {
        T sum = T.Zero;
        foreach (int i in indices)
            sum += targets[i];
        return sum / T.CreateChecked(indices.Length);
    }

    private sealed class Node
    {
        public bool IsLeaf;
        public T Value;
        public int FeatureIndex;
        public T Threshold = T.Zero;
        public Node? Left;
        public Node? Right;

        public static Node Leaf(T value) =>
            new() { IsLeaf = true, Value = value };
    }
}

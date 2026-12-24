using System.Numerics;

namespace Vorcyc.Mathematics.MachineLearning.Internal;

/// <summary>
/// Shared feature-threshold search and sample-index partitioning for numeric CART.
/// </summary>
internal static class CartThresholdSearch
{
    public static bool TryFindBestSplit<T>(
        T[,] x,
        int[] indices,
        HashSet<int>? allowedFeatures,
        Func<int, T, ReadOnlySpan<int>, ReadOnlySpan<int>, T> evaluateSplit,
        out int bestFeature,
        out T bestThreshold,
        out int[] bestLeft,
        out int[] bestRight,
        ComputingContext? context = null,
        bool honorContext = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        bestFeature = -1;
        bestThreshold = T.Zero;
        bestLeft = [];
        bestRight = [];
        int cols = x.GetLength(1);
        int n = indices.Length;

        if (!honorContext)
        {
            T bestScore = T.CreateChecked(double.MaxValue);
            var leftScratch = new int[n];
            var rightScratch = new int[n];
            var values = new T[n];

            for (int feature = 0; feature < cols; feature++)
            {
                if (allowedFeatures != null && !allowedFeatures.Contains(feature))
                    continue;

                for (int i = 0; i < n; i++)
                    values[i] = x[indices[i], feature];
                Array.Sort(values);

                for (int t = 0; t < n - 1; t++)
                {
                    if (values[t] == values[t + 1])
                        continue;

                    T threshold = (values[t] + values[t + 1]) / T.CreateChecked(2.0);
                    SplitIndices(x, indices, feature, threshold, leftScratch, rightScratch, out int leftLen, out int rightLen);
                    if (leftLen == 0 || rightLen == 0)
                        continue;

                    T score = evaluateSplit(
                        feature,
                        threshold,
                        leftScratch.AsSpan(0, leftLen),
                        rightScratch.AsSpan(0, rightLen));
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestFeature = feature;
                        bestThreshold = threshold;
                        bestLeft = leftScratch.AsSpan(0, leftLen).ToArray();
                        bestRight = rightScratch.AsSpan(0, rightLen).ToArray();
                    }
                }
            }

            return bestFeature >= 0;
        }

        var featureScores = new T[cols];
        var featureThresholds = new T[cols];
        var featureLeft = new int[cols][];
        var featureRight = new int[cols][];
        var featureFound = new bool[cols];
        ComputingContextExecution.ForEach(context, 0, cols, feature =>
        {
            if (allowedFeatures != null && !allowedFeatures.Contains(feature))
                return;

            var values = new T[n];
            var leftScratch = new int[n];
            var rightScratch = new int[n];
            for (int i = 0; i < n; i++)
                values[i] = x[indices[i], feature];
            Array.Sort(values);

            T bestScore = T.CreateChecked(double.MaxValue);
            bool found = false;
            T thresholdBest = T.Zero;
            int[] leftBest = [];
            int[] rightBest = [];
            for (int t = 0; t < n - 1; t++)
            {
                if (values[t] == values[t + 1])
                    continue;

                T threshold = (values[t] + values[t + 1]) / T.CreateChecked(2.0);
                SplitIndices(x, indices, feature, threshold, leftScratch, rightScratch, out int leftLen, out int rightLen);
                if (leftLen == 0 || rightLen == 0)
                    continue;

                T score = evaluateSplit(
                    feature,
                    threshold,
                    leftScratch.AsSpan(0, leftLen),
                    rightScratch.AsSpan(0, rightLen));
                if (score < bestScore)
                {
                    bestScore = score;
                    found = true;
                    thresholdBest = threshold;
                    leftBest = leftScratch.AsSpan(0, leftLen).ToArray();
                    rightBest = rightScratch.AsSpan(0, rightLen).ToArray();
                }
            }

            if (!found)
                return;
            featureFound[feature] = true;
            featureScores[feature] = bestScore;
            featureThresholds[feature] = thresholdBest;
            featureLeft[feature] = leftBest;
            featureRight[feature] = rightBest;
        }, workPerItem: n);

        T chosen = T.CreateChecked(double.MaxValue);
        for (int feature = 0; feature < cols; feature++)
        {
            if (!featureFound[feature] || featureScores[feature] >= chosen)
                continue;
            chosen = featureScores[feature];
            bestFeature = feature;
            bestThreshold = featureThresholds[feature];
            bestLeft = featureLeft[feature];
            bestRight = featureRight[feature];
        }

        return bestFeature >= 0;
    }

    public static void SplitIndices<T>(
        T[,] x,
        int[] indices,
        int feature,
        T threshold,
        int[] leftBuffer,
        int[] rightBuffer,
        out int leftLength,
        out int rightLength)
        where T : struct, IFloatingPointIeee754<T>
    {
        leftLength = 0;
        rightLength = 0;
        foreach (int i in indices)
        {
            if (x[i, feature] <= threshold)
                leftBuffer[leftLength++] = i;
            else
                rightBuffer[rightLength++] = i;
        }
    }

    public static void SplitIndices<T>(
        T[,] x,
        int[] indices,
        int feature,
        T threshold,
        out int[] left,
        out int[] right)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = indices.Length;
        var leftBuf = new int[n];
        var rightBuf = new int[n];
        SplitIndices(x, indices, feature, threshold, leftBuf, rightBuf, out int leftLen, out int rightLen);
        left = leftBuf.AsSpan(0, leftLen).ToArray();
        right = rightBuf.AsSpan(0, rightLen).ToArray();
    }
}

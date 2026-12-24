using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning;

/// <summary>
/// Gradient boosting classifier (multiclass, log loss + regression-tree weak learners).
/// </summary>
public class GradientBoostingClassifier<T> : IClassifier<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private T[]? _baseScores;
    private List<RegressionTreeCore<T>[]>? _stages;
    private int _numClasses;

    /// <summary>
    /// Initializes the gradient boosting classifier.
    /// </summary>
    /// <param name="nEstimators">The number of boosting rounds.</param>
    /// <param name="learningRate">The learning rate (shrinkage factor).</param>
    /// <param name="maxDepth">The maximum depth of the weak learners.</param>
    /// <param name="minSamplesSplit">The minimum number of samples required to split.</param>
    public GradientBoostingClassifier(
        int nEstimators = 50,
        T learningRate = default,
        int maxDepth = 3,
        int minSamplesSplit = 2)
    {
        if (nEstimators <= 0)
            throw new ArgumentOutOfRangeException(nameof(nEstimators));
        if (maxDepth <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxDepth));
        if (minSamplesSplit < 2)
            throw new ArgumentOutOfRangeException(nameof(minSamplesSplit));

        NEstimators = nEstimators;
        LearningRate = learningRate.Equals(default) ? T.CreateChecked(0.1) : learningRate;
        MaxDepth = maxDepth;
        MinSamplesSplit = minSamplesSplit;
    }

    /// <summary>The number of boosting rounds.</summary>
    public int NEstimators { get; }

    /// <summary>The learning rate.</summary>
    public T LearningRate { get; }

    /// <summary>The maximum depth of the weak learners.</summary>
    public int MaxDepth { get; }

    /// <summary>The minimum number of samples to split.</summary>
    public int MinSamplesSplit { get; }


    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Classification;

    /// <summary>
    /// Fits the multiclass model. Labels must be non-negative integers.
    /// </summary>
    public void Fit(T[,] x, int[] y)
    {
        if (x == null || y == null)
            throw new ArgumentException("Input cannot be null.");

        int rows = x.GetLength(0);
        if (rows == 0 || y.Length == 0 || rows != y.Length)
            throw new ArgumentException("The number of samples does not match the number of labels.");
        if (y.Min() < 0)
            throw new ArgumentException("Labels must be non-negative integers.");

        _numClasses = y.Max() + 1;
        _baseScores = ComputeBaseScores(y, _numClasses);
        _stages = new List<RegressionTreeCore<T>[]>(NEstimators);

        var scores = new T[rows][];
        for (int i = 0; i < rows; i++)
        {
            scores[i] = (T[])_baseScores.Clone();
        }

        for (int stage = 0; stage < NEstimators; stage++)
        {
            var trees = new RegressionTreeCore<T>[_numClasses];
            ComputingContextExecution.ForEach(
                null,
                0,
                _numClasses,
                c =>
                {
                    // Per-class scratch buffers keep this loop safe to run in parallel.
                    var localProbabilities = new T[_numClasses];
                    var localResiduals = new T[rows];
                    for (int i = 0; i < rows; i++)
                    {
                        StableProbabilities.Softmax(scores[i], localProbabilities);
                        T target = y[i] == c ? T.One : T.Zero;
                        localResiduals[i] = target - localProbabilities[c];
                    }

                    trees[c] = RegressionTreeCore<T>.Fit(
                        x,
                        localResiduals,
                        MaxDepth,
                        MinSamplesSplit);
                },
                workPerItem: (long)rows * MaxDepth);

            _stages.Add(trees);

            for (int i = 0; i < rows; i++)
            {
                for (int c = 0; c < _numClasses; c++)
                {
                    scores[i][c] += LearningRate * trees[c].Predict(Array2DHelpers.GetRow(x, i));
                }
            }
        }
    }

    /// <summary>
    /// Predicts the class.
    /// </summary>
    public int Predict(T[] sample)
    {
        if (_baseScores == null || _stages == null)
            throw new InvalidOperationException("The model has not been fitted yet.");
        if (sample == null)
            throw new ArgumentNullException(nameof(sample));

        var scores = (T[])_baseScores.Clone();
        foreach (var stage in _stages)
        {
            for (int c = 0; c < _numClasses; c++)
                scores[c] += LearningRate * stage[c].Predict(sample);
        }

        return ClassificationMath.ArgMax(scores);
    }

    private static T[] ComputeBaseScores(int[] y, int numClasses)
    {
        var counts = new int[numClasses];
        foreach (int label in y)
            counts[label]++;

        T n = T.CreateChecked(y.Length);
        var baseScores = new T[numClasses];
        for (int c = 0; c < numClasses; c++)
        {
            T prior = T.CreateChecked(counts[c]) / n;
            prior = T.Max(prior, T.CreateChecked(1e-6));
            baseScores[c] = T.Log(prior);
        }
        return baseScores;
    }

}

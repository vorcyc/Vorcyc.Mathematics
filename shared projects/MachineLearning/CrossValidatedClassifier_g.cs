using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning;

/// <summary>
/// Classifier that keeps fold scores and out-of-fold predictions, then refits on every sample so <see cref="Predict"/> is available.
/// </summary>
public sealed class CrossValidatedClassifier<T> : IBatchClassifier<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly Func<IClassifier<T>> _factory;
    private readonly int _folds;
    private readonly int? _seed;
    private IClassifier<T>? _model;

    /// <summary>
    /// Creates a classifier that records K-fold scores before refitting on every sample.
    /// </summary>
    /// <param name="factory">Factory that creates a new classifier for each fold and for the final fit.</param>
    /// <param name="folds">Number of folds. The default is 5.</param>
    /// <param name="seed">Shuffle seed passed to <see cref="CrossValidation.KFold"/>. Null leaves the shuffle non-deterministic.</param>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="folds"/> is less than 2.</exception>
    public CrossValidatedClassifier(Func<IClassifier<T>> factory, int folds = 5, int? seed = null)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
        if (folds < 2)
            throw new ArgumentOutOfRangeException(nameof(folds));
        _folds = folds;
        _seed = seed;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Classification;

    /// <summary>
    /// Gets the cross-validation scores from the last successful fit, or null before the model is fitted.
    /// </summary>
    public CrossValidationResult? Validation { get; private set; }

    /// <summary>
    /// Gets the out-of-fold label of each training row from the last successful fit, or null before the model is fitted.
    /// </summary>
    public int[]? OutOfFoldPredictions { get; private set; }

    /// <summary>
    /// Scores K folds, stores out-of-fold predictions, then refits on every sample.
    /// </summary>
    /// <param name="x">Training samples, one row per observation.</param>
    /// <param name="y">Integer class label of each row.</param>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> or <paramref name="y"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The labels do not match the rows.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The fold count is greater than the number of rows.</exception>
    public void Fit(T[,] x, int[] y)
    {
        ArgumentNullException.ThrowIfNull(x);
        ArgumentNullException.ThrowIfNull(y);
        int rows = x.GetLength(0);
        if (rows != y.Length)
            throw new ArgumentException("The number of samples does not match the number of labels.");

        var foldIndices = CrossValidation.KFold(rows, _folds, _seed);
        var outOfFold = new int[rows];
        var accuracies = new double[_folds];
        var macroF1 = new double[_folds];

        for (int fold = 0; fold < _folds; fold++)
        {
            var testSet = new HashSet<int>(foldIndices[fold]);
            var trainIndex = Enumerable.Range(0, rows).Where(i => !testSet.Contains(i)).ToArray();
            var testIndex = foldIndices[fold];
            var model = _factory();
            model.Fit(Array2DHelpers.CopyRows(x, trainIndex), Array2DHelpers.CopyIntLabels(y, trainIndex));

            var truth = new int[testIndex.Length];
            var predicted = new int[testIndex.Length];
            for (int i = 0; i < testIndex.Length; i++)
            {
                int row = testIndex[i];
                truth[i] = y[row];
                predicted[i] = model.Predict(Array2DHelpers.GetRow(x, row));
                outOfFold[row] = predicted[i];
            }

            accuracies[fold] = EvaluationMetrics.Accuracy(truth, predicted);
            macroF1[fold] = ClassificationMetrics.MacroF1(truth, predicted);
        }

        Validation = new CrossValidationResult
        {
            MeanAccuracy = accuracies.Average(),
            StdAccuracy = StandardDeviation(accuracies),
            MeanMacroF1 = macroF1.Average(),
            StdMacroF1 = StandardDeviation(macroF1),
            FoldAccuracies = accuracies,
            FoldMacroF1 = macroF1
        };
        OutOfFoldPredictions = outOfFold;

        _model = _factory();
        _model.Fit(x, y);
    }

    /// <summary>
    /// Predicts the class with the model refitted on every training sample.
    /// </summary>
    /// <param name="sample">Feature vector.</param>
    /// <returns>The predicted class label.</returns>
    /// <exception cref="InvalidOperationException">The model has not been fitted.</exception>
    public int Predict(T[] sample)
    {
        EnsureFitted();
        return _model!.Predict(sample);
    }

    /// <summary>
    /// Predicts a class for each row of <paramref name="x"/> with the refitted model.
    /// </summary>
    /// <param name="x">Samples, one row per observation.</param>
    /// <param name="predictions">Buffer that receives one label per row.</param>
    /// <exception cref="InvalidOperationException">The model has not been fitted.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="x"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="predictions"/> is shorter than the number of rows.</exception>
    public void PredictBatch(T[,] x, Span<int> predictions)
    {
        EnsureFitted();
        ArgumentNullException.ThrowIfNull(x);
        int rows = x.GetLength(0);
        if (predictions.Length < rows)
            throw new ArgumentException("The prediction buffer is shorter than the sample count.");

        ModelBatchContextOverride.Map(rows, x.GetLength(1), predictions, i => _model!.Predict(Array2DHelpers.GetRow(x, i)));
    }

    void EnsureFitted()
    {
        if (_model == null)
            throw new InvalidOperationException("The model has not been fitted yet.");
    }

    static double StandardDeviation(double[] values)
    {
        if (values.Length <= 1)
            return 0;
        double mean = values.Average();
        double sum = 0;
        for (int i = 0; i < values.Length; i++)
        {
            double delta = values[i] - mean;
            sum += delta * delta;
        }

        return Math.Sqrt(sum / (values.Length - 1));
    }
}

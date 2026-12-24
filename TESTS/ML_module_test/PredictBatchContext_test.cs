using Vorcyc.Mathematics;
using Vorcyc.Mathematics.MachineLearning;

namespace ML_module_test;

/// <summary>
/// <see cref="ModelBatchExtensions.PredictBatch{T}(IClassifier{T}, T[,], ComputingContext?)"/>
/// can pass <see cref="ComputingContext.PreferSimd"/> or <see cref="ComputingContext.PreferParallel"/>
/// for that call. A null argument does not install an override.
/// </summary>
internal static class PredictBatchContext_test
{
    public static void Go()
    {
        Console.WriteLine("--- PredictBatch one-call context ---");
        var x = new double[2, 1];
        x[0, 0] = 1;
        x[1, 0] = 2;

        var probe = new ProbeClassifier();
        ModelBatchExtensions.PredictBatch(probe, x, ComputingContext.PreferParallel);
        if (probe.Seen != ComputingContext.PreferParallel)
            throw new InvalidOperationException("PredictBatch did not install PreferParallel for this call.");

        probe.Seen = ComputingContext.Auto;
        ModelBatchExtensions.PredictBatch(probe, x, context: null);
        if (probe.Seen is not null)
            throw new InvalidOperationException("A null PredictBatch context installed an override.");

        var inner = new ProbeClassifier();
        var pipeline = new ClassificationPipeline<double>();
        pipeline.SetClassifier(inner);
        ModelBatchExtensions.PredictBatch(pipeline, x, ComputingContext.PreferSimd);
        if (inner.Seen != ComputingContext.PreferSimd)
            throw new InvalidOperationException("Pipeline inner batch model did not see the one-call override.");

        inner.Seen = ComputingContext.Auto;
        ModelBatchExtensions.PredictBatch(pipeline, x, context: null);
        if (inner.Seen is not null)
            throw new InvalidOperationException("Pipeline inner model saw an override when the call passed null.");

        Console.WriteLine("PredictBatch one-call context OK");
    }

    sealed class ProbeClassifier : IBatchClassifier<double>
    {
        public ComputingContext? Seen { get; set; }

        public MachineLearningTask Task => MachineLearningTask.Classification;

        public void Fit(double[,] x, int[] y)
        {
        }

        public int Predict(double[] sample) => 0;

        public void PredictBatch(double[,] x, Span<int> predictions)
        {
            Seen = ModelBatchContextOverride.Current;
            for (int i = 0; i < predictions.Length; i++)
                predictions[i] = 0;
        }
    }
}

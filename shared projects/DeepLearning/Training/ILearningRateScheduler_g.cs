namespace Vorcyc.Mathematics.DeepLearning.Training;

using System.Numerics;

/// <summary>
/// Computes the learning rate for a training epoch.
/// </summary>
/// <typeparam name="T">Element type.</typeparam>
public interface ILearningRateScheduler<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Returns the learning rate for the given epoch.
    /// </summary>
    /// <param name="epoch">Current epoch (1-based).</param>
    /// <param name="totalEpochs">Total number of epochs.</param>
    T GetLearningRate(int epoch, int totalEpochs);
}

/// <summary>
/// Keeps the learning rate constant.
/// </summary>
public sealed class ConstantLearningRateScheduler<T> : ILearningRateScheduler<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a scheduler that always returns the same learning rate.
    /// </summary>
    /// <param name="learningRate">The learning rate returned for every epoch.</param>
    public ConstantLearningRateScheduler(T learningRate) => LearningRate = learningRate;

    /// <summary>Gets the constant learning rate.</summary>
    public T LearningRate { get; }

    /// <inheritdoc/>
    public T GetLearningRate(int epoch, int totalEpochs) => LearningRate;
}

/// <summary>
/// Multiplies the learning rate by a factor every fixed number of epochs.
/// </summary>
public sealed class StepDecayScheduler<T> : ILearningRateScheduler<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a scheduler that multiplies the learning rate by a factor after every fixed number of epochs.
    /// </summary>
    /// <param name="initialLearningRate">The learning rate used before the first decay step.</param>
    /// <param name="decayFactor">The multiplier applied at each decay step.</param>
    /// <param name="stepEpochs">The number of epochs between decay steps.</param>
    public StepDecayScheduler(T initialLearningRate, T decayFactor, int stepEpochs)
    {
        InitialLearningRate = initialLearningRate;
        DecayFactor = decayFactor;
        StepEpochs = stepEpochs;
    }

    /// <summary>Gets the learning rate used before the first decay step.</summary>
    public T InitialLearningRate { get; }
    /// <summary>Gets the multiplier applied at each decay step.</summary>
    public T DecayFactor { get; }
    /// <summary>Gets the number of epochs between decay steps.</summary>
    public int StepEpochs { get; }

    /// <inheritdoc/>
    public T GetLearningRate(int epoch, int totalEpochs)
    {
        int steps = Math.Max(0, (epoch - 1) / StepEpochs);
        return InitialLearningRate * T.Pow(DecayFactor, T.CreateTruncating(steps));
    }
}

/// <summary>
/// Exponential decay: lr = initial * exp(-decayRate * epoch).
/// </summary>
public sealed class ExponentialDecayScheduler<T> : ILearningRateScheduler<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a scheduler whose rate is the initial rate times e raised to minus the decay rate times the zero-based epoch.
    /// </summary>
    /// <param name="initialLearningRate">The learning rate at epoch 1.</param>
    /// <param name="decayRate">The coefficient of the zero-based epoch in the exponent.</param>
    public ExponentialDecayScheduler(T initialLearningRate, T decayRate)
    {
        InitialLearningRate = initialLearningRate;
        DecayRate = decayRate;
    }

    /// <summary>Gets the learning rate at epoch 1.</summary>
    public T InitialLearningRate { get; }
    /// <summary>Gets the coefficient of the zero-based epoch in the exponent.</summary>
    public T DecayRate { get; }

    /// <inheritdoc/>
    public T GetLearningRate(int epoch, int totalEpochs)
        => InitialLearningRate * T.Exp(-DecayRate * T.CreateTruncating(epoch - 1));
}

/// <summary>
/// Cosine annealing from the initial learning rate down to a minimum value.
/// </summary>
public sealed class CosineAnnealingScheduler<T> : ILearningRateScheduler<T>
    where T : unmanaged, IBinaryFloatingPointIeee754<T>
{
    /// <summary>
    /// Creates a scheduler that follows a cosine curve from the initial rate down to the minimum rate.
    /// </summary>
    /// <param name="initialLearningRate">The learning rate at the first epoch.</param>
    /// <param name="minimumLearningRate">The learning rate at the last epoch when more than one epoch is requested.</param>
    public CosineAnnealingScheduler(T initialLearningRate, T minimumLearningRate)
    {
        InitialLearningRate = initialLearningRate;
        MinimumLearningRate = minimumLearningRate;
    }

    /// <summary>Gets the learning rate at the first epoch.</summary>
    public T InitialLearningRate { get; }
    /// <summary>Gets the learning rate reached at the end of a multi-epoch schedule.</summary>
    public T MinimumLearningRate { get; }

    /// <inheritdoc/>
    public T GetLearningRate(int epoch, int totalEpochs)
    {
        if (totalEpochs <= 1)
        {
            return InitialLearningRate;
        }

        var progress = T.CreateTruncating((epoch - 1) / (double)(totalEpochs - 1));
        var cosine = T.Cos(progress * T.Pi);
        return MinimumLearningRate + (InitialLearningRate - MinimumLearningRate) * (T.One + cosine) / T.CreateChecked(2.0);
    }
}

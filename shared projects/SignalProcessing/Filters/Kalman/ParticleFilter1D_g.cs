namespace Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;

using System;
using System.Numerics;

/// <summary>
/// Scalar bootstrap particle filter. Particles start at initialState plus initialStateStdDev times a uniform draw in [0, 1), with equal weights.
/// </summary>
/// <typeparam name="T">Numeric type. It must implement <see cref="IFloatingPointIeee754{T}"/>.</typeparam>
/// <remarks>
/// Predict adds u and processNoiseStdDev times another uniform draw in [0, 1) to every particle.
/// Update sets Gaussian weights, normalizes them, and always draws a new cloud with multinomial resampling.
/// Estimate returns the weighted mean.
/// </remarks>
//[Filter(design: FilterDesignMethod.ParticleFilter, structure: FilterStructure.Kalman, description: "一维粒子滤波器")]
public class ParticleFilter1D<T>
    where T : struct, IFloatingPointIeee754<T>
{
    private int numParticles;
    private T[] particles;
    private T[] weights;
    private T processNoiseStdDev;
    private T measurementNoiseStdDev;
    private System.Random random;

    /// <summary>
    /// Creates the particle cloud and gives every particle the same weight.
    /// </summary>
    /// <param name="numParticles">Number of particles.</param>
    /// <param name="initialState">Center of the initial cloud.</param>
    /// <param name="initialStateStdDev">Scale of the uniform draw added to the initial state.</param>
    /// <param name="processNoiseStdDev">Scale of the uniform draw added on each predict step.</param>
    /// <param name="measurementNoiseStdDev">Standard deviation of the Gaussian measurement weight.</param>
    public ParticleFilter1D(int numParticles, T initialState, T initialStateStdDev, T processNoiseStdDev, T measurementNoiseStdDev)
    {
        this.numParticles = numParticles;
        this.particles = new T[numParticles];
        this.weights = new T[numParticles];
        this.processNoiseStdDev = processNoiseStdDev;
        this.measurementNoiseStdDev = measurementNoiseStdDev;
        this.random = new System.Random();

        // 初始化粒子和权重
        for (int i = 0; i < numParticles; i++)
        {
            particles[i] = initialState + initialStateStdDev * T.CreateChecked(random.NextDouble());
            weights[i] = T.One / T.CreateChecked(numParticles);
        }
    }

    /// <summary>
    /// Adds the control input and a uniform process draw to every particle.
    /// </summary>
    /// <param name="u">Control input.</param>
    public void Predict(T u)
    {
        for (int i = 0; i < numParticles; i++)
        {
            // 预测粒子状态
            particles[i] = particles[i] + u + processNoiseStdDev * T.CreateChecked(random.NextDouble());
        }
    }

    /// <summary>
    /// Reweights the particles with a Gaussian measurement density, normalizes the weights, and resamples.
    /// </summary>
    /// <param name="z">Measurement.</param>
    public void Update(T z)
    {
        T weightSum = T.Zero;

        for (int i = 0; i < numParticles; i++)
        {
            // 计算粒子的权重
            T measurementError = z - particles[i];
            weights[i] = T.Exp(-measurementError * measurementError / (T.CreateChecked(2) * measurementNoiseStdDev * measurementNoiseStdDev));
            weightSum += weights[i];
        }

        // 归一化权重
        for (int i = 0; i < numParticles; i++)
        {
            weights[i] /= weightSum;
        }

        // 重采样
        Resample();
    }

    /// <summary>
    /// Returns the weighted mean of the particles.
    /// </summary>
    /// <returns>The current state estimate.</returns>
    public T Estimate()
    {
        T estimate = T.Zero;

        for (int i = 0; i < numParticles; i++)
        {
            estimate += particles[i] * weights[i];
        }

        return estimate;
    }

    private void Resample()
    {
        T[] newParticles = new T[numParticles];
        T[] cumulativeWeights = new T[numParticles];
        cumulativeWeights[0] = weights[0];

        for (int i = 1; i < numParticles; i++)
        {
            cumulativeWeights[i] = cumulativeWeights[i - 1] + weights[i];
        }

        for (int i = 0; i < numParticles; i++)
        {
            T randomValue = T.CreateChecked(random.NextDouble());
            int index = Array.BinarySearch(cumulativeWeights, randomValue);

            if (index < 0)
            {
                index = ~index;
            }

            newParticles[i] = particles[index];
        }

        particles = newParticles;
    }
}

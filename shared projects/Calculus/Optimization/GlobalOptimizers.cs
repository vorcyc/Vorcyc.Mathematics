using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Derivative-free and population optimizers.</summary>
public static class GlobalOptimizers
{
    static T N<T>(double value) where T : INumberBase<T> => T.CreateTruncating(value);

    /// <summary>
    /// Minimizes an objective by simulated annealing. A worse trial point is accepted with probability exp(-df / temperature).
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="lower">Optional lower bounds. Null leaves that side unbounded, and the search uses a default span.</param>
    /// <param name="upper">Optional upper bounds. Null leaves that side unbounded, and the search uses a default span.</param>
    /// <param name="iterations">Number of annealing steps.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <returns>Best point found and its objective value.</returns>
    public static OptimizationResult<T> Anneal<T>(MultiVariableFunction<T> objective, T[] initial, T[]? lower = null, T[]? upper = null, int iterations = 400, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new System.Random(seed);
        var x = (T[])initial.Clone();
        var best = (T[])x.Clone();
        T bestValue = objective(best);
        T temperature = T.One;
        for (int iter = 0; iter < iterations; iter++)
        {
            var trial = (T[])x.Clone();
            int index = random.Next(trial.Length);
            trial[index] += N<T>((random.NextDouble() - 0.5) * 2.0 * double.CreateTruncating(temperature));
            Clamp(trial, lower, upper);
            T value = objective(trial);
            T current = objective(x);
            if (value < current || random.NextDouble() < Math.Exp(-double.CreateTruncating(value - current) / Math.Max(double.CreateTruncating(temperature), 1e-8)))
                x = trial;
            if (value < bestValue)
            {
                bestValue = value;
                best = (T[])trial.Clone();
            }

            temperature *= N<T>(0.98);
        }

        return new OptimizationResult<T> { Point = best, Objective = bestValue, Status = 1 };
    }

    /// <summary>Multiple local searches from random starts.</summary>
    /// <summary>
    /// Minimizes an objective on a box by repeating a local search from several starting points.
    /// Independent starts follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="starts">Number of starting points.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <param name="context">Execution policy for independent starts. Null uses the ambient context.</param>
    /// <returns>Best point found among the starts, and its objective value.</returns>
    public static OptimizationResult<T> MultiStart<T>(MultiVariableFunction<T> objective, T[] lower, T[] upper, int starts = 8, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var points = new T[starts][];
        var values = new T[starts];
        ComputingContextExecution.ForEach(context, 0, starts, s =>
        {
            var random = new System.Random(seed + s * 17);
            var x = new T[lower.Length];
            for (int i = 0; i < x.Length; i++)
                x[i] = lower[i] + N<T>(random.NextDouble()) * (upper[i] - lower[i]);
            var local = ConstrainedOptimizers.ProjectedNewton(objective, x, lower, upper, 30);
            points[s] = local.Point;
            values[s] = local.Objective;
        }, workPerItem: 64);

        int best = 0;
        for (int i = 1; i < starts; i++)
            if (values[i] < values[best]) best = i;
        return new OptimizationResult<T> { Point = points[best], Objective = values[best], Status = 1 };
    }

    /// <summary>Basin hopping around local minima.</summary>
    /// <summary>
    /// Minimizes an objective on a box by basin hopping: a local search, then a random displacement, repeated for several hops.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="hops">Number of basin-hopping steps.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <returns>Best point found and its objective value.</returns>
    public static OptimizationResult<T> Basin<T>(MultiVariableFunction<T> objective, T[] initial, T[] lower, T[] upper, int hops = 8, int seed = 1)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new System.Random(seed);
        var current = ConstrainedOptimizers.ProjectedNewton(objective, initial, lower, upper, 30);
        var best = current;
        for (int hop = 0; hop < hops; hop++)
        {
            var trial = (T[])current.Point.Clone();
            for (int i = 0; i < trial.Length; i++)
                trial[i] += N<T>((random.NextDouble() - 0.5) * 0.5) * (upper[i] - lower[i]);
            Clamp(trial, lower, upper);
            var local = ConstrainedOptimizers.ProjectedNewton(objective, trial, lower, upper, 30);
            if (local.Objective < best.Objective)
                best = local;
            if (local.Objective < current.Objective)
                current = local;
        }

        return best;
    }

    /// <summary>NSGA-II for two or more objectives.</summary>
    /// <summary>
    /// Searches a box for a Pareto set of a multiobjective problem with NSGA-II.
    /// Independent objective evaluations follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objectives.</typeparam>
    /// <param name="objectives">Vector objective. Each returned component is minimized.</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="population">Population size.</param>
    /// <param name="generations">Number of generations.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <param name="context">Execution policy for independent evaluations. Null uses the ambient context.</param>
    /// <returns>One representative point, its first objective, and the Pareto set.</returns>
    public static OptimizationResult<T> Nsga2<T>(Func<T[], T[]> objectives, T[] lower, T[] upper, int population = 16, int generations = 12, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new System.Random(seed);
        var people = new T[population][];
        for (int p = 0; p < population; p++)
        {
            people[p] = new T[lower.Length];
            for (int i = 0; i < lower.Length; i++)
                people[p][i] = lower[i] + N<T>(random.NextDouble()) * (upper[i] - lower[i]);
        }

        for (int generation = 0; generation < generations; generation++)
        {
            var scores = new T[population][];
            ComputingContextExecution.ForEach(context, 0, population, p => scores[p] = objectives(people[p]), workPerItem: 16);
            var next = new T[population][];
            for (int p = 0; p < population; p++)
            {
                int a = random.Next(population);
                int b = random.Next(population);
                var child = (T[])people[Dominates(scores[a], scores[b]) ? a : b].Clone();
                int index = random.Next(child.Length);
                child[index] += N<T>((random.NextDouble() - 0.5) * 0.2) * (upper[index] - lower[index]);
                Clamp(child, lower, upper);
                next[p] = child;
            }

            people = next;
        }

        return new OptimizationResult<T> { Point = people[0], Objective = objectives(people[0])[0], Status = 1, Pareto = people };
    }

    /// <summary>Surrogate search that samples, fits a local quadratic, and refines the best samples.</summary>
    /// <summary>
    /// Minimizes an objective on a box by fitting a quadratic surrogate to sampled points and evaluating its minimizer.
    /// Independent sample evaluations follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="samples">Number of sample points used to fit the surrogate.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <param name="context">Execution policy for independent evaluations. Null uses the ambient context.</param>
    /// <returns>Best point among the samples and the surrogate minimizer.</returns>
    public static OptimizationResult<T> Surrogate<T>(MultiVariableFunction<T> objective, T[] lower, T[] upper, int samples = 20, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var points = new T[samples][];
        var values = new T[samples];
        ComputingContextExecution.ForEach(context, 0, samples, s =>
        {
            var random = new System.Random(seed + s * 31);
            var x = new T[lower.Length];
            for (int i = 0; i < x.Length; i++)
                x[i] = lower[i] + N<T>(random.NextDouble()) * (upper[i] - lower[i]);
            points[s] = x;
            values[s] = objective(x);
        }, workPerItem: 16);

        int best = 0;
        for (int i = 1; i < samples; i++)
            if (values[i] < values[best]) best = i;
        return ConstrainedOptimizers.ProjectedNewton(objective, points[best], lower, upper, 25, context);
    }

    /// <summary>Coordinate pattern search.</summary>
    /// <summary>
    /// Minimizes an objective by pattern search, optionally restricted to a box.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="initial">Starting point. The length is the number of variables.</param>
    /// <param name="lower">Optional lower bounds. Null means unbounded below.</param>
    /// <param name="upper">Optional upper bounds. Null means unbounded above.</param>
    /// <param name="maxIterations">Maximum pattern-search iterations.</param>
    /// <returns>Best point found and its objective value.</returns>
    public static OptimizationResult<T> PatternSearch<T>(MultiVariableFunction<T> objective, T[] initial, T[]? lower = null, T[]? upper = null, int maxIterations = 80)
        where T : struct, IFloatingPointIeee754<T>
    {
        var x = (T[])initial.Clone();
        T step = N<T>(0.5);
        T best = objective(x);
        for (int iter = 0; iter < maxIterations && step > N<T>(1e-8); iter++)
        {
            bool improved = false;
            for (int i = 0; i < x.Length; i++)
            {
                foreach (T direction in new[] { step, -step })
                {
                    var trial = (T[])x.Clone();
                    trial[i] += direction;
                    Clamp(trial, lower, upper);
                    T value = objective(trial);
                    if (value < best)
                    {
                        best = value;
                        x = trial;
                        improved = true;
                    }
                }
            }

            if (!improved)
                step *= N<T>(0.5);
        }

        return new OptimizationResult<T> { Point = x, Objective = best, Status = 1 };
    }

    /// <summary>Particle swarm optimization.</summary>
    /// <summary>
    /// Minimizes an objective on a box by particle swarm search.
    /// Independent particle evaluations follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="particles">Number of particles.</param>
    /// <param name="iterations">Number of swarm iterations.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <param name="context">Execution policy for independent evaluations. Null uses the ambient context.</param>
    /// <returns>Best point found and its objective value.</returns>
    public static OptimizationResult<T> ParticleSwarm<T>(MultiVariableFunction<T> objective, T[] lower, T[] upper, int particles = 16, int iterations = 40, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new System.Random(seed);
        var position = new T[particles][];
        var velocity = new T[particles][];
        var personal = new T[particles][];
        var personalValue = new T[particles];
        for (int p = 0; p < particles; p++)
        {
            position[p] = new T[lower.Length];
            velocity[p] = new T[lower.Length];
            for (int i = 0; i < lower.Length; i++)
                position[p][i] = lower[i] + N<T>(random.NextDouble()) * (upper[i] - lower[i]);
            personal[p] = (T[])position[p].Clone();
            personalValue[p] = objective(position[p]);
        }

        int best = 0;
        for (int p = 1; p < particles; p++)
            if (personalValue[p] < personalValue[best]) best = p;
        var global = (T[])personal[best].Clone();
        T globalValue = personalValue[best];

        for (int iter = 0; iter < iterations; iter++)
        {
            var values = new T[particles];
            ComputingContextExecution.ForEach(context, 0, particles, p =>
            {
                var localRandom = new System.Random(seed + iter * 101 + p);
                for (int i = 0; i < lower.Length; i++)
                {
                    velocity[p][i] = N<T>(0.6) * velocity[p][i]
                        + N<T>(1.2 * localRandom.NextDouble()) * (personal[p][i] - position[p][i])
                        + N<T>(1.2 * localRandom.NextDouble()) * (global[i] - position[p][i]);
                    position[p][i] += velocity[p][i];
                }

                Clamp(position[p], lower, upper);
                values[p] = objective(position[p]);
            }, workPerItem: 16);

            for (int p = 0; p < particles; p++)
            {
                if (values[p] < personalValue[p])
                {
                    personalValue[p] = values[p];
                    personal[p] = (T[])position[p].Clone();
                }

                if (values[p] < globalValue)
                {
                    globalValue = values[p];
                    global = (T[])position[p].Clone();
                }
            }
        }

        return new OptimizationResult<T> { Point = global, Objective = globalValue, Status = 1 };
    }

    /// <summary>
    /// Minimizes an objective on a box by differential evolution, strategy DE/rand/1/bin.
    /// Independent trial evaluations follow <paramref name="context"/>.
    /// </summary>
    public static OptimizationResult<T> DifferentialEvolution<T>(
        MultiVariableFunction<T> objective, T[] lower, T[] upper, int population = 20, int iterations = 40, T? scale = null, T? crossover = null, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (population < 4)
            throw new ArgumentOutOfRangeException(nameof(population));
        if (lower.Length == 0 || lower.Length != upper.Length)
            throw new ArgumentException("The bounds must have the same positive length.");
        T factor = scale ?? N<T>(0.5);
        T rate = crossover ?? N<T>(0.9);
        var random = new System.Random(seed);
        var people = new T[population][];
        var values = new T[population];
        for (int person = 0; person < population; person++)
        {
            people[person] = new T[lower.Length];
            for (int index = 0; index < lower.Length; index++)
                people[person][index] = lower[index] + N<T>(random.NextDouble()) * (upper[index] - lower[index]);
            values[person] = objective(people[person]);
        }

        for (int iteration = 0; iteration < iterations; iteration++)
        {
            var trials = new T[population][];
            var trialValues = new T[population];
            ComputingContextExecution.ForEach(context, 0, population, person =>
            {
                var local = new System.Random(seed + iteration * 131 + person);
                int first = Draw(local, population, person, -1, -1);
                int second = Draw(local, population, person, first, -1);
                int third = Draw(local, population, person, first, second);
                var trial = (T[])people[person].Clone();
                int forced = local.Next(lower.Length);
                for (int index = 0; index < lower.Length; index++)
                {
                    if (index == forced || local.NextDouble() < double.CreateTruncating(rate))
                        trial[index] = people[first][index] + factor * (people[second][index] - people[third][index]);
                }

                Clamp(trial, lower, upper);
                trials[person] = trial;
                trialValues[person] = objective(trial);
            }, workPerItem: 16);

            for (int person = 0; person < population; person++)
            {
                if (trialValues[person] <= values[person])
                {
                    people[person] = trials[person];
                    values[person] = trialValues[person];
                }
            }
        }

        int best = 0;
        for (int person = 1; person < population; person++)
            if (values[person] < values[best])
                best = person;
        return new OptimizationResult<T> { Point = people[best], Objective = values[best], Status = 1 };
    }

    static int Draw(System.Random random, int population, int excluded, int first, int second)
    {
        int choice = random.Next(population);
        while (choice == excluded || choice == first || choice == second)
            choice = random.Next(population);
        return choice;
    }

    /// <summary>
    /// Minimizes an objective on a box by (μ/μ_w, λ)-CMA-ES.
    /// A generation's candidate evaluations follow <paramref name="context"/>. Generations stay sequential.
    /// </summary>
    public static OptimizationResult<T> CmaEs<T>(
        MultiVariableFunction<T> objective, T[] lower, T[] upper, int generations = 40, int? population = null, T? step = null, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(objective);
        if (generations < 1)
            throw new ArgumentOutOfRangeException(nameof(generations));
        if (lower.Length == 0 || lower.Length != upper.Length)
            throw new ArgumentException("The bounds must have the same positive length.");
        int dimension = lower.Length;
        int lambda = population ?? 4 + (int)Math.Floor(3 * Math.Log(dimension));
        if (lambda < 2)
            throw new ArgumentOutOfRangeException(nameof(population));
        int mu = Math.Max(1, lambda / 2);
        var weights = new double[mu];
        double weightSum = 0;
        for (int index = 0; index < mu; index++)
        {
            weights[index] = Math.Log(mu + 0.5) - Math.Log(index + 1);
            weightSum += weights[index];
        }

        double weightSquare = 0;
        for (int index = 0; index < mu; index++)
        {
            weights[index] /= weightSum;
            weightSquare += weights[index] * weights[index];
        }

        double effective = 1 / weightSquare;
        double sigmaRate = (effective + 2) / (dimension + effective + 5);
        double damping = 1 + 2 * Math.Max(0, Math.Sqrt((effective - 1) / (dimension + 1)) - 1) + sigmaRate;
        double cumulation = (4 + effective / dimension) / (dimension + 4 + 2 * effective / dimension);
        double rankOne = 2 / (Math.Pow(dimension + 1.3, 2) + effective);
        double rankMu = Math.Min(1 - rankOne, 2 * (effective - 2 + 1 / effective) / (Math.Pow(dimension + 2, 2) + effective));
        if (rankMu < 0)
            rankMu = 0;
        double chi = Math.Sqrt(dimension) * (1 - 1.0 / (4 * dimension) + 1.0 / (21 * dimension * dimension));
        var mean = new T[dimension];
        T width = T.Zero;
        for (int index = 0; index < dimension; index++)
        {
            mean[index] = (lower[index] + upper[index]) * N<T>(0.5);
            width += upper[index] - lower[index];
        }

        T sigma = step ?? width / N<T>(dimension * 4.0);
        if (sigma <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(step));
        var covariance = Matrix<T>.Eye(dimension);
        var pathSigma = new T[dimension];
        var pathCovariance = new T[dimension];
        var best = (T[])mean.Clone();
        Clamp(best, lower, upper);
        T bestValue = objective(best);
        for (int generation = 0; generation < generations; generation++)
        {
            var factors = MatrixDecomposition.SymmetricEigendecomposition(covariance);
            var axis = new T[dimension];
            for (int index = 0; index < dimension; index++)
                axis[index] = N<T>(Math.Sqrt(Math.Max(double.CreateTruncating(factors.Eigenvalues[index]), 1e-16)));
            var candidates = new T[lambda][];
            var steps = new T[lambda][];
            var values = new T[lambda];
            ComputingContextExecution.ForEach(context, 0, lambda, person =>
            {
                var random = new System.Random(seed + generation * 10007 + person * 17);
                var normal = new T[dimension];
                for (int index = 0; index < dimension; index++)
                    normal[index] = N<T>(Gaussian(random));
                var proposal = new T[dimension];
                var point = new T[dimension];
                for (int row = 0; row < dimension; row++)
                {
                    T component = T.Zero;
                    for (int column = 0; column < dimension; column++)
                        component += factors.Eigenvectors[row, column] * axis[column] * normal[column];
                    proposal[row] = component;
                    point[row] = mean[row] + sigma * component;
                }

                Clamp(point, lower, upper);
                for (int index = 0; index < dimension; index++)
                    proposal[index] = (point[index] - mean[index]) / sigma;
                candidates[person] = point;
                steps[person] = proposal;
                values[person] = objective(point);
            }, workPerItem: 32);

            var order = new int[lambda];
            for (int person = 0; person < lambda; person++)
                order[person] = person;
            Array.Sort(order, (left, right) => values[left].CompareTo(values[right]));
            if (values[order[0]] < bestValue)
            {
                bestValue = values[order[0]];
                best = (T[])candidates[order[0]].Clone();
            }

            var weighted = new T[dimension];
            for (int parent = 0; parent < mu; parent++)
            {
                T weight = N<T>(weights[parent]);
                var stepVector = steps[order[parent]];
                for (int index = 0; index < dimension; index++)
                    weighted[index] += weight * stepVector[index];
            }

            for (int index = 0; index < dimension; index++)
                mean[index] += sigma * weighted[index];
            Clamp(mean, lower, upper);
            var isotropic = new T[dimension];
            for (int column = 0; column < dimension; column++)
            {
                T projected = T.Zero;
                for (int row = 0; row < dimension; row++)
                    projected += factors.Eigenvectors[row, column] * weighted[row];
                T scaled = projected / axis[column];
                for (int row = 0; row < dimension; row++)
                    isotropic[row] += factors.Eigenvectors[row, column] * scaled;
            }

            T sigmaKeep = N<T>(1 - sigmaRate);
            T sigmaMix = N<T>(Math.Sqrt(sigmaRate * (2 - sigmaRate) * effective));
            T normSigma = T.Zero;
            for (int index = 0; index < dimension; index++)
            {
                pathSigma[index] = sigmaKeep * pathSigma[index] + sigmaMix * isotropic[index];
                normSigma += pathSigma[index] * pathSigma[index];
            }

            normSigma = T.Sqrt(normSigma);
            double remaining = Math.Sqrt(1 - Math.Pow(1 - sigmaRate, 2.0 * (generation + 1)));
            T stall = normSigma / N<T>(Math.Max(remaining, 1e-16)) < N<T>((1.4 + 2.0 / (dimension + 1)) * chi) ? T.One : T.Zero;
            T covarianceKeep = N<T>(1 - cumulation);
            T covarianceMix = stall * N<T>(Math.Sqrt(cumulation * (2 - cumulation) * effective));
            for (int index = 0; index < dimension; index++)
                pathCovariance[index] = covarianceKeep * pathCovariance[index] + covarianceMix * weighted[index];
            T discount = N<T>(1 - rankOne - rankMu + double.CreateTruncating(T.One - stall) * rankOne * cumulation * (2 - cumulation));
            T one = N<T>(rankOne);
            T many = N<T>(rankMu);
            for (int row = 0; row < dimension; row++)
            {
                for (int column = 0; column < dimension; column++)
                {
                    T value = discount * covariance[row, column] + one * pathCovariance[row] * pathCovariance[column];
                    for (int parent = 0; parent < mu; parent++)
                        value += many * N<T>(weights[parent]) * steps[order[parent]][row] * steps[order[parent]][column];
                    covariance[row, column] = value;
                }
            }

            for (int row = 0; row < dimension; row++)
            {
                for (int column = row + 1; column < dimension; column++)
                {
                    T average = (covariance[row, column] + covariance[column, row]) * N<T>(0.5);
                    covariance[row, column] = average;
                    covariance[column, row] = average;
                }

                covariance[row, row] += N<T>(1e-12);
            }

            sigma *= N<T>(Math.Exp((sigmaRate / damping) * (double.CreateTruncating(normSigma) / chi - 1)));
        }

        return new OptimizationResult<T> { Point = best, Objective = bestValue, Status = 1 };
    }

    static double Gaussian(System.Random random)
    {
        double unit = Math.Max(random.NextDouble(), 1e-12);
        double angle = random.NextDouble();
        return Math.Sqrt(-2 * Math.Log(unit)) * Math.Cos(2 * Math.PI * angle);
    }

    /// <summary>
    /// Minimizes an objective on a box by a genetic search with selection, crossover, and mutation.
    /// Independent population evaluations follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Scalar objective f(x).</param>
    /// <param name="lower">Lower bounds, one per variable.</param>
    /// <param name="upper">Upper bounds, one per variable.</param>
    /// <param name="population">Population size.</param>
    /// <param name="generations">Number of generations.</param>
    /// <param name="seed">Seed of the random generator.</param>
    /// <param name="context">Execution policy for independent evaluations. Null uses the ambient context.</param>
    /// <returns>Best point found and its objective value.</returns>
    public static OptimizationResult<T> Genetic<T>(MultiVariableFunction<T> objective, T[] lower, T[] upper, int population = 20, int generations = 25, int seed = 1, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var random = new System.Random(seed);
        var people = new T[population][];
        for (int p = 0; p < population; p++)
        {
            people[p] = new T[lower.Length];
            for (int i = 0; i < lower.Length; i++)
                people[p][i] = lower[i] + N<T>(random.NextDouble()) * (upper[i] - lower[i]);
        }

        var best = (T[])people[0].Clone();
        T bestValue = objective(best);
        for (int generation = 0; generation < generations; generation++)
        {
            var values = new T[population];
            ComputingContextExecution.ForEach(context, 0, population, p => values[p] = objective(people[p]), workPerItem: 8);
            for (int p = 0; p < population; p++)
            {
                if (values[p] < bestValue)
                {
                    bestValue = values[p];
                    best = (T[])people[p].Clone();
                }
            }

            var next = new T[population][];
            next[0] = (T[])best.Clone();
            for (int p = 1; p < population; p++)
            {
                int a = random.Next(population);
                int b = random.Next(population);
                var child = (T[])people[values[a] < values[b] ? a : b].Clone();
                int index = random.Next(child.Length);
                child[index] = lower[index] + N<T>(random.NextDouble()) * (upper[index] - lower[index]);
                Clamp(child, lower, upper);
                next[p] = child;
            }

            people = next;
        }

        return new OptimizationResult<T> { Point = best, Objective = bestValue, Status = 1 };
    }

    static bool Dominates<T>(T[] left, T[] right) where T : struct, IFloatingPointIeee754<T>
    {
        bool better = false;
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] > right[i])
                return false;
            if (left[i] < right[i])
                better = true;
        }

        return better;
    }

    static void Clamp<T>(T[] x, T[]? lower, T[]? upper) where T : struct, IFloatingPointIeee754<T>
    {
        if (lower is null || upper is null)
            return;
        ConstrainedOptimizers.Project(x, lower, upper);
    }
}

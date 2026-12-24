using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning.Clustering;

/// <summary>
/// Flat-kernel mean shift. Neighbors are the samples inside the bandwidth, measured by <see cref="NumericKernels.SquaredDistance{T}"/>.
/// Modes closer than the bandwidth share a cluster.
/// </summary>
public sealed class MeanShift<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T[][] _samples;
    readonly T _bandwidth;
    readonly int _iterations;

    /// <summary>
    /// Creates a mean-shift model over the samples.
    /// </summary>
    /// <param name="samples">Samples. Each vector must have the same length.</param>
    /// <param name="bandwidth">Neighborhood radius. Neighbors are points inside this distance.</param>
    /// <param name="iterations">Maximum shifts of each point. The default is 40.</param>
    /// <exception cref="ArgumentNullException"><paramref name="samples"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="samples"/> is empty, a sample is empty, or the samples do not share one length.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bandwidth"/> is not positive, or <paramref name="iterations"/> is less than 1.</exception>
    public MeanShift(T[][] samples, T bandwidth, int iterations = 40)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length == 0 || samples[0].Length == 0)
            throw new ArgumentException("Mean shift needs at least one nonempty sample.", nameof(samples));
        if (bandwidth <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(bandwidth));
        if (iterations < 1)
            throw new ArgumentOutOfRangeException(nameof(iterations));
        int width = samples[0].Length;
        for (int index = 1; index < samples.Length; index++)
        {
            if (samples[index].Length != width)
                throw new ArgumentException("Every sample must have the same length.", nameof(samples));
        }

        _samples = samples;
        _bandwidth = bandwidth;
        _iterations = iterations;
    }

    /// <summary>
    /// Shifts every sample toward the mean of its neighbors and returns a cluster id for each sample.
    /// </summary>
    /// <returns>A cluster id for each input sample. Modes closer than the bandwidth share an id.</returns>
    public int[] ClusterLabels()
    {
        int count = _samples.Length;
        T radius = _bandwidth * _bandwidth;
        T tolerance = radius * T.CreateTruncating(1e-8);
        var modes = new T[count][];
        for (int index = 0; index < count; index++)
        {
            var point = (T[])_samples[index].Clone();
            for (int iteration = 0; iteration < _iterations; iteration++)
            {
                var mean = new T[point.Length];
                int neighbors = 0;
                for (int other = 0; other < count; other++)
                {
                    if (NumericKernels.SquaredDistance<T>(point, _samples[other]) > radius)
                        continue;
                    neighbors++;
                    for (int coordinate = 0; coordinate < point.Length; coordinate++)
                        mean[coordinate] += _samples[other][coordinate];
                }

                T scale = T.CreateTruncating(neighbors);
                T shift = T.Zero;
                for (int coordinate = 0; coordinate < point.Length; coordinate++)
                {
                    mean[coordinate] /= scale;
                    T delta = mean[coordinate] - point[coordinate];
                    shift += delta * delta;
                    point[coordinate] = mean[coordinate];
                }

                if (shift <= tolerance)
                    break;
            }

            modes[index] = point;
        }

        var parent = new int[count];
        for (int index = 0; index < count; index++)
            parent[index] = index;
        for (int left = 0; left < count; left++)
        {
            for (int right = left + 1; right < count; right++)
            {
                if (NumericKernels.SquaredDistance<T>(modes[left], modes[right]) <= radius)
                    Union(parent, left, right);
            }
        }

        var labels = new int[count];
        var ids = new Dictionary<int, int>();
        for (int index = 0; index < count; index++)
        {
            int root = Find(parent, index);
            if (!ids.TryGetValue(root, out int label))
            {
                label = ids.Count;
                ids[root] = label;
            }

            labels[index] = label;
        }

        return labels;
    }

    static int Find(int[] parent, int index)
    {
        while (parent[index] != index)
        {
            parent[index] = parent[parent[index]];
            index = parent[index];
        }

        return index;
    }

    static void Union(int[] parent, int left, int right)
    {
        int first = Find(parent, left);
        int second = Find(parent, right);
        if (first != second)
            parent[second] = first;
    }
}

/// <summary>
/// OPTICS ordering. Neighborhood tests compare <see cref="NumericKernels.SquaredDistance{T}"/> with <c>eps * eps</c>.
/// </summary>
public sealed class Optics<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T[] _core;
    readonly T[] _reachability;
    readonly int[] _ordering;

    /// <summary>
    /// Builds the OPTICS ordering of the samples.
    /// </summary>
    /// <param name="samples">Samples. Each vector must have the same length.</param>
    /// <param name="eps">Neighborhood radius.</param>
    /// <param name="minPts">Minimum number of points used for the core distance.</param>
    /// <exception cref="ArgumentNullException"><paramref name="samples"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="samples"/> is empty, <paramref name="minPts"/> is less than 1, or the samples do not share one length.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="eps"/> is not positive.</exception>
    public Optics(T[][] samples, T eps, int minPts)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length == 0 || minPts < 1)
            throw new ArgumentException("OPTICS needs samples and a positive minimum count.");
        if (eps <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(eps));
        int width = samples[0].Length;
        for (int index = 1; index < samples.Length; index++)
        {
            if (samples[index].Length != width)
                throw new ArgumentException("Every sample must have the same length.", nameof(samples));
        }

        int count = samples.Length;
        T radius = eps * eps;
        _core = new T[count];
        _reachability = new T[count];
        Array.Fill(_core, T.PositiveInfinity);
        Array.Fill(_reachability, T.PositiveInfinity);
        var processed = new bool[count];
        var order = new List<int>(count);
        var seeds = new List<int>();
        for (int start = 0; start < count; start++)
        {
            if (processed[start])
                continue;
            var neighbors = Neighbors(samples, start, radius);
            processed[start] = true;
            order.Add(start);
            T core = CoreDistance(samples, start, neighbors, minPts);
            _core[start] = core;
            if (T.IsPositiveInfinity(core))
                continue;
            seeds.Clear();
            UpdateSeeds(samples, start, neighbors, core, processed, seeds);
            while (seeds.Count > 0)
            {
                int chosen = 0;
                for (int index = 1; index < seeds.Count; index++)
                {
                    if (_reachability[seeds[index]] < _reachability[seeds[chosen]])
                        chosen = index;
                }

                int point = seeds[chosen];
                seeds.RemoveAt(chosen);
                if (processed[point])
                    continue;
                var next = Neighbors(samples, point, radius);
                processed[point] = true;
                order.Add(point);
                T nextCore = CoreDistance(samples, point, next, minPts);
                _core[point] = nextCore;
                if (!T.IsPositiveInfinity(nextCore))
                    UpdateSeeds(samples, point, next, nextCore, processed, seeds);
            }
        }

        _ordering = order.ToArray();
    }

    /// <summary>
    /// Gets a copy of the sample indices in OPTICS visit order.
    /// </summary>
    public int[] Ordering => (int[])_ordering.Clone();

    /// <summary>
    /// Gets a copy of the reachability distance of each sample. Unreachable samples are positive infinity.
    /// </summary>
    public T[] Reachability => (T[])_reachability.Clone();

    /// <summary>Extracts clusters where the reachability falls to the cutoff. Noise is -1.</summary>
    public int[] ClusterLabels(T cutoff)
    {
        var labels = new int[_reachability.Length];
        Array.Fill(labels, -1);
        int cluster = -1;
        foreach (int point in _ordering)
        {
            if (_reachability[point] > cutoff)
            {
                if (_core[point] <= cutoff)
                {
                    cluster++;
                    labels[point] = cluster;
                }
            }
            else
                labels[point] = cluster;
        }

        return labels;
    }

    static List<int> Neighbors<TValue>(TValue[][] samples, int index, TValue radius)
        where TValue : struct, IFloatingPointIeee754<TValue>
    {
        var neighbors = new List<int>();
        for (int other = 0; other < samples.Length; other++)
        {
            if (NumericKernels.SquaredDistance<TValue>(samples[index], samples[other]) <= radius)
                neighbors.Add(other);
        }

        return neighbors;
    }

    static TValue CoreDistance<TValue>(TValue[][] samples, int index, List<int> neighbors, int minPts)
        where TValue : struct, IFloatingPointIeee754<TValue>
    {
        if (neighbors.Count < minPts)
            return TValue.PositiveInfinity;
        var distances = new TValue[neighbors.Count];
        for (int neighbor = 0; neighbor < neighbors.Count; neighbor++)
            distances[neighbor] = TValue.Sqrt(NumericKernels.SquaredDistance<TValue>(samples[index], samples[neighbors[neighbor]]));
        Array.Sort(distances);
        return distances[minPts - 1];
    }

    void UpdateSeeds(T[][] samples, int source, List<int> neighbors, T core, bool[] processed, List<int> seeds)
    {
        foreach (int neighbor in neighbors)
        {
            if (processed[neighbor] || neighbor == source)
                continue;
            T candidate = T.Max(core, T.Sqrt(NumericKernels.SquaredDistance<T>(samples[source], samples[neighbor])));
            if (T.IsPositiveInfinity(_reachability[neighbor]))
            {
                _reachability[neighbor] = candidate;
                seeds.Add(neighbor);
            }
            else if (candidate < _reachability[neighbor])
                _reachability[neighbor] = candidate;
        }
    }
}

/// <summary>
/// Spectral clustering with a Gaussian affinity and the symmetric normalized Laplacian.
/// The embedding is clustered by <see cref="KMeansClusterer{T}"/>.
/// </summary>
public sealed class SpectralClustering<T>
    where T : struct, IFloatingPointIeee754<T>
{
    readonly T[][] _samples;
    readonly int _clusters;
    readonly T _sigma;

    /// <summary>
    /// Creates a spectral clustering model with a Gaussian affinity.
    /// </summary>
    /// <param name="samples">Samples. Each vector must have the same length.</param>
    /// <param name="clusters">Number of clusters.</param>
    /// <param name="sigma">Scale of the Gaussian affinity.</param>
    /// <exception cref="ArgumentNullException"><paramref name="samples"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="clusters"/> is less than 1, <paramref name="clusters"/> is greater than the sample count, or the samples do not share one length.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sigma"/> is not positive.</exception>
    public SpectralClustering(T[][] samples, int clusters, T sigma)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (samples.Length < clusters || clusters < 1)
            throw new ArgumentException("The cluster count must be positive and no larger than the sample count.");
        if (sigma <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(sigma));
        int width = samples[0].Length;
        for (int index = 1; index < samples.Length; index++)
        {
            if (samples[index].Length != width)
                throw new ArgumentException("Every sample must have the same length.", nameof(samples));
        }

        _samples = samples;
        _clusters = clusters;
        _sigma = sigma;
    }

    /// <summary>
    /// Clusters the samples from the smallest eigenvectors of the symmetric normalized Laplacian.
    /// </summary>
    /// <returns>A cluster id for each input sample.</returns>
    public int[] ClusterLabels()
    {
        int count = _samples.Length;
        T scale = _sigma * _sigma * T.CreateTruncating(2);
        var affinity = new Matrix<T>(count, count);
        var degree = new T[count];
        for (int row = 0; row < count; row++)
        {
            for (int column = row + 1; column < count; column++)
            {
                T distance = NumericKernels.SquaredDistance<T>(_samples[row], _samples[column]);
                T weight = T.Exp(-distance / scale);
                affinity[row, column] = weight;
                affinity[column, row] = weight;
                degree[row] += weight;
                degree[column] += weight;
            }
        }

        var laplacian = new Matrix<T>(count, count);
        for (int row = 0; row < count; row++)
        {
            T rowScale = degree[row] > T.Zero ? T.Sqrt(degree[row]) : T.One;
            for (int column = 0; column < count; column++)
            {
                T columnScale = degree[column] > T.Zero ? T.Sqrt(degree[column]) : T.One;
                T normalized = affinity[row, column] / (rowScale * columnScale);
                laplacian[row, column] = (row == column ? T.One : T.Zero) - normalized;
            }
        }

        var factors = MatrixDecomposition.SymmetricEigendecomposition(laplacian);
        var embedding = new T[count][];
        int first = count - _clusters;
        for (int row = 0; row < count; row++)
        {
            embedding[row] = new T[_clusters];
            T norm = T.Zero;
            for (int column = 0; column < _clusters; column++)
            {
                T value = factors.Eigenvectors[row, first + column];
                embedding[row][column] = value;
                norm += value * value;
            }

            if (norm <= T.Zero)
                continue;
            T unit = T.Sqrt(norm);
            for (int column = 0; column < _clusters; column++)
                embedding[row][column] /= unit;
        }

        int[]? best = null;
        T bestScore = T.PositiveInfinity;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            int[] labels = new KMeansClusterer<T>(embedding, _clusters, 100, T.CreateTruncating(1e-6)).Cluster();
            T score = Inertia(embedding, labels);
            if (score < bestScore)
            {
                bestScore = score;
                best = labels;
            }
        }

        return best!;
    }

    static T Inertia(T[][] embedding, int[] labels)
    {
        int clusters = 0;
        for (int index = 0; index < labels.Length; index++)
            clusters = Math.Max(clusters, labels[index] + 1);
        if (clusters < 1)
            return T.PositiveInfinity;
        var counts = new int[clusters];
        var means = new T[clusters][];
        for (int cluster = 0; cluster < clusters; cluster++)
            means[cluster] = new T[embedding[0].Length];
        for (int index = 0; index < labels.Length; index++)
        {
            int cluster = labels[index];
            if (cluster < 0)
                return T.PositiveInfinity;
            counts[cluster]++;
            for (int coordinate = 0; coordinate < embedding[index].Length; coordinate++)
                means[cluster][coordinate] += embedding[index][coordinate];
        }

        for (int cluster = 0; cluster < clusters; cluster++)
        {
            if (counts[cluster] == 0)
                return T.PositiveInfinity;
            for (int coordinate = 0; coordinate < means[cluster].Length; coordinate++)
                means[cluster][coordinate] /= T.CreateTruncating(counts[cluster]);
        }

        T score = T.Zero;
        for (int index = 0; index < labels.Length; index++)
            score += NumericKernels.SquaredDistance<T>(embedding[index], means[labels[index]]);
        return score;
    }
}

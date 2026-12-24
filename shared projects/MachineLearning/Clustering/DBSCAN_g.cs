using System.Numerics;
using Vorcyc.Mathematics.MachineLearning.Internal;

namespace Vorcyc.Mathematics.MachineLearning.Clustering;

/// <summary>
/// Represents the DBSCAN clustering algorithm for points on a 2D plane.
/// </summary>
/// <typeparam name="T">The numeric type of the coordinates.</typeparam>
public class DBSCAN<T> :IMachineLearning
    where T : struct, IFloatingPointIeee754<T>
{
    private readonly Point<T>[] _points;
    private T[][]? _samples;
    private readonly T _eps;
    private readonly int _minPts;
    private readonly HashSet<Point<T>> _visited;
    private readonly HashSet<Point<T>> _noise;
    private readonly List<List<Point<T>>> _clusters;


    /// <summary>
    /// Initializes a new instance of the <see cref="DBSCAN{T}"/> class using the specified points, neighborhood radius, and minimum number of points.
    /// </summary>
    /// <param name="points">The points to cluster.</param>
    /// <param name="eps">The neighborhood radius.</param>
    /// <param name="minPts">The minimum number of points required to form a cluster.</param>
    public DBSCAN(Point<T>[] points, T eps, int minPts)
    {
        _points = points;
        _eps = eps;
        _minPts = minPts;
        _visited = new HashSet<Point<T>>();
        _noise = new HashSet<Point<T>>();
        _clusters = new List<List<Point<T>>>();
    }

    /// <summary>
    /// Clusters samples of any dimension. Neighborhood tests use <see cref="NumericKernels.SquaredDistance{T}"/>.
    /// </summary>
    /// <param name="samples">One feature vector per sample. Every vector must have the same length.</param>
    /// <param name="eps">Neighborhood radius.</param>
    /// <param name="minPts">Minimum number of points, including the point itself, required to form a core point.</param>
    public DBSCAN(T[][] samples, T eps, int minPts)
        : this(Array.Empty<Point<T>>(), eps, minPts)
    {
        if (samples.Length == 0 || samples[0].Length == 0)
            throw new ArgumentException("At least one non-empty sample is required.", nameof(samples));
        int dimension = samples[0].Length;
        for (int index = 0; index < samples.Length; index++)
        {
            if (samples[index].Length != dimension)
                throw new ArgumentException("Every sample must have the same dimension.", nameof(samples));
        }

        _samples = samples;
    }

    /// <inheritdoc />
    public MachineLearningTask Task => MachineLearningTask.Clustering;

    /// <summary>
    /// Runs the DBSCAN clustering.
    /// </summary>
    /// <returns>The list of clusters; each cluster is a list of points.</returns>
    public List<List<Point<T>>> Cluster()
    {
        if (_samples != null)
            throw new InvalidOperationException("Call ClusterLabels for sample input.");
        foreach (var point in _points)
        {
            if (_visited.Contains(point))
                continue;

            _visited.Add(point);
            var neighbors = GetNeighbors(point);

            if (neighbors.Count < _minPts)
            {
                _noise.Add(point);
            }
            else
            {
                var cluster = new List<Point<T>>();
                _clusters.Add(cluster);
                ExpandCluster(point, neighbors, cluster);
            }
        }

        return _clusters;
    }

    /// <summary>
    /// Clusters the sample vectors. Noise samples are labeled <c>-1</c>, and the remaining labels start at zero.
    /// </summary>
    public int[] ClusterLabels()
    {
        if (_samples == null)
            throw new InvalidOperationException("ClusterLabels requires the sample constructor.");
        int count = _samples.Length;
        var labels = new int[count];
        Array.Fill(labels, -1);
        var visited = new bool[count];
        int cluster = 0;
        T radius = _eps * _eps;
        for (int index = 0; index < count; index++)
        {
            if (visited[index])
                continue;
            visited[index] = true;
            var neighbors = SampleNeighbors(index, radius);
            if (neighbors.Count < _minPts)
                continue;
            labels[index] = cluster;
            var pending = new Queue<int>(neighbors);
            var queued = new bool[count];
            foreach (int neighbor in neighbors)
                queued[neighbor] = true;
            while (pending.Count > 0)
            {
                int current = pending.Dequeue();
                if (!visited[current])
                {
                    visited[current] = true;
                    var expanded = SampleNeighbors(current, radius);
                    if (expanded.Count >= _minPts)
                    {
                        foreach (int candidate in expanded)
                        {
                            if (!queued[candidate])
                            {
                                queued[candidate] = true;
                                pending.Enqueue(candidate);
                            }
                        }
                    }
                }

                if (labels[current] < 0)
                    labels[current] = cluster;
            }

            cluster++;
        }

        return labels;
    }

    List<int> SampleNeighbors(int index, T radiusSquared)
    {
        var samples = _samples!;
        var flags = new bool[samples.Length];
        ComputingContextExecution.ForEach(
            null,
            0,
            samples.Length,
            other =>
            {
                flags[other] = NumericKernels.SquaredDistance<T>(samples[index], samples[other]) <= radiusSquared;
            });
        var neighbors = new List<int>();
        for (int other = 0; other < samples.Length; other++)
        {
            if (flags[other])
                neighbors.Add(other);
        }

        return neighbors;
    }

    /// <summary>
    /// Expands the cluster.
    /// </summary>
    /// <param name="point">The current point.</param>
    /// <param name="neighbors">The neighbors of the current point.</param>
    /// <param name="cluster">The current cluster.</param>
    private void ExpandCluster(Point<T> point, List<Point<T>> neighbors, List<Point<T>> cluster)
    {
        cluster.Add(point);

        for (int i = 0; i < neighbors.Count; i++)
        {
            var neighbor = neighbors[i];

            if (!_visited.Contains(neighbor))
            {
                _visited.Add(neighbor);
                var neighborNeighbors = GetNeighbors(neighbor);

                if (neighborNeighbors.Count >= _minPts)
                {
                    neighbors.AddRange(neighborNeighbors);
                }
            }

            if (!_noise.Contains(neighbor))
            {
                cluster.Add(neighbor);
            }
        }
    }

    /// <summary>
    /// Gets the neighbors of a point.
    /// </summary>
    /// <param name="point">The current point.</param>
    /// <returns>The list of neighbors.</returns>
    private List<Point<T>> GetNeighbors(Point<T> point)
    {
        var neighbors = new List<Point<T>>();
        bool[] isNeighbor = new bool[_points.Length];

        ComputingContextExecution.ForEach(
            null,
            0,
            _points.Length,
            i =>
            {
                isNeighbor[i] = Point<T>.Distance(point, _points[i]) <= _eps;
            });

        for (int i = 0; i < _points.Length; i++)
        {
            if (isNeighbor[i])
            {
                neighbors.Add(_points[i]);
            }
        }

        return neighbors;
    }
}

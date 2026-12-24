namespace Vorcyc.Mathematics.Graphs;

/// <summary>Weighted graph stored as adjacency lists.</summary>
public sealed partial class Graph
{
    private readonly List<(int To, double Weight)>[] _adjacency;

    /// <summary>Creates a graph with the given number of vertices.</summary>
    /// <param name="vertexCount">Number of vertices. The value must be positive.</param>
    /// <param name="directed">When true, edges have a direction.</param>
    public Graph(int vertexCount, bool directed = false)
    {
        if (vertexCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(vertexCount));
        Directed = directed;
        _adjacency = new List<(int To, double Weight)>[vertexCount];
        for (int i = 0; i < vertexCount; i++)
            _adjacency[i] = [];
    }

    /// <summary>Whether edges have a direction.</summary>
    public bool Directed { get; }

    /// <summary>Number of vertices.</summary>
    public int VertexCount => _adjacency.Length;

    /// <summary>Adds an edge.</summary>
    /// <param name="from">Source vertex.</param>
    /// <param name="to">Target vertex.</param>
    /// <param name="weight">Edge weight.</param>
    public void AddEdge(int from, int to, double weight = 1)
    {
        Check(from);
        Check(to);
        _adjacency[from].Add((to, weight));
        if (!Directed)
            _adjacency[to].Add((from, weight));
    }

    /// <summary>Returns the outgoing neighbors of a vertex.</summary>
    /// <param name="vertex">Vertex index.</param>
    /// <returns>Neighbor vertices and edge weights.</returns>
    public IReadOnlyList<(int To, double Weight)> Neighbors(int vertex)
    {
        Check(vertex);
        return _adjacency[vertex];
    }

    /// <summary>Computes shortest-path distances from a source vertex.</summary>
    /// <param name="source">Source vertex.</param>
    /// <returns>Distances. Unreachable vertices have positive infinity.</returns>
    public double[] ShortestPaths(int source)
    {
        Check(source);
        var distance = new double[VertexCount];
        Array.Fill(distance, double.PositiveInfinity);
        distance[source] = 0;
        var used = new bool[VertexCount];
        for (int step = 0; step < VertexCount; step++)
        {
            int best = -1;
            for (int vertex = 0; vertex < VertexCount; vertex++)
            {
                if (!used[vertex] && (best < 0 || distance[vertex] < distance[best]))
                    best = vertex;
            }

            if (best < 0 || double.IsPositiveInfinity(distance[best]))
                break;
            used[best] = true;
            foreach (var (to, weight) in _adjacency[best])
            {
                double candidate = distance[best] + weight;
                if (candidate < distance[to])
                    distance[to] = candidate;
            }
        }

        return distance;
    }

    /// <summary>Computes shortest-path distances that may include negative edge weights.</summary>
    /// <param name="source">Source vertex.</param>
    /// <param name="context">Execution policy for independent vertices of one relaxation pass. Null uses the ambient context. Passes stay sequential.</param>
    /// <returns>Distances. Unreachable vertices have positive infinity.</returns>
    public double[] ShortestPathsNegative(int source, ComputingContext? context = null)
    {
        Check(source);
        var distance = new double[VertexCount];
        Array.Fill(distance, double.PositiveInfinity);
        distance[source] = 0;
        for (int pass = 0; pass < VertexCount - 1; pass++)
        {
            var proposals = new double[VertexCount][];
            ComputingContextExecution.ForEach(context, 0, VertexCount, from =>
            {
                var local = new double[VertexCount];
                Array.Fill(local, double.PositiveInfinity);
                if (!double.IsPositiveInfinity(distance[from]))
                {
                    foreach (var (to, weight) in _adjacency[from])
                    {
                        double candidate = distance[from] + weight;
                        if (candidate < local[to])
                            local[to] = candidate;
                    }
                }

                proposals[from] = local;
            }, workPerItem: 4);

            var next = (double[])distance.Clone();
            for (int from = 0; from < VertexCount; from++)
            {
                var local = proposals[from];
                for (int to = 0; to < VertexCount; to++)
                {
                    if (local[to] < next[to])
                        next[to] = local[to];
                }
            }

            bool changed = false;
            for (int i = 0; i < VertexCount; i++)
            {
                if (next[i] < distance[i])
                    changed = true;
                distance[i] = next[i];
            }

            if (!changed)
                break;
        }

        var cycle = new bool[1];
        ComputingContextExecution.ForEach(context, 0, VertexCount, from =>
        {
            if (double.IsPositiveInfinity(distance[from]))
                return;
            foreach (var (to, weight) in _adjacency[from])
            {
                if (distance[from] + weight < distance[to])
                    cycle[0] = true;
            }
        });

        if (cycle[0])
            throw new InvalidOperationException("The graph contains a negative cycle reachable from the source.");

        return distance;
    }

    /// <summary>Computes a minimum spanning tree of an undirected graph.</summary>
    /// <returns>Tree edges and the total weight.</returns>
    public ((int From, int To, double Weight)[] Edges, double Weight) MinimumSpanningTree()
    {
        var edges = new List<(int From, int To, double Weight)>();
        for (int from = 0; from < VertexCount; from++)
        {
            foreach (var (to, weight) in _adjacency[from])
            {
                if (Directed || from < to)
                    edges.Add((from, to, weight));
            }
        }

        edges.Sort((left, right) => left.Weight.CompareTo(right.Weight));
        var parent = new int[VertexCount];
        for (int i = 0; i < parent.Length; i++)
            parent[i] = i;
        var tree = new List<(int From, int To, double Weight)>();
        double total = 0;
        foreach (var edge in edges)
        {
            int left = Find(parent, edge.From);
            int right = Find(parent, edge.To);
            if (left == right)
                continue;
            parent[left] = right;
            tree.Add(edge);
            total += edge.Weight;
        }

        return (tree.ToArray(), total);
    }

    /// <summary>Labels connected components. Directed graphs use weakly connected components.</summary>
    /// <returns>Component index of each vertex.</returns>
    public int[] ConnectedComponents()
    {
        var labels = new int[VertexCount];
        Array.Fill(labels, -1);
        int component = 0;
        var undirected = UndirectedNeighbors();
        for (int start = 0; start < VertexCount; start++)
        {
            if (labels[start] >= 0)
                continue;
            var stack = new Stack<int>();
            stack.Push(start);
            labels[start] = component;
            while (stack.Count > 0)
            {
                int vertex = stack.Pop();
                foreach (int next in undirected[vertex])
                {
                    if (labels[next] >= 0)
                        continue;
                    labels[next] = component;
                    stack.Push(next);
                }
            }

            component++;
        }

        return labels;
    }

    /// <summary>Computes degree centrality.</summary>
    /// <returns>Degree of each vertex divided by the number of other vertices.</returns>
    public double[] DegreeCentrality()
    {
        var result = new double[VertexCount];
        double scale = VertexCount == 1 ? 1 : VertexCount - 1;
        for (int vertex = 0; vertex < VertexCount; vertex++)
            result[vertex] = _adjacency[vertex].Count / scale;
        return result;
    }

    /// <summary>Computes closeness centrality from shortest-path distances.</summary>
    /// <returns>Closeness of each vertex.</returns>
    public double[] ClosenessCentrality()
    {
        var result = new double[VertexCount];
        for (int vertex = 0; vertex < VertexCount; vertex++)
        {
            var distance = ShortestPaths(vertex);
            double sum = 0;
            int reachable = 0;
            for (int other = 0; other < VertexCount; other++)
            {
                if (other == vertex || double.IsPositiveInfinity(distance[other]))
                    continue;
                sum += distance[other];
                reachable++;
            }

            result[vertex] = sum == 0 ? 0 : reachable / sum;
        }

        return result;
    }

    /// <summary>Computes betweenness centrality.</summary>
    /// <returns>Betweenness of each vertex.</returns>
    public double[] BetweennessCentrality()
    {
        var score = new double[VertexCount];
        for (int source = 0; source < VertexCount; source++)
        {
            var stack = new Stack<int>();
            var predecessors = new List<int>[VertexCount];
            var paths = new double[VertexCount];
            var distance = new double[VertexCount];
            for (int i = 0; i < VertexCount; i++)
            {
                predecessors[i] = [];
                distance[i] = -1;
            }

            paths[source] = 1;
            distance[source] = 0;
            var queue = new Queue<int>();
            queue.Enqueue(source);
            while (queue.Count > 0)
            {
                int vertex = queue.Dequeue();
                stack.Push(vertex);
                foreach (var (next, _) in _adjacency[vertex])
                {
                    if (distance[next] < 0)
                    {
                        distance[next] = distance[vertex] + 1;
                        queue.Enqueue(next);
                    }

                    if (distance[next] == distance[vertex] + 1)
                    {
                        paths[next] += paths[vertex];
                        predecessors[next].Add(vertex);
                    }
                }
            }

            var dependency = new double[VertexCount];
            while (stack.Count > 0)
            {
                int vertex = stack.Pop();
                foreach (int previous in predecessors[vertex])
                {
                    if (paths[vertex] != 0)
                        dependency[previous] += paths[previous] / paths[vertex] * (1 + dependency[vertex]);
                }

                if (vertex != source)
                    score[vertex] += dependency[vertex];
            }
        }

        if (!Directed)
        {
            for (int i = 0; i < score.Length; i++)
                score[i] /= 2;
        }

        return score;
    }

    List<int>[] UndirectedNeighbors()
    {
        var neighbors = new List<int>[VertexCount];
        for (int i = 0; i < VertexCount; i++)
            neighbors[i] = [];
        for (int from = 0; from < VertexCount; from++)
        {
            foreach (var (to, _) in _adjacency[from])
            {
                neighbors[from].Add(to);
                if (Directed)
                    neighbors[to].Add(from);
            }
        }

        return neighbors;
    }

    static int Find(int[] parent, int vertex)
    {
        while (parent[vertex] != vertex)
        {
            parent[vertex] = parent[parent[vertex]];
            vertex = parent[vertex];
        }

        return vertex;
    }

    void Check(int vertex)
    {
        if ((uint)vertex >= (uint)VertexCount)
            throw new ArgumentOutOfRangeException(nameof(vertex));
    }
}

namespace Vorcyc.Mathematics.Graphs;

public sealed partial class Graph
{
    /// <summary>Computes shortest-path distances between every pair of vertices.</summary>
    /// <param name="context">Execution policy for independent source relaxations. Null uses the ambient context. The dynamic-programming updates stay sequential.</param>
    /// <returns>Distance matrix. Unreachable pairs have positive infinity.</returns>
    public double[,] AllPairsShortestPaths(ComputingContext? context = null)
    {
        int n = VertexCount;
        var distance = new double[n, n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            for (int j = 0; j < n; j++)
                distance[i, j] = i == j ? 0 : double.PositiveInfinity;
            foreach (var (to, weight) in Neighbors(i))
                if (weight < distance[i, to])
                    distance[i, to] = weight;
        }, workPerItem: n);
        for (int via = 0; via < n; via++)
        {
            int pivot = via;
            ComputingContextExecution.ForEach(context, 0, n, from =>
            {
                if (double.IsPositiveInfinity(distance[from, pivot]))
                    return;
                for (int to = 0; to < n; to++)
                {
                    double candidate = distance[from, pivot] + distance[pivot, to];
                    if (candidate < distance[from, to])
                        distance[from, to] = candidate;
                }
            }, workPerItem: n);
        }

        return distance;
    }

    /// <summary>Computes a maximum flow from a source to a sink.</summary>
    /// <param name="source">Source vertex.</param>
    /// <param name="sink">Sink vertex.</param>
    /// <returns>Maximum flow value.</returns>
    public double MaximumFlow(int source, int sink)
        => FlowAndCut(source, sink).Flow;

    /// <summary>Computes a minimum cut between a source and a sink.</summary>
    /// <param name="source">Source vertex.</param>
    /// <param name="sink">Sink vertex.</param>
    /// <returns>Cut capacity and the vertices on the source side.</returns>
    public (double Capacity, int[] SourceSide) MinimumCut(int source, int sink)
    {
        var result = FlowAndCut(source, sink);
        return (result.Flow, result.SourceSide);
    }

    /// <summary>Orders vertices of a directed acyclic graph.</summary>
    /// <returns>Vertices in topological order.</returns>
    public int[] TopologicalSort()
    {
        if (!Directed)
            throw new InvalidOperationException("Topological sort requires a directed graph.");
        var indegree = new int[VertexCount];
        for (int from = 0; from < VertexCount; from++)
            foreach (var (to, _) in Neighbors(from))
                indegree[to]++;
        var queue = new Queue<int>();
        for (int vertex = 0; vertex < VertexCount; vertex++)
            if (indegree[vertex] == 0)
                queue.Enqueue(vertex);
        var order = new List<int>();
        while (queue.Count > 0)
        {
            int vertex = queue.Dequeue();
            order.Add(vertex);
            foreach (var (to, _) in Neighbors(vertex))
            {
                indegree[to]--;
                if (indegree[to] == 0)
                    queue.Enqueue(to);
            }
        }

        if (order.Count != VertexCount)
            throw new InvalidOperationException("The graph contains a cycle.");
        return order.ToArray();
    }

    /// <summary>Finds strongly connected components.</summary>
    /// <returns>Component index of each vertex.</returns>
    public int[] StronglyConnectedComponents()
    {
        int n = VertexCount;
        var index = new int[n];
        var low = new int[n];
        var onStack = new bool[n];
        var component = new int[n];
        Array.Fill(index, -1);
        var stack = new Stack<int>();
        int next = 0;
        int count = 0;
        for (int vertex = 0; vertex < n; vertex++)
            if (index[vertex] < 0)
                Connect(vertex);
        return component;

        void Connect(int vertex)
        {
            index[vertex] = next;
            low[vertex] = next;
            next++;
            stack.Push(vertex);
            onStack[vertex] = true;
            foreach (var (to, _) in Neighbors(vertex))
            {
                if (index[to] < 0)
                {
                    Connect(to);
                    low[vertex] = Math.Min(low[vertex], low[to]);
                }
                else if (onStack[to])
                {
                    low[vertex] = Math.Min(low[vertex], index[to]);
                }
            }

            if (low[vertex] != index[vertex])
                return;
            while (true)
            {
                int member = stack.Pop();
                onStack[member] = false;
                component[member] = count;
                if (member == vertex)
                    break;
            }

            count++;
        }
    }

    /// <summary>Computes PageRank scores.</summary>
    /// <param name="damping">Probability of following an edge. Default is 0.85.</param>
    /// <param name="iterations">Number of power iterations.</param>
    /// <param name="context">Execution policy for independent vertices. Null uses the ambient context. Iterations stay sequential.</param>
    /// <returns>Scores that sum to one.</returns>
    public double[] PageRank(double damping = 0.85, int iterations = 40, ComputingContext? context = null)
    {
        int n = VertexCount;
        var rank = new double[n];
        Array.Fill(rank, 1.0 / n);
        var outgoing = new int[n];
        ComputingContextExecution.ForEach(context, 0, n, vertex =>
            outgoing[vertex] = Neighbors(vertex).Count, workPerItem: 1);
        for (int iteration = 0; iteration < iterations; iteration++)
        {
            double dangling = 0;
            for (int vertex = 0; vertex < n; vertex++)
                if (outgoing[vertex] == 0)
                    dangling += rank[vertex];
            var next = new double[n];
            ComputingContextExecution.ForEach(context, 0, n, vertex =>
            {
                double sum = 0;
                for (int from = 0; from < n; from++)
                {
                    if (outgoing[from] == 0)
                        continue;
                    foreach (var (to, _) in Neighbors(from))
                        if (to == vertex)
                            sum += rank[from] / outgoing[from];
                }

                next[vertex] = (1 - damping) / n + damping * (sum + dangling / n);
            }, workPerItem: n);
            rank = next;
        }

        double total = rank.Sum();
        if (total > 0)
            ComputingContextExecution.ForEach(context, 0, n, i => rank[i] /= total, workPerItem: 1);
        return rank;
    }

    (double Flow, int[] SourceSide) FlowAndCut(int source, int sink)
    {
        if (source < 0 || source >= VertexCount || sink < 0 || sink >= VertexCount)
            throw new ArgumentOutOfRangeException(nameof(source));
        int n = VertexCount;
        var capacity = new double[n, n];
        for (int from = 0; from < n; from++)
            foreach (var (to, weight) in Neighbors(from))
                capacity[from, to] += Math.Max(weight, 0);
        double flow = 0;
        while (true)
        {
            var parent = new int[n];
            Array.Fill(parent, -1);
            parent[source] = source;
            var queue = new Queue<int>();
            queue.Enqueue(source);
            while (queue.Count > 0 && parent[sink] < 0)
            {
                int from = queue.Dequeue();
                for (int to = 0; to < n; to++)
                {
                    if (parent[to] >= 0 || capacity[from, to] <= 1e-12)
                        continue;
                    parent[to] = from;
                    queue.Enqueue(to);
                }
            }

            if (parent[sink] < 0)
                break;
            double bottleneck = double.PositiveInfinity;
            for (int vertex = sink; vertex != source; vertex = parent[vertex])
                bottleneck = Math.Min(bottleneck, capacity[parent[vertex], vertex]);
            for (int vertex = sink; vertex != source; vertex = parent[vertex])
            {
                capacity[parent[vertex], vertex] -= bottleneck;
                capacity[vertex, parent[vertex]] += bottleneck;
            }

            flow += bottleneck;
        }

        var side = new List<int>();
        var seen = new bool[n];
        var search = new Queue<int>();
        search.Enqueue(source);
        seen[source] = true;
        while (search.Count > 0)
        {
            int from = search.Dequeue();
            side.Add(from);
            for (int to = 0; to < n; to++)
            {
                if (seen[to] || capacity[from, to] <= 1e-12)
                    continue;
                seen[to] = true;
                search.Enqueue(to);
            }
        }

        return (flow, side.ToArray());
    }
}

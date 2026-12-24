using Vorcyc.Mathematics.Graphs;

namespace Core_example;

/// <summary>
/// 四顶点无向带权图。0 到 3 的最短路绕开权重 100 的直边，距离是 6；最小生成树总权重也是 6。
/// PageRank 只检查非负并且和为 1。
/// </summary>
internal static class GraphDemo
{
    public static int Run()
    {
        Console.WriteLine("--- 图 (最短路 / 最小生成树 / PageRank) ---");

        var graph = new Graph(4, directed: false);
        graph.AddEdge(0, 1, 1);
        graph.AddEdge(1, 2, 2);
        graph.AddEdge(0, 2, 10);
        graph.AddEdge(2, 3, 3);
        graph.AddEdge(0, 3, 100);

        double[] distance = graph.ShortestPaths(0);
        var tree = graph.MinimumSpanningTree();
        double[] rank = graph.PageRank();
        double rankSum = rank.Sum();

        Console.WriteLine("无向带权图: 0—1 (1), 1—2 (2), 0—2 (10), 2—3 (3), 0—3 (100)");
        Console.WriteLine($"从 0 的最短路: [{string.Join(", ", distance.Select(value => value.ToString("F0")))}]  (期望 0, 1, 3, 6)");
        Console.WriteLine($"最小生成树权重: {tree.Weight:F0}  (期望 6)，边数 {tree.Edges.Length}");
        Console.WriteLine($"PageRank: [{string.Join(", ", rank.Select(value => value.ToString("F4")))}]，和 {rankSum:F4}");
        return 0;
    }
}

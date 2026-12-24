using System.Numerics;
using Vorcyc.Mathematics;

namespace Vorcyc.Mathematics.Numerics;

/// <summary>Planar computational geometry: triangulation, hull, Voronoi cells, polygon area, and point location.</summary>
public static partial class Geometry
{
    /// <summary>
    /// Builds a Delaunay triangulation of planar points by Bowyer-Watson insertion.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates, one per point.</param>
    /// <param name="context">Execution policy for independent in-circle tests. Null uses the ambient context. Point insertion stays sequential.</param>
    /// <returns>Triangles as triples of point indices.</returns>
    public static int[][] Delaunay<T>(T[] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Point coordinates must have the same length.");
        if (x.Length < 3)
            throw new ArgumentException("Delaunay triangulation needs at least three points.");
        if (AllCollinear(x, y))
            throw new ArgumentException("Delaunay triangulation needs points that are not all collinear.");
        int n = x.Length;
        T minX = x[0], maxX = x[0], minY = y[0], maxY = y[0];
        for (int i = 1; i < n; i++)
        {
            minX = T.Min(minX, x[i]);
            maxX = T.Max(maxX, x[i]);
            minY = T.Min(minY, y[i]);
            maxY = T.Max(maxY, y[i]);
        }

        T span = T.Max(T.Max(maxX - minX, maxY - minY), T.One) * T.CreateTruncating(16);
        T midX = (minX + maxX) / T.CreateTruncating(2);
        T midY = (minY + maxY) / T.CreateTruncating(2);
        var sx = new T[n + 3];
        var sy = new T[n + 3];
        Array.Copy(x, sx, n);
        Array.Copy(y, sy, n);
        sx[n] = midX - span;
        sy[n] = midY - span;
        sx[n + 1] = midX + span;
        sy[n + 1] = midY - span;
        sx[n + 2] = midX;
        sy[n + 2] = midY + span;
        var triangles = new List<(int A, int B, int C)> { (n, n + 1, n + 2) };
        for (int p = 0; p < n; p++)
        {
            var bad = new List<int>();
            var snapshot = triangles.ToArray();
            var flags = new bool[snapshot.Length];
            ComputingContextExecution.ForEach(context, 0, snapshot.Length, t =>
            {
                var tri = snapshot[t];
                flags[t] = InCircle(sx[tri.A], sy[tri.A], sx[tri.B], sy[tri.B], sx[tri.C], sy[tri.C], sx[p], sy[p]);
            });
            for (int t = 0; t < flags.Length; t++)
            {
                if (flags[t])
                    bad.Add(t);
            }

            var edges = new List<(int U, int V)>();
            foreach (int index in bad)
            {
                var tri = triangles[index];
                Toggle(edges, tri.A, tri.B);
                Toggle(edges, tri.B, tri.C);
                Toggle(edges, tri.C, tri.A);
            }

            for (int i = bad.Count - 1; i >= 0; i--)
                triangles.RemoveAt(bad[i]);
            foreach (var edge in edges)
                triangles.Add((edge.U, edge.V, p));
        }

        var kept = new List<int[]>();
        foreach (var tri in triangles)
        {
            if (tri.A < n && tri.B < n && tri.C < n)
                kept.Add([tri.A, tri.B, tri.C]);
        }

        return kept.ToArray();
    }

    /// <summary>
    /// Computes the convex hull of planar points by the monotone chain algorithm.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates, one per point.</param>
    /// <returns>Hull vertex indices in counterclockwise order. The first vertex is not repeated at the end.</returns>
    public static int[] ConvexHull<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Point coordinates must have the same length.");
        int n = x.Length;
        if (n == 0)
            return [];
        var order = Enumerable.Range(0, n).ToArray();
        Array.Sort(order, (left, right) =>
        {
            int compare = x[left].CompareTo(x[right]);
            return compare != 0 ? compare : y[left].CompareTo(y[right]);
        });
        var hull = new int[2 * n];
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            while (count >= 2 && Cross(x, y, hull[count - 2], hull[count - 1], order[i]) <= T.Zero)
                count--;
            hull[count++] = order[i];
        }

        int lower = count + 1;
        for (int i = n - 2; i >= 0; i--)
        {
            while (count >= lower && Cross(x, y, hull[count - 2], hull[count - 1], order[i]) <= T.Zero)
                count--;
            hull[count++] = order[i];
        }

        if (count > 1)
            count--;
        var result = new int[count];
        Array.Copy(hull, result, count);
        return result;
    }

    /// <summary>
    /// Builds clipped Voronoi cells. Each cell lists the vertices of its boundary, clipped to the bounding box of the sites.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates, one per point.</param>
    /// <param name="context">Execution policy for independent cells. Null uses the ambient context.</param>
    /// <returns>For each site, the x and y coordinates of its Voronoi vertices.</returns>
    public static (T[] X, T[] Y)[] Voronoi<T>(T[] x, T[] y, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Point coordinates must have the same length.");
        T minX = x[0], maxX = x[0], minY = y[0], maxY = y[0];
        for (int i = 1; i < x.Length; i++)
        {
            minX = T.Min(minX, x[i]);
            maxX = T.Max(maxX, x[i]);
            minY = T.Min(minY, y[i]);
            maxY = T.Max(maxY, y[i]);
        }

        T padX = T.Max(maxX - minX, T.One) * T.CreateTruncating(0.05);
        T padY = T.Max(maxY - minY, T.One) * T.CreateTruncating(0.05);
        minX -= padX;
        maxX += padX;
        minY -= padY;
        maxY += padY;
        var result = new (T[] X, T[] Y)[x.Length];
        ComputingContextExecution.ForEach(context, 0, x.Length, i =>
        {
            var polygon = new List<(T X, T Y)>
            {
                (minX, minY),
                (maxX, minY),
                (maxX, maxY),
                (minX, maxY),
            };
            for (int j = 0; j < x.Length; j++)
            {
                if (j == i)
                    continue;
                polygon = ClipHalfPlane(polygon, x[i], y[i], x[j], y[j]);
                if (polygon.Count == 0)
                    break;
            }

            result[i] = (polygon.Select(point => point.X).ToArray(), polygon.Select(point => point.Y).ToArray());
        }, workPerItem: x.Length);

        return result;
    }

    /// <summary>
    /// Computes the area of a simple polygon by the shoelace formula.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Vertex x coordinates, in boundary order.</param>
    /// <param name="y">Vertex y coordinates, one per vertex.</param>
    /// <returns>Absolute polygon area.</returns>
    public static T PolygonArea<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Polygon coordinates must have the same length.");
        if (x.Length < 3)
            return T.Zero;
        T sum = T.Zero;
        for (int i = 0; i < x.Length; i++)
        {
            int next = (i + 1) % x.Length;
            sum += x[i] * y[next] - x[next] * y[i];
        }

        return T.Abs(sum) / T.CreateTruncating(2);
    }

    /// <summary>
    /// Tests whether a point lies inside a polygon, using the even-odd rule. A point on the boundary counts as inside.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Polygon vertex x coordinates.</param>
    /// <param name="y">Polygon vertex y coordinates, one per vertex.</param>
    /// <param name="px">Query x coordinate.</param>
    /// <param name="py">Query y coordinate.</param>
    /// <returns>True when the point is inside or on the boundary.</returns>
    public static bool PointInPolygon<T>(T[] x, T[] y, T px, T py)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("Polygon coordinates must have the same length.");
        bool inside = false;
        for (int i = 0, j = x.Length - 1; i < x.Length; j = i++)
        {
            T cross = (x[j] - x[i]) * (py - y[i]) - (y[j] - y[i]) * (px - x[i]);
            if (cross == T.Zero
                && px >= T.Min(x[i], x[j]) && px <= T.Max(x[i], x[j])
                && py >= T.Min(y[i], y[j]) && py <= T.Max(y[i], y[j]))
                return true;
            bool crosses = (y[i] > py) != (y[j] > py);
            if (crosses && px < (x[j] - x[i]) * (py - y[i]) / (y[j] - y[i]) + x[i])
                inside = !inside;
        }

        return inside;
    }

    static T Cross<T>(T[] x, T[] y, int a, int b, int c)
        where T : struct, IFloatingPointIeee754<T>
        => (x[b] - x[a]) * (y[c] - y[a]) - (y[b] - y[a]) * (x[c] - x[a]);

    static void Toggle(List<(int U, int V)> edges, int u, int v)
    {
        for (int i = 0; i < edges.Count; i++)
        {
            if (edges[i].U == v && edges[i].V == u)
            {
                edges.RemoveAt(i);
                return;
            }
        }

        edges.Add((u, v));
    }

    static bool AllCollinear<T>(T[] x, T[] y)
        where T : struct, IFloatingPointIeee754<T>
    {
        int origin = 0;
        int other = -1;
        T span = T.Zero;
        for (int i = 0; i < x.Length; i++)
        {
            span = T.Max(span, T.Abs(x[i] - x[0]) + T.Abs(y[i] - y[0]));
            if (other < 0 && (x[i] != x[0] || y[i] != y[0]))
                other = i;
        }

        if (other < 0)
            return true;
        T tolerance = T.Max(span, T.One) * T.Max(span, T.One) * T.CreateTruncating(1e-12);
        for (int i = 0; i < x.Length; i++)
        {
            T cross = (x[other] - x[origin]) * (y[i] - y[origin]) - (y[other] - y[origin]) * (x[i] - x[origin]);
            if (T.Abs(cross) > tolerance)
                return false;
        }

        return true;
    }

    static List<(T X, T Y)> ClipHalfPlane<T>(List<(T X, T Y)> polygon, T ax, T ay, T bx, T by)
        where T : struct, IFloatingPointIeee754<T>
    {
        var clipped = new List<(T X, T Y)>();
        if (polygon.Count == 0)
            return clipped;
        T nx = bx - ax, ny = by - ay;
        T limit = (bx * bx + by * by - ax * ax - ay * ay) / T.CreateTruncating(2);
        bool Inside((T X, T Y) point) => nx * point.X + ny * point.Y <= limit;
        for (int i = 0; i < polygon.Count; i++)
        {
            var current = polygon[i];
            var next = polygon[(i + 1) % polygon.Count];
            bool currentInside = Inside(current);
            bool nextInside = Inside(next);
            if (currentInside)
                clipped.Add(current);
            if (currentInside != nextInside)
            {
                T dx = next.X - current.X, dy = next.Y - current.Y;
                T denom = nx * dx + ny * dy;
                T t = denom == T.Zero ? T.Zero : (limit - nx * current.X - ny * current.Y) / denom;
                clipped.Add((current.X + t * dx, current.Y + t * dy));
            }
        }

        return clipped;
    }

    static bool InCircle<T>(T ax, T ay, T bx, T by, T cx, T cy, T px, T py)
        where T : struct, IFloatingPointIeee754<T>
    {
        T orientation = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        T orientationScale = T.Abs(bx - ax) + T.Abs(cy - ay) + T.Abs(by - ay) + T.Abs(cx - ax) + T.One;
        if (orientation < -T.CreateTruncating(1e-12) * orientationScale * orientationScale)
            (bx, by, cx, cy) = (cx, cy, bx, by);
        T apx = ax - px, apy = ay - py;
        T bpx = bx - px, bpy = by - py;
        T cpx = cx - px, cpy = cy - py;
        T det = (apx * apx + apy * apy) * (bpx * cpy - cpx * bpy)
            - (bpx * bpx + bpy * bpy) * (apx * cpy - cpx * apy)
            + (cpx * cpx + cpy * cpy) * (apx * bpy - bpx * apy);
        T scale = T.Abs(apx) + T.Abs(apy) + T.Abs(bpx) + T.Abs(bpy) + T.Abs(cpx) + T.Abs(cpy) + T.One;
        T scale2 = scale * scale;
        return det > T.CreateTruncating(1e-12) * scale2 * scale2;
    }

    static (T X, T Y) Circumcenter<T>(T ax, T ay, T bx, T by, T cx, T cy)
        where T : struct, IFloatingPointIeee754<T>
    {
        T d = T.CreateTruncating(2) * (ax * (by - cy) + bx * (cy - ay) + cx * (ay - by));
        if (d == T.Zero)
            return ((ax + bx + cx) / T.CreateTruncating(3), (ay + by + cy) / T.CreateTruncating(3));
        T a2 = ax * ax + ay * ay;
        T b2 = bx * bx + by * by;
        T c2 = cx * cx + cy * cy;
        T ux = (a2 * (by - cy) + b2 * (cy - ay) + c2 * (ay - by)) / d;
        T uy = (a2 * (cx - bx) + b2 * (ax - cx) + c2 * (bx - ax)) / d;
        return (ux, uy);
    }
}

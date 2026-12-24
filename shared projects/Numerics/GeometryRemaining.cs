using System.Numerics;

namespace Vorcyc.Mathematics.Numerics;

public static partial class Geometry
{
    /// <summary>Computes the convex hull of three-dimensional points.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates.</param>
    /// <param name="z">Point z coordinates.</param>
    /// <param name="context">Execution policy for independent face visibility tests. Null uses the ambient context. Point insertion stays sequential.</param>
    /// <returns>Hull faces as triples of point indices, oriented outward.</returns>
    public static int[][] ConvexHull3<T>(T[] x, T[] y, T[] z, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != z.Length)
            throw new ArgumentException("Point coordinates must have the same length.");
        if (x.Length < 4)
            throw new ArgumentException("A three-dimensional hull needs at least four points.");
        int a = 0, b = 1, c = -1, d = -1;
        for (int i = 2; i < x.Length; i++)
        {
            if (c < 0 && !Collinear3(x, y, z, a, b, i))
                c = i;
        }

        if (c < 0)
            throw new ArgumentException("A three-dimensional hull needs points that are not collinear.");
        for (int i = 0; i < x.Length; i++)
        {
            if (T.Abs(Orient3(x, y, z, a, b, c, i)) > T.CreateChecked(1e-12))
            {
                d = i;
                break;
            }
        }

        if (d < 0)
            throw new ArgumentException("A three-dimensional hull needs points that are not coplanar.");
        if (Orient3(x, y, z, a, b, c, d) > T.Zero)
            (c, d) = (d, c);
        var faces = new List<int[]>
        {
            OrientFace(x, y, z, a, b, c, d),
            OrientFace(x, y, z, a, d, b, c),
            OrientFace(x, y, z, a, c, d, b),
            OrientFace(x, y, z, b, d, c, a),
        };
        for (int point = 0; point < x.Length; point++)
        {
            if (point == a || point == b || point == c || point == d)
                continue;
            var visible = new bool[faces.Count];
            var snapshot = faces.ToArray();
            int captured = point;
            ComputingContextExecution.ForEach(context, 0, snapshot.Length, face =>
            {
                visible[face] = Sees(x, y, z, snapshot[face], captured);
            }, workPerItem: 8);
            bool any = false;
            for (int face = 0; face < visible.Length; face++)
                any |= visible[face];

            if (!any)
                continue;
            var horizon = new List<(int From, int To)>();
            for (int face = 0; face < faces.Count; face++)
            {
                if (!visible[face])
                    continue;
                var tri = faces[face];
                AddHorizon(horizon, faces, visible, tri[0], tri[1]);
                AddHorizon(horizon, faces, visible, tri[1], tri[2]);
                AddHorizon(horizon, faces, visible, tri[2], tri[0]);
            }

            for (int face = faces.Count - 1; face >= 0; face--)
                if (visible[face])
                    faces.RemoveAt(face);
            foreach (var edge in horizon)
                faces.Add([edge.From, edge.To, point]);
        }

        return faces.ToArray();
    }

    /// <summary>Builds a Delaunay tetrahedralization of three-dimensional points.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates.</param>
    /// <param name="z">Point z coordinates.</param>
    /// <param name="context">Execution policy for independent circumsphere tests. Null uses the ambient context. Point insertion stays sequential.</param>
    /// <returns>Tetrahedra as quadruples of point indices.</returns>
    public static int[][] Delaunay3<T>(T[] x, T[] y, T[] z, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != z.Length)
            throw new ArgumentException("Point coordinates must have the same length.");
        if (x.Length < 4)
            throw new ArgumentException("Delaunay tetrahedralization needs at least four points.");
        int n = x.Length;
        T minX = x[0], maxX = x[0], minY = y[0], maxY = y[0], minZ = z[0], maxZ = z[0];
        for (int i = 1; i < n; i++)
        {
            minX = T.Min(minX, x[i]);
            maxX = T.Max(maxX, x[i]);
            minY = T.Min(minY, y[i]);
            maxY = T.Max(maxY, y[i]);
            minZ = T.Min(minZ, z[i]);
            maxZ = T.Max(maxZ, z[i]);
        }

        T span = T.Max(T.Max(maxX - minX, maxY - minY), T.Max(maxZ - minZ, T.One)) * T.CreateChecked(16);
        T midX = (minX + maxX) / T.CreateChecked(2);
        T midY = (minY + maxY) / T.CreateChecked(2);
        T midZ = (minZ + maxZ) / T.CreateChecked(2);
        var sx = new T[n + 4];
        var sy = new T[n + 4];
        var sz = new T[n + 4];
        Array.Copy(x, sx, n);
        Array.Copy(y, sy, n);
        Array.Copy(z, sz, n);
        sx[n] = midX - span; sy[n] = midY - span; sz[n] = midZ - span;
        sx[n + 1] = midX + span; sy[n + 1] = midY - span; sz[n + 1] = midZ - span;
        sx[n + 2] = midX; sy[n + 2] = midY + span; sz[n + 2] = midZ - span;
        sx[n + 3] = midX; sy[n + 3] = midY; sz[n + 3] = midZ + span;
        var tetrahedra = new List<int[]> { OrientTetra(sx, sy, sz, n, n + 1, n + 2, n + 3) };
        for (int point = 0; point < n; point++)
        {
            var snapshot = tetrahedra.ToArray();
            var bad = new bool[snapshot.Length];
            int captured = point;
            ComputingContextExecution.ForEach(context, 0, snapshot.Length, index =>
            {
                bad[index] = InSphere(sx, sy, sz, snapshot[index], captured);
            }, workPerItem: 16);
            var faces = new List<(int A, int B, int C)>();
            for (int index = 0; index < snapshot.Length; index++)
            {
                if (!bad[index])
                    continue;
                var tetra = snapshot[index];
                ToggleFace(faces, tetra[0], tetra[1], tetra[2]);
                ToggleFace(faces, tetra[0], tetra[1], tetra[3]);
                ToggleFace(faces, tetra[0], tetra[2], tetra[3]);
                ToggleFace(faces, tetra[1], tetra[2], tetra[3]);
            }

            for (int index = tetrahedra.Count - 1; index >= 0; index--)
                if (bad[index])
                    tetrahedra.RemoveAt(index);
            foreach (var face in faces)
                tetrahedra.Add(OrientTetra(sx, sy, sz, face.A, face.B, face.C, point));
        }

        return tetrahedra
            .Where(tetra => tetra.All(index => index < n))
            .Select(tetra => (int[])tetra.Clone())
            .ToArray();
    }

    /// <summary>Builds three-dimensional Voronoi cells from the Delaunay tetrahedralization.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates.</param>
    /// <param name="z">Point z coordinates.</param>
    /// <param name="context">Execution policy for independent cell vertices. Null uses the ambient context.</param>
    /// <returns>For each site, the circumcenters of the incident tetrahedra.</returns>
    public static (T[] X, T[] Y, T[] Z)[] Voronoi3<T>(T[] x, T[] y, T[] z, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var tetrahedra = Delaunay3(x, y, z, context);
        var cells = new List<(T X, T Y, T Z)>[x.Length];
        for (int i = 0; i < cells.Length; i++)
            cells[i] = [];
        var centers = new (T X, T Y, T Z)[tetrahedra.Length];
        ComputingContextExecution.ForEach(context, 0, tetrahedra.Length, index =>
        {
            centers[index] = Circumcenter(x, y, z, tetrahedra[index]);
        }, workPerItem: 16);
        for (int index = 0; index < tetrahedra.Length; index++)
            foreach (int vertex in tetrahedra[index])
                cells[vertex].Add(centers[index]);
        return cells.Select(cell => (cell.Select(point => point.X).ToArray(), cell.Select(point => point.Y).ToArray(), cell.Select(point => point.Z).ToArray())).ToArray();
    }

    /// <summary>Computes a planar alpha shape from the Delaunay triangulation.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="x">Point x coordinates.</param>
    /// <param name="y">Point y coordinates.</param>
    /// <param name="alpha">Largest circumradius retained by the shape.</param>
    /// <param name="context">Execution policy forwarded to the triangulation. Null uses the ambient context.</param>
    /// <returns>Retained triangles and the boundary edges of the shape.</returns>
    public static (int[][] Triangles, int[][] Edges) AlphaShape<T>(T[] x, T[] y, T alpha, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (alpha <= T.Zero)
            throw new ArgumentOutOfRangeException(nameof(alpha));
        var triangles = Delaunay(x, y, context);
        var keep = new bool[triangles.Length];
        ComputingContextExecution.ForEach(context, 0, triangles.Length, index =>
        {
            keep[index] = Circumradius(x, y, triangles[index]) <= alpha;
        }, workPerItem: 8);
        var kept = new List<int[]>();
        for (int index = 0; index < triangles.Length; index++)
            if (keep[index])
                kept.Add(triangles[index]);

        var edges = new List<int[]>();
        foreach (var triangle in kept)
        {
            AddBoundary(edges, kept, triangle[0], triangle[1]);
            AddBoundary(edges, kept, triangle[1], triangle[2]);
            AddBoundary(edges, kept, triangle[2], triangle[0]);
        }

        return (kept.ToArray(), edges.ToArray());
    }

    /// <summary>Computes the intersection of two simple polygons.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="ax">First polygon x coordinates.</param>
    /// <param name="ay">First polygon y coordinates.</param>
    /// <param name="bx">Second polygon x coordinates.</param>
    /// <param name="by">Second polygon y coordinates.</param>
    /// <param name="context">Execution policy for independent edge-pair tests. Null uses the ambient context. Intersection insertion stays sequential.</param>
    /// <returns>Result polygons, each given by x and y coordinates.</returns>
    public static (T[] X, T[] Y)[] PolygonIntersection<T>(T[] ax, T[] ay, T[] bx, T[] by, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ClipPolygons(ax, ay, bx, by, PolygonOperation.Intersection, context);

    /// <summary>Computes the union of two simple polygons.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="ax">First polygon x coordinates.</param>
    /// <param name="ay">First polygon y coordinates.</param>
    /// <param name="bx">Second polygon x coordinates.</param>
    /// <param name="by">Second polygon y coordinates.</param>
    /// <param name="context">Execution policy for independent edge-pair tests. Null uses the ambient context. Intersection insertion stays sequential.</param>
    /// <returns>Result polygons, each given by x and y coordinates.</returns>
    public static (T[] X, T[] Y)[] PolygonUnion<T>(T[] ax, T[] ay, T[] bx, T[] by, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ClipPolygons(ax, ay, bx, by, PolygonOperation.Union, context);

    /// <summary>Computes the difference of two simple polygons.</summary>
    /// <typeparam name="T">Floating-point type of the coordinates.</typeparam>
    /// <param name="ax">First polygon x coordinates.</param>
    /// <param name="ay">First polygon y coordinates.</param>
    /// <param name="bx">Second polygon x coordinates.</param>
    /// <param name="by">Second polygon y coordinates.</param>
    /// <param name="context">Execution policy for independent edge-pair tests. Null uses the ambient context. Intersection insertion stays sequential.</param>
    /// <returns>Result polygons, each given by x and y coordinates.</returns>
    public static (T[] X, T[] Y)[] PolygonDifference<T>(T[] ax, T[] ay, T[] bx, T[] by, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
        => ClipPolygons(ax, ay, bx, by, PolygonOperation.Difference, context);

    enum PolygonOperation { Intersection, Union, Difference }

    sealed class ClipVertex<T> where T : struct, IFloatingPointIeee754<T>
    {
        public T X;
        public T Y;
        public bool Intersection;
        public bool Entry;
        public bool Visited;
        public ClipVertex<T>? Neighbor;
        public ClipVertex<T>? Next;
        public T Alpha;
    }

    static (T[] X, T[] Y)[] ClipPolygons<T>(T[] ax, T[] ay, T[] bx, T[] by, PolygonOperation operation, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (ax.Length != ay.Length || bx.Length != by.Length)
            throw new ArgumentException("Polygon coordinates must have the same length.");
        var first = BuildRing(ax, ay);
        var second = BuildRing(bx, by);
        InsertIntersections(first, second, context);
        var pieces = new List<(T X0, T Y0, T X1, T Y1, List<(T X, T Y)> Points)>();
        CollectPieces(first, bx, by, operation != PolygonOperation.Intersection, pieces);
        CollectPieces(second, ax, ay, operation == PolygonOperation.Union, pieces, reverse: operation == PolygonOperation.Difference, insideWanted: operation != PolygonOperation.Union);
        if (operation == PolygonOperation.Intersection)
        {
            pieces.Clear();
            CollectPieces(first, bx, by, false, pieces);
            CollectPieces(second, ax, ay, false, pieces, reverse: false, insideWanted: true);
        }

        var result = Stitch(pieces);
        if (result.Count == 0)
            result.AddRange(ContainedFallback(ax, ay, bx, by, operation));
        return result.ToArray();
    }

    static IEnumerable<(T[] X, T[] Y)> ContainedFallback<T>(T[] ax, T[] ay, T[] bx, T[] by, PolygonOperation operation)
        where T : struct, IFloatingPointIeee754<T>
    {
        bool aInB = PointInPolygon(bx, by, ax[0], ay[0]);
        bool bInA = PointInPolygon(ax, ay, bx[0], by[0]);
        if (operation == PolygonOperation.Intersection)
        {
            if (aInB) yield return ((T[])ax.Clone(), (T[])ay.Clone());
            else if (bInA) yield return ((T[])bx.Clone(), (T[])by.Clone());
        }
        else if (operation == PolygonOperation.Union)
        {
            if (aInB) yield return ((T[])bx.Clone(), (T[])by.Clone());
            else if (bInA) yield return ((T[])ax.Clone(), (T[])ay.Clone());
            else
            {
                yield return ((T[])ax.Clone(), (T[])ay.Clone());
                yield return ((T[])bx.Clone(), (T[])by.Clone());
            }
        }
        else if (!aInB)
        {
            yield return ((T[])ax.Clone(), (T[])ay.Clone());
        }
    }

    static ClipVertex<T> BuildRing<T>(T[] x, T[] y) where T : struct, IFloatingPointIeee754<T>
    {
        var vertices = new ClipVertex<T>[x.Length];
        for (int i = 0; i < x.Length; i++)
            vertices[i] = new ClipVertex<T> { X = x[i], Y = y[i] };
        for (int i = 0; i < x.Length; i++)
            vertices[i].Next = vertices[(i + 1) % x.Length];
        return vertices[0];
    }

    static IEnumerable<ClipVertex<T>> Enumerate<T>(ClipVertex<T> start) where T : struct, IFloatingPointIeee754<T>
    {
        var current = start;
        do
        {
            yield return current;
            current = current.Next!;
        }
        while (current != start);
    }

    static ClipVertex<T> Previous<T>(ClipVertex<T> vertex) where T : struct, IFloatingPointIeee754<T>
    {
        var current = vertex;
        while (current.Next != vertex)
            current = current.Next!;
        return current;
    }

    static void InsertIntersections<T>(ClipVertex<T> first, ClipVertex<T> second, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var leftEdges = Enumerate(first).Where(vertex => !vertex.Intersection).ToArray();
        var rightEdges = Enumerate(second).Where(vertex => !vertex.Intersection).ToArray();
        int pairs = leftEdges.Length * rightEdges.Length;
        var hits = new (bool Hit, T X, T Y, T Alpha, T Beta)[pairs];
        ComputingContextExecution.ForEach(context, 0, pairs, index =>
        {
            int leftIndex = rightEdges.Length == 0 ? 0 : index / rightEdges.Length;
            int rightIndex = rightEdges.Length == 0 ? 0 : index % rightEdges.Length;
            var left = leftEdges[leftIndex];
            var right = rightEdges[rightIndex];
            if (!SegmentIntersection(left, left.Next!, right, right.Next!, out T px, out T py, out T alpha, out T beta))
                return;
            hits[index] = (true, px, py, alpha, beta);
        }, workPerItem: 8);
        for (int leftIndex = 0; leftIndex < leftEdges.Length; leftIndex++)
        {
            var left = leftEdges[leftIndex];
            for (int rightIndex = 0; rightIndex < rightEdges.Length; rightIndex++)
            {
                var hit = hits[leftIndex * rightEdges.Length + rightIndex];
                if (!hit.Hit)
                    continue;
                var right = rightEdges[rightIndex];
                var leftNode = new ClipVertex<T> { X = hit.X, Y = hit.Y, Intersection = true, Alpha = hit.Alpha };
                var rightNode = new ClipVertex<T> { X = hit.X, Y = hit.Y, Intersection = true, Alpha = hit.Beta };
                leftNode.Neighbor = rightNode;
                rightNode.Neighbor = leftNode;
                InsertOnEdge(left, leftNode);
                InsertOnEdge(right, rightNode);
            }
        }
    }

    static void InsertOnEdge<T>(ClipVertex<T> start, ClipVertex<T> node) where T : struct, IFloatingPointIeee754<T>
    {
        var current = start;
        while (current.Next!.Intersection && current.Next != start && current.Next.Alpha < node.Alpha)
            current = current.Next;
        node.Next = current.Next;
        current.Next = node;
    }

    static bool SegmentIntersection<T>(ClipVertex<T> a, ClipVertex<T> b, ClipVertex<T> c, ClipVertex<T> d, out T x, out T y, out T alpha, out T beta)
        where T : struct, IFloatingPointIeee754<T>
    {
        x = y = alpha = beta = T.Zero;
        T rx = b.X - a.X, ry = b.Y - a.Y;
        T sx = d.X - c.X, sy = d.Y - c.Y;
        T denom = rx * sy - ry * sx;
        if (T.Abs(denom) <= T.CreateChecked(1e-14))
            return false;
        T qpx = c.X - a.X, qpy = c.Y - a.Y;
        alpha = (qpx * sy - qpy * sx) / denom;
        beta = (qpx * ry - qpy * rx) / denom;
        if (alpha <= T.CreateChecked(1e-12) || alpha >= T.One - T.CreateChecked(1e-12))
            return false;
        if (beta <= T.CreateChecked(1e-12) || beta >= T.One - T.CreateChecked(1e-12))
            return false;
        x = a.X + alpha * rx;
        y = a.Y + alpha * ry;
        return true;
    }

    static void CollectPieces<T>(
        ClipVertex<T> ring,
        T[] otherX,
        T[] otherY,
        bool outside,
        List<(T X0, T Y0, T X1, T Y1, List<(T X, T Y)> Points)> pieces,
        bool reverse = false,
        bool insideWanted = false)
        where T : struct, IFloatingPointIeee754<T>
    {
        _ = insideWanted;
        var nodes = Enumerate(ring).ToArray();
        int count = nodes.Length;
        var starts = new List<int>();
        for (int i = 0; i < count; i++)
            if (nodes[i].Intersection)
                starts.Add(i);
        if (starts.Count == 0)
        {
            var whole = nodes.Select(node => (node.X, node.Y)).ToList();
            whole.Add((nodes[0].X, nodes[0].Y));
            T midX = nodes[0].X;
            T midY = nodes[0].Y;
            bool insideWhole = PointInPolygon(otherX, otherY, midX, midY);
            if (insideWhole != outside)
            {
                if (reverse)
                    whole.Reverse();
                pieces.Add((whole[0].X, whole[0].Y, whole[^1].X, whole[^1].Y, whole));
            }

            return;
        }

        foreach (int startIndex in starts)
        {
            var points = new List<(T X, T Y)> { (nodes[startIndex].X, nodes[startIndex].Y) };
            int j = (startIndex + 1) % count;
            int guard = 0;
            while (!nodes[j].Intersection && guard++ < count)
            {
                points.Add((nodes[j].X, nodes[j].Y));
                j = (j + 1) % count;
            }

            points.Add((nodes[j].X, nodes[j].Y));
            T midX = (points[0].X + points[^1].X) / T.CreateChecked(2);
            T midY = (points[0].Y + points[^1].Y) / T.CreateChecked(2);
            if (points.Count > 2)
            {
                midX = (points[0].X + points[1].X) / T.CreateChecked(2);
                midY = (points[0].Y + points[1].Y) / T.CreateChecked(2);
            }

            bool inside = PointInPolygon(otherX, otherY, midX, midY) && !OnBoundary(otherX, otherY, midX, midY);
            if (inside == outside)
                continue;
            if (reverse)
                points.Reverse();
            pieces.Add((points[0].X, points[0].Y, points[^1].X, points[^1].Y, points));
        }
    }

    static bool OnBoundary<T>(T[] x, T[] y, T px, T py) where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0, j = x.Length - 1; i < x.Length; j = i++)
        {
            T cross = (x[j] - x[i]) * (py - y[i]) - (y[j] - y[i]) * (px - x[i]);
            if (T.Abs(cross) <= T.CreateChecked(1e-9)
                && px >= T.Min(x[i], x[j]) - T.CreateChecked(1e-9) && px <= T.Max(x[i], x[j]) + T.CreateChecked(1e-9)
                && py >= T.Min(y[i], y[j]) - T.CreateChecked(1e-9) && py <= T.Max(y[i], y[j]) + T.CreateChecked(1e-9))
                return true;
        }

        return false;
    }

    static List<(T[] X, T[] Y)> Stitch<T>(List<(T X0, T Y0, T X1, T Y1, List<(T X, T Y)> Points)> pieces)
        where T : struct, IFloatingPointIeee754<T>
    {
        var used = new bool[pieces.Count];
        var result = new List<(T[] X, T[] Y)>();
        for (int start = 0; start < pieces.Count; start++)
        {
            if (used[start])
                continue;
            var points = new List<(T X, T Y)>(pieces[start].Points);
            used[start] = true;
            T endX = pieces[start].X1;
            T endY = pieces[start].Y1;
            for (int guard = 0; guard < pieces.Count; guard++)
            {
                int next = -1;
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (used[i])
                        continue;
                    if (Near(pieces[i].X0, endX) && Near(pieces[i].Y0, endY))
                    {
                        next = i;
                        break;
                    }
                }

                if (next < 0)
                    break;
                used[next] = true;
                for (int k = 1; k < pieces[next].Points.Count; k++)
                    points.Add(pieces[next].Points[k]);
                endX = pieces[next].X1;
                endY = pieces[next].Y1;
                if (Near(endX, pieces[start].X0) && Near(endY, pieces[start].Y0))
                    break;
            }

            if (points.Count >= 3)
                result.Add((points.Select(point => point.X).ToArray(), points.Select(point => point.Y).ToArray()));
        }

        return result;
    }

    static bool Near<T>(T left, T right) where T : struct, IFloatingPointIeee754<T>
        => T.Abs(left - right) <= T.CreateChecked(1e-8);

    static void MarkEntries<T>(ClipVertex<T> ring, T[] otherX, T[] otherY, bool entryWhenEntering) where T : struct, IFloatingPointIeee754<T>
    {
        bool inside = PointInPolygon(otherX, otherY, ring.X, ring.Y);
        foreach (var vertex in Enumerate(ring))
        {
            if (!vertex.Intersection)
            {
                inside = PointInPolygon(otherX, otherY, vertex.X, vertex.Y);
                continue;
            }

            vertex.Entry = entryWhenEntering ? !inside : inside;
            inside = !inside;
        }
    }

    static void ReverseMarks<T>(ClipVertex<T> ring) where T : struct, IFloatingPointIeee754<T>
    {
        foreach (var vertex in Enumerate(ring))
            if (vertex.Intersection)
                vertex.Entry = !vertex.Entry;
    }

    static bool Collinear3<T>(T[] x, T[] y, T[] z, int a, int b, int c) where T : struct, IFloatingPointIeee754<T>
    {
        T ux = x[b] - x[a], uy = y[b] - y[a], uz = z[b] - z[a];
        T vx = x[c] - x[a], vy = y[c] - y[a], vz = z[c] - z[a];
        T cx = uy * vz - uz * vy;
        T cy = uz * vx - ux * vz;
        T cz = ux * vy - uy * vx;
        return cx * cx + cy * cy + cz * cz <= T.CreateChecked(1e-18);
    }

    static T Orient3<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d) where T : struct, IFloatingPointIeee754<T>
    {
        T ux = x[b] - x[a], uy = y[b] - y[a], uz = z[b] - z[a];
        T vx = x[c] - x[a], vy = y[c] - y[a], vz = z[c] - z[a];
        T wx = x[d] - x[a], wy = y[d] - y[a], wz = z[d] - z[a];
        return ux * (vy * wz - vz * wy) - uy * (vx * wz - vz * wx) + uz * (vx * wy - vy * wx);
    }

    static int[] OrientFace<T>(T[] x, T[] y, T[] z, int a, int b, int c, int opposite) where T : struct, IFloatingPointIeee754<T>
        => Orient3(x, y, z, a, b, c, opposite) > T.Zero ? [a, c, b] : [a, b, c];

    static bool Sees<T>(T[] x, T[] y, T[] z, int[] face, int point) where T : struct, IFloatingPointIeee754<T>
        => Orient3(x, y, z, face[0], face[1], face[2], point) > T.CreateChecked(1e-12);

    static void AddHorizon(List<(int From, int To)> horizon, List<int[]> faces, bool[] visible, int from, int to)
    {
        for (int face = 0; face < faces.Count; face++)
        {
            if (visible[face])
                continue;
            var tri = faces[face];
            if (HasEdge(tri, from, to) || HasEdge(tri, to, from))
            {
                horizon.Add((from, to));
                return;
            }
        }
    }

    static bool HasEdge(int[] triangle, int from, int to)
    {
        for (int i = 0; i < 3; i++)
            if (triangle[i] == from && triangle[(i + 1) % 3] == to)
                return true;
        return false;
    }

    static int[] OrientTetra<T>(T[] x, T[] y, T[] z, int a, int b, int c, int d) where T : struct, IFloatingPointIeee754<T>
        => Orient3(x, y, z, a, b, c, d) < T.Zero ? [a, c, b, d] : [a, b, c, d];

    static bool InSphere<T>(T[] x, T[] y, T[] z, int[] tetra, int point) where T : struct, IFloatingPointIeee754<T>
    {
        T ax = x[tetra[0]] - x[point], ay = y[tetra[0]] - y[point], az = z[tetra[0]] - z[point];
        T bx = x[tetra[1]] - x[point], by = y[tetra[1]] - y[point], bz = z[tetra[1]] - z[point];
        T cx = x[tetra[2]] - x[point], cy = y[tetra[2]] - y[point], cz = z[tetra[2]] - z[point];
        T dx = x[tetra[3]] - x[point], dy = y[tetra[3]] - y[point], dz = z[tetra[3]] - z[point];
        T a2 = ax * ax + ay * ay + az * az;
        T b2 = bx * bx + by * by + bz * bz;
        T c2 = cx * cx + cy * cy + cz * cz;
        T d2 = dx * dx + dy * dy + dz * dz;
        T det =
            a2 * (bx * (cy * dz - cz * dy) - by * (cx * dz - cz * dx) + bz * (cx * dy - cy * dx))
            - b2 * (ax * (cy * dz - cz * dy) - ay * (cx * dz - cz * dx) + az * (cx * dy - cy * dx))
            + c2 * (ax * (by * dz - bz * dy) - ay * (bx * dz - bz * dx) + az * (bx * dy - by * dx))
            - d2 * (ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx));
        return det > T.CreateChecked(1e-12);
    }

    static void ToggleFace(List<(int A, int B, int C)> faces, int a, int b, int c)
    {
        int[] key = [a, b, c];
        Array.Sort(key);
        for (int i = 0; i < faces.Count; i++)
        {
            int[] existing = [faces[i].A, faces[i].B, faces[i].C];
            Array.Sort(existing);
            if (existing[0] == key[0] && existing[1] == key[1] && existing[2] == key[2])
            {
                faces.RemoveAt(i);
                return;
            }
        }

        faces.Add((a, b, c));
    }

    static (T X, T Y, T Z) Circumcenter<T>(T[] x, T[] y, T[] z, int[] tetra) where T : struct, IFloatingPointIeee754<T>
    {
        T ax = x[tetra[1]] - x[tetra[0]], ay = y[tetra[1]] - y[tetra[0]], az = z[tetra[1]] - z[tetra[0]];
        T bx = x[tetra[2]] - x[tetra[0]], by = y[tetra[2]] - y[tetra[0]], bz = z[tetra[2]] - z[tetra[0]];
        T cx = x[tetra[3]] - x[tetra[0]], cy = y[tetra[3]] - y[tetra[0]], cz = z[tetra[3]] - z[tetra[0]];
        T a2 = (ax * ax + ay * ay + az * az) / T.CreateChecked(2);
        T b2 = (bx * bx + by * by + bz * bz) / T.CreateChecked(2);
        T c2 = (cx * cx + cy * cy + cz * cz) / T.CreateChecked(2);
        T det = ax * (by * cz - bz * cy) - ay * (bx * cz - bz * cx) + az * (bx * cy - by * cx);
        if (T.Abs(det) <= T.CreateChecked(1e-18))
            return (x[tetra[0]], y[tetra[0]], z[tetra[0]]);
        T ux = (a2 * (by * cz - bz * cy) - ay * (b2 * cz - bz * c2) + az * (b2 * cy - by * c2)) / det;
        T uy = (ax * (b2 * cz - bz * c2) - a2 * (bx * cz - bz * cx) + az * (bx * c2 - b2 * cx)) / det;
        T uz = (ax * (by * c2 - b2 * cy) - ay * (bx * c2 - b2 * cx) + a2 * (bx * cy - by * cx)) / det;
        return (x[tetra[0]] + ux, y[tetra[0]] + uy, z[tetra[0]] + uz);
    }

    static T Circumradius<T>(T[] x, T[] y, int[] triangle) where T : struct, IFloatingPointIeee754<T>
    {
        T ax = x[triangle[0]], ay = y[triangle[0]];
        T bx = x[triangle[1]], by = y[triangle[1]];
        T cx = x[triangle[2]], cy = y[triangle[2]];
        T a = T.Hypot(bx - cx, by - cy);
        T b = T.Hypot(ax - cx, ay - cy);
        T c = T.Hypot(ax - bx, ay - by);
        T area = T.Abs((bx - ax) * (cy - ay) - (by - ay) * (cx - ax)) / T.CreateChecked(2);
        if (area <= T.CreateChecked(1e-18))
            return T.PositiveInfinity;
        return a * b * c / (T.CreateChecked(4) * area);
    }

    static void AddBoundary(List<int[]> edges, List<int[]> triangles, int from, int to)
    {
        int count = 0;
        foreach (var triangle in triangles)
        {
            if (HasEdge(triangle, from, to) || HasEdge(triangle, to, from))
                count++;
        }

        if (count == 1)
            edges.Add([from, to]);
    }
}

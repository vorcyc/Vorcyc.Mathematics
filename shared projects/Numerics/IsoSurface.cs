using System.Numerics;

namespace Vorcyc.Mathematics.Numerics;

/// <summary>Triangle mesh extracted from a scalar field.</summary>
/// <typeparam name="T">Floating-point type of the vertex coordinates.</typeparam>
public sealed class IsoSurfaceMesh<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Vertices packed as x, y, z. Vertex i occupies indices 3i, 3i+1, and 3i+2.</summary>
    public required T[] Vertices { get; init; }

    /// <summary>Zero-based triangle indices into the packed vertex list. Each triangle uses three consecutive indices.</summary>
    public required int[] Faces { get; init; }
}

/// <summary>Marching tetrahedra on a regular three-dimensional grid.</summary>
public static class IsoSurface
{
    /// <summary>
    /// Extracts triangles where the field crosses <paramref name="level"/>, using marching tetrahedra.
    /// Values are row-major with size nx by ny by nz, indexed as ((z * ny) + y) * nx + x.
    /// Coordinates are centered so the middle of the array is the origin and the spacing is 1.
    /// Independent cubes follow <paramref name="context"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the field and the vertex coordinates.</typeparam>
    /// <param name="values">Scalar field values.</param>
    /// <param name="nx">Number of samples along x. The value must be at least 2.</param>
    /// <param name="ny">Number of samples along y. The value must be at least 2.</param>
    /// <param name="nz">Number of samples along z. The value must be at least 2.</param>
    /// <param name="level">Isosurface level.</param>
    /// <param name="context">Execution policy for independent cubes. Null uses the ambient context.</param>
    /// <returns>Packed vertices and triangle indices.</returns>
    public static IsoSurfaceMesh<T> Extract<T>(T[] values, int nx, int ny, int nz, T level, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (nx < 2 || ny < 2 || nz < 2 || values.Length < nx * ny * (long)nz)
            throw new ArgumentException("Isosurface extraction requires a 3-D array with at least 2 points on each side.");

        int cubes = (nx - 1) * (ny - 1) * (nz - 1);
        var parts = new (List<T> Vertices, List<int> Faces)[cubes];
        ComputingContextExecution.ForEach(context, 0, cubes, index =>
        {
            int plane = (nx - 1) * (ny - 1);
            int z = index / plane;
            int rest = index - z * plane;
            int y = rest / (nx - 1);
            int x = rest - y * (nx - 1);
            parts[index] = ExtractCube(values, nx, ny, nz, x, y, z, level);
        }, workPerItem: 8);

        var vertices = new List<T>();
        var faces = new List<int>();
        foreach (var part in parts)
        {
            if (part.Vertices is null)
                continue;
            int offset = vertices.Count / 3;
            vertices.AddRange(part.Vertices);
            foreach (int face in part.Faces)
                faces.Add(face + offset);
        }

        return new IsoSurfaceMesh<T> { Vertices = vertices.ToArray(), Faces = faces.ToArray() };
    }

    static (List<T> Vertices, List<int> Faces) ExtractCube<T>(T[] values, int nx, int ny, int nz, int x, int y, int z, T level)
        where T : struct, IFloatingPointIeee754<T>
    {
        int Index(int ix, int iy, int iz) => ((iz * ny) + iy) * nx + ix;
        T Coord(int i, int count) => T.CreateTruncating(i) - T.CreateTruncating(count - 1) / T.CreateTruncating(2);
        var corner = new (T X, T Y, T Z, T V)[8];
        corner[0] = (Coord(x, nx), Coord(y, ny), Coord(z, nz), values[Index(x, y, z)]);
        corner[1] = (Coord(x + 1, nx), Coord(y, ny), Coord(z, nz), values[Index(x + 1, y, z)]);
        corner[2] = (Coord(x + 1, nx), Coord(y + 1, ny), Coord(z, nz), values[Index(x + 1, y + 1, z)]);
        corner[3] = (Coord(x, nx), Coord(y + 1, ny), Coord(z, nz), values[Index(x, y + 1, z)]);
        corner[4] = (Coord(x, nx), Coord(y, ny), Coord(z + 1, nz), values[Index(x, y, z + 1)]);
        corner[5] = (Coord(x + 1, nx), Coord(y, ny), Coord(z + 1, nz), values[Index(x + 1, y, z + 1)]);
        corner[6] = (Coord(x + 1, nx), Coord(y + 1, ny), Coord(z + 1, nz), values[Index(x + 1, y + 1, z + 1)]);
        corner[7] = (Coord(x, nx), Coord(y + 1, ny), Coord(z + 1, nz), values[Index(x, y + 1, z + 1)]);

        var vertices = new List<T>();
        var faces = new List<int>();
        Tet(corner, 0, 1, 2, 6, level, vertices, faces);
        Tet(corner, 0, 2, 3, 6, level, vertices, faces);
        Tet(corner, 0, 3, 7, 6, level, vertices, faces);
        Tet(corner, 0, 7, 4, 6, level, vertices, faces);
        Tet(corner, 0, 4, 5, 6, level, vertices, faces);
        Tet(corner, 0, 5, 1, 6, level, vertices, faces);
        return (vertices, faces);
    }

    static void Tet<T>((T X, T Y, T Z, T V)[] corner, int a, int b, int c, int d, T level, List<T> vertices, List<int> faces)
        where T : struct, IFloatingPointIeee754<T>
    {
        int[] id = [a, b, c, d];
        int inside = 0;
        for (int i = 0; i < 4; i++)
            if (corner[id[i]].V >= level)
                inside++;
        if (inside is 0 or 4)
            return;

        var hit = new (T X, T Y, T Z)[6];
        int count = 0;
        for (int i = 0; i < 4; i++)
        {
            for (int j = i + 1; j < 4; j++)
            {
                var left = corner[id[i]];
                var right = corner[id[j]];
                bool leftIn = left.V >= level;
                bool rightIn = right.V >= level;
                if (leftIn == rightIn)
                    continue;
                T denom = right.V - left.V;
                T t = T.Abs(denom) < T.CreateTruncating(1e-15) ? T.CreateTruncating(0.5) : (level - left.V) / denom;
                t = T.Clamp(t, T.Zero, T.One);
                hit[count++] = (
                    left.X + t * (right.X - left.X),
                    left.Y + t * (right.Y - left.Y),
                    left.Z + t * (right.Z - left.Z));
            }
        }

        if (count is 3 or 4)
            Emit(hit, count, vertices, faces);
    }

    static void Emit<T>((T X, T Y, T Z)[] hit, int count, List<T> vertices, List<int> faces)
        where T : struct, IFloatingPointIeee754<T>
    {
        int first = vertices.Count / 3;
        for (int i = 0; i < count; i++)
        {
            vertices.Add(hit[i].X);
            vertices.Add(hit[i].Y);
            vertices.Add(hit[i].Z);
        }

        faces.Add(first);
        faces.Add(first + 1);
        faces.Add(first + 2);
        if (count == 4)
        {
            faces.Add(first);
            faces.Add(first + 2);
            faces.Add(first + 3);
        }
    }
}

using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

/// <summary>Mesh, states, and derivatives from Lobatto collocation.</summary>
/// <typeparam name="T">Floating-point type of the mesh and the state.</typeparam>
public sealed class CollocationSolution<T> where T : struct, IFloatingPointIeee754<T>
{
    /// <summary>Strictly increasing nodes, including both endpoints.</summary>
    public required T[] Mesh { get; init; }

    /// <summary>State at each node, packed as node-major with one block of equations per node.</summary>
    public required T[] States { get; init; }

    /// <summary>Derivative at each node, same layout as <see cref="States"/>.</summary>
    public required T[] Derivative { get; init; }

    /// <summary>Interior Lobatto slopes for the fifth-order formula. Null for the fourth-order formula.</summary>
    public T[]? InternalSlope { get; init; }

    /// <summary>Number of equations in the first-order system.</summary>
    public int Equations { get; init; }
}

public static partial class AdvancedOdeSolvers
{
    internal static CollocationSolution<T> SolveLobatto4<T>(
        T[] mesh, T[] guess, int equations,
        Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary,
        T relativeTolerance, T absoluteTolerance, int maxPoints)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateCollocation(mesh, guess, equations, relativeTolerance, absoluteTolerance, maxPoints, "bvp4c");
        T[] x = Clone(mesh);
        T[] y = Clone(guess);
        for (int refine = 0; refine < 8; refine++)
        {
            CollocationNewton(x, y, equations, field, boundary, fourth: true);
            T[] derivative = NodeSlopes(x, y, equations, field);
            if (!NeedsSplit4(x, y, derivative, equations, field, relativeTolerance, absoluteTolerance, out bool[] split))
                return new CollocationSolution<T> { Mesh = x, States = y, Derivative = derivative, Equations = equations };
            int count = x.Length + split.Count(flag => flag);
            if (count > maxPoints)
                throw new InvalidOperationException("bvp4c reached the mesh limit before the defect tolerance was met.");
            (x, y) = Refine4(x, y, derivative, equations, split);
        }

        throw new InvalidOperationException("bvp4c reached the mesh limit before the defect tolerance was met.");
    }

    internal static CollocationSolution<T> SolveLobatto5<T>(
        T[] mesh, T[] guess, int equations,
        Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary,
        T relativeTolerance, T absoluteTolerance, int maxPoints)
        where T : struct, IFloatingPointIeee754<T>
    {
        ValidateCollocation(mesh, guess, equations, relativeTolerance, absoluteTolerance, maxPoints, "bvp5c");
        T[] x = Clone(mesh);
        T[] y = Clone(guess);
        for (int refine = 0; refine < 8; refine++)
        {
            CollocationNewton(x, y, equations, field, boundary, fourth: false);
            T[] derivative = NodeSlopes(x, y, equations, field);
            T[] interior = InteriorSlopes(x, y, equations, field);
            if (!NeedsSplit5(x, y, derivative, interior, equations, field, relativeTolerance, absoluteTolerance, out bool[] split))
                return new CollocationSolution<T> { Mesh = x, States = y, Derivative = derivative, InternalSlope = interior, Equations = equations };
            int count = x.Length + split.Count(flag => flag);
            if (count > maxPoints)
                throw new InvalidOperationException("bvp5c reached the mesh limit before the defect tolerance was met.");
            (x, y) = Refine5(x, y, derivative, interior, equations, split);
        }

        throw new InvalidOperationException("bvp5c reached the mesh limit before the defect tolerance was met.");
    }

    static void ValidateCollocation<T>(T[] mesh, T[] guess, int equations, T relative, T absolute, int maxPoints, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (equations < 1)
            throw new ArgumentException(name + " requires at least one equation.");
        if (mesh.Length < 2)
            throw new ArgumentException(name + " mesh must have at least two points.");
        if (guess.Length != equations * mesh.Length)
            throw new ArgumentException(name + " initial guess must have one column per mesh point.");
        if (!(relative > T.Zero) || !(absolute >= T.Zero))
            throw new ArgumentException(name + " tolerances must be positive.");
        if (maxPoints < mesh.Length)
            throw new ArgumentException(name + " NMax is smaller than the initial mesh.");
        for (int i = 1; i < mesh.Length; i++)
        {
            if (!(mesh[i] > mesh[i - 1]) || !T.IsFinite(mesh[i]) || !T.IsFinite(mesh[i - 1]))
                throw new ArgumentException(name + " mesh must be strictly increasing.");
        }
    }

    static void CollocationNewton<T>(
        T[] mesh, T[] y, int equations, Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary, bool fourth)
        where T : struct, IFloatingPointIeee754<T>
    {
        int unknown = y.Length;
        var residual = new T[unknown];
        var trial = new T[unknown];
        var perturbed = new T[unknown];
        string name = fourth ? "bvp4c" : "bvp5c";
        for (int iter = 0; iter < 12; iter++)
        {
            CollocationResidual(mesh, y, equations, field, boundary, residual, fourth);
            T norm = VectorNorm(residual);
            if (norm <= Num<T>(1e-10))
                return;
            var jacobian = new T[unknown * unknown];
            for (int col = 0; col < unknown; col++)
            {
                T step = Num<T>(1e-8) * T.Max(T.One, T.Abs(y[col]));
                Array.Copy(y, perturbed, unknown);
                perturbed[col] += step;
                CollocationResidual(mesh, perturbed, equations, field, boundary, trial, fourth);
                for (int row = 0; row < unknown; row++)
                    jacobian[col * unknown + row] = (trial[row] - residual[row]) / step;
            }

            var delta = new T[unknown];
            var rhs = new T[unknown];
            for (int i = 0; i < unknown; i++)
                rhs[i] = -residual[i];
            if (!SolveColumn(jacobian, rhs, delta, unknown))
                throw new InvalidOperationException(name + " did not converge.");
            bool accepted = false;
            T scale = T.One;
            for (int cut = 0; cut < 6; cut++)
            {
                for (int i = 0; i < unknown; i++)
                    trial[i] = y[i] + scale * delta[i];
                CollocationResidual(mesh, trial, equations, field, boundary, perturbed, fourth);
                if (VectorNorm(perturbed) < norm)
                {
                    Array.Copy(trial, y, unknown);
                    accepted = true;
                    break;
                }

                scale *= Num<T>(0.5);
            }

            if (!accepted)
                throw new InvalidOperationException(name + " did not converge.");
        }

        CollocationResidual(mesh, y, equations, field, boundary, residual, fourth);
        if (VectorNorm(residual) > Num<T>(1e-8))
            throw new InvalidOperationException(name + " did not converge.");
    }

    static void CollocationResidual<T>(
        T[] mesh, T[] y, int equations, Func<T, T[], T[]> field, Func<T[], T[], T[]> boundary, T[] residual, bool fourth)
        where T : struct, IFloatingPointIeee754<T>
    {
        int intervals = mesh.Length - 1;
        var left = new T[equations];
        var right = new T[equations];
        var mid = new T[equations];
        var f2 = new T[equations];
        var f3 = new T[equations];
        for (int i = 0; i < intervals; i++)
        {
            T h = mesh[i + 1] - mesh[i];
            LoadNode(y, i, equations, left);
            LoadNode(y, i + 1, equations, right);
            T[] fi = CollocationField(field, mesh[i], left, equations);
            T[] fj = CollocationField(field, mesh[i + 1], right, equations);
            if (fourth)
            {
                for (int eq = 0; eq < equations; eq++)
                    mid[eq] = Num<T>(0.5) * (left[eq] + right[eq]) - h / Num<T>(8) * (fj[eq] - fi[eq]);
                T[] fm = CollocationField(field, Num<T>(0.5) * (mesh[i] + mesh[i + 1]), mid, equations);
                for (int eq = 0; eq < equations; eq++)
                    residual[i * equations + eq] = right[eq] - left[eq] - h / Num<T>(6) * (fi[eq] + Num<T>(4) * fm[eq] + fj[eq]);
            }
            else
            {
                InteriorStage(field, mesh[i], left, fi, mesh[i + 1], right, fj, equations, f2, f3);
                T w0 = Num<T>(1.0 / 12);
                T w1 = Num<T>(5.0 / 12);
                for (int eq = 0; eq < equations; eq++)
                    residual[i * equations + eq] = right[eq] - left[eq] - h * (w0 * fi[eq] + w1 * f2[eq] + w1 * f3[eq] + w0 * fj[eq]);
            }
        }

        LoadNode(y, 0, equations, left);
        LoadNode(y, intervals, equations, right);
        T[] bc = boundary(left, right);
        if (bc.Length != equations)
            throw new InvalidOperationException((fourth ? "bvp4c" : "bvp5c") + " boundary condition must return one value per equation.");
        for (int eq = 0; eq < equations; eq++)
        {
            if (!T.IsFinite(bc[eq]))
                throw new InvalidOperationException((fourth ? "bvp4c" : "bvp5c") + " boundary condition must be finite.");
            residual[intervals * equations + eq] = bc[eq];
        }
    }

    static void InteriorStage<T>(
        Func<T, T[], T[]> field, T x0, T[] y0, T[] f0, T x1, T[] y1, T[] f1, int equations, T[] fAt2, T[] fAt3)
        where T : struct, IFloatingPointIeee754<T>
    {
        T root5 = T.Sqrt(Num<T>(5));
        T c2 = (Num<T>(5) - root5) / Num<T>(10);
        T c3 = (Num<T>(5) + root5) / Num<T>(10);
        T h = x1 - x0;
        int unknown = 2 * equations;
        var stage = new T[unknown];
        for (int eq = 0; eq < equations; eq++)
        {
            stage[eq] = (T.One - c2) * y0[eq] + c2 * y1[eq];
            stage[equations + eq] = (T.One - c3) * y0[eq] + c3 * y1[eq];
        }

        var residual = new T[unknown];
        var trial = new T[unknown];
        var probe = new T[unknown];
        var y2 = new T[equations];
        var y3 = new T[equations];
        for (int iter = 0; iter < 8; iter++)
        {
            StageResidual(field, x0, y0, f0, f1, h, stage, equations, y2, y3, residual, c2, c3, root5);
            if (VectorNorm(residual) <= Num<T>(1e-12) * (T.One + VectorNorm(stage)))
            {
                Array.Copy(CollocationField(field, x0 + c2 * h, y2, equations), fAt2, equations);
                Array.Copy(CollocationField(field, x0 + c3 * h, y3, equations), fAt3, equations);
                return;
            }

            var jacobian = new T[unknown * unknown];
            for (int col = 0; col < unknown; col++)
            {
                T step = Num<T>(1e-8) * T.Max(T.One, T.Abs(stage[col]));
                Array.Copy(stage, probe, unknown);
                probe[col] += step;
                StageResidual(field, x0, y0, f0, f1, h, probe, equations, y2, y3, trial, c2, c3, root5);
                for (int row = 0; row < unknown; row++)
                    jacobian[col * unknown + row] = (trial[row] - residual[row]) / step;
            }

            var delta = new T[unknown];
            var rhs = new T[unknown];
            for (int i = 0; i < unknown; i++)
                rhs[i] = -residual[i];
            if (!SolveColumn(jacobian, rhs, delta, unknown) || !AllFinite(delta))
                throw new InvalidOperationException("bvp5c did not converge.");
            for (int i = 0; i < unknown; i++)
                stage[i] += delta[i];
        }

        throw new InvalidOperationException("bvp5c did not converge.");
    }

    static void StageResidual<T>(
        Func<T, T[], T[]> field, T x0, T[] y0, T[] f0, T[] f1, T h, T[] stage, int equations,
        T[] y2, T[] y3, T[] residual, T c2, T c3, T root5) where T : struct, IFloatingPointIeee754<T>
    {
        Array.Copy(stage, 0, y2, 0, equations);
        Array.Copy(stage, equations, y3, 0, equations);
        T[] f2 = CollocationField(field, x0 + c2 * h, y2, equations);
        T[] f3 = CollocationField(field, x0 + c3 * h, y3, equations);
        T[] stageCoeff =
        [
            (Num<T>(11) + root5) / Num<T>(120), (Num<T>(25) - root5) / Num<T>(120), (Num<T>(25) - Num<T>(13) * root5) / Num<T>(120), (Num<T>(-1) + root5) / Num<T>(120),
            (Num<T>(11) - root5) / Num<T>(120), (Num<T>(25) + Num<T>(13) * root5) / Num<T>(120), (Num<T>(25) + root5) / Num<T>(120), (Num<T>(-1) - root5) / Num<T>(120),
        ];
        for (int eq = 0; eq < equations; eq++)
        {
            T mix2 = stageCoeff[0] * f0[eq] + stageCoeff[1] * f2[eq] + stageCoeff[2] * f3[eq] + stageCoeff[3] * f1[eq];
            T mix3 = stageCoeff[4] * f0[eq] + stageCoeff[5] * f2[eq] + stageCoeff[6] * f3[eq] + stageCoeff[7] * f1[eq];
            residual[eq] = y2[eq] - y0[eq] - h * mix2;
            residual[equations + eq] = y3[eq] - y0[eq] - h * mix3;
        }
    }

    static bool NeedsSplit4<T>(
        T[] mesh, T[] y, T[] derivative, int equations, Func<T, T[], T[]> field, T relative, T absolute, out bool[] split)
        where T : struct, IFloatingPointIeee754<T>
    {
        T scale = T.One;
        for (int i = 0; i < y.Length; i++)
            scale = T.Max(scale, T.Abs(y[i]));
        T tol = relative * scale + absolute;
        split = new bool[mesh.Length - 1];
        bool any = false;
        foreach (double sample in new[] { 0.25, 0.75 })
        {
            T s = Num<T>(sample);
            for (int i = 0; i < split.Length; i++)
            {
                T h = mesh[i + 1] - mesh[i];
                var state = new T[equations];
                var slope = new T[equations];
                for (int eq = 0; eq < equations; eq++)
                {
                    T ya = y[i * equations + eq];
                    T yb = y[(i + 1) * equations + eq];
                    T fa = derivative[i * equations + eq];
                    T fb = derivative[(i + 1) * equations + eq];
                    T h00 = (T.One + Num<T>(2) * s) * (T.One - s) * (T.One - s);
                    T h10 = s * (T.One - s) * (T.One - s);
                    T h01 = s * s * (Num<T>(3) - Num<T>(2) * s);
                    T h11 = s * s * (s - T.One);
                    state[eq] = h00 * ya + h10 * h * fa + h01 * yb + h11 * h * fb;
                    T dh00 = Num<T>(-6) * s + Num<T>(6) * s * s;
                    T dh10 = T.One - Num<T>(4) * s + Num<T>(3) * s * s;
                    T dh01 = Num<T>(6) * s - Num<T>(6) * s * s;
                    T dh11 = Num<T>(3) * s * s - Num<T>(2) * s;
                    slope[eq] = (dh00 * ya + dh10 * h * fa + dh01 * yb + dh11 * h * fb) / h;
                }

                T[] f = CollocationField(field, mesh[i] + s * h, state, equations);
                for (int eq = 0; eq < equations; eq++)
                {
                    if (T.Abs(slope[eq] - f[eq]) > tol)
                    {
                        split[i] = true;
                        any = true;
                    }
                }
            }
        }

        return any;
    }

    static (T[] Mesh, T[] States) Refine4<T>(T[] mesh, T[] states, T[] derivative, int equations, bool[] split)
        where T : struct, IFloatingPointIeee754<T>
    {
        var points = new List<T> { mesh[0] };
        var values = new List<T[]>();
        var first = new T[equations];
        LoadNode(states, 0, equations, first);
        values.Add(first);
        for (int i = 0; i < split.Length; i++)
        {
            if (split[i])
            {
                T mid = Num<T>(0.5) * (mesh[i] + mesh[i + 1]);
                points.Add(mid);
                values.Add(InterpolateHermite(mesh, states, derivative, equations, mid));
            }

            points.Add(mesh[i + 1]);
            var node = new T[equations];
            LoadNode(states, i + 1, equations, node);
            values.Add(node);
        }

        var packed = new T[equations * points.Count];
        for (int point = 0; point < points.Count; point++)
        {
            for (int eq = 0; eq < equations; eq++)
                packed[point * equations + eq] = values[point][eq];
        }

        return ([.. points], packed);
    }

    internal static T[] InterpolateHermite<T>(T[] mesh, T[] states, T[] derivative, int equations, T x)
        where T : struct, IFloatingPointIeee754<T>
    {
        int interval = mesh.Length - 2;
        for (int i = 0; i < mesh.Length - 1; i++)
        {
            if (x <= mesh[i + 1] || i == mesh.Length - 2)
            {
                interval = i;
                break;
            }
        }

        T h = mesh[interval + 1] - mesh[interval];
        T s = h == T.Zero ? T.Zero : (x - mesh[interval]) / h;
        var y = new T[equations];
        for (int eq = 0; eq < equations; eq++)
        {
            T ya = states[interval * equations + eq];
            T yb = states[(interval + 1) * equations + eq];
            T fa = derivative[interval * equations + eq];
            T fb = derivative[(interval + 1) * equations + eq];
            T h00 = (T.One + Num<T>(2) * s) * (T.One - s) * (T.One - s);
            T h10 = s * (T.One - s) * (T.One - s);
            T h01 = s * s * (Num<T>(3) - Num<T>(2) * s);
            T h11 = s * s * (s - T.One);
            y[eq] = h00 * ya + h10 * h * fa + h01 * yb + h11 * h * fb;
        }

        return y;
    }

    static bool NeedsSplit5<T>(
        T[] mesh, T[] y, T[] derivative, T[] interior, int equations, Func<T, T[], T[]> field,
        T relative, T absolute, out bool[] split) where T : struct, IFloatingPointIeee754<T>
    {
        T scale = T.One;
        for (int i = 0; i < y.Length; i++)
            scale = T.Max(scale, T.Abs(y[i]));
        T tol = relative * scale + absolute;
        split = new bool[mesh.Length - 1];
        bool any = false;
        for (int i = 0; i < split.Length; i++)
        {
            T mid = Num<T>(0.5) * (mesh[i] + mesh[i + 1]);
            T[] state = InterpolateLobatto5(mesh, y, derivative, interior, equations, mid);
            T[] slope = DerivativeAt5(mesh, derivative, interior, equations, i, Num<T>(0.5));
            T[] f = CollocationField(field, mid, state, equations);
            for (int eq = 0; eq < equations; eq++)
            {
                if (T.Abs(slope[eq] - f[eq]) > tol)
                {
                    split[i] = true;
                    any = true;
                }
            }
        }

        return any;
    }

    static (T[] Mesh, T[] States) Refine5<T>(T[] mesh, T[] states, T[] derivative, T[] interior, int equations, bool[] split)
        where T : struct, IFloatingPointIeee754<T>
    {
        var points = new List<T> { mesh[0] };
        var values = new List<T[]>();
        var first = new T[equations];
        LoadNode(states, 0, equations, first);
        values.Add(first);
        for (int i = 0; i < split.Length; i++)
        {
            if (split[i])
            {
                T mid = Num<T>(0.5) * (mesh[i] + mesh[i + 1]);
                points.Add(mid);
                values.Add(InterpolateLobatto5(mesh, states, derivative, interior, equations, mid));
            }

            points.Add(mesh[i + 1]);
            var node = new T[equations];
            LoadNode(states, i + 1, equations, node);
            values.Add(node);
        }

        var packed = new T[equations * points.Count];
        for (int point = 0; point < points.Count; point++)
        {
            for (int eq = 0; eq < equations; eq++)
                packed[point * equations + eq] = values[point][eq];
        }

        return ([.. points], packed);
    }

    internal static T[] InterpolateLobatto5<T>(T[] mesh, T[] states, T[] derivative, T[] internalSlope, int equations, T x)
        where T : struct, IFloatingPointIeee754<T>
    {
        int interval = mesh.Length - 2;
        for (int i = 0; i < mesh.Length - 1; i++)
        {
            if (x <= mesh[i + 1] || i == mesh.Length - 2)
            {
                interval = i;
                break;
            }
        }

        T h = mesh[interval + 1] - mesh[interval];
        T tau = h == T.Zero ? T.Zero : (x - mesh[interval]) / h;
        var y = new T[equations];
        if (tau <= Num<T>(1e-12))
        {
            Array.Copy(states, interval * equations, y, 0, equations);
            return y;
        }

        if (tau >= T.One - Num<T>(1e-12))
        {
            Array.Copy(states, (interval + 1) * equations, y, 0, equations);
            return y;
        }

        var slopes = new T[4][];
        slopes[0] = new T[equations];
        slopes[3] = new T[equations];
        Array.Copy(derivative, interval * equations, slopes[0], 0, equations);
        Array.Copy(derivative, (interval + 1) * equations, slopes[3], 0, equations);
        slopes[1] = new T[equations];
        slopes[2] = new T[equations];
        Array.Copy(internalSlope, (2 * interval) * equations, slopes[1], 0, equations);
        Array.Copy(internalSlope, (2 * interval + 1) * equations, slopes[2], 0, equations);
        for (int eq = 0; eq < equations; eq++)
        {
            T value = states[interval * equations + eq];
            for (int basis = 0; basis < 4; basis++)
                value += h * IntegralBasis<T>(basis, tau) * slopes[basis][eq];
            y[eq] = value;
        }

        return y;
    }

    static T[] DerivativeAt5<T>(T[] mesh, T[] derivative, T[] interior, int equations, int interval, T tau)
        where T : struct, IFloatingPointIeee754<T>
    {
        var slope = new T[equations];
        var basis = new T[4];
        for (int j = 0; j < 4; j++)
            basis[j] = Lagrange5<T>(j, tau);
        for (int eq = 0; eq < equations; eq++)
        {
            slope[eq] =
                basis[0] * derivative[interval * equations + eq]
                + basis[1] * interior[(2 * interval) * equations + eq]
                + basis[2] * interior[(2 * interval + 1) * equations + eq]
                + basis[3] * derivative[(interval + 1) * equations + eq];
        }

        _ = mesh;
        return slope;
    }

    static T Lagrange5<T>(int basis, T t) where T : struct, IFloatingPointIeee754<T>
    {
        T root5 = T.Sqrt(Num<T>(5));
        T[] nodes = [T.Zero, (Num<T>(5) - root5) / Num<T>(10), (Num<T>(5) + root5) / Num<T>(10), T.One];
        T value = T.One;
        for (int other = 0; other < 4; other++)
        {
            if (other == basis)
                continue;
            value *= (t - nodes[other]) / (nodes[basis] - nodes[other]);
        }

        return value;
    }

    static T IntegralBasis<T>(int basis, T tau) where T : struct, IFloatingPointIeee754<T>
    {
        if (tau == T.Zero)
            return T.Zero;
        T[] gaussNode = [-T.Sqrt(Num<T>(0.6)), T.Zero, T.Sqrt(Num<T>(0.6))];
        T[] gaussWeight = [Num<T>(5.0 / 9), Num<T>(8.0 / 9), Num<T>(5.0 / 9)];
        T sum = T.Zero;
        for (int i = 0; i < 3; i++)
        {
            T s = Num<T>(0.5) * tau * (gaussNode[i] + T.One);
            sum += gaussWeight[i] * Lagrange5<T>(basis, s);
        }

        return Num<T>(0.5) * tau * sum;
    }

    static T[] InteriorSlopes<T>(T[] mesh, T[] states, int equations, Func<T, T[], T[]> field)
        where T : struct, IFloatingPointIeee754<T>
    {
        int intervals = mesh.Length - 1;
        var packed = new T[equations * 2 * intervals];
        var left = new T[equations];
        var right = new T[equations];
        var f2 = new T[equations];
        var f3 = new T[equations];
        for (int i = 0; i < intervals; i++)
        {
            LoadNode(states, i, equations, left);
            LoadNode(states, i + 1, equations, right);
            T[] fLeft = CollocationField(field, mesh[i], left, equations);
            T[] fRight = CollocationField(field, mesh[i + 1], right, equations);
            InteriorStage(field, mesh[i], left, fLeft, mesh[i + 1], right, fRight, equations, f2, f3);
            Array.Copy(f2, 0, packed, (2 * i) * equations, equations);
            Array.Copy(f3, 0, packed, (2 * i + 1) * equations, equations);
        }

        return packed;
    }

    static T[] NodeSlopes<T>(T[] mesh, T[] states, int equations, Func<T, T[], T[]> field)
        where T : struct, IFloatingPointIeee754<T>
    {
        var slope = new T[states.Length];
        var node = new T[equations];
        for (int point = 0; point < mesh.Length; point++)
        {
            LoadNode(states, point, equations, node);
            T[] f = CollocationField(field, mesh[point], node, equations);
            Array.Copy(f, 0, slope, point * equations, equations);
        }

        return slope;
    }

    static T[] CollocationField<T>(Func<T, T[], T[]> field, T x, T[] y, int equations)
        where T : struct, IFloatingPointIeee754<T>
    {
        T[] value = field(x, y);
        if (value.Length != equations)
            throw new InvalidOperationException("bvp odefun must return one value per equation.");
        if (!AllFinite(value))
            throw new InvalidOperationException("bvp odefun must return a finite vector.");
        return value;
    }

    static void LoadNode<T>(T[] states, int point, int equations, T[] dest)
        => Array.Copy(states, point * equations, dest, 0, equations);
}

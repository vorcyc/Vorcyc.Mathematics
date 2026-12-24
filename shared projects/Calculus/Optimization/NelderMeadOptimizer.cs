using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.Optimization;

/// <summary>Derivative-free Nelder-Mead minimization.</summary>
public static class NelderMeadOptimizer
{
    /// <summary>
    /// Minimizes an objective by the Nelder-Mead simplex method.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the decision variables and the objective.</typeparam>
    /// <param name="objective">Objective function of the decision vector.</param>
    /// <param name="start">Initial point.</param>
    /// <param name="step">Initial simplex offsets, one per variable. A zero offset uses 0.05.</param>
    /// <param name="maxIterations">Maximum simplex iterations.</param>
    /// <returns>Best point found.</returns>
    public static T[] Minimize<T>(Func<T[], T> objective, T[] start, T[] step, int maxIterations = 250)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(objective);
        int n = start.Length;
        var simplex = new T[n + 1][];
        var values = new T[n + 1];
        simplex[0] = (T[])start.Clone();
        values[0] = objective(simplex[0]);
        for (int i = 0; i < n; i++)
        {
            simplex[i + 1] = (T[])start.Clone();
            simplex[i + 1][i] += step[i] == T.Zero ? T.CreateTruncating(0.05) : step[i];
            values[i + 1] = objective(simplex[i + 1]);
        }

        T stop = T.CreateTruncating(1e-12);
        for (int iteration = 0; iteration < maxIterations; iteration++)
        {
            Sort(simplex, values);
            if (values[n] - values[0] < stop)
                break;

            var centroid = new T[n];
            for (int i = 0; i < n; i++)
            {
                T sum = T.Zero;
                for (int j = 0; j < n; j++)
                    sum += simplex[j][i];
                centroid[i] = sum / T.CreateTruncating(n);
            }

            var reflected = Move(centroid, simplex[n], T.One);
            T reflectedValue = objective(reflected);
            if (reflectedValue < values[0])
            {
                var expanded = Move(centroid, simplex[n], T.CreateTruncating(2));
                T expandedValue = objective(expanded);
                if (expandedValue < reflectedValue)
                    Replace(simplex, values, n, expanded, expandedValue);
                else
                    Replace(simplex, values, n, reflected, reflectedValue);
            }
            else if (reflectedValue < values[n - 1])
            {
                Replace(simplex, values, n, reflected, reflectedValue);
            }
            else
            {
                T factor = reflectedValue < values[n] ? T.CreateTruncating(0.5) : T.CreateTruncating(-0.5);
                var contracted = Move(centroid, simplex[n], factor);
                T contractedValue = objective(contracted);
                if (contractedValue < T.Min(reflectedValue, values[n]))
                {
                    Replace(simplex, values, n, contracted, contractedValue);
                }
                else
                {
                    for (int j = 1; j <= n; j++)
                    {
                        for (int i = 0; i < n; i++)
                            simplex[j][i] = T.CreateTruncating(0.5) * (simplex[j][i] + simplex[0][i]);
                        values[j] = objective(simplex[j]);
                    }
                }
            }
        }

        Sort(simplex, values);
        return simplex[0];
    }

    static T[] Move<T>(T[] centroid, T[] worst, T factor) where T : struct, IFloatingPointIeee754<T>
    {
        var point = new T[centroid.Length];
        for (int i = 0; i < centroid.Length; i++)
            point[i] = centroid[i] + factor * (centroid[i] - worst[i]);
        return point;
    }

    static void Replace<T>(T[][] simplex, T[] values, int index, T[] point, T value)
    {
        simplex[index] = point;
        values[index] = value;
    }

    static void Sort<T>(T[][] simplex, T[] values) where T : struct, IFloatingPointIeee754<T>
    {
        int n = values.Length;
        for (int i = 0; i < n - 1; i++)
        {
            int best = i;
            for (int j = i + 1; j < n; j++)
            {
                if (values[j] < values[best])
                    best = j;
            }

            if (best != i)
            {
                (values[i], values[best]) = (values[best], values[i]);
                (simplex[i], simplex[best]) = (simplex[best], simplex[i]);
            }
        }
    }
}

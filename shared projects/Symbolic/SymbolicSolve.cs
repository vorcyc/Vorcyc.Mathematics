namespace Vorcyc.Mathematics.Symbolic;

/// <summary>Dense solve used by the symbolic module. The right-hand side is overwritten.</summary>
static class SymbolicSolve
{
    public static bool Solve(double[] a, double[] b, int n)
    {
        for (int k = 0; k < n; k++)
        {
            int pivot = k;
            double best = Math.Abs(a[k * n + k]);
            for (int i = k + 1; i < n; i++)
            {
                double value = Math.Abs(a[i * n + k]);
                if (value > best)
                {
                    best = value;
                    pivot = i;
                }
            }

            if (best <= 1e-14)
                return false;
            if (pivot != k)
            {
                for (int j = k; j < n; j++)
                    (a[k * n + j], a[pivot * n + j]) = (a[pivot * n + j], a[k * n + j]);
                (b[k], b[pivot]) = (b[pivot], b[k]);
            }

            double diag = a[k * n + k];
            for (int i = k + 1; i < n; i++)
            {
                double factor = a[i * n + k] / diag;
                a[i * n + k] = factor;
                for (int j = k + 1; j < n; j++)
                    a[i * n + j] -= factor * a[k * n + j];
                b[i] -= factor * b[k];
            }
        }

        for (int i = n - 1; i >= 0; i--)
        {
            double sum = b[i];
            for (int j = i + 1; j < n; j++)
                sum -= a[i * n + j] * b[j];
            b[i] = sum / a[i * n + i];
        }

        return true;
    }
}

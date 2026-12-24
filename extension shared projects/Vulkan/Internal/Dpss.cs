namespace Vorcyc.Mathematics.Extensions.Vulkan.Internal;

/// <summary>Host DPSS tapers. The iteration matches the CUDA multitaper path.</summary>
internal static class Dpss
{
    internal static (float[] Windows, float[] Lambdas) DpssFloat(int length, double timeBandwidth, int tapers)
    {
        float bandwidth = (float)timeBandwidth / length;
        var kernel = new float[length];
        kernel[0] = 2f * bandwidth;
        for (int lag = 1; lag < length; lag++)
            kernel[lag] = MathF.Sin(2f * MathF.PI * bandwidth * lag) / (MathF.PI * lag);

        var basis = new float[length, tapers];
        float scale = MathF.Sqrt(2f / (length + 1f));
        for (int taper = 0; taper < tapers; taper++)
        {
            for (int n = 0; n < length; n++)
                basis[n, taper] = scale * MathF.Sin(MathF.PI * (taper + 1) * (n + 1) / (length + 1f));
        }

        Orthonormalize(basis);
        var image = new float[length, tapers];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            for (int taper = 0; taper < tapers; taper++)
            {
                float[] column = Column(basis, taper);
                float[] product = Prolate(kernel, column);
                for (int n = 0; n < length; n++)
                    image[n, taper] = product[n];
            }

            var gram = new float[tapers, tapers];
            for (int i = 0; i < tapers; i++)
            {
                for (int j = 0; j < tapers; j++)
                {
                    float sum = 0f;
                    for (int n = 0; n < length; n++)
                        sum += basis[n, i] * image[n, j];
                    gram[i, j] = sum;
                }
            }

            var rotation = new float[tapers, tapers];
            Jacobi(gram, rotation);
            float[,] rotated = Multiply(image, rotation);
            for (int n = 0; n < length; n++)
                for (int taper = 0; taper < tapers; taper++)
                    basis[n, taper] = rotated[n, taper];
            Orthonormalize(basis);
        }

        var lambdas = new float[tapers];
        var windows = new float[tapers * length];
        for (int taper = 0; taper < tapers; taper++)
        {
            float[] column = Column(basis, taper);
            float sum = 0f;
            for (int n = 0; n < length; n++)
                sum += column[n];
            if (sum < 0f)
            {
                for (int n = 0; n < length; n++)
                    column[n] = -column[n];
            }

            float[] concentrated = Prolate(kernel, column);
            float lambda = 0f;
            for (int n = 0; n < length; n++)
                lambda += column[n] * concentrated[n];
            if (lambda < 0f)
                lambda = 0f;
            if (lambda > 1f)
                lambda = 1f;
            lambdas[taper] = lambda;
            column.CopyTo(windows.AsSpan(taper * length));
        }

        return (windows, lambdas);
    }

    internal static (double[] Windows, double[] Lambdas) DpssDouble(int length, double timeBandwidth, int tapers)
    {
        double bandwidth = timeBandwidth / length;
        var kernel = new double[length];
        kernel[0] = 2.0 * bandwidth;
        for (int lag = 1; lag < length; lag++)
            kernel[lag] = Math.Sin(2.0 * Math.PI * bandwidth * lag) / (Math.PI * lag);

        var basis = new double[length, tapers];
        double scale = Math.Sqrt(2.0 / (length + 1.0));
        for (int taper = 0; taper < tapers; taper++)
        {
            for (int n = 0; n < length; n++)
                basis[n, taper] = scale * Math.Sin(Math.PI * (taper + 1) * (n + 1) / (length + 1.0));
        }

        Orthonormalize(basis);
        var image = new double[length, tapers];
        for (int iteration = 0; iteration < 20; iteration++)
        {
            for (int taper = 0; taper < tapers; taper++)
            {
                double[] column = Column(basis, taper);
                double[] product = Prolate(kernel, column);
                for (int n = 0; n < length; n++)
                    image[n, taper] = product[n];
            }

            var gram = new double[tapers, tapers];
            for (int i = 0; i < tapers; i++)
            {
                for (int j = 0; j < tapers; j++)
                {
                    double sum = 0.0;
                    for (int n = 0; n < length; n++)
                        sum += basis[n, i] * image[n, j];
                    gram[i, j] = sum;
                }
            }

            var rotation = new double[tapers, tapers];
            Jacobi(gram, rotation);
            double[,] rotated = Multiply(image, rotation);
            for (int n = 0; n < length; n++)
                for (int taper = 0; taper < tapers; taper++)
                    basis[n, taper] = rotated[n, taper];
            Orthonormalize(basis);
        }

        var lambdas = new double[tapers];
        var windows = new double[tapers * length];
        for (int taper = 0; taper < tapers; taper++)
        {
            double[] column = Column(basis, taper);
            double sum = 0.0;
            for (int n = 0; n < length; n++)
                sum += column[n];
            if (sum < 0.0)
            {
                for (int n = 0; n < length; n++)
                    column[n] = -column[n];
            }

            double[] concentrated = Prolate(kernel, column);
            double lambda = 0.0;
            for (int n = 0; n < length; n++)
                lambda += column[n] * concentrated[n];
            if (lambda < 0.0)
                lambda = 0.0;
            if (lambda > 1.0)
                lambda = 1.0;
            lambdas[taper] = lambda;
            column.CopyTo(windows.AsSpan(taper * length));
        }

        return (windows, lambdas);
    }

    internal static float[] Prolate(float[] kernel, float[] vector)
    {
        int n = vector.Length;
        var result = new float[n];
        for (int i = 0; i < n; i++)
        {
            float sum = kernel[0] * vector[i];
            for (int j = 0; j < n; j++)
            {
                if (i != j)
                    sum += kernel[Math.Abs(i - j)] * vector[j];
            }

            result[i] = sum;
        }

        return result;
    }

    internal static double[] Prolate(double[] kernel, double[] vector)
    {
        int n = vector.Length;
        var result = new double[n];
        for (int i = 0; i < n; i++)
        {
            double sum = kernel[0] * vector[i];
            for (int j = 0; j < n; j++)
            {
                if (i != j)
                    sum += kernel[Math.Abs(i - j)] * vector[j];
            }

            result[i] = sum;
        }

        return result;
    }

    internal static float[] Column(float[,] matrix, int column)
    {
        int rows = matrix.GetLength(0);
        var values = new float[rows];
        for (int row = 0; row < rows; row++)
            values[row] = matrix[row, column];
        return values;
    }

    internal static double[] Column(double[,] matrix, int column)
    {
        int rows = matrix.GetLength(0);
        var values = new double[rows];
        for (int row = 0; row < rows; row++)
            values[row] = matrix[row, column];
        return values;
    }

    internal static void Orthonormalize(float[,] matrix)
    {
        int rows = matrix.GetLength(0);
        int cols = matrix.GetLength(1);
        float floor = float.Epsilon * 64f;
        for (int col = 0; col < cols; col++)
        {
            for (int previous = 0; previous < col; previous++)
            {
                float dot = 0f;
                for (int row = 0; row < rows; row++)
                    dot += matrix[row, col] * matrix[row, previous];
                for (int row = 0; row < rows; row++)
                    matrix[row, col] -= dot * matrix[row, previous];
            }

            float norm = 0f;
            for (int row = 0; row < rows; row++)
                norm += matrix[row, col] * matrix[row, col];
            norm = MathF.Sqrt(norm);
            if (norm < floor)
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] = 0f;
                matrix[col % rows, col] = 1f;
            }
            else
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] /= norm;
            }
        }
    }

    internal static void Orthonormalize(double[,] matrix)
    {
        int rows = matrix.GetLength(0);
        int cols = matrix.GetLength(1);
        double floor = double.Epsilon * 64.0;
        for (int col = 0; col < cols; col++)
        {
            for (int previous = 0; previous < col; previous++)
            {
                double dot = 0.0;
                for (int row = 0; row < rows; row++)
                    dot += matrix[row, col] * matrix[row, previous];
                for (int row = 0; row < rows; row++)
                    matrix[row, col] -= dot * matrix[row, previous];
            }

            double norm = 0.0;
            for (int row = 0; row < rows; row++)
                norm += matrix[row, col] * matrix[row, col];
            norm = Math.Sqrt(norm);
            if (norm < floor)
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] = 0.0;
                matrix[col % rows, col] = 1.0;
            }
            else
            {
                for (int row = 0; row < rows; row++)
                    matrix[row, col] /= norm;
            }
        }
    }

    internal static void Jacobi(float[,] symmetric, float[,] eigenvectors)
    {
        int n = symmetric.GetLength(0);
        var a = (float[,])symmetric.Clone();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                eigenvectors[i, j] = i == j ? 1f : 0f;

        float tiny = float.Epsilon * 64f;
        float offFloor = tiny * tiny;
        for (int sweep = 0; sweep < 60; sweep++)
        {
            float off = 0f;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                    off += a[p, q] * a[p, q];
            if (off < offFloor)
                break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    float apq = a[p, q];
                    if (MathF.Abs(apq) <= tiny * (MathF.Abs(a[p, p]) + MathF.Abs(a[q, q]) + 1f))
                        continue;

                    float tau = (a[q, q] - a[p, p]) / (2f * apq);
                    float t = tau == 0f
                        ? 1f
                        : MathF.CopySign(1f, tau) / (MathF.Abs(tau) + MathF.Sqrt(1f + tau * tau));
                    float c = 1f / MathF.Sqrt(1f + t * t);
                    float s = t * c;
                    float app = a[p, p];
                    float aqq = a[q, q];
                    a[p, p] = app - t * apq;
                    a[q, q] = aqq + t * apq;
                    a[p, q] = 0f;
                    a[q, p] = 0f;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == p || k == q)
                            continue;
                        float aik = a[k, p];
                        float akq = a[k, q];
                        float newKp = c * aik - s * akq;
                        float newKq = s * aik + c * akq;
                        a[k, p] = newKp;
                        a[p, k] = newKp;
                        a[k, q] = newKq;
                        a[q, k] = newKq;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        float vip = eigenvectors[k, p];
                        float viq = eigenvectors[k, q];
                        eigenvectors[k, p] = c * vip - s * viq;
                        eigenvectors[k, q] = s * vip + c * viq;
                    }
                }
            }
        }

        var eigenvalues = new float[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[i, i];
            order[i] = i;
        }

        Array.Sort(eigenvalues, order, Comparer<float>.Create((x, y) => y.CompareTo(x)));
        var sorted = new float[n, n];
        for (int col = 0; col < n; col++)
        {
            int source = order[col];
            for (int row = 0; row < n; row++)
                sorted[row, col] = eigenvectors[row, source];
        }

        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                eigenvectors[row, col] = sorted[row, col];
    }

    internal static void Jacobi(double[,] symmetric, double[,] eigenvectors)
    {
        int n = symmetric.GetLength(0);
        var a = (double[,])symmetric.Clone();
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                eigenvectors[i, j] = i == j ? 1.0 : 0.0;

        double tiny = double.Epsilon * 64.0;
        double offFloor = tiny * tiny;
        for (int sweep = 0; sweep < 60; sweep++)
        {
            double off = 0.0;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                    off += a[p, q] * a[p, q];
            if (off < offFloor)
                break;

            for (int p = 0; p < n; p++)
            {
                for (int q = p + 1; q < n; q++)
                {
                    double apq = a[p, q];
                    if (Math.Abs(apq) <= tiny * (Math.Abs(a[p, p]) + Math.Abs(a[q, q]) + 1.0))
                        continue;

                    double tau = (a[q, q] - a[p, p]) / (2.0 * apq);
                    double t = tau == 0.0
                        ? 1.0
                        : Math.CopySign(1.0, tau) / (Math.Abs(tau) + Math.Sqrt(1.0 + tau * tau));
                    double c = 1.0 / Math.Sqrt(1.0 + t * t);
                    double s = t * c;
                    double app = a[p, p];
                    double aqq = a[q, q];
                    a[p, p] = app - t * apq;
                    a[q, q] = aqq + t * apq;
                    a[p, q] = 0.0;
                    a[q, p] = 0.0;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == p || k == q)
                            continue;
                        double aik = a[k, p];
                        double akq = a[k, q];
                        double newKp = c * aik - s * akq;
                        double newKq = s * aik + c * akq;
                        a[k, p] = newKp;
                        a[p, k] = newKp;
                        a[k, q] = newKq;
                        a[q, k] = newKq;
                    }

                    for (int k = 0; k < n; k++)
                    {
                        double vip = eigenvectors[k, p];
                        double viq = eigenvectors[k, q];
                        eigenvectors[k, p] = c * vip - s * viq;
                        eigenvectors[k, q] = s * vip + c * viq;
                    }
                }
            }
        }

        var eigenvalues = new double[n];
        var order = new int[n];
        for (int i = 0; i < n; i++)
        {
            eigenvalues[i] = a[i, i];
            order[i] = i;
        }

        Array.Sort(eigenvalues, order, Comparer<double>.Create((x, y) => y.CompareTo(x)));
        var sorted = new double[n, n];
        for (int col = 0; col < n; col++)
        {
            int source = order[col];
            for (int row = 0; row < n; row++)
                sorted[row, col] = eigenvectors[row, source];
        }

        for (int col = 0; col < n; col++)
            for (int row = 0; row < n; row++)
                eigenvectors[row, col] = sorted[row, col];
    }

    internal static float[,] Multiply(float[,] left, float[,] right)
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new float[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                float sum = 0f;
                for (int k = 0; k < inner; k++)
                    sum += left[i, k] * right[k, j];
                result[i, j] = sum;
            }
        }

        return result;
    }

    internal static double[,] Multiply(double[,] left, double[,] right)
    {
        int rows = left.GetLength(0);
        int inner = left.GetLength(1);
        int cols = right.GetLength(1);
        var result = new double[rows, cols];
        for (int i = 0; i < rows; i++)
        {
            for (int j = 0; j < cols; j++)
            {
                double sum = 0.0;
                for (int k = 0; k < inner; k++)
                    sum += left[i, k] * right[k, j];
                result[i, j] = sum;
            }
        }

        return result;
    }
}

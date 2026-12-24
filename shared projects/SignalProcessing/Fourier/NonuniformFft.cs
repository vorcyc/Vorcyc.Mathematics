using System.Numerics;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier;

/// <summary>One-dimensional type-1 nonuniform FFT by Gaussian gridding onto an oversampled uniform FFT.</summary>
public static class NonuniformFft
{
    /// <summary>
    /// Approximates sum_j value_j exp(-i k x_j) for k = 0 .. <paramref name="frequencies"/> - 1.
    /// Locations lie in [0, 2π).
    /// </summary>
    public static (T[] Real, T[] Imag) Type1<T>(T[] locations, T[] real, T[] imag, int frequencies, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (frequencies < 1)
            throw new ArgumentOutOfRangeException(nameof(frequencies));
        if (locations.Length != real.Length || locations.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        int grid = frequencies * 2;
        const double tau = 0.5;
        const int support = 6;
        var gridReal = new T[grid];
        var gridImag = new T[grid];
        var correction = new double[frequencies];
        for (int bin = 0; bin < frequencies; bin++)
        {
            double sum = 0;
            for (int offset = -support; offset <= support; offset++)
                sum += Math.Exp(-offset * offset / (4 * tau)) * Math.Cos(2 * Math.PI * bin * offset / grid);
            correction[bin] = sum == 0 ? 1 : sum;
        }

        T twoPi = N<T>(2 * Math.PI);
        for (int sample = 0; sample < locations.Length; sample++)
        {
            T location = locations[sample];
            if (location < T.Zero || location >= twoPi || !T.IsFinite(location))
                throw new ArgumentOutOfRangeException(nameof(locations), "Locations must lie in [0, 2π).");
            double coordinate = double.CreateTruncating(location / twoPi) * grid;
            int center = (int)Math.Floor(coordinate);
            double fraction = coordinate - center;
            for (int offset = -support; offset <= support; offset++)
            {
                double delta = offset - fraction;
                double weight = Math.Exp(-delta * delta / (4 * tau));
                int index = center + offset;
                index %= grid;
                if (index < 0)
                    index += grid;
                T scaled = N<T>(weight);
                gridReal[index] += scaled * real[sample];
                gridImag[index] += scaled * imag[sample];
            }
        }

        ArbitraryFft<T>.Direct(gridReal, gridImag, context);
        var outputReal = new T[frequencies];
        var outputImag = new T[frequencies];
        for (int bin = 0; bin < frequencies; bin++)
        {
            T scale = N<T>(1 / correction[bin]);
            outputReal[bin] = gridReal[bin] * scale;
            outputImag[bin] = gridImag[bin] * scale;
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Evaluates sum_k coefficient_k exp(+i k x) at nonuniform locations in [0, 2π).
    /// Coefficients are the uniform modes k = 0 .. length - 1.
    /// </summary>
    public static (T[] Real, T[] Imag) Type2<T>(T[] locations, T[] coefficientReal, T[] coefficientImag, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (coefficientReal.Length != coefficientImag.Length)
            throw new ArgumentException("Coefficient arrays must have the same length.");
        if (coefficientReal.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(coefficientReal));
        int frequencies = coefficientReal.Length;
        int grid = frequencies * 2;
        var gridReal = new T[grid];
        var gridImag = new T[grid];
        for (int bin = 0; bin < frequencies; bin++)
        {
            T scale = N<T>(1 / Correction(bin, grid));
            gridReal[bin] = coefficientReal[bin] * scale;
            gridImag[bin] = coefficientImag[bin] * scale;
        }

        ArbitraryFft<T>.Inverse(gridReal, gridImag, context);
        T restored = N<T>(grid);
        for (int index = 0; index < grid; index++)
        {
            gridReal[index] *= restored;
            gridImag[index] *= restored;
        }

        var outputReal = new T[locations.Length];
        var outputImag = new T[locations.Length];
        for (int sample = 0; sample < locations.Length; sample++)
        {
            (double real, double imag) = Gather(locations[sample], gridReal, gridImag);
            outputReal[sample] = N<T>(real);
            outputImag[sample] = N<T>(imag);
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Approximates sum_j value_j exp(-i ω x_j) for nonuniform locations and nonuniform frequencies.
    /// Frequencies use the same bin units as <see cref="Type1{T}"/>.
    /// </summary>
    public static (T[] Real, T[] Imag) Type3<T>(T[] locations, T[] real, T[] imag, T[] frequencies, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (locations.Length != real.Length || locations.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        if (frequencies.Length < 1)
            throw new ArgumentOutOfRangeException(nameof(frequencies));
        var outputReal = new T[frequencies.Length];
        var outputImag = new T[frequencies.Length];
        for (int target = 0; target < frequencies.Length; target++)
        {
            double omega = double.CreateTruncating(frequencies[target]);
            if (!double.IsFinite(omega))
                throw new ArgumentOutOfRangeException(nameof(frequencies));
            int bin = (int)Math.Round(omega);
            if (bin < 0)
                throw new ArgumentOutOfRangeException(nameof(frequencies), "Frequencies must be non-negative.");
            double fraction = omega - bin;
            var shiftedReal = new T[locations.Length];
            var shiftedImag = new T[locations.Length];
            for (int sample = 0; sample < locations.Length; sample++)
            {
                double location = double.CreateTruncating(locations[sample]);
                double angle = -fraction * location;
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                double valueReal = double.CreateTruncating(real[sample]);
                double valueImag = double.CreateTruncating(imag[sample]);
                shiftedReal[sample] = N<T>(valueReal * cosine - valueImag * sine);
                shiftedImag[sample] = N<T>(valueReal * sine + valueImag * cosine);
            }

            (T[] spectrumReal, T[] spectrumImag) = Type1(locations, shiftedReal, shiftedImag, bin + 1, context);
            outputReal[target] = spectrumReal[bin];
            outputImag[target] = spectrumImag[bin];
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Approximates the two-dimensional type-1 transform sum_j value_j exp(-i (k x_j + ℓ y_j)).
    /// Both coordinates lie in [0, 2π). The Gaussian kernel separates across the two axes.
    /// </summary>
    public static (T[,] Real, T[,] Imag) Type1Plane<T>(T[] x, T[] y, T[] real, T[] imag, int frequenciesX, int frequenciesY, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (frequenciesX < 1)
            throw new ArgumentOutOfRangeException(nameof(frequenciesX));
        if (frequenciesY < 1)
            throw new ArgumentOutOfRangeException(nameof(frequenciesY));
        if (x.Length != y.Length || x.Length != real.Length || x.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        int gridX = frequenciesX * 2;
        int gridY = frequenciesY * 2;
        var gridReal = new T[gridX, gridY];
        var gridImag = new T[gridX, gridY];
        T twoPi = N<T>(2 * Math.PI);
        for (int sample = 0; sample < x.Length; sample++)
        {
            if (x[sample] < T.Zero || x[sample] >= twoPi || y[sample] < T.Zero || y[sample] >= twoPi)
                throw new ArgumentOutOfRangeException(nameof(x), "Locations must lie in [0, 2π).");
            SpreadPlane(gridReal, gridImag, x[sample], y[sample], real[sample], imag[sample], gridX, gridY);
        }

        ArbitraryFft<T>.TransformN(gridReal, gridImag, inverse: false, context);
        var outputReal = new T[frequenciesX, frequenciesY];
        var outputImag = new T[frequenciesX, frequenciesY];
        for (int binX = 0; binX < frequenciesX; binX++)
        {
            double scaleX = Correction(binX, gridX);
            for (int binY = 0; binY < frequenciesY; binY++)
            {
                T scale = N<T>(1 / (scaleX * Correction(binY, gridY)));
                outputReal[binX, binY] = gridReal[binX, binY] * scale;
                outputImag[binX, binY] = gridImag[binX, binY] * scale;
            }
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Evaluates sum_{k,ℓ} coefficient_{kℓ} exp(+i (k x + ℓ y)) at nonuniform locations in [0, 2π).
    /// Coefficients are the uniform modes, with the first axis as k and the second as ℓ.
    /// </summary>
    public static (T[] Real, T[] Imag) Type2Plane<T>(T[] x, T[] y, T[,] coefficientReal, T[,] coefficientImag, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length)
            throw new ArgumentException("The two location arrays must have the same length.");
        if (coefficientReal.GetLength(0) != coefficientImag.GetLength(0) || coefficientReal.GetLength(1) != coefficientImag.GetLength(1))
            throw new ArgumentException("Coefficient arrays must have the same shape.");
        int frequenciesX = coefficientReal.GetLength(0);
        int frequenciesY = coefficientReal.GetLength(1);
        if (frequenciesX < 1 || frequenciesY < 1)
            throw new ArgumentOutOfRangeException(nameof(coefficientReal));
        int gridX = frequenciesX * 2;
        int gridY = frequenciesY * 2;
        var gridReal = new T[gridX, gridY];
        var gridImag = new T[gridX, gridY];
        for (int binX = 0; binX < frequenciesX; binX++)
        {
            double scaleX = Correction(binX, gridX);
            for (int binY = 0; binY < frequenciesY; binY++)
            {
                T scale = N<T>(1 / (scaleX * Correction(binY, gridY)));
                gridReal[binX, binY] = coefficientReal[binX, binY] * scale;
                gridImag[binX, binY] = coefficientImag[binX, binY] * scale;
            }
        }

        ArbitraryFft<T>.TransformN(gridReal, gridImag, inverse: true, context);
        T restored = N<T>(gridX * gridY);
        for (int binX = 0; binX < gridX; binX++)
        {
            for (int binY = 0; binY < gridY; binY++)
            {
                gridReal[binX, binY] *= restored;
                gridImag[binX, binY] *= restored;
            }
        }

        var outputReal = new T[x.Length];
        var outputImag = new T[x.Length];
        for (int sample = 0; sample < x.Length; sample++)
        {
            (double real, double imag) = GatherPlane(x[sample], y[sample], gridReal, gridImag);
            outputReal[sample] = N<T>(real);
            outputImag[sample] = N<T>(imag);
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Approximates sum_j value_j exp(-i (ωx x_j + ωy y_j)) for nonuniform locations and nonuniform frequencies.
    /// Frequencies use the same bin units as <see cref="Type1Plane{T}"/>.
    /// </summary>
    public static (T[] Real, T[] Imag) Type3Plane<T>(T[] x, T[] y, T[] real, T[] imag, T[] frequencyX, T[] frequencyY, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != real.Length || x.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        if (frequencyX.Length != frequencyY.Length || frequencyX.Length < 1)
            throw new ArgumentException("The two frequency arrays must have the same positive length.");
        var outputReal = new T[frequencyX.Length];
        var outputImag = new T[frequencyX.Length];
        for (int target = 0; target < frequencyX.Length; target++)
        {
            double omegaX = double.CreateTruncating(frequencyX[target]);
            double omegaY = double.CreateTruncating(frequencyY[target]);
            if (!double.IsFinite(omegaX) || !double.IsFinite(omegaY))
                throw new ArgumentOutOfRangeException(nameof(frequencyX));
            int binX = (int)Math.Round(omegaX);
            int binY = (int)Math.Round(omegaY);
            if (binX < 0 || binY < 0)
                throw new ArgumentOutOfRangeException(nameof(frequencyX), "Frequencies must be non-negative.");
            double fractionX = omegaX - binX;
            double fractionY = omegaY - binY;
            var shiftedReal = new T[x.Length];
            var shiftedImag = new T[x.Length];
            for (int sample = 0; sample < x.Length; sample++)
            {
                double locationX = double.CreateTruncating(x[sample]);
                double locationY = double.CreateTruncating(y[sample]);
                double angle = -(fractionX * locationX + fractionY * locationY);
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                double valueReal = double.CreateTruncating(real[sample]);
                double valueImag = double.CreateTruncating(imag[sample]);
                shiftedReal[sample] = N<T>(valueReal * cosine - valueImag * sine);
                shiftedImag[sample] = N<T>(valueReal * sine + valueImag * cosine);
            }

            (T[,] spectrumReal, T[,] spectrumImag) = Type1Plane(x, y, shiftedReal, shiftedImag, binX + 1, binY + 1, context);
            outputReal[target] = spectrumReal[binX, binY];
            outputImag[target] = spectrumImag[binX, binY];
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Approximates the three-dimensional type-1 transform sum_j value_j exp(-i (k x_j + ℓ y_j + m z_j)).
    /// Coordinates lie in [0, 2π). The Gaussian kernel separates across the three axes.
    /// </summary>
    public static (T[,,] Real, T[,,] Imag) Type1Volume<T>(T[] x, T[] y, T[] z, T[] real, T[] imag, int frequenciesX, int frequenciesY, int frequenciesZ, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (frequenciesX < 1 || frequenciesY < 1 || frequenciesZ < 1)
            throw new ArgumentOutOfRangeException(nameof(frequenciesX));
        if (x.Length != y.Length || x.Length != z.Length || x.Length != real.Length || x.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        int gridX = frequenciesX * 2;
        int gridY = frequenciesY * 2;
        int gridZ = frequenciesZ * 2;
        var gridReal = new T[gridX, gridY, gridZ];
        var gridImag = new T[gridX, gridY, gridZ];
        for (int sample = 0; sample < x.Length; sample++)
            SpreadVolume(gridReal, gridImag, x[sample], y[sample], z[sample], real[sample], imag[sample]);
        ArbitraryFft<T>.TransformN(gridReal, gridImag, inverse: false, context);
        var outputReal = new T[frequenciesX, frequenciesY, frequenciesZ];
        var outputImag = new T[frequenciesX, frequenciesY, frequenciesZ];
        for (int binX = 0; binX < frequenciesX; binX++)
        {
            double scaleX = Correction(binX, gridX);
            for (int binY = 0; binY < frequenciesY; binY++)
            {
                double scaleY = Correction(binY, gridY);
                for (int binZ = 0; binZ < frequenciesZ; binZ++)
                {
                    T scale = N<T>(1 / (scaleX * scaleY * Correction(binZ, gridZ)));
                    outputReal[binX, binY, binZ] = gridReal[binX, binY, binZ] * scale;
                    outputImag[binX, binY, binZ] = gridImag[binX, binY, binZ] * scale;
                }
            }
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Evaluates sum_{k,ℓ,m} coefficient_{kℓm} exp(+i (k x + ℓ y + m z)) at nonuniform locations in [0, 2π).
    /// </summary>
    public static (T[] Real, T[] Imag) Type2Volume<T>(T[] x, T[] y, T[] z, T[,,] coefficientReal, T[,,] coefficientImag, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != z.Length)
            throw new ArgumentException("The location arrays must have the same length.");
        if (coefficientReal.GetLength(0) != coefficientImag.GetLength(0) || coefficientReal.GetLength(1) != coefficientImag.GetLength(1) || coefficientReal.GetLength(2) != coefficientImag.GetLength(2))
            throw new ArgumentException("Coefficient arrays must have the same shape.");
        int frequenciesX = coefficientReal.GetLength(0);
        int frequenciesY = coefficientReal.GetLength(1);
        int frequenciesZ = coefficientReal.GetLength(2);
        if (frequenciesX < 1 || frequenciesY < 1 || frequenciesZ < 1)
            throw new ArgumentOutOfRangeException(nameof(coefficientReal));
        int gridX = frequenciesX * 2;
        int gridY = frequenciesY * 2;
        int gridZ = frequenciesZ * 2;
        var gridReal = new T[gridX, gridY, gridZ];
        var gridImag = new T[gridX, gridY, gridZ];
        for (int binX = 0; binX < frequenciesX; binX++)
        {
            double scaleX = Correction(binX, gridX);
            for (int binY = 0; binY < frequenciesY; binY++)
            {
                double scaleY = Correction(binY, gridY);
                for (int binZ = 0; binZ < frequenciesZ; binZ++)
                {
                    T scale = N<T>(1 / (scaleX * scaleY * Correction(binZ, gridZ)));
                    gridReal[binX, binY, binZ] = coefficientReal[binX, binY, binZ] * scale;
                    gridImag[binX, binY, binZ] = coefficientImag[binX, binY, binZ] * scale;
                }
            }
        }

        ArbitraryFft<T>.TransformN(gridReal, gridImag, inverse: true, context);
        T restored = N<T>(gridX * (double)gridY * gridZ);
        for (int binX = 0; binX < gridX; binX++)
            for (int binY = 0; binY < gridY; binY++)
                for (int binZ = 0; binZ < gridZ; binZ++)
                {
                    gridReal[binX, binY, binZ] *= restored;
                    gridImag[binX, binY, binZ] *= restored;
                }

        var outputReal = new T[x.Length];
        var outputImag = new T[x.Length];
        for (int sample = 0; sample < x.Length; sample++)
        {
            (double real, double imag) = GatherVolume(x[sample], y[sample], z[sample], gridReal, gridImag);
            outputReal[sample] = N<T>(real);
            outputImag[sample] = N<T>(imag);
        }

        return (outputReal, outputImag);
    }

    /// <summary>
    /// Approximates sum_j value_j exp(-i (ωx x_j + ωy y_j + ωz z_j)) for nonuniform locations and frequencies.
    /// Frequencies use the same bin units as <see cref="Type1Volume{T}"/>.
    /// </summary>
    public static (T[] Real, T[] Imag) Type3Volume<T>(T[] x, T[] y, T[] z, T[] real, T[] imag, T[] frequencyX, T[] frequencyY, T[] frequencyZ, ComputingContext? context = null)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        if (x.Length != y.Length || x.Length != z.Length || x.Length != real.Length || x.Length != imag.Length)
            throw new ArgumentException("Locations and values must have the same length.");
        if (frequencyX.Length != frequencyY.Length || frequencyX.Length != frequencyZ.Length || frequencyX.Length < 1)
            throw new ArgumentException("The frequency arrays must have the same positive length.");
        var outputReal = new T[frequencyX.Length];
        var outputImag = new T[frequencyX.Length];
        for (int target = 0; target < frequencyX.Length; target++)
        {
            double omegaX = double.CreateTruncating(frequencyX[target]);
            double omegaY = double.CreateTruncating(frequencyY[target]);
            double omegaZ = double.CreateTruncating(frequencyZ[target]);
            if (!double.IsFinite(omegaX) || !double.IsFinite(omegaY) || !double.IsFinite(omegaZ))
                throw new ArgumentOutOfRangeException(nameof(frequencyX));
            int binX = (int)Math.Round(omegaX);
            int binY = (int)Math.Round(omegaY);
            int binZ = (int)Math.Round(omegaZ);
            if (binX < 0 || binY < 0 || binZ < 0)
                throw new ArgumentOutOfRangeException(nameof(frequencyX), "Frequencies must be non-negative.");
            double fractionX = omegaX - binX;
            double fractionY = omegaY - binY;
            double fractionZ = omegaZ - binZ;
            var shiftedReal = new T[x.Length];
            var shiftedImag = new T[x.Length];
            for (int sample = 0; sample < x.Length; sample++)
            {
                double angle = -(fractionX * double.CreateTruncating(x[sample]) + fractionY * double.CreateTruncating(y[sample]) + fractionZ * double.CreateTruncating(z[sample]));
                double cosine = Math.Cos(angle);
                double sine = Math.Sin(angle);
                double valueReal = double.CreateTruncating(real[sample]);
                double valueImag = double.CreateTruncating(imag[sample]);
                shiftedReal[sample] = N<T>(valueReal * cosine - valueImag * sine);
                shiftedImag[sample] = N<T>(valueReal * sine + valueImag * cosine);
            }

            (T[,,] spectrumReal, T[,,] spectrumImag) = Type1Volume(x, y, z, shiftedReal, shiftedImag, binX + 1, binY + 1, binZ + 1, context);
            outputReal[target] = spectrumReal[binX, binY, binZ];
            outputImag[target] = spectrumImag[binX, binY, binZ];
        }

        return (outputReal, outputImag);
    }

    static void SpreadPlane<T>(T[,] gridReal, T[,] gridImag, T x, T y, T real, T imag, int gridX, int gridY)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        double coordinateX = double.CreateTruncating(x) / (2 * Math.PI) * gridX;
        double coordinateY = double.CreateTruncating(y) / (2 * Math.PI) * gridY;
        int centerX = (int)Math.Floor(coordinateX);
        int centerY = (int)Math.Floor(coordinateY);
        double fractionX = coordinateX - centerX;
        double fractionY = coordinateY - centerY;
        double valueReal = double.CreateTruncating(real);
        double valueImag = double.CreateTruncating(imag);
        for (int offsetX = -Support; offsetX <= Support; offsetX++)
        {
            double weightX = Kernel(offsetX - fractionX);
            int indexX = Mod(centerX + offsetX, gridX);
            for (int offsetY = -Support; offsetY <= Support; offsetY++)
            {
                double weight = weightX * Kernel(offsetY - fractionY);
                int indexY = Mod(centerY + offsetY, gridY);
                gridReal[indexX, indexY] += N<T>(weight * valueReal);
                gridImag[indexX, indexY] += N<T>(weight * valueImag);
            }
        }
    }

    static (double Real, double Imag) Gather<T>(T location, T[] gridReal, T[] gridImag)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int grid = gridReal.Length;
        T twoPi = N<T>(2 * Math.PI);
        if (location < T.Zero || location >= twoPi || !T.IsFinite(location))
            throw new ArgumentOutOfRangeException(nameof(location), "Locations must lie in [0, 2π).");
        double coordinate = double.CreateTruncating(location / twoPi) * grid;
        int center = (int)Math.Floor(coordinate);
        double fraction = coordinate - center;
        double real = 0;
        double imag = 0;
        for (int offset = -Support; offset <= Support; offset++)
        {
            double weight = Kernel(offset - fraction);
            int index = Mod(center + offset, grid);
            real += weight * double.CreateTruncating(gridReal[index]);
            imag += weight * double.CreateTruncating(gridImag[index]);
        }

        return (real, imag);
    }

    static (double Real, double Imag) GatherPlane<T>(T x, T y, T[,] gridReal, T[,] gridImag)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int gridX = gridReal.GetLength(0);
        int gridY = gridReal.GetLength(1);
        T twoPi = N<T>(2 * Math.PI);
        if (x < T.Zero || x >= twoPi || y < T.Zero || y >= twoPi || !T.IsFinite(x) || !T.IsFinite(y))
            throw new ArgumentOutOfRangeException(nameof(x), "Locations must lie in [0, 2π).");
        double coordinateX = double.CreateTruncating(x / twoPi) * gridX;
        double coordinateY = double.CreateTruncating(y / twoPi) * gridY;
        int centerX = (int)Math.Floor(coordinateX);
        int centerY = (int)Math.Floor(coordinateY);
        double fractionX = coordinateX - centerX;
        double fractionY = coordinateY - centerY;
        double real = 0;
        double imag = 0;
        for (int offsetX = -Support; offsetX <= Support; offsetX++)
        {
            double weightX = Kernel(offsetX - fractionX);
            int indexX = Mod(centerX + offsetX, gridX);
            for (int offsetY = -Support; offsetY <= Support; offsetY++)
            {
                double weight = weightX * Kernel(offsetY - fractionY);
                int indexY = Mod(centerY + offsetY, gridY);
                real += weight * double.CreateTruncating(gridReal[indexX, indexY]);
                imag += weight * double.CreateTruncating(gridImag[indexX, indexY]);
            }
        }

        return (real, imag);
    }

    static void SpreadVolume<T>(T[,,] gridReal, T[,,] gridImag, T x, T y, T z, T real, T imag)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int gridX = gridReal.GetLength(0);
        int gridY = gridReal.GetLength(1);
        int gridZ = gridReal.GetLength(2);
        T twoPi = N<T>(2 * Math.PI);
        if (x < T.Zero || x >= twoPi || y < T.Zero || y >= twoPi || z < T.Zero || z >= twoPi || !T.IsFinite(x) || !T.IsFinite(y) || !T.IsFinite(z))
            throw new ArgumentOutOfRangeException(nameof(x), "Locations must lie in [0, 2π).");
        double coordinateX = double.CreateTruncating(x) / (2 * Math.PI) * gridX;
        double coordinateY = double.CreateTruncating(y) / (2 * Math.PI) * gridY;
        double coordinateZ = double.CreateTruncating(z) / (2 * Math.PI) * gridZ;
        int centerX = (int)Math.Floor(coordinateX);
        int centerY = (int)Math.Floor(coordinateY);
        int centerZ = (int)Math.Floor(coordinateZ);
        double fractionX = coordinateX - centerX;
        double fractionY = coordinateY - centerY;
        double fractionZ = coordinateZ - centerZ;
        double valueReal = double.CreateTruncating(real);
        double valueImag = double.CreateTruncating(imag);
        for (int offsetX = -Support; offsetX <= Support; offsetX++)
        {
            double weightX = Kernel(offsetX - fractionX);
            int indexX = Mod(centerX + offsetX, gridX);
            for (int offsetY = -Support; offsetY <= Support; offsetY++)
            {
                double weightY = weightX * Kernel(offsetY - fractionY);
                int indexY = Mod(centerY + offsetY, gridY);
                for (int offsetZ = -Support; offsetZ <= Support; offsetZ++)
                {
                    double weight = weightY * Kernel(offsetZ - fractionZ);
                    int indexZ = Mod(centerZ + offsetZ, gridZ);
                    gridReal[indexX, indexY, indexZ] += N<T>(weight * valueReal);
                    gridImag[indexX, indexY, indexZ] += N<T>(weight * valueImag);
                }
            }
        }
    }

    static (double Real, double Imag) GatherVolume<T>(T x, T y, T z, T[,,] gridReal, T[,,] gridImag)
        where T : unmanaged, IFloatingPointIeee754<T>
    {
        int gridX = gridReal.GetLength(0);
        int gridY = gridReal.GetLength(1);
        int gridZ = gridReal.GetLength(2);
        T twoPi = N<T>(2 * Math.PI);
        if (x < T.Zero || x >= twoPi || y < T.Zero || y >= twoPi || z < T.Zero || z >= twoPi || !T.IsFinite(x) || !T.IsFinite(y) || !T.IsFinite(z))
            throw new ArgumentOutOfRangeException(nameof(x), "Locations must lie in [0, 2π).");
        double coordinateX = double.CreateTruncating(x / twoPi) * gridX;
        double coordinateY = double.CreateTruncating(y / twoPi) * gridY;
        double coordinateZ = double.CreateTruncating(z / twoPi) * gridZ;
        int centerX = (int)Math.Floor(coordinateX);
        int centerY = (int)Math.Floor(coordinateY);
        int centerZ = (int)Math.Floor(coordinateZ);
        double fractionX = coordinateX - centerX;
        double fractionY = coordinateY - centerY;
        double fractionZ = coordinateZ - centerZ;
        double real = 0;
        double imag = 0;
        for (int offsetX = -Support; offsetX <= Support; offsetX++)
        {
            double weightX = Kernel(offsetX - fractionX);
            int indexX = Mod(centerX + offsetX, gridX);
            for (int offsetY = -Support; offsetY <= Support; offsetY++)
            {
                double weightY = weightX * Kernel(offsetY - fractionY);
                int indexY = Mod(centerY + offsetY, gridY);
                for (int offsetZ = -Support; offsetZ <= Support; offsetZ++)
                {
                    double weight = weightY * Kernel(offsetZ - fractionZ);
                    int indexZ = Mod(centerZ + offsetZ, gridZ);
                    real += weight * double.CreateTruncating(gridReal[indexX, indexY, indexZ]);
                    imag += weight * double.CreateTruncating(gridImag[indexX, indexY, indexZ]);
                }
            }
        }

        return (real, imag);
    }

    const double Tau = 0.5;
    const int Support = 6;

    static double Correction(int bin, int grid)
    {
        double sum = 0;
        for (int offset = -Support; offset <= Support; offset++)
            sum += Kernel(offset) * Math.Cos(2 * Math.PI * bin * offset / grid);
        return sum == 0 ? 1 : sum;
    }

    static double Kernel(double delta) => Math.Exp(-delta * delta / (4 * Tau));

    static int Mod(int index, int length)
    {
        index %= length;
        return index < 0 ? index + length : index;
    }

    static TValue N<TValue>(double value) where TValue : INumberBase<TValue> => TValue.CreateTruncating(value);
}

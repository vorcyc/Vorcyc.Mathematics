using System.Numerics;
using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Fourier;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Operations;

/// <summary>Two-dimensional filtering, spectrum shifts, smoothing, wavelets, and filter design helpers.</summary>
public static partial class SignalGap
{
    /// <summary>Shifts the zero-frequency component to the center of the spectrum.</summary>
    /// <typeparam name="T">Element type of the spectrum.</typeparam>
    /// <param name="values">Spectrum to shift in place.</param>
    /// <param name="context">Execution policy for independent swaps. Null uses the ambient context.</param>
    public static void FftShift<T>(T[] values, ComputingContext? context = null)
    {
        int n = values.Length;
        int half = n / 2;
        ComputingContextExecution.ForEach(context, 0, half, i =>
        {
            int j = i + half;
            (values[i], values[j]) = (values[j], values[i]);
        });
    }

    /// <summary>Undoes <see cref="FftShift{T}"/>.</summary>
    /// <typeparam name="T">Element type of the spectrum.</typeparam>
    /// <param name="values">Spectrum to shift in place.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    public static void IfftShift<T>(T[] values, ComputingContext? context = null)
    {
        int n = values.Length;
        if (n % 2 == 0)
        {
            FftShift(values, context);
            return;
        }

        int half = (n + 1) / 2;
        var copy = (T[])values.Clone();
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            values[i] = copy[(i + half) % n];
        });
    }

    /// <summary>Computes the full two-dimensional convolution.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="left">Left image.</param>
    /// <param name="right">Kernel.</param>
    /// <param name="context">Execution policy for independent output rows. Null uses the ambient context.</param>
    /// <returns>Full convolution.</returns>
    public static T[,] Conv2<T>(T[,] left, T[,] right, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = left.GetLength(0) + right.GetLength(0) - 1;
        int cols = left.GetLength(1) + right.GetLength(1) - 1;
        var result = new T[rows, cols];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            for (int col = 0; col < cols; col++)
            {
                T sum = T.Zero;
                for (int i = 0; i < right.GetLength(0); i++)
                {
                    int sourceRow = row - i;
                    if ((uint)sourceRow >= (uint)left.GetLength(0))
                        continue;
                    for (int j = 0; j < right.GetLength(1); j++)
                    {
                        int sourceCol = col - j;
                        if ((uint)sourceCol >= (uint)left.GetLength(1))
                            continue;
                        sum += left[sourceRow, sourceCol] * right[i, j];
                    }
                }

                result[row, col] = sum;
            }
        }, workPerItem: cols);
        return result;
    }

    /// <summary>
    /// Computes the full N-dimensional convolution of two arrays with the same rank.
    /// The rank is 1, 2, 3, or 4. A rank-2 result matches <see cref="Conv2{T}"/>.
    /// </summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="left">First array.</param>
    /// <param name="right">Second array.</param>
    /// <param name="shape">full, same, or valid. same matches the first array. valid keeps only complete overlaps.</param>
    /// <param name="context">Execution policy for independent output positions along the first dimension. Null uses the ambient context.</param>
    /// <returns>Convolution. A full result has length left[d] + right[d] - 1 on dimension d.</returns>
    public static Array ConvN<T>(Array left, Array right, string shape = "full", ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (left is null)
            throw new ArgumentNullException(nameof(left));
        if (right is null)
            throw new ArgumentNullException(nameof(right));
        if (left.Rank != right.Rank || left.Rank < 1 || left.Rank > 4)
            throw new ArgumentException("ConvN requires two arrays with the same rank, from 1 through 4.");

        int rank = left.Rank;
        var leftShape = new int[rank];
        var rightShape = new int[rank];
        var fullShape = new int[rank];
        var outShape = new int[rank];
        var origin = new int[rank];
        string mode = (shape ?? "full").Trim().ToLowerInvariant();
        long outputs = 1;
        long fullCount = 1;
        for (int dimension = 0; dimension < rank; dimension++)
        {
            leftShape[dimension] = left.GetLength(dimension);
            rightShape[dimension] = right.GetLength(dimension);
            if (leftShape[dimension] <= 0 || rightShape[dimension] <= 0)
                throw new ArgumentException("ConvN requires non-empty arrays.");
            fullShape[dimension] = leftShape[dimension] + rightShape[dimension] - 1;
            fullCount *= fullShape[dimension];
            if (mode == "same")
            {
                outShape[dimension] = leftShape[dimension];
                origin[dimension] = (rightShape[dimension] - 1) / 2;
            }
            else if (mode == "valid")
            {
                if (leftShape[dimension] < rightShape[dimension])
                    throw new ArgumentException("Valid convolution requires the first array to be at least as long as the second on every axis.");
                outShape[dimension] = leftShape[dimension] - rightShape[dimension] + 1;
                origin[dimension] = rightShape[dimension] - 1;
            }
            else if (mode == "full")
            {
                outShape[dimension] = fullShape[dimension];
            }
            else
            {
                throw new ArgumentException("ConvN shape must be full, same, or valid.");
            }

            outputs *= outShape[dimension];
        }

        if (fullCount > 4096 && (typeof(T) == typeof(double) || typeof(T) == typeof(float)))
            return ConvNByFft<T>(left, right, leftShape, rightShape, fullShape, outShape, origin, context);

        var result = Array.CreateInstance(typeof(T), outShape);
        int rows = outShape[0];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var index = new int[rank];
            var fullIndex = new int[rank];
            index[0] = row;
            fullIndex[0] = row + origin[0];
            WriteConvSlice<T>(result, left, right, leftShape, rightShape, outShape, origin, index, fullIndex, 1);
        }, workPerItem: Math.Max(1, outputs / rows));
        return result;
    }

    static void WriteConvSlice<T>(Array result, Array left, Array right, int[] leftShape, int[] rightShape, int[] outShape, int[] origin, int[] index, int[] fullIndex, int dimension)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (dimension == outShape.Length)
        {
            result.SetValue(ConvolveAt<T>(left, right, leftShape, rightShape, fullIndex), index);
            return;
        }

        for (int position = 0; position < outShape[dimension]; position++)
        {
            index[dimension] = position;
            fullIndex[dimension] = position + origin[dimension];
            WriteConvSlice<T>(result, left, right, leftShape, rightShape, outShape, origin, index, fullIndex, dimension + 1);
        }
    }

    static Array ConvNByFft<T>(Array left, Array right, int[] leftShape, int[] rightShape, int[] fullShape, int[] outShape, int[] origin, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rank = fullShape.Length;
        var leftRe = Array.CreateInstance(typeof(T), fullShape);
        var leftIm = Array.CreateInstance(typeof(T), fullShape);
        var rightRe = Array.CreateInstance(typeof(T), fullShape);
        var rightIm = Array.CreateInstance(typeof(T), fullShape);
        CopyInto<T>(left, leftRe, leftShape);
        CopyInto<T>(right, rightRe, rightShape);
        TransformPadded(leftRe, leftIm, inverse: false, context);
        TransformPadded(rightRe, rightIm, inverse: false, context);
        long count = 1;
        for (int dimension = 0; dimension < rank; dimension++)
            count *= fullShape[dimension];
        for (long flat = 0; flat < count; flat++)
        {
            var coords = Unflatten(flat, fullShape);
            T aRe = (T)leftRe.GetValue(coords)!;
            T aIm = (T)leftIm.GetValue(coords)!;
            T bRe = (T)rightRe.GetValue(coords)!;
            T bIm = (T)rightIm.GetValue(coords)!;
            leftRe.SetValue(aRe * bRe - aIm * bIm, coords);
            leftIm.SetValue(aRe * bIm + aIm * bRe, coords);
        }

        TransformPadded(leftRe, leftIm, inverse: true, context);
        var result = Array.CreateInstance(typeof(T), outShape);
        var cursor = new int[rank];
        CopyCrop<T>(leftRe, result, outShape, origin, cursor, 0);
        return result;
    }

    static void TransformPadded(Array real, Array imag, bool inverse, ComputingContext? context)
    {
        if (real.GetType().GetElementType() == typeof(double))
            ArbitraryFft<double>.TransformN(real, imag, inverse, context);
        else
            ArbitraryFft<float>.TransformN(real, imag, inverse, context);
    }

    static void CopyInto<T>(Array source, Array destination, int[] shape)
        where T : struct, IFloatingPointIeee754<T>
    {
        var index = new int[shape.Length];
        CopyIntoAt<T>(source, destination, shape, index, 0);
    }

    static void CopyIntoAt<T>(Array source, Array destination, int[] shape, int[] index, int dimension)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (dimension == shape.Length)
        {
            destination.SetValue(source.GetValue(index), index);
            return;
        }

        for (int position = 0; position < shape[dimension]; position++)
        {
            index[dimension] = position;
            CopyIntoAt<T>(source, destination, shape, index, dimension + 1);
        }
    }

    static void CopyCrop<T>(Array full, Array result, int[] outShape, int[] origin, int[] index, int dimension)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (dimension == outShape.Length)
        {
            var fullIndex = new int[outShape.Length];
            for (int axis = 0; axis < outShape.Length; axis++)
                fullIndex[axis] = index[axis] + origin[axis];
            result.SetValue(full.GetValue(fullIndex), index);
            return;
        }

        for (int position = 0; position < outShape[dimension]; position++)
        {
            index[dimension] = position;
            CopyCrop<T>(full, result, outShape, origin, index, dimension + 1);
        }
    }

    static int[] Unflatten(long flat, int[] lengths)
    {
        var coords = new int[lengths.Length];
        for (int axis = lengths.Length - 1; axis >= 0; axis--)
        {
            coords[axis] = (int)(flat % lengths[axis]);
            flat /= lengths[axis];
        }

        return coords;
    }

    static T ConvolveAt<T>(Array left, Array right, int[] leftShape, int[] rightShape, int[] outIndex)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rank = outIndex.Length;
        var kernel = new int[rank];
        var source = new int[rank];
        T sum = T.Zero;
        while (true)
        {
            bool inside = true;
            for (int dimension = 0; dimension < rank; dimension++)
            {
                int sample = outIndex[dimension] - kernel[dimension];
                if ((uint)sample >= (uint)leftShape[dimension])
                {
                    inside = false;
                    break;
                }

                source[dimension] = sample;
            }

            if (inside)
                sum += (T)left.GetValue(source)! * (T)right.GetValue(kernel)!;

            int cursor = rank - 1;
            while (cursor >= 0)
            {
                kernel[cursor]++;
                if (kernel[cursor] < rightShape[cursor])
                    break;
                kernel[cursor] = 0;
                cursor--;
            }

            if (cursor < 0)
                return sum;
        }
    }

    /// <summary>Computes the two-dimensional cross-correlation.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="left">Left image.</param>
    /// <param name="right">Right image.</param>
    /// <param name="context">Execution policy for independent output rows. Null uses the ambient context.</param>
    /// <returns>Full correlation.</returns>
    public static T[,] Xcorr2<T>(T[,] left, T[,] right, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = right.GetLength(0), cols = right.GetLength(1);
        var flipped = new T[rows, cols];
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
                flipped[i, j] = right[rows - 1 - i, cols - 1 - j];
        return Conv2(left, flipped, context);
    }

    /// <summary>Filters an image by correlation with a kernel and returns the same size as the input.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="image">Input image.</param>
    /// <param name="kernel">Filter kernel.</param>
    /// <param name="context">Execution policy for independent output rows. Null uses the ambient context.</param>
    /// <returns>Filtered image, the same size as <paramref name="image"/>.</returns>
    public static T[,] Filter2<T>(T[,] image, T[,] kernel, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var full = Xcorr2(image, kernel, context);
        int rows = image.GetLength(0), cols = image.GetLength(1);
        int rowOffset = kernel.GetLength(0) / 2;
        int colOffset = kernel.GetLength(1) / 2;
        var result = new T[rows, cols];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            for (int col = 0; col < cols; col++)
                result[row, col] = full[row + rowOffset, col + colOffset];
        }, workPerItem: cols);
        return result;
    }

    /// <summary>Builds the discrete Fourier transform matrix.</summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="size">Transform length. The value must be positive.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>DFT matrix with real and imaginary parts stored separately.</returns>
    public static (T[,] Real, T[,] Imag) DftMatrix<T>(int size, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var real = new T[size, size];
        var imag = new T[size, size];
        ComputingContextExecution.ForEach(context, 0, size, k =>
        {
            for (int n = 0; n < size; n++)
            {
                T angle = T.CreateTruncating(-2.0 * Math.PI * k * n / size);
                real[k, n] = T.Cos(angle);
                imag[k, n] = T.Sin(angle);
            }
        }, workPerItem: size);

        return (real, imag);
    }

    /// <summary>Builds the type-II discrete cosine transform matrix.</summary>
    /// <typeparam name="T">Floating-point type of the matrix entries.</typeparam>
    /// <param name="size">Transform length. The value must be positive.</param>
    /// <param name="context">Execution policy for independent rows. Null uses the ambient context.</param>
    /// <returns>DCT matrix.</returns>
    public static T[,] DctMatrix<T>(int size, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var matrix = new T[size, size];
        ComputingContextExecution.ForEach(context, 0, size, k =>
        {
            for (int n = 0; n < size; n++)
                matrix[k, n] = T.Cos(T.CreateTruncating(Math.PI * (n + 0.5) * k / size));
        }, workPerItem: size);
        return matrix;
    }

    /// <summary>Applies a Savitzky-Golay filter of the given polynomial order and window length.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="order">Polynomial order.</param>
    /// <param name="window">Odd window length, greater than the order.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Smoothed samples.</returns>
    public static T[] SavitzkyGolay<T>(T[] samples, int order, int window, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        if (window % 2 == 0 || window <= order)
            throw new ArgumentException("Savitzky-Golay needs an odd window longer than the polynomial order.");
        int half = window / 2;
        var design = new Matrix<T>(window, order + 1);
        for (int row = 0; row < window; row++)
        {
            T x = T.CreateTruncating(row - half);
            T power = T.One;
            for (int column = 0; column <= order; column++)
            {
                design[row, column] = power;
                power *= x;
            }
        }

        var result = new T[samples.Length];
        ComputingContextExecution.ForEach(context, 0, samples.Length, i =>
        {
            var observations = new T[window];
            for (int k = 0; k < window; k++)
            {
                int index = Math.Clamp(i + k - half, 0, samples.Length - 1);
                observations[k] = samples[index];
            }

            var coefficients = design.SolveLeastSquares(observations, context);
            result[i] = coefficients[0];
        }, workPerItem: window * order);
        return result;
    }

    /// <summary>Replaces samples that differ from the local median by more than a multiple of the local median absolute deviation.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="window">Odd window length.</param>
    /// <param name="threshold">Deviation threshold in units of the local scale.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Filtered samples.</returns>
    public static T[] Hampel<T>(T[] samples, int window = 5, T? threshold = null, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        T limit = threshold ?? T.CreateTruncating(3);
        var median = MovingMedian(samples, window, context);
        var mad = MovingMad(samples, window, context);
        var result = (T[])samples.Clone();
        T scale = T.CreateTruncating(1.4826);
        ComputingContextExecution.ForEach(context, 0, samples.Length, i =>
        {
            if (T.Abs(samples[i] - median[i]) > limit * scale * mad[i])
                result[i] = median[i];
        }, workPerItem: window);

        return result;
    }

    /// <summary>Computes the moving median.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="window">Window length.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Median at each sample.</returns>
    public static T[] MovingMedian<T>(T[] samples, int window, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int half = Math.Max(window, 1) / 2;
        var result = new T[samples.Length];
        ComputingContextExecution.ForEach(context, 0, samples.Length, i =>
        {
            result[i] = Median(samples, Math.Max(0, i - half), Math.Min(samples.Length - 1, i + half));
        }, workPerItem: window);
        return result;
    }

    /// <summary>Computes the moving median absolute deviation.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="window">Window length.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Median absolute deviation at each sample.</returns>
    public static T[] MovingMad<T>(T[] samples, int window, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var median = MovingMedian(samples, window, context);
        int half = Math.Max(window, 1) / 2;
        var result = new T[samples.Length];
        ComputingContextExecution.ForEach(context, 0, samples.Length, i =>
        {
            int start = Math.Max(0, i - half);
            int end = Math.Min(samples.Length - 1, i + half);
            var deviation = new T[end - start + 1];
            for (int k = start; k <= end; k++)
                deviation[k - start] = T.Abs(samples[k] - median[i]);
            Array.Sort(deviation);
            result[i] = deviation[deviation.Length / 2];
        }, workPerItem: window);

        return result;
    }

    /// <summary>Generates a Tukey window.</summary>
    /// <param name="length">Window length.</param>
    /// <param name="alpha">Taper fraction. The default is 0.5.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Window coefficients.</returns>
    public static float[] Tukey(int length, double alpha = 0.5, ComputingContext? context = null)
    {
        var window = new float[length];
        if (length == 1)
        {
            window[0] = 1f;
            return window;
        }

        alpha = Math.Clamp(alpha, 0, 1);
        ComputingContextExecution.ForEach(context, 0, length, i =>
        {
            double x = (double)i / (length - 1);
            if (x < alpha / 2)
                window[i] = (float)(0.5 * (1 + Math.Cos(Math.PI * (2 * x / alpha - 1))));
            else if (x > 1 - alpha / 2)
                window[i] = (float)(0.5 * (1 + Math.Cos(Math.PI * (2 * x / alpha - 2 / alpha + 1))));
            else
                window[i] = 1f;
        });

        return window;
    }

    /// <summary>Generates a Nuttall window.</summary>
    /// <param name="length">Window length.</param>
    /// <param name="context">Execution policy for independent samples. Null uses the ambient context.</param>
    /// <returns>Window coefficients.</returns>
    public static float[] Nuttall(int length, ComputingContext? context = null)
    {
        var window = new float[length];
        ComputingContextExecution.ForEach(context, 0, length, i =>
        {
            double x = 2 * Math.PI * i / Math.Max(length - 1, 1);
            window[i] = (float)(0.355768 - 0.487396 * Math.Cos(x) + 0.144232 * Math.Cos(2 * x) - 0.012604 * Math.Cos(3 * x));
        });

        return window;
    }

    /// <summary>Returns wavelet-packet coefficients at every decomposition level.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="levels">Decomposition levels.</param>
    /// <param name="context">Execution policy for independent nodes at one level. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Packet nodes indexed by level and then by node. Level zero contains the input signal.</returns>
    public static T[][][] WaveletPacketLevels<T>(T[] signal, T[] low, T[] high, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[Math.Max(levels, 0) + 1][][];
        var nodes = new T[][] { signal };
        result[0] = [signal];
        for (int level = 0; level < levels; level++)
        {
            var next = new T[nodes.Length * 2][];
            ComputingContextExecution.ForEach(context, 0, nodes.Length, i =>
            {
                next[2 * i] = Downsample(nodes[i], low, context);
                next[2 * i + 1] = Downsample(nodes[i], high, context);
            }, workPerItem: nodes[0].Length);
            nodes = next;
            result[level + 1] = nodes;
        }

        return result;
    }

    /// <summary>Reconstructs a signal from the final-level wavelet-packet nodes.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="nodes">Packet nodes at the final level, in the order returned by <see cref="WaveletPacket{T}"/>.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="context">Execution policy for independent pairs at one level. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] InverseWaveletPacket<T>(T[][] nodes, T[] low, T[] high, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Length == 0)
            return [];
        var current = nodes;
        while (current.Length > 1)
        {
            var next = new T[current.Length / 2][];
            ComputingContextExecution.ForEach(context, 0, next.Length, i =>
            {
                next[i] = UpsampleAdd(current[2 * i], current[2 * i + 1], low, high, context);
            }, workPerItem: current[0].Length);
            current = next;
        }

        return current[0];
    }

    /// <summary>Reconstructs a signal from stationary wavelet coefficients.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="approximation">Approximation coefficients at each level.</param>
    /// <param name="detail">Detail coefficients at each level.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="context">Execution policy for the reconstruction solve. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] InverseStationaryWavelet<T>(T[][] approximation, T[][] detail, T[] low, T[] high, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        ArgumentNullException.ThrowIfNull(approximation);
        ArgumentNullException.ThrowIfNull(detail);
        if (approximation.Length == 0)
            return [];
        var current = approximation[^1];
        for (int level = approximation.Length - 1; level >= 0; level--)
            current = InvertStationaryLevel(approximation[level], detail[level], low, high, 1 << level, context);
        return current;
    }

    /// <summary>Reconstructs an image from one level of two-dimensional wavelet coefficients.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="approximation">Approximation coefficients.</param>
    /// <param name="horizontal">Horizontal detail.</param>
    /// <param name="vertical">Vertical detail.</param>
    /// <param name="diagonal">Diagonal detail.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="context">Execution policy for independent columns and rows. Null uses the ambient context.</param>
    /// <returns>Reconstructed image.</returns>
    public static T[,] InverseWavelet2D<T>(T[,] approximation, T[,] horizontal, T[,] vertical, T[,] diagonal, T[] low, T[] high, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int halfRows = approximation.GetLength(0);
        int halfCols = approximation.GetLength(1);
        var lowColumns = new T[halfRows * 2, halfCols];
        var highColumns = new T[halfRows * 2, halfCols];
        ComputingContextExecution.ForEach(context, 0, halfCols, col =>
        {
            var lowBand = new T[halfRows];
            var highBand = new T[halfRows];
            var verticalBand = new T[halfRows];
            var diagonalBand = new T[halfRows];
            for (int row = 0; row < halfRows; row++)
            {
                lowBand[row] = approximation[row, col];
                highBand[row] = horizontal[row, col];
                verticalBand[row] = vertical[row, col];
                diagonalBand[row] = diagonal[row, col];
            }

            var lowRestored = UpsampleAdd(lowBand, highBand, low, high, context);
            var highRestored = UpsampleAdd(verticalBand, diagonalBand, low, high, context);
            for (int row = 0; row < lowRestored.Length && row < lowColumns.GetLength(0); row++)
            {
                lowColumns[row, col] = lowRestored[row];
                highColumns[row, col] = highRestored[row];
            }
        }, workPerItem: halfRows);

        int rows = lowColumns.GetLength(0);
        var image = new T[rows, halfCols * 2];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var lowBand = new T[halfCols];
            var highBand = new T[halfCols];
            for (int col = 0; col < halfCols; col++)
            {
                lowBand[col] = lowColumns[row, col];
                highBand[col] = highColumns[row, col];
            }

            var restored = UpsampleAdd(lowBand, highBand, low, high, context);
            for (int col = 0; col < restored.Length && col < image.GetLength(1); col++)
                image[row, col] = restored[col];
        }, workPerItem: halfCols);

        return image;
    }

    /// <summary>Decomposes a signal into wavelet-packet coefficients at the requested level.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="levels">Decomposition levels.</param>
    /// <param name="context">Execution policy for independent nodes at one level. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Packet nodes at the final level.</returns>
    public static T[][] WaveletPacket<T>(T[] signal, T[] low, T[] high, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var nodes = new T[][] { signal };
        for (int level = 0; level < levels; level++)
        {
            var next = new T[nodes.Length * 2][];
            ComputingContextExecution.ForEach(context, 0, nodes.Length, i =>
            {
                next[2 * i] = Downsample(nodes[i], low, context);
                next[2 * i + 1] = Downsample(nodes[i], high, context);
            }, workPerItem: nodes[0].Length);
            nodes = next;
        }

        return nodes;
    }

    /// <summary>Computes the stationary wavelet transform.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="signal">Input samples.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="levels">Decomposition levels.</param>
    /// <param name="context">Execution policy for independent samples of one convolution. Null uses the ambient context. Levels stay sequential.</param>
    /// <returns>Approximation and detail coefficients at each level.</returns>
    public static (T[][] Approximation, T[][] Detail) StationaryWavelet<T>(T[] signal, T[] low, T[] high, int levels, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var approximation = new T[levels][];
        var detail = new T[levels][];
        var current = signal;
        for (int level = 0; level < levels; level++)
        {
            int step = 1 << level;
            approximation[level] = ConvolveStep(current, low, step, context);
            detail[level] = ConvolveStep(current, high, step, context);
            current = approximation[level];
        }

        return (approximation, detail);
    }

    /// <summary>Computes one level of the two-dimensional wavelet transform.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="image">Input image.</param>
    /// <param name="low">Low-pass analysis filter.</param>
    /// <param name="high">High-pass analysis filter.</param>
    /// <param name="context">Execution policy for independent rows and columns. Null uses the ambient context.</param>
    /// <returns>Approximation, horizontal detail, vertical detail, and diagonal detail.</returns>
    public static (T[,] Approximation, T[,] Horizontal, T[,] Vertical, T[,] Diagonal) Wavelet2D<T>(T[,] image, T[] low, T[] high, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int rows = image.GetLength(0), cols = image.GetLength(1);
        var lowRows = new T[rows][];
        var highRows = new T[rows][];
        ComputingContextExecution.ForEach(context, 0, rows, row =>
        {
            var line = new T[cols];
            for (int col = 0; col < cols; col++)
                line[col] = image[row, col];
            lowRows[row] = Downsample(line, low, context);
            highRows[row] = Downsample(line, high, context);
        }, workPerItem: cols);

        int halfCols = lowRows[0].Length;
        T[,] Combine(T[][] source, T[] filter)
        {
            var columns = new T[source.Length, halfCols];
            for (int row = 0; row < source.Length; row++)
                for (int col = 0; col < halfCols; col++)
                    columns[row, col] = source[row][col];
            var filtered = new T[halfCols][];
            ComputingContextExecution.ForEach(context, 0, halfCols, col =>
            {
                var line = new T[source.Length];
                for (int row = 0; row < source.Length; row++)
                    line[row] = columns[row, col];
                filtered[col] = Downsample(line, filter, context);
            }, workPerItem: source.Length);

            int halfRows = filtered[0].Length;
            var result = new T[halfRows, halfCols];
            ComputingContextExecution.ForEach(context, 0, halfCols, col =>
            {
                for (int row = 0; row < halfRows; row++)
                    result[row, col] = filtered[col][row];
            }, workPerItem: halfRows);
            return result;
        }

        return (Combine(lowRows, low), Combine(lowRows, high), Combine(highRows, low), Combine(highRows, high));
    }

    /// <summary>Computes continuous wavelet coefficients for a named analytic wavelet.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="scales">Wavelet scales.</param>
    /// <param name="wavelet">Wavelet name: morlet, mexicanhat, paul, dog, or bump.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context.</param>
    /// <param name="parameter">Morlet center frequency, Paul order, or DOG derivative order. Null uses 6, 4, or 2.</param>
    /// <returns>Coefficients indexed as [scale, time].</returns>
    public static T[,] AnalyticCwt<T>(T[] samples, T[] scales, string wavelet = "morlet", ComputingContext? context = null, double? parameter = null)
        where T : struct, IFloatingPointIeee754<T>
        => AnalyticCwtComplex(samples, scales, wavelet, context, parameter).Real;

    /// <summary>Computes complex continuous wavelet coefficients for a named wavelet.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="scales">Wavelet scales.</param>
    /// <param name="wavelet">Wavelet name: morlet, mexicanhat, paul, dog, or bump.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context.</param>
    /// <param name="parameter">Morlet center frequency, Paul order, or DOG derivative order. Null uses 6, 4, or 2.</param>
    /// <returns>Real and imaginary coefficients indexed as [scale, time].</returns>
    public static (T[,] Real, T[,] Imag) AnalyticCwtComplex<T>(T[] samples, T[] scales, string wavelet = "morlet", ComputingContext? context = null, double? parameter = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var spec = ContinuousWavelet.Parse(wavelet, parameter);
        int radius = ContinuousWavelet.Radius(spec);
        var real = new T[scales.Length, samples.Length];
        var imag = new T[scales.Length, samples.Length];
        ComputingContextExecution.ForEach(context, 0, scales.Length, s =>
        {
            T scale = T.Abs(scales[s]) + T.CreateTruncating(1e-12);
            int half = Math.Max(1, int.CreateSaturating(T.CreateTruncating(radius) * scale));
            T norm = T.Sqrt(scale);
            for (int t = 0; t < samples.Length; t++)
            {
                T sumReal = T.Zero, sumImag = T.Zero;
                for (int k = -half; k <= half; k++)
                {
                    int index = t + k;
                    if ((uint)index >= (uint)samples.Length)
                        continue;
                    var value = ContinuousWavelet.Evaluate(double.CreateTruncating(T.CreateTruncating(k) / scale), spec);
                    sumReal += samples[index] * T.CreateTruncating(value.Real);
                    sumImag -= samples[index] * T.CreateTruncating(value.Imag);
                }

                real[s, t] = sumReal / norm;
                imag[s, t] = sumImag / norm;
            }
        }, workPerItem: samples.Length);
        return (real, imag);
    }

    /// <summary>Reconstructs a signal from continuous wavelet coefficients by summing over scales.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="coefficients">Coefficients indexed as [scale, time].</param>
    /// <param name="scales">Scales corresponding to the rows.</param>
    /// <param name="context">Execution policy for independent time samples. Null uses the ambient context.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] InverseCwt<T>(T[,] coefficients, T[] scales, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        return InverseCwt(coefficients, null, scales, context);
    }

    /// <summary>Reconstructs a signal from complex continuous wavelet coefficients with scale weighting.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="real">Real coefficients indexed as [scale, time].</param>
    /// <param name="imag">Imaginary coefficients indexed as [scale, time].</param>
    /// <param name="scales">Scales corresponding to the rows.</param>
    /// <param name="context">Execution policy for independent time samples. Null uses the ambient context.</param>
    /// <returns>Reconstructed samples.</returns>
    public static T[] InverseCwt<T>(T[,] real, T[,]? imag, T[] scales, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int times = real.GetLength(1);
        var signal = new T[times];
        var weights = new T[scales.Length];
        T weightSum = T.Zero;
        for (int s = 0; s < scales.Length; s++)
        {
            T scale = T.Abs(scales[s]) + T.CreateTruncating(1e-12);
            T delta = scales.Length == 1
                ? T.One
                : s == 0
                    ? T.Abs(scales[1] - scales[0])
                    : s == scales.Length - 1
                        ? T.Abs(scales[s] - scales[s - 1])
                        : T.Abs(scales[s + 1] - scales[s - 1]) / T.CreateTruncating(2);
            weights[s] = delta / (scale * T.Sqrt(scale));
            weightSum += weights[s];
        }

        ComputingContextExecution.ForEach(context, 0, times, t =>
        {
            T sum = T.Zero;
            for (int s = 0; s < scales.Length; s++)
                sum += real[s, t] * weights[s];
            signal[t] = weightSum > T.Zero ? sum / weightSum : sum;
        }, workPerItem: scales.Length);

        return signal;
    }

    /// <summary>Computes the discrete Wigner-Ville distribution.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="samples">Input samples.</param>
    /// <param name="context">Execution policy for independent times and the inner transform. Null uses the ambient context.</param>
    /// <returns>Distribution indexed as [time, frequency].</returns>
    public static T[,] WignerVille<T>(T[] samples, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = samples.Length;
        var analytic = AnalyticSignal(samples, context);
        var result = new T[n, n];
        ComputingContextExecution.ForEach(context, 0, n, t =>
        {
            var re = new T[n];
            var im = new T[n];
            for (int tau = 0; tau < n; tau++)
            {
                int left = t + tau - n / 2;
                int right = t - (tau - n / 2);
                if ((uint)left < (uint)n && (uint)right < (uint)n)
                {
                    re[tau] = analytic.Real[left] * analytic.Real[right] + analytic.Imag[left] * analytic.Imag[right];
                    im[tau] = analytic.Imag[left] * analytic.Real[right] - analytic.Real[left] * analytic.Imag[right];
                }
            }

            if (typeof(T) == typeof(float))
            {
                var rf = (float[])(object)re;
                var fi = (float[])(object)im;
                ArbitraryFftFp32.Direct(rf, fi, context);
                for (int f = 0; f < n; f++)
                    result[t, f] = T.CreateTruncating(rf[f]);
            }
            else if (typeof(T) == typeof(double))
            {
                var rd = (double[])(object)re;
                var id = (double[])(object)im;
                ArbitraryFftFp64.Direct(rd, id, context);
                for (int f = 0; f < n; f++)
                    result[t, f] = T.CreateTruncating(rd[f]);
            }
            else
            {
                for (int f = 0; f < n; f++)
                {
                    T sum = T.Zero;
                    for (int tau = 0; tau < n; tau++)
                        sum += re[tau] * T.Cos(T.CreateTruncating(-2.0 * Math.PI * f * tau / n));
                    result[t, f] = sum;
                }
            }
        }, workPerItem: (long)n * n);

        return result;
    }

    /// <summary>Reassigns a spectrogram by moving each bin toward its local center of gravity.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="spectrogram">Magnitude spectrogram indexed as [time, frequency].</param>
    /// <param name="context">Execution policy for independent bins. Null uses the ambient context. Accumulation stays sequential so colliding writes keep their order.</param>
    /// <returns>Reassigned spectrogram.</returns>
    public static T[,] ReassignedSpectrum<T>(T[,] spectrogram, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int times = spectrogram.GetLength(0), freqs = spectrogram.GetLength(1);
        var result = new T[times, freqs];
        var targetTimes = new int[times, freqs];
        var targetFreqs = new int[times, freqs];
        ComputingContextExecution.ForEach(context, 0, times, t =>
        {
            for (int f = 0; f < freqs; f++)
            {
                int targetT = t;
                int targetF = f;
                if (t > 0 && t + 1 < times && spectrogram[t + 1, f] > spectrogram[t - 1, f])
                    targetT = t + 1;
                else if (t > 0 && t + 1 < times && spectrogram[t - 1, f] > spectrogram[t + 1, f])
                    targetT = t - 1;
                if (f > 0 && f + 1 < freqs && spectrogram[t, f + 1] > spectrogram[t, f - 1])
                    targetF = f + 1;
                else if (f > 0 && f + 1 < freqs && spectrogram[t, f - 1] > spectrogram[t, f + 1])
                    targetF = f - 1;
                targetTimes[t, f] = targetT;
                targetFreqs[t, f] = targetF;
            }
        }, workPerItem: freqs);

        for (int t = 0; t < times; t++)
            for (int f = 0; f < freqs; f++)
                result[targetTimes[t, f], targetFreqs[t, f]] += spectrogram[t, f];

        return result;
    }

    /// <summary>Reassigns a complex short-time spectrum by instantaneous frequency and group delay.</summary>
    /// <typeparam name="T">Floating-point type of the spectrum.</typeparam>
    /// <param name="real">Real part of the short-time spectrum, indexed as [time, frequency].</param>
    /// <param name="imag">Imaginary part of the short-time spectrum, indexed as [time, frequency].</param>
    /// <param name="context">Execution policy for independent bins. Null uses the ambient context. Accumulation stays sequential so colliding writes keep their order.</param>
    /// <returns>Reassigned magnitude indexed as [time, frequency].</returns>
    public static T[,] ReassignedSpectrum<T>(T[,] real, T[,] imag, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int times = real.GetLength(0), freqs = real.GetLength(1);
        var result = new T[times, freqs];
        var magnitudes = new T[times, freqs];
        var targetTimes = new int[times, freqs];
        var targetFreqs = new int[times, freqs];
        T twoPi = T.CreateTruncating(2.0 * Math.PI);
        ComputingContextExecution.ForEach(context, 0, times, t =>
        {
            for (int f = 0; f < freqs; f++)
            {
                magnitudes[t, f] = T.Sqrt(real[t, f] * real[t, f] + imag[t, f] * imag[t, f]);
                int targetT = t;
                int targetF = f;
                if (t > 0 && t + 1 < times)
                {
                    T crossReal = real[t + 1, f] * real[t - 1, f] + imag[t + 1, f] * imag[t - 1, f];
                    T crossImag = imag[t + 1, f] * real[t - 1, f] - real[t + 1, f] * imag[t - 1, f];
                    T advance = T.Atan2(crossImag, crossReal);
                    T expected = twoPi * T.CreateTruncating(f) / T.CreateTruncating(Math.Max(freqs, 1)) * T.CreateTruncating(2);
                    T correction = advance - expected;
                    while (correction > T.Pi)
                        correction -= twoPi;
                    while (correction < -T.Pi)
                        correction += twoPi;
                    targetF = Math.Clamp(f + int.CreateSaturating(T.Round(correction / twoPi * T.CreateTruncating(freqs))), 0, freqs - 1);
                }

                if (f > 0 && f + 1 < freqs)
                {
                    T crossReal = real[t, f + 1] * real[t, f] + imag[t, f + 1] * imag[t, f];
                    T crossImag = imag[t, f + 1] * real[t, f] - real[t, f + 1] * imag[t, f];
                    T delay = T.Atan2(crossImag, crossReal);
                    targetT = Math.Clamp(t - int.CreateSaturating(T.Round(delay / twoPi * T.CreateTruncating(times))), 0, times - 1);
                }

                targetTimes[t, f] = targetT;
                targetFreqs[t, f] = targetF;
            }
        }, workPerItem: freqs);

        for (int t = 0; t < times; t++)
            for (int f = 0; f < freqs; f++)
                result[targetTimes[t, f], targetFreqs[t, f]] += magnitudes[t, f];

        return result;
    }

    /// <summary>Squeezes continuous wavelet coefficients onto frequency bins.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="coefficients">Coefficients indexed as [scale, time].</param>
    /// <param name="scales">Scales corresponding to the rows.</param>
    /// <param name="bins">Number of frequency bins.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context.</param>
    /// <returns>Synchrosqueezed transform indexed as [frequency, time].</returns>
    public static T[,] Synchrosqueeze<T>(T[,] coefficients, T[] scales, int bins, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int scalesCount = coefficients.GetLength(0);
        int times = coefficients.GetLength(1);
        var imag = new T[scalesCount, times];
        ComputingContextExecution.ForEach(context, 0, scalesCount, s =>
        {
            var row = new T[times];
            for (int t = 0; t < times; t++)
                row[t] = coefficients[s, t];
            var analytic = AnalyticSignal(row, context);
            for (int t = 0; t < times; t++)
                imag[s, t] = analytic.Imag[t];
        }, workPerItem: (long)times * times);

        return Synchrosqueeze(coefficients, imag, scales, bins, context);
    }

    /// <summary>Squeezes complex continuous wavelet coefficients onto instantaneous-frequency bins.</summary>
    /// <typeparam name="T">Floating-point type of the samples.</typeparam>
    /// <param name="real">Real coefficients indexed as [scale, time].</param>
    /// <param name="imag">Imaginary coefficients indexed as [scale, time].</param>
    /// <param name="scales">Scales corresponding to the rows.</param>
    /// <param name="bins">Number of frequency bins.</param>
    /// <param name="context">Execution policy for independent scales. Null uses the ambient context. Scale contributions are added in scale order.</param>
    /// <returns>Synchrosqueezed transform indexed as [frequency, time].</returns>
    public static T[,] Synchrosqueeze<T>(T[,] real, T[,] imag, T[] scales, int bins, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int times = real.GetLength(1);
        var result = new T[bins, times];
        var partial = new T[scales.Length][,];
        T twoPi = T.CreateTruncating(2.0 * Math.PI);
        ComputingContextExecution.ForEach(context, 0, scales.Length, s =>
        {
            var local = new T[bins, times];
            for (int t = 0; t < times; t++)
            {
                int previous = Math.Max(t - 1, 0);
                T crossReal = real[s, t] * real[s, previous] + imag[s, t] * imag[s, previous];
                T crossImag = imag[s, t] * real[s, previous] - real[s, t] * imag[s, previous];
                T frequency = T.Abs(T.Atan2(crossImag, crossReal)) / twoPi;
                int bin = Math.Clamp(int.CreateSaturating(frequency * T.CreateTruncating(2) * T.CreateTruncating(bins - 1)), 0, bins - 1);
                T magnitude = T.Sqrt(real[s, t] * real[s, t] + imag[s, t] * imag[s, t]);
                local[bin, t] += magnitude / T.Sqrt(T.Abs(scales[s]) + T.CreateTruncating(1e-12));
            }

            partial[s] = local;
        }, workPerItem: times);

        for (int s = 0; s < scales.Length; s++)
        {
            var local = partial[s];
            for (int bin = 0; bin < bins; bin++)
                for (int t = 0; t < times; t++)
                    result[bin, t] += local[bin, t];
        }

        return result;
    }

    /// <summary>Returns the analog Bessel prototype poles for the given order. Frequencies are in radians per second.</summary>
    /// <param name="order">Filter order. The value must be at least 1.</param>
    /// <returns>Analog poles.</returns>
    public static System.Numerics.Complex[] AnalogBesselPrototype(int order)
    {
        var poles = Filters.Bessel.PrototypeBessel.Poles<double>(order);
        var result = new System.Numerics.Complex[poles.Length];
        for (int i = 0; i < poles.Length; i++)
            result[i] = new System.Numerics.Complex(poles[i].Real, poles[i].Imaginary);
        return result;
    }

    /// <summary>Designs a linear-phase FIR filter by least squares.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="order">Filter order. The length of the result is order + 1.</param>
    /// <param name="frequencies">Band edges in cycles per sample, between 0 and 0.5.</param>
    /// <param name="amplitudes">Desired amplitudes at the band edges.</param>
    /// <param name="context">Execution policy for independent design rows and the least-squares solve. Null uses the ambient context.</param>
    /// <returns>Filter coefficients.</returns>
    public static T[] LeastSquaresFir<T>(int order, T[] frequencies, T[] amplitudes, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        int length = order + 1;
        int half = length / 2;
        int unknowns = length % 2 == 0 ? half : half + 1;
        int samples = Math.Max(length * 4, 32);
        var design = new Matrix<T>(samples, unknowns);
        var desired = new T[samples];
        ComputingContextExecution.ForEach(context, 0, samples, row =>
        {
            T frequency = T.CreateTruncating(0.5) * T.CreateTruncating(row) / T.CreateTruncating(samples - 1);
            desired[row] = Desired(frequency, frequencies, amplitudes);
            T omega = T.CreateTruncating(2.0 * Math.PI) * frequency;
            if (length % 2 == 1)
            {
                design[row, 0] = T.One;
                for (int column = 1; column < unknowns; column++)
                    design[row, column] = T.CreateTruncating(2) * T.Cos(omega * T.CreateTruncating(column));
            }
            else
            {
                for (int column = 0; column < unknowns; column++)
                    design[row, column] = T.CreateTruncating(2) * T.Cos(omega * (T.CreateTruncating(column) + T.CreateTruncating(0.5)));
            }
        }, workPerItem: unknowns);

        var unique = design.SolveLeastSquaresSvd(desired, context: context);
        var coefficients = new T[length];
        if (length % 2 == 1)
        {
            coefficients[half] = unique[0];
            for (int column = 1; column < unknowns; column++)
            {
                coefficients[half - column] = unique[column];
                coefficients[half + column] = unique[column];
            }
        }
        else
        {
            for (int column = 0; column < unknowns; column++)
            {
                coefficients[half - 1 - column] = unique[column];
                coefficients[half + column] = unique[column];
            }
        }

        return coefficients;
    }

    /// <summary>Designs a least-squares FIR filter and scales it so the passband peak does not exceed the requested bound.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="order">Filter order.</param>
    /// <param name="frequencies">Band edges in cycles per sample.</param>
    /// <param name="amplitudes">Desired amplitudes at the band edges.</param>
    /// <param name="peak">Largest allowed passband magnitude.</param>
    /// <param name="context">Execution policy for independent frequency samples. Null uses the ambient context. The projection iteration stays sequential.</param>
    /// <returns>Filter coefficients.</returns>
    public static T[] ConstrainedLeastSquaresFir<T>(int order, T[] frequencies, T[] amplitudes, T peak, ComputingContext? context = null)
        where T : struct, IFloatingPointIeee754<T>
    {
        var coefficients = LeastSquaresFir(order, frequencies, amplitudes, context);
        T passLimit = T.Zero;
        foreach (T amplitude in amplitudes)
            passLimit = T.Max(passLimit, T.Abs(amplitude));
        T passFloor = passLimit * T.CreateTruncating(0.5);
        for (int iteration = 0; iteration < 40; iteration++)
        {
            int worst = -1;
            T worstExcess = T.Zero;
            T worstAmplitude = T.Zero;
            var excesses = new T[129];
            var responses = new T[129];
            var active = new bool[129];
            ComputingContextExecution.ForEach(context, 0, 129, sample =>
            {
                T frequency = T.CreateTruncating(0.5) * T.CreateTruncating(sample) / T.CreateTruncating(128);
                T desired = Desired(frequency, frequencies, amplitudes);
                if (T.Abs(desired) < passFloor)
                    return;
                T amplitude = AmplitudeResponse(coefficients, frequency, order);
                active[sample] = true;
                responses[sample] = amplitude;
                excesses[sample] = T.Abs(amplitude) - peak;
            }, workPerItem: coefficients.Length);

            for (int sample = 0; sample <= 128; sample++)
            {
                if (!active[sample])
                    continue;
                if (excesses[sample] > worstExcess)
                {
                    worstExcess = excesses[sample];
                    worst = sample;
                    worstAmplitude = responses[sample];
                }
            }

            if (worst < 0)
                break;

            T frequencyWorst = T.CreateTruncating(0.5) * T.CreateTruncating(worst) / T.CreateTruncating(128);
            T omega = T.CreateTruncating(2.0 * Math.PI) * frequencyWorst;
            var basis = new T[coefficients.Length];
            T norm = T.Zero;
            for (int i = 0; i < coefficients.Length; i++)
            {
                basis[i] = T.Cos(omega * T.CreateTruncating(i - order / 2.0));
                norm += basis[i] * basis[i];
            }

            if (norm <= T.Epsilon)
                break;
            T target = worstAmplitude < T.Zero ? -peak : peak;
            T current = T.Zero;
            for (int i = 0; i < coefficients.Length; i++)
                current += coefficients[i] * basis[i];
            T step = (current - target) / norm;
            for (int i = 0; i < coefficients.Length; i++)
                coefficients[i] -= step * basis[i];
            for (int i = 0; i < coefficients.Length / 2; i++)
            {
                T average = (coefficients[i] + coefficients[coefficients.Length - 1 - i]) / T.CreateTruncating(2);
                coefficients[i] = average;
                coefficients[coefficients.Length - 1 - i] = average;
            }
        }

        return coefficients;
    }

    static T AmplitudeResponse<T>(T[] coefficients, T frequency, int order)
        where T : struct, IFloatingPointIeee754<T>
    {
        T omega = T.CreateTruncating(2.0 * Math.PI) * frequency;
        T sum = T.Zero;
        for (int i = 0; i < coefficients.Length; i++)
            sum += coefficients[i] * T.Cos(omega * T.CreateTruncating(i - order / 2.0));
        return sum;
    }

    /// <summary>Estimates the Kaiser window order for the given attenuation and transition width.</summary>
    /// <param name="attenuation">Stopband attenuation in decibels.</param>
    /// <param name="transitionWidth">Transition width in cycles per sample.</param>
    /// <returns>Estimated filter order.</returns>
    public static int KaiserOrder(double attenuation, double transitionWidth)
    {
        if (transitionWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(transitionWidth));
        double order = (attenuation - 8.0) / (2.285 * 2.0 * Math.PI * transitionWidth);
        return Math.Max(1, (int)Math.Ceiling(order));
    }

    /// <summary>Scales numerator coefficients so the largest magnitude between two normalized frequencies is one.</summary>
    /// <param name="numerator">Numerator coefficients.</param>
    /// <param name="denominator">Denominator coefficients.</param>
    /// <param name="low">Lower normalized frequency in cycles per sample.</param>
    /// <param name="high">Upper normalized frequency in cycles per sample.</param>
    /// <param name="context">Execution policy for independent frequency samples. Null uses the ambient context.</param>
    /// <returns>Scaled numerator coefficients.</returns>
    public static float[] NormalizePassbandPeak(float[] numerator, float[] denominator, float low, float high, ComputingContext? context = null)
    {
        var magnitudes = new float[129];
        ComputingContextExecution.ForEach(context, 0, 129, sample =>
        {
            float frequency = low + (high - low) * sample / 128f;
            magnitudes[sample] = Magnitude(numerator, denominator, frequency);
        }, workPerItem: numerator.Length + denominator.Length);

        float peak = 0f;
        for (int sample = 0; sample <= 128; sample++)
            peak = Math.Max(peak, magnitudes[sample]);

        var scaled = (float[])numerator.Clone();
        if (peak > 0f)
        {
            for (int i = 0; i < scaled.Length; i++)
                scaled[i] /= peak;
        }

        return scaled;
    }

    /// <summary>Converts a prediction polynomial to reflection coefficients.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="polynomial">Prediction polynomial, with leading coefficient 1.</param>
    /// <returns>Reflection coefficients.</returns>
    public static T[] PolynomialToReflection<T>(T[] polynomial)
        where T : struct, IFloatingPointIeee754<T>
    {
        int order = polynomial.Length - 1;
        var current = (T[])polynomial.Clone();
        var reflection = new T[order];
        for (int stage = order; stage >= 1; stage--)
        {
            reflection[stage - 1] = current[stage];
            T factor = T.One - reflection[stage - 1] * reflection[stage - 1];
            if (factor == T.Zero)
                break;
            var next = new T[stage];
            next[0] = T.One;
            for (int i = 1; i < stage; i++)
                next[i] = (current[i] - reflection[stage - 1] * current[stage - i]) / factor;
            current = next;
        }

        return reflection;
    }

    /// <summary>Converts reflection coefficients to a prediction polynomial.</summary>
    /// <typeparam name="T">Floating-point type of the coefficients.</typeparam>
    /// <param name="reflection">Reflection coefficients.</param>
    /// <returns>Prediction polynomial, with leading coefficient 1.</returns>
    public static T[] ReflectionToPolynomial<T>(T[] reflection)
        where T : struct, IFloatingPointIeee754<T>
    {
        var polynomial = new T[] { T.One };
        for (int stage = 0; stage < reflection.Length; stage++)
        {
            var next = new T[polynomial.Length + 1];
            next[0] = T.One;
            for (int i = 1; i < polynomial.Length; i++)
                next[i] = polynomial[i] + reflection[stage] * polynomial[polynomial.Length - i];
            next[^1] = reflection[stage];
            polynomial = next;
        }

        return polynomial;
    }

    static T Median<T>(T[] samples, int start, int end) where T : struct, IFloatingPointIeee754<T>
    {
        var window = new T[end - start + 1];
        Array.Copy(samples, start, window, 0, window.Length);
        Array.Sort(window);
        return window[window.Length / 2];
    }

    static T[] Downsample<T>(T[] signal, T[] filter, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        int length = Math.Max(1, (signal.Length + 1) / 2);
        var result = new T[length];
        ComputingContextExecution.ForEach(context, 0, length, i =>
        {
            T sum = T.Zero;
            for (int k = 0; k < filter.Length; k++)
            {
                int index = 2 * i + k;
                if ((uint)index < (uint)signal.Length)
                    sum += signal[index] * filter[k];
            }

            result[i] = sum;
        }, workPerItem: filter.Length);

        return result;
    }

    static T[] ConvolveStep<T>(T[] signal, T[] filter, int step, ComputingContext? context) where T : struct, IFloatingPointIeee754<T>
    {
        var result = new T[signal.Length];
        ComputingContextExecution.ForEach(context, 0, signal.Length, i =>
        {
            T sum = T.Zero;
            for (int k = 0; k < filter.Length; k++)
            {
                int index = i + k * step;
                if ((uint)index < (uint)signal.Length)
                    sum += signal[index] * filter[k];
            }

            result[i] = sum;
        }, workPerItem: filter.Length);

        return result;
    }

    static T[] InvertStationaryLevel<T>(T[] approximation, T[] detail, T[] low, T[] high, int step, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = approximation.Length;
        var design = new Matrix<T>(2 * n, n);
        var target = new T[2 * n];
        ComputingContextExecution.ForEach(context, 0, n, i =>
        {
            target[i] = approximation[i];
            target[n + i] = detail[i];
            for (int k = 0; k < low.Length; k++)
            {
                int index = i + k * step;
                if ((uint)index < (uint)n)
                    design[i, index] += low[k];
            }

            for (int k = 0; k < high.Length; k++)
            {
                int index = i + k * step;
                if ((uint)index < (uint)n)
                    design[n + i, index] += high[k];
            }
        }, workPerItem: low.Length + high.Length);

        return design.SolveLeastSquaresSvd(target, context: context);
    }

    static T[] Reverse<T>(T[] filter)
    {
        var reversed = (T[])filter.Clone();
        Array.Reverse(reversed);
        return reversed;
    }

    static T[] UpsampleAdd<T>(T[] lowBand, T[] highBand, T[] low, T[] high, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int length = Math.Max(lowBand.Length, highBand.Length) * 2;
        var result = new T[length];
        var lowPart = new T[length];
        var highPart = new T[length];
        ComputingContextExecution.ForEach(context, 0, length, index =>
        {
            T sum = T.Zero;
            for (int i = 0; i < lowBand.Length; i++)
            {
                int offset = index - 2 * i;
                if ((uint)offset < (uint)low.Length)
                    sum += lowBand[i] * low[offset];
            }

            lowPart[index] = sum;
        }, workPerItem: lowBand.Length);

        ComputingContextExecution.ForEach(context, 0, length, index =>
        {
            T sum = T.Zero;
            for (int i = 0; i < highBand.Length; i++)
            {
                int offset = index - 2 * i;
                if ((uint)offset < (uint)high.Length)
                    sum += highBand[i] * high[offset];
            }

            highPart[index] = sum;
        }, workPerItem: highBand.Length);

        for (int index = 0; index < length; index++)
            result[index] = lowPart[index] + highPart[index];
        return result;
    }

    static (T[] Real, T[] Imag) AnalyticSignal<T>(T[] samples, ComputingContext? context)
        where T : struct, IFloatingPointIeee754<T>
    {
        int n = samples.Length;
        var spectrumReal = new T[n];
        var spectrumImag = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, k =>
        {
            T sumReal = T.Zero, sumImag = T.Zero;
            for (int t = 0; t < n; t++)
            {
                T angle = T.CreateTruncating(-2.0 * Math.PI * k * t / Math.Max(n, 1));
                sumReal += samples[t] * T.Cos(angle);
                sumImag += samples[t] * T.Sin(angle);
            }

            spectrumReal[k] = sumReal;
            spectrumImag[k] = sumImag;
        }, workPerItem: n);

        if (n > 0)
        {
            int lastPositive = (n - 1) / 2;
            for (int k = 1; k <= lastPositive; k++)
            {
                spectrumReal[k] *= T.CreateTruncating(2);
                spectrumImag[k] *= T.CreateTruncating(2);
            }

            int firstNegative = n % 2 == 0 ? n / 2 + 1 : lastPositive + 1;
            for (int k = firstNegative; k < n; k++)
            {
                spectrumReal[k] = T.Zero;
                spectrumImag[k] = T.Zero;
            }
        }

        var real = new T[n];
        var imag = new T[n];
        ComputingContextExecution.ForEach(context, 0, n, t =>
        {
            T sumReal = T.Zero, sumImag = T.Zero;
            for (int k = 0; k < n; k++)
            {
                T angle = T.CreateTruncating(2.0 * Math.PI * k * t / Math.Max(n, 1));
                sumReal += spectrumReal[k] * T.Cos(angle) - spectrumImag[k] * T.Sin(angle);
                sumImag += spectrumReal[k] * T.Sin(angle) + spectrumImag[k] * T.Cos(angle);
            }

            real[t] = sumReal / T.CreateTruncating(Math.Max(n, 1));
            imag[t] = sumImag / T.CreateTruncating(Math.Max(n, 1));
        }, workPerItem: n);

        return (real, imag);
    }

    static T WaveletValue<T>(T x, string wavelet) where T : struct, IFloatingPointIeee754<T>
    {
        T square = x * x;
        return wavelet.ToLowerInvariant() switch
        {
            "mexicanhat" or "mexh" => (T.One - square) * T.Exp(-square / T.CreateTruncating(2)),
            "paul" => T.Exp(-T.Abs(x)) * T.Cos(T.CreateTruncating(4) * x),
            "dog" => -x * T.Exp(-square / T.CreateTruncating(2)),
            _ => T.Exp(-square / T.CreateTruncating(2)) * T.Cos(T.CreateTruncating(6) * x),
        };
    }

    static T Desired<T>(T frequency, T[] frequencies, T[] amplitudes) where T : struct, IFloatingPointIeee754<T>
    {
        if (frequencies.Length == 0)
            return T.Zero;
        for (int i = 0; i + 1 < frequencies.Length; i += 2)
        {
            if (frequency >= frequencies[i] && frequency <= frequencies[Math.Min(i + 1, frequencies.Length - 1)])
            {
                T left = amplitudes[Math.Min(i, amplitudes.Length - 1)];
                T right = amplitudes[Math.Min(i + 1, amplitudes.Length - 1)];
                T span = frequencies[Math.Min(i + 1, frequencies.Length - 1)] - frequencies[i];
                T weight = span == T.Zero ? T.Zero : (frequency - frequencies[i]) / span;
                return left + weight * (right - left);
            }
        }

        return T.Zero;
    }

    static float Magnitude(float[] numerator, float[] denominator, float frequency)
    {
        float omega = 2f * MathF.PI * frequency;
        float nr = 0f, ni = 0f, dr = 0f, di = 0f;
        for (int i = 0; i < numerator.Length; i++)
        {
            nr += numerator[i] * MathF.Cos(omega * i);
            ni -= numerator[i] * MathF.Sin(omega * i);
        }

        for (int i = 0; i < denominator.Length; i++)
        {
            dr += denominator[i] * MathF.Cos(omega * i);
            di -= denominator[i] * MathF.Sin(omega * i);
        }

        float den = dr * dr + di * di;
        if (den <= 0f)
            return 0f;
        float real = (nr * dr + ni * di) / den;
        float imag = (ni * dr - nr * di) / den;
        return MathF.Sqrt(real * real + imag * imag);
    }
}

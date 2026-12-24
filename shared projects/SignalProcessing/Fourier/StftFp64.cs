using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Signals;
using Vorcyc.Mathematics.SignalProcessing.Windowing;

namespace Vorcyc.Mathematics.SignalProcessing.Fourier
{
    /// <summary>
    /// Represents Short-Time Fourier Transform.
    /// </summary>
    public class StftFp64
    {
        /// <summary>
        /// Gets FFT size.
        /// </summary>
        public int Size => _fftSize;
        private readonly int _fftSize;

        /// <summary>
        /// Internal FFT transformer.
        /// </summary>
        private readonly RealFftFp64 _fft;

        /// <summary>
        /// Overlap size (number of samples).
        /// </summary>
        private readonly int _hopSize;

        /// <summary>
        /// Window size (number of samples).
        /// </summary>
        private readonly int _windowSize;

        /// <summary>
        /// Window type.
        /// </summary>
        private readonly WindowType _window;

        /// <summary>
        /// Pre-computed samples of the window function.
        /// </summary>
        private readonly double[] _windowSamples;

        /// <summary>
        /// Constructs STFT transformer.
        /// </summary>
        /// <param name="windowSize">Size of analysis window</param>
        /// <param name="hopSize">Hop (overlap) size</param>
        /// <param name="window">Type of the window function to apply</param>
        /// <param name="fftSize">Size of FFT</param>
        public StftFp64(int windowSize = 1024, int hopSize = 256, WindowType window = WindowType.Hann, int fftSize = 0)
        {
            _fftSize = FftSize.AtLeast(fftSize, windowSize);
            _fft = new RealFftFp64(_fftSize);

            _hopSize = hopSize;
            _windowSize = windowSize;
            _window = window;
            _windowSamples = WindowBuilder64.OfType(_window, _windowSize);
        }

        /// <summary>
        /// Does STFT of an <paramref name="input"/>.
        /// Returns list of computed spectra (real and imaginary parts) in time.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="context">Execution context driving Normal/SIMD/Parallel dispatch (optional)</param>
        public List<(double[], double[])> Direct(double[] input, ComputingContext? context = null)
            => Direct(input.AsSpan(), context);

        /// <summary>
        /// Does STFT of sample data.
        /// </summary>
        public List<(double[], double[])> Direct(ReadOnlySpan<double> input, ComputingContext? context = null)
        {
            var len = input.Length >= _windowSize ? (input.Length - _windowSize) / _hopSize + 1 : 0;

            var stft = new List<(double[], double[])>(len + 1);

            for (var i = 0; i < len; i++)
            {
                stft.Add((new double[_fftSize], new double[_fftSize]));
            }

            bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, len, _fftSize);
            var frameFft = frameParallel ? NestedFrameFftContext(context) : context;

            // stft:

            if (frameParallel)
            {
                // Frame-level parallelism: each frame writes its own pre-allocated (re, im)
                // slot, so writes never overlap. One RealFftFp64 + scratch buffer per worker keeps
                // the internal FFT buffers thread-safe. Frame FFT uses SIMD when outer is Parallel.
                var inputArray = input.ToArray();
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                using var bufLocal = new ThreadLocal<double[]>(() => new double[_fftSize]);

                ComputingContextExecution.ForEach(context, 0, len, i =>
                {
                    var buf = bufLocal.Value!;
                    CopyFrame(inputArray, i * _hopSize, _windowSize, buf);
                    buf.ApplyWindow(_windowSamples);
                    var (re, im) = stft[i];
                    fftLocal.Value!.Direct(buf, re, im, frameFft);
                }, workPerItem: _fftSize);
            }
            else
            {
                var windowedBuffer = new double[_fftSize];
                var pos = 0;
                for (var i = 0; i < len; pos += _hopSize, i++)
                {
                    CopyFrame(input, pos, _windowSize, windowedBuffer);
                    windowedBuffer.ApplyWindow(_windowSamples);
                    var (re, im) = stft[i];
                    _fft.Direct(windowedBuffer, re, im, frameFft);
                }
            }

            // last (incomplete) frame (always serial):

            stft.Add((new double[_fftSize], new double[_fftSize]));

            var lastBuffer = new double[_fftSize];
            var lastPos = len * _hopSize;
            CopyFrame(input, lastPos, input.Length - lastPos, lastBuffer);
            lastBuffer.ApplyWindow(_windowSamples);

            var (lre, lim) = stft.Last();

            _fft.Direct(lastBuffer, lre, lim, context);

            return stft;
        }

        /// <summary>
        /// Does STFT of a <paramref name="signal"/>.
        /// Returns list of computed spectra (real and imaginary parts) in time.
        /// </summary>
        /// <param name="signal">Input signal</param>
        public List<(double[], double[])> Direct(SignalFp64 signal, ComputingContext? context = null)
            => Direct(signal.Samples, context);

        /// <summary>
        /// Does Inverse STFT from list of spectra <paramref name="stft"/>.
        /// </summary>
        /// <param name="stft">List of spectra (real and imaginary parts)</param>
        /// <param name="perfectReconstruction">Perfect reconstruction mode</param>
        public double[] Inverse(List<(double[], double[])> stft, bool perfectReconstruction = true, ComputingContext? context = null)
        {
            var spectraCount = stft.Count;
            var output = new double[spectraCount * _hopSize + _fftSize];

            double gain;

            if (perfectReconstruction)
            {
                Guard.AgainstExceedance(_hopSize, _windowSize, "Hop size for perfect reconstruction", "window size");

                gain = 1 / _windowSize;
            }
            // simpler reconstruction of the signal
            // (with insignificant discrepancies in the beginning and in the end)
            else
            {
                gain = 1 / (_fftSize * _windowSamples.Select(w => w * w).Sum() / _hopSize);
            }

            // Two-phase: parallel per-frame IFFT into disjoint buffers, then serial overlap-add
            // (the overlap-add writes into shared, overlapping output regions so it stays serial).
            if (ComputingContextExecution.UseParallelIndexed(context, spectraCount, _fftSize))
            {
                var frameBufs = new double[spectraCount][];
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                var frameFft = NestedFrameFftContext(context);

                ComputingContextExecution.ForEach(context, 0, spectraCount, i =>
                {
                    var (re, im) = stft[i];
                    var b = new double[_fftSize];
                    fftLocal.Value!.Inverse(re, im, b, frameFft);
                    frameBufs[i] = b;
                }, workPerItem: _fftSize);

                var p = 0;
                for (var i = 0; i < spectraCount; i++)
                {
                    var b = frameBufs[i];
                    for (var j = 0; j < _windowSize; j++)
                    {
                        output[p + j] += b[j] * _windowSamples[j];
                    }
                    for (var j = 0; j < _hopSize; j++)
                    {
                        output[p + j] *= gain;
                    }
                    p += _hopSize;
                }

                return InverseFinalize(output, gain, perfectReconstruction, spectraCount * _hopSize);
            }

            var buf = new double[_fftSize];

            var pos = 0;

            for (var i = 0; i < spectraCount; i++)
            {
                var (re, im) = stft[i];

                _fft.Inverse(re, im, buf, context);

                // windowing and reconstruction

                for (var j = 0; j < _windowSize; j++)
                {
                    output[pos + j] += buf[j] * _windowSamples[j];
                }

                for (var j = 0; j < _hopSize; j++)
                {
                    output[pos + j] *= gain;
                }

                pos += _hopSize;
            }

            return InverseFinalize(output, gain, perfectReconstruction, pos);
        }

        /// <summary>
        /// Applies the trailing-frame gain and (optionally) the perfect-reconstruction
        /// window normalization shared by <see cref="Inverse"/> and
        /// <see cref="ReconstructMagnitudePhase"/>.
        /// </summary>
        /// <param name="output">Overlap-added output buffer</param>
        /// <param name="gain">Reconstruction gain</param>
        /// <param name="perfectReconstruction">Perfect reconstruction mode</param>
        /// <param name="tailPos">Position where the last frame's window begins</param>
        private double[] InverseFinalize(double[] output, double gain, bool perfectReconstruction, int tailPos)
        {
            for (var j = 0; j < _windowSize; j++)
            {
                output[tailPos + j] *= gain;
            }

            if (perfectReconstruction)      // additional normalization
            {
                double[] windowSummed = ComputeWindowSummed();

                var offset = _windowSize - _hopSize;

                for (int j = 0, k = output.Length - _hopSize - 1; j < offset; j++, k--)
                {
                    if (Math.Abs(windowSummed[j]) > 1e-30)
                    {
                        output[j] /= windowSummed[j];   // leftmost part of the signal
                        output[k] /= windowSummed[j];   // rightmost part of the signal
                    }
                }

                // main central part of the signal

                for (int j = offset, k = offset; j < output.Length - _windowSize; j++, k++)
                {
                    if (k == _windowSize) k = offset;

                    output[j] /= windowSummed[k];
                }
            }

            return output;
        }

        /// <summary>
        /// Helper method for ISTFT in 'perfect reconstruction' mode.
        /// </summary>
        /// <returns>Summed window coefficients</returns>
        private double[] ComputeWindowSummed()
        {
            var windowSummed = new double[_windowSize];

            for (var pos = 0; pos < _windowSize; pos += _hopSize)
            {
                for (var j = 0; pos + j < _windowSize; j++)
                {
                    windowSummed[pos + j] += _windowSamples[j] * _windowSamples[j];
                }
            }

            return windowSummed;
        }

        /// <summary>
        /// Computes spectrogram. 
        /// The spectrogram is essentially a list of power spectra in time.
        /// </summary>
        /// <param name="input">Input data</param>
        /// <param name="normalize">Normalize each spectrum</param>
        public List<double[]> Spectrogram(double[] input, bool normalize = true, ComputingContext? context = null)
            => Spectrogram(input.AsSpan(), normalize, context);

        /// <summary>
        /// Computes spectrogram from sample data.
        /// </summary>
        public List<double[]> Spectrogram(ReadOnlySpan<double> input, bool normalize = true, ComputingContext? context = null)
        {
            var len = input.Length >= _windowSize ? (input.Length - _windowSize) / _hopSize + 1 : 0;

            var spectrogram = new List<double[]>(len + 1);

            for (var i = 0; i < len; i++)
            {
                spectrogram.Add(new double[_fftSize / 2 + 1]);
            }

            // spectrogram:

            bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, len, _fftSize);
            var frameFft = frameParallel ? NestedFrameFftContext(context) : context;

            if (frameParallel)
            {
                var inputArray = input.ToArray();
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                using var bufLocal = new ThreadLocal<double[]>(() => new double[_fftSize]);

                ComputingContextExecution.ForEach(context, 0, len, i =>
                {
                    var buf = bufLocal.Value!;
                    CopyFrame(inputArray, i * _hopSize, _windowSize, buf);
                    if (_window != WindowType.Rectangular)
                    {
                        buf.ApplyWindow(_windowSamples);
                    }
                    fftLocal.Value!.PowerSpectrum(buf, spectrogram[i], normalize, frameFft);
                }, workPerItem: _fftSize);
            }
            else
            {
                var windowedBuffer = new double[_fftSize];
                var pos = 0;
                for (int i = 0; i < len; pos += _hopSize, i++)
                {
                    CopyFrame(input, pos, _windowSize, windowedBuffer);
                    if (_window != WindowType.Rectangular)
                    {
                        windowedBuffer.ApplyWindow(_windowSamples);
                    }
                    _fft.PowerSpectrum(windowedBuffer, spectrogram[i], normalize, frameFft);
                }
            }

            // last (incomplete) frame (always serial):

            var lastBuffer = new double[_fftSize];
            var lastPos = len * _hopSize;
            CopyFrame(input, lastPos, input.Length - lastPos, lastBuffer);
            lastBuffer.ApplyWindow(_windowSamples);

            spectrogram.Add(new double[_fftSize / 2 + 1]);

            _fft.PowerSpectrum(lastBuffer, spectrogram.Last(), normalize, context);

            return spectrogram;
        }

        /// <summary>
        /// Computes spectrogram from <paramref name="signal"/>.
        /// </summary>
        public List<double[]> Spectrogram(SignalFp64 signal, bool normalize = true, ComputingContext? context = null)
            => Spectrogram(signal.Samples, normalize, context);

        /// <summary>
        /// Computes averaged periodogram (Welch-style): mean of per-frame power spectra over
        /// <b>complete</b> windows only (trailing samples that do not fill a window are discarded).
        /// Memory-efficient — does not store all spectra. Honors <paramref name="context"/> for
        /// frame-level parallel dispatch; when frames are parallelized, each frame FFT uses SIMD
        /// (not nested Parallel) to avoid oversubscription.
        /// </summary>
        /// <param name="input">Input data</param>
        public double[] AveragePeriodogram(double[] input, ComputingContext? context = null)
            => AveragePeriodogram(input.AsSpan(), context);

        /// <summary>
        /// Computes averaged periodogram from sample data (complete frames only; see overload remarks).
        /// </summary>
        public double[] AveragePeriodogram(ReadOnlySpan<double> input, ComputingContext? context = null)
        {
            var len = input.Length >= _windowSize ? (input.Length - _windowSize) / _hopSize + 1 : 0;

            var binCount = _fftSize / 2 + 1;
            var periodogram = new double[binCount];
            if (len < 1)
                return periodogram;

            // Frame-level parallelism; when active, downgrade inner FFT to SIMD to avoid nested Parallel.For.
            bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, len, _fftSize);
            var frameFftContext = frameParallel ? NestedFrameFftContext(context) : context;

            if (frameParallel)
            {
                var inputArray = input.ToArray();
                var locals = new System.Collections.Concurrent.ConcurrentBag<double[]>();
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                using var bufLocal = new ThreadLocal<double[]>(() => new double[_fftSize]);
                using var specLocal = new ThreadLocal<double[]>(() => new double[binCount]);
                using var accLocal = new ThreadLocal<double[]>(() =>
                {
                    var acc = new double[binCount];
                    locals.Add(acc);
                    return acc;
                }, trackAllValues: false);

                ComputingContextExecution.ForEach(context, 0, len, i =>
                {
                    var buf = bufLocal.Value!;
                    CopyFrame(inputArray, i * _hopSize, _windowSize, buf);
                    if (_window != WindowType.Rectangular)
                    {
                        buf.ApplyWindow(_windowSamples);
                    }
                    var spectrum = specLocal.Value!;
                    fftLocal.Value!.PowerSpectrum(buf, spectrum, false, frameFftContext);
                    var acc = accLocal.Value!;
                    for (var j = 0; j < binCount; j++)
                    {
                        acc[j] += spectrum[j];
                    }
                }, workPerItem: _fftSize);

                foreach (var acc in locals)
                {
                    for (var j = 0; j < binCount; j++)
                    {
                        periodogram[j] += acc[j];
                    }
                }
            }
            else
            {
                var spectrum = new double[binCount];
                var windowedBuffer = new double[_fftSize];
                var pos = 0;
                for (var i = 0; i < len; pos += _hopSize, i++)
                {
                    CopyFrame(input, pos, _windowSize, windowedBuffer);
                    if (_window != WindowType.Rectangular)
                    {
                        windowedBuffer.ApplyWindow(_windowSamples);
                    }
                    _fft.PowerSpectrum(windowedBuffer, spectrum, false, frameFftContext);
                    for (var j = 0; j < binCount; j++)
                    {
                        periodogram[j] += spectrum[j];
                    }
                }
            }

            double inv = 1 / len;
            for (var j = 0; j < binCount; j++)
                periodogram[j] *= inv;

            return periodogram;
        }

        /// <summary>
        /// Keeps per-frame FFTs on serial SIMD so an outer parallel frame loop does not start another <see cref="Parallel.For"/>.
        /// </summary>
        static ComputingContext NestedFrameFftContext(ComputingContext? context)
            => SampleKernels.Nested(context, outerParallel: true);

        /// <summary>
        /// Computes averaged periodogram from <paramref name="signal"/>.
        /// </summary>
        public double[] AveragePeriodogram(SignalFp64 signal, ComputingContext? context = null)
            => AveragePeriodogram(signal.Samples, context);

        /// <summary>
        /// Computes spectrogram in the form of list of magnitudes and phases from <paramref name="input"/>.
        /// </summary>
        /// <param name="input">Input data</param>
        public MagnitudePhaseList64 MagnitudePhaseSpectrogram(double[] input, ComputingContext? context = null)
            => MagnitudePhaseSpectrogram(input.AsSpan(), context);

        /// <summary>
        /// Computes magnitude-phase spectrogram from sample data.
        /// </summary>
        public MagnitudePhaseList64 MagnitudePhaseSpectrogram(ReadOnlySpan<double> input, ComputingContext? context = null)
        {
            var len = input.Length >= _windowSize ? (input.Length - _windowSize) / _hopSize + 1 : 0;

            var binCount = _fftSize / 2 + 1;

            var mag = new List<double[]>(len + 1);
            var phase = new List<double[]>(len + 1);

            for (var i = 0; i < len; i++)
            {
                mag.Add(new double[binCount]);
                phase.Add(new double[binCount]);
            }

            // magnitude-phase spectrogram:

            bool frameParallel = ComputingContextExecution.UseParallelIndexed(context, len, _fftSize);
            var frameFft = frameParallel ? NestedFrameFftContext(context) : context;

            if (frameParallel)
            {
                var inputArray = input.ToArray();
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                using var bufLocal = new ThreadLocal<double[]>(() => new double[_fftSize]);
                using var reLocal = new ThreadLocal<double[]>(() => new double[binCount]);
                using var imLocal = new ThreadLocal<double[]>(() => new double[binCount]);

                ComputingContextExecution.ForEach(context, 0, len, i =>
                {
                    var buf = bufLocal.Value!;
                    CopyFrame(inputArray, i * _hopSize, _windowSize, buf);
                    buf.ApplyWindow(_windowSamples);
                    var re = reLocal.Value!;
                    var im = imLocal.Value!;
                    fftLocal.Value!.Direct(buf, re, im, frameFft);
                    var mi = mag[i];
                    var pi = phase[i];
                    for (var j = 0; j < binCount; j++)
                    {
                        mi[j] = Math.Sqrt(re[j] * re[j] + im[j] * im[j]);
                        pi[j] = Math.Atan2(im[j], re[j]);
                    }
                }, workPerItem: _fftSize);
            }
            else
            {
                var windowedBuffer = new double[_fftSize];
                var re = new double[binCount];
                var im = new double[binCount];
                var pos = 0;
                for (var i = 0; i < len; pos += _hopSize, i++)
                {
                    CopyFrame(input, pos, _windowSize, windowedBuffer);
                    windowedBuffer.ApplyWindow(_windowSamples);
                    _fft.Direct(windowedBuffer, re, im, frameFft);
                    for (var j = 0; j < binCount; j++)
                    {
                        mag[i][j] = Math.Sqrt(re[j] * re[j] + im[j] * im[j]);
                        phase[i][j] = Math.Atan2(im[j], re[j]);
                    }
                }
            }

            // last (incomplete) frame (always serial):

            var lastBuffer = new double[_fftSize];
            var lastRe = new double[binCount];
            var lastIm = new double[binCount];
            var lastPos = len * _hopSize;
            CopyFrame(input, lastPos, input.Length - lastPos, lastBuffer);
            lastBuffer.ApplyWindow(_windowSamples);

            mag.Add(new double[binCount]);
            phase.Add(new double[binCount]);

            _fft.Direct(lastBuffer, lastRe, lastIm, context);

            var m = mag.Last();
            var p = phase.Last();

            for (var j = 0; j < binCount; j++)
            {
                m[j] = Math.Sqrt(lastRe[j] * lastRe[j] + lastIm[j] * lastIm[j]);
                p[j] = Math.Atan2(lastIm[j], lastRe[j]);
            }

            return new MagnitudePhaseList64 { Magnitudes = mag, Phases = phase };
        }

        /// <summary>
        /// Computes spectrogram in the form of list of magnitudes and phases from <paramref name="signal"/>.
        /// </summary>
        /// <param name="signal">Input signal</param>
        public MagnitudePhaseList64 MagnitudePhaseSpectrogram(SignalFp64 signal, ComputingContext? context = null)
            => MagnitudePhaseSpectrogram(signal.Samples, context);

        /// <summary>
        /// Reconstructs samples from <paramref name="spectrogram"/> in the form of list of magnitudes and phases.
        /// </summary>
        /// <param name="spectrogram">Spectrogram in the form of list of magnitudes and phases</param>
        /// <param name="perfectReconstruction">Perfect reconstruction mode</param>
        public double[] ReconstructMagnitudePhase(MagnitudePhaseList64 spectrogram, bool perfectReconstruction = true, ComputingContext? context = null)
        {
            var spectraCount = spectrogram.Magnitudes.Count;
            var output = new double[spectraCount * _hopSize + _windowSize];

            var mag = spectrogram.Magnitudes;
            var phase = spectrogram.Phases;

            var binCount = _fftSize / 2 + 1;

            double gain;

            if (perfectReconstruction)
            {
                Guard.AgainstExceedance(_hopSize, _windowSize, "Hop size for perfect reconstruction", "window size");

                gain = 1 / _windowSize;
            }
            // simpler reconstruction of the signal
            // (with insignificant discrepancies in the beginning and in the end)
            else
            {
                gain = 1 / (_fftSize * _windowSamples.Select(w => w * w).Sum() / _hopSize);
            }

            // Two-phase: parallel per-frame IFFT (mag/phase -> re/im -> buffer) into disjoint
            // buffers, then serial overlap-add into the shared, overlapping output regions.
            if (ComputingContextExecution.UseParallelIndexed(context, spectraCount, _fftSize))
            {
                var frameBufs = new double[spectraCount][];
                using var fftLocal = new ThreadLocal<RealFftFp64>(() => new RealFftFp64(_fftSize));
                using var reLocal = new ThreadLocal<double[]>(() => new double[binCount]);
                using var imLocal = new ThreadLocal<double[]>(() => new double[binCount]);
                var frameFft = NestedFrameFftContext(context);

                ComputingContextExecution.ForEach(context, 0, spectraCount, i =>
                {
                    var re = reLocal.Value!;
                    var im = imLocal.Value!;
                    var mi = mag[i];
                    var pi = phase[i];
                    for (var j = 0; j < binCount; j++)
                    {
                        re[j] = mi[j] * Math.Cos(pi[j]);
                        im[j] = mi[j] * Math.Sin(pi[j]);
                    }
                    var b = new double[_fftSize];
                    fftLocal.Value!.Inverse(re, im, b, frameFft);
                    frameBufs[i] = b;
                }, workPerItem: _fftSize);

                var p = 0;
                for (var i = 0; i < spectraCount; i++)
                {
                    var b = frameBufs[i];
                    for (var j = 0; j < _windowSize; j++)
                    {
                        output[p + j] += b[j] * _windowSamples[j];
                    }
                    for (var j = 0; j < _hopSize; j++)
                    {
                        output[p + j] *= gain;
                    }
                    p += _hopSize;
                }

                return InverseFinalize(output, gain, perfectReconstruction, spectraCount * _hopSize);
            }

            var buf = new double[_fftSize];
            var re0 = new double[binCount];
            var im0 = new double[binCount];

            var pos = 0;

            for (var i = 0; i < spectraCount; i++)
            {
                for (var j = 0; j < binCount; j++)
                {
                    re0[j] = mag[i][j] * Math.Cos(phase[i][j]);
                    im0[j] = mag[i][j] * Math.Sin(phase[i][j]);
                }

                _fft.Inverse(re0, im0, buf, context);

                // windowing and reconstruction

                for (var j = 0; j < _windowSize; j++)
                {
                    output[pos + j] += buf[j] * _windowSamples[j];
                }

                for (var j = 0; j < _hopSize; j++)
                {
                    output[pos + j] *= gain;
                }

                pos += _hopSize;
            }

            return InverseFinalize(output, gain, perfectReconstruction, pos);
        }

        private static void CopyFrame(ReadOnlySpan<double> input, int position, int count, Span<double> destination)
        {
            input.Slice(position, count).CopyTo(destination.Slice(0, count));
        }
    }

    /// <summary>
    /// Represents spectrogram in the form of list of magnitudes and phases.
    /// </summary>
    public struct MagnitudePhaseList64
    {
        /// <summary>
        /// Gets or sets list of magnitudes.
        /// </summary>
        public List<double[]> Magnitudes { get; set; }

        /// <summary>
        /// Gets or sets list of phases.
        /// </summary>
        public List<double[]> Phases { get; set; }
    }
}

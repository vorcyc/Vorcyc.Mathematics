Location: [Home](HOME) / [CUDA extension](Module_Extensions_Cuda)

# CUDA extension

`Vorcyc.Mathematics.Extensions.Cuda` is an optional package. It loads the NVIDIA driver (`nvcuda.dll`) and JITs embedded PTX. It does not ship the CUDA Toolkit, cuFFT, cuBLAS, NVRTC, or a bundled runtime. With no driver the types still load, and compute calls throw `CudaException`.

> Assembly name: Vorcyc.Mathematics.Extensions.Cuda  
> Namespace: Vorcyc.Mathematics.Extensions.Cuda  
> Package version: 0.12.3  
> Dependencies: Vorcyc.Mathematics. No native DLL.

The main package stays CPU-only. `ComputingContext` is unchanged and has no GPU mode. These types do not replace `FftFp32` or `RealFftFp32`. History and the reason the main package stays free of CUDA are in the [GPU policy](Module_GPU_Policy).

---

## Device

`CudaDevice.IsAvailable` probes the driver once and caches the result. `CudaDevice.Info` reports the name, compute capability, multiprocessor count, and driver version. `CudaBuffer<T>` is a device allocation with upload, download, and clear. Calls are serialized on one primary context.

## Element types

`CudaFft`, `CudaOps`, `CudaSpectral`, `CudaFir`, `CudaDct`, `CudaResampler`, and `CudaFeatures` are generic. `T` is `float`, `double`, `System.Half`, or `BFloat16`. Any other type throws `NotSupportedException` before the driver is used. A call that passes `CudaBuffer<float>` still infers `T`, so existing float call sites keep compiling.

`float` and `double` are computed at that width. `Half` and `BFloat16` are storage formats: values are widened to `float`, the float kernels run, and the result is rounded back to the storage format with round-to-nearest, ties to even. The caller's buffer stays 16 bits wide. `BFloat16` is a 2-byte struct in this package. Half uses `System.Half`.

The main image targets `sm_75` and contains the half conversions, so Turing and newer devices load it. Bfloat16 conversions live in a second image that targets `sm_80`. If the device is older than compute capability 8.0, a `BFloat16` call throws `CudaException` and that image is not loaded. Float, double, and half keep working.

TF32, FP8, FP6, and FP4 are not element types. TF32 is not a stored array format here. The other three are sub-byte or tensor-core formats and do not match this per-element buffer.

On a consumer GPU, double is much slower than float. The extra precision is in the transform, not in a second window formula: windows still come from the float `WindowBuilder` and are converted on upload.

## Transforms

`CudaFft` is power-of-two.

| Method | Contract |
|---|---|
| `ComplexForward` | Unnormalized, negative exponent |
| `ComplexInverse` | Divide by `n` |
| `RealForward` | `n/2+1` bins, DC and Nyquist imaginary parts cleared |
| `RealInverse` | Divide by `n`, so a forward followed by an inverse restores the signal |

`n == 1` is the identity. Batch layout is row-major.

Lengths that fit in the default 48KB shared-memory budget use one radix-4 Stockham transform, with a single radix-2 stage when the length is not a power of four. Complex float fits through 4096. Complex double fits through 2048. Half and bfloat16 use the float tile after they are widened. Longer lengths use one four-step factorization: column FFTs, a twiddle, row FFTs, then a transpose back to normal order. Float covers through 2^24. Double covers through 2^22. Twiddles are computed in double on the host and stored at the compute width.

A real transform packs even and odd samples into a half-length complex FFT and finishes with the same post-process as `RealFftFp32`. The inverse divides by `n`.

## Elementwise, reductions, frames

`CudaOps` covers scale, multiply, complex multiply, magnitude, square magnitude, log with a floor, atan2, sin, cos, polar, sum, max, count above a threshold, sum down columns, deterministic random phase, unfold, and overlap-add. Float and the narrow formats use the float device math. Double uses its own sine, cosine, logarithm, atan2, and reduction. Narrow reductions run in float and the scalar is then rounded.

`RandomPhase` fills `[0, 2π)` from a seed. The same seed and index always produce the same value.

## Spectral helpers

`CudaSpectral` keeps intermediate spectra on the device.

| Method | Contract |
|---|---|
| `MagnitudePhase` / `InverseMagnitudePhase` | `StftFp32` magnitude-phase spectrogram and its inverse, including the trailing partial frame |
| `GriffinLim` | Iterative reconstruction. The first iteration uses `initial` or `seed` |
| `Welch` | Complete windows only, with the same scaling as `Operation.Welch` |
| `Cpsd` | Averaged `conj(X) Y`, then the same Welch scale, including the DC and Nyquist half |
| `Mscohere` | `|Pxy|² / (Pxx Pyy)` before Welch scaling. A non-positive auto-power bin is zero |
| `TfEstimate` | `Pxy / Pxx` before Welch scaling. A non-positive input auto-power bin is zero |
| `Analytic` / `AnalyticMagnitude` | `HilbertTransformFp32.AnalyticSignal` |
| `RealCepstrum` | `CepstralTransformFp32.RealCepstrum` with a natural log |
| `Convolve` | Linear convolution |
| `CrossCorrelate` | Reverse the second buffer, then convolve. Inputs are not modified |
| `ApplyFilterbank` | Row-major weights `[filters, bins]`. Optional natural log or log10 after a floor |
| `Mfcc` | Complete frames only. Hamming, unnormalized power, HTK mel, log10, normalized DCT-II |
| `Pmtm` | Thomson multitaper spectrum, matching `Operation.Pmtm` |
| `Pyulear` / `Pburg` / `Pcov` | Autoregressive spectra, matching the `Operation` methods of the same names |
| `LombScargle` | One value per frequency. Optional mean subtraction and normalization |
| `ComplexCepstrum` | Natural log. Returns the circular delay |
| `InverseComplexCepstrum` | Restores the signal from a complex cepstrum and a delay |
| `PowerCepstrum` / `PhaseCepstrum` | Power cepstrum and phase cepstrum, natural log |
| `Hartley` / `HartleyInverse` / `HartleyNorm` / `HartleyInverseNorm` | Hartley transform. The normalized inverse divides by the length |
| `GoertzelFp32` | One recurrence per bin. Writes the real and imaginary parts |

Real inverses inside reconstruction and convolution are scaled to match the unnormalized `RealFftFp32.Inverse`. `CudaFft.RealInverse` itself stays normalized.

`Cpsd`, `Mscohere`, and `TfEstimate` take two signals of equal length and the same complete-window count as `Welch`. A signal shorter than one window writes zeros. Coherence and the frequency response use the averaged periodograms before the Welch scale.

`Mfcc` frame count is `(length - frameSize) / hop + 1`. A signal shorter than one frame throws. The window covers the frame and the rest of the FFT block is zero. Power is `re² + im²` with no division by `n`. Mel weights come from `FilterBanks.MelBands` and `FilterBanks.Triangular` (HTK, `HerzToMel`) and are uploaded as `T`. Double uses those float weights. The normalized DCT-II keeps the first `coefficients` values. There is no pre-emphasis, lifter, energy coefficient, decibel conversion, or cube root.

`Pmtm` builds the DPSS tapers on the host and uploads them as `T`. Each frame uses the variance of the raw samples, and the adaptive combination runs for six iterations. `Pyulear`, `Pburg`, and `Pcov` remove the mean, then form the autoregressive spectrum. A singular covariance system throws `InvalidOperationException`. `LombScargle` writes one value per frequency. A positive sampling rate divides the spectrum by that rate.

Hartley length is a power of two. When the input length is a multiple of that length, each row is transformed. The inverse equals the forward transform. GoertzelFp32 writes one real part and one imaginary part per bin. Input shorter than the FFT length is zero-padded, and a longer input uses the leading samples.

## FIR and block convolution

`CudaFir.Direct` writes the full linear convolution, `signal.Length + kernel.Length - 1` samples, the same sum as `FirFilter<T>.ApplyDifferenceEquation`. It does not switch to an FFT for a long kernel.

`CudaBlockConvolver<T>.OverlapAdd` and `OverlapSave` keep the kernel spectrum and the overlap tail on the device. The kernel is transformed once. `fftSize` rounds up to a power of two and must cover the kernel. `HopSize` is `fftSize - kernelLength + 1`. `Apply` resets and matches `ApplyTo`, including the flushed tail. `Process` keeps the tail. Its input length is a multiple of the hop and it writes one sample per input sample. Block convolution calls `RealInverse`, which already divides by `n`, so it does not scale by `1/n` again. Half and bfloat16 keep that state in float and round on write.

## DCT and MDCT

`CudaDct` provides DCT-II, DCT-III, DCT-IV, DCT-I, and MDCT, each with an unnormalized and a normalized forward and inverse. DCT-III is DCT-II with the two directions swapped. DCT-IV is its own unnormalized inverse. An MDCT reads `2n` samples and writes `n`. DCT-I length is at least 2 and at most 512. Its inverse is the same transform as the corresponding forward.

A power-of-two length above 1 uses the FFT. That complex inverse skips the division by `n`. `CudaFft.ComplexInverse` still divides. Every other length up to 512 uses the cosine matrix from the same formulas as `Dct2Fp32`, `Dct3Fp32`, and `Dct4Fp32`. A longer length that is not a power of two throws `ArgumentException`. `n = 1` uses the matrix. The inverse MDCT at `n = 1` clears its output, because `MdctFp32` loops only up to `n/2` and stores nothing.

## Resampling

`CudaResampler` follows `Resampler` for the default filters. Coefficients come from `DesignFilter.FirWinLp`. A kernel shorter than 64 samples uses direct convolution. A longer kernel uses overlap-save, with the FFT length rounded up from four times the kernel length.

| Method | Contract |
|---|---|
| `Interpolate` | Zero insertion, scale by the factor, then the low-pass. Factor 1 copies |
| `Decimate` | Low-pass, then every factor-th sample. A supplied kernel is applied before the stride |
| `Resample` | Windowed sinc. A lower rate is filtered with the 101-tap low-pass first. Equal rates copy |
| `ResampleUpDown` | Interpolate, filter, then decimate. Both factors above 20 use the sinc path |

`InterpolateLength`, `DecimateLength`, `ResampleLength`, and `ResampleUpDownLength` give the output length.

## Frame features

`CudaFeatures` keeps complete frames only. The frame count is `(length - frameSize) / hop + 1`. A signal shorter than one frame throws. Output is frame-major. Frames are processed in blocks of at most 32. LPC autocorrelation is the direct sum `r(k) = Σ x[n] x[n-k]` on the device, with `n` running from `k` through the end of the frame.

| Method | Contract |
|---|---|
| `Lpc` | Each frame writes `[error, a1, ..., a_order]`. The default window is rectangular |
| `Lpcc` | LPC cepstrum. Order 0 uses `featureCount - 1`. A positive lifter size applies the cepstral lifter |
| `Chroma` | Unnormalized power spectrum. Weights come from `FilterBanks.Chroma` |
| `FilterbankFeatures` | Caller supplies row-major weights. Spectrum may be power or magnitude, optionally normalized by the FFT length |

Pre-emphasis applies when the coefficient is greater than `1e-10`. The first sample of a frame that starts at 0 uses 0 as the previous sample. Later frames use the sample immediately before the frame start. A rectangular window is not multiplied. Any other window multiplies the frame samples, and the rest of the FFT block stays zero.

`FilterbankFeatures` can leave the band energy unchanged, or apply a natural log, log10, decibel conversion, or cube root. Logarithms first raise the energy to the floor. The default floor is `float.Epsilon`, or `double.Epsilon` for double. Decibel conversion defaults to a floor of `1e-10`.

## Dense linear algebra

`CudaLinear` keeps row-major `float` and `double` on the device. The index is `row * columns + column`. `Half` and `BFloat16` throw `NotSupportedException` before the driver is touched. There is no batch of independent matrices. One small product is not the case this path is for. A product is compared with `Matrix<T>.Multiply` using a tolerance, because the two sides accumulate in a different order. Transpose matches `Matrix<T>.Transpose` entry for entry.

| Method | Contract |
|---|---|
| `Multiply` | `C = A * B` |
| `Transpose` | Writes `columns × rows` and leaves the input unchanged |
| `Cholesky` / `CholeskySolve` | In-place lower factor, `A = L Lᵀ`. A non-positive diagonal throws. One factor solves several row-major right-hand sides |
| `LuFactor` / `LuSolve` | Packed partial-pivot LU. The pivot rule and cutoff match `FactorLu`. Compare the solution, not separate L and U factors |
| `LeastSquares` | Normal equations on the device. Cholesky, then LU if that fails. Both failures throw. There is no SVD fallback |
| `Ridge` | Adds lambda to the diagonal after the normal matrix is formed. `regularizeIntercept` false starts at index 1, matching `SolveRidgeLeastSquares` |

`Matrix<T>.Multiply` and `LinearEquationSolver` stay on the CPU. `ComputingContext` does not gain a GPU mode. A design that the CPU sends to a thin SVD, including one whose condition number is above `1e10`, need not match.

## What this package does not do

No FFT of a length that is not a power of two, no IIR or adaptive filters, and no Slaney mel scale. No TF32, FP8, FP6, or FP4 element types, no CUDA graphs or extra streams. No QR, SVD, eigenvalues, sparse factorizations, or a batch of independent small matrices. No neural-network training, statistics, or calculus. Those stay on the CPU. `CudaLinear` does not replace the solvers in the main package. Arbitrary-length DFTs stay on the FFTW extension.

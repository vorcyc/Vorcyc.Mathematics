Location: [Home](HOME) / [Vulkan extension](Module_Extensions_Vulkan)

# Vulkan extension

`Vorcyc.Mathematics.Extensions.Vulkan` is an optional package for float and double DSP on a Vulkan 1.2 compute device. It loads `vulkan-1.dll` from the GPU driver and runs embedded SPIR-V. It does not ship a loader, a shader compiler, validation layers, or a third-party binding. With no loader or no eligible device the types still load, `VulkanDevice.IsAvailable` is false, and a compute call throws `VulkanException`.

> Assembly name: Vorcyc.Mathematics.Extensions.Vulkan  
> Namespace: Vorcyc.Mathematics.Extensions.Vulkan  
> Package version: 0.12.2  
> Dependencies: Vorcyc.Mathematics. No bundled native DLL.

The main package stays CPU-only. `ComputingContext` is unchanged and has no GPU mode. These types do not replace `FftFp32` or `RealFftFp32`. NVIDIA spectral work stays on [`Vorcyc.Mathematics.Extensions.Cuda`](Module_Extensions_Cuda). This package can still run when an NVIDIA driver exposes Vulkan. It does not refuse that device and it does not fall back to CUDA. See the [GPU policy](Module_GPU_Policy).

---

## Device

`VulkanDevice.IsAvailable` probes once and caches the result. `UnavailableReason` explains a miss. `Info` reports the name, vendor, PCI vendor id, API version, driver version, whether the GPU is discrete, device-local memory, the shared-memory limit, the maximum workgroup size, the float FFT tile, and whether `shaderFloat64` is enabled. `SupportsDouble` is true only when that feature was enabled and a double FFT pipeline was created. `DoubleTile` is then the longest single-pass double FFT. `EligibleCount` is the number of Vulkan 1.2 integrated or discrete GPUs that have a compute queue. CPU and virtual devices are skipped.

Double depends on `shaderFloat64`. The probe reads that feature before creating the logical device and enables only that bit when the device reports it. A missing feature does not make the device unavailable: float allocation and compute continue, and any double call throws `VulkanException`. Integrated GPUs without `shaderFloat64` are float-only.

The default device is the discrete GPU with the most device-local memory. `UseDevice(index)` selects an eligible device in enumeration order and must run before the first probe. `VORCYC_VULKAN_DISABLE=1` hides the device even when one is present.

`VulkanBuffer<T>` holds one contiguous run of `float` or `double` values. Any other `T` throws `NotSupportedException` before the device is touched. It uploads, downloads, and clears. A second dispose does nothing. Calls are serialized on one compute queue. Parameters go through one reused storage-buffer descriptor set. The package does not require buffer device addresses or push descriptors. A double scalar rides in the existing 32-byte push constant as two `uint` values and is reassembled in the shader.

## Transforms

`VulkanFft` is power-of-two. `T` is `float` or `double`.

| Method | Contract |
|---|---|
| `ComplexForward` | Unnormalized, negative exponent |
| `ComplexInverse` | Divide by `n` |
| `RealForward` | `n/2+1` bins. The input is not written |
| `RealInverse` | Divide by `n`. The spectrum is not written |

`n == 1` is the identity. Batch layout is row-major. The float comparison on the CPU is `FftFp32` and `RealFftFp32.InverseNorm`. Double uses `FftFp64` and `RealFftFp64.InverseNorm`.

The float tile is the longest single-pass FFT the device can hold: 4096, 2048, 1024, or 512. It is the largest of those whose shared memory, workgroup invocation limit, and workgroup size all fit, and whose pipeline the driver accepts. A 32 KB device with 1024 threads uses 4096. The double tile is half of that for the same shared-memory budget: 2048, 1024, 512, or 256, because each sample occupies 16 bytes of shared memory instead of 8. Lengths inside the tile use a radix-4 Stockham transform, with one radix-2 stage when the length is not a power of four. Longer lengths use one four-step factorization: column FFTs, a twiddle, row FFTs, then a transpose back to normal order. The limit is `tile * tile`. A float tile of 4096 reaches 2^24. The largest double tile reaches 2^22. Twiddles are computed in double on the host and stored at the element width. Reductions inside the transform are workgroup trees. There is no global atomic add.

A real transform packs even and odd samples into a half-length complex FFT. The forward post-process matches `RealFftFp32` / `RealFftFp64`. The inverse divides by the half length inside the complex inverse, which is the same as dividing the real signal by `n`.

## Elementwise, reductions, frames

`VulkanOps` is the subset used by convolution.

| Method | Contract |
|---|---|
| `Scale` | `factor * source`. The destination may be the source |
| `Multiply` | Elementwise product |
| `ComplexMultiply` | Elementwise complex product. A destination may alias an input |
| `Magnitude` | `sqrt(re² + im²)` |
| `Power` | `re² + im²` |
| `Sum` / `Max` | One scalar. The maximum of an all-negative buffer is the largest value, not zero |
| `CountAbove` | How many elements are strictly greater than the threshold. A workgroup tree, with no global atomic add |
| `SumColumns` | One sum per column of a row-major matrix |
| `Unfold` | Frame `f` sample `s` reads `input[f * hop + s]` and multiplies by the window |
| `OverlapAdd` | Each output sample is the sum of the frame samples that land on it |
| `Log` | `ln(max(x, floor))`. `floor` must be finite and positive |
| `Atan2`, `Sin`, `Cos` | The matching `MathF` or `Math` function |
| `Polar` | `magnitude * (cos(phase) + i sin(phase))` |
| `MultiplyReal` | Both parts of a complex value times one real mask |
| `RandomPhase` | A phase in `[0, 2π)` from `h = index * 0x9E3779B9 + seed`, three shift-xors, then a 9-bit shift |

Sums and maxima combine in shared memory. Overlap-add does not use a global atomic add. Float trigonometry and logarithms call the GLSL builtin. SPIR-V has no float64 `sin`, `cos`, `log`, or `atan`, so the double forms round the value to float, call that builtin, and widen the result. Square root and the rest of the double arithmetic stay in float64. The square root used by Griffin–Lim is not a public method.

## FIR and block convolution

`VulkanFir.Direct` writes the full linear convolution, `signal.Length + kernel.Length - 1` samples, the same sum as `FirFilter<T>.ApplyDifferenceEquation`.

`VulkanFir.OverlapAdd` and `OverlapSave` return a `VulkanBlockConvolver<T>`. The kernel spectrum stays on the device. `FftSize` rounds up to a power of two and must cover the kernel. `HopSize` is `FftSize - KernelLength + 1`. `Apply` resets and writes `signal.Length + kernel length - 1` samples, including the flushed tail. `Process` keeps the overlap. Its input length is a positive multiple of the hop, and it writes one sample per input sample. Each block writes its own samples, then a later deterministic add merges the overlap. The real inverse already divides by `n`.

## Spectral helpers

`VulkanSpectral<T>` follows the frame counts of the CUDA spectral helpers. Windows and mel weights are built in float with `WindowBuilder` and `FilterBanks`, then converted on upload for double.

| Method | Contract |
|---|---|
| `SpectrogramFrames` | Complete frames plus the trailing partial frame |
| `WelchFrames` | Complete windows only. Zero when the signal is shorter than the window |
| `InverseLength` | `frames * hop + windowSize` |
| `MfccFrames` | Complete frames only. The signal must cover one frame |
| `MagnitudePhase` | Row-major magnitude and phase, `fftSize / 2 + 1` bins per frame, including the partial frame |
| `InverseMagnitudePhase` | Normalized real inverse, then multiply by `fftSize`, so the scale matches unnormalized `RealFft.Inverse`. Perfect reconstruction divides by the window length; otherwise the gain is `hop / (fftSize * window energy)`, then the window-overlap sum |
| `GriffinLim` | The first iteration uses `initial` when it is supplied, otherwise `seed` |
| `Welch`, `Cpsd` | DC and Nyquist are halved, then the Welch scale is applied |
| `Mscohere`, `TfEstimate` | Use the averaged spectra before Welch scaling. A bin whose auto-power is not positive is zero |
| `Analytic`, `AnalyticMagnitude` | The same mask as `HilbertTransform<T>.AnalyticSignalInPlace` |
| `RealCepstrum` | Natural logarithm |
| `Convolve` | Linear convolution. The normalized real inverse is the direct sum |
| `CrossCorrelate` | Reverses a copy of the second input. The originals are not modified |
| `ApplyFilterbank` | Row-major weights `[filters, bins]`. Optional natural log or log10 |
| `Mfcc` | Hamming, unnormalized power, HTK mel, log10, then the first `coefficients` of a normalized DCT-II. No pre-emphasis, lifter, energy coefficient, decibel curve, or cube root |

The DCT inside MFCC stays private. The host builds the normalized DCT-II cosine matrix for at most 512 filters and the device multiplies by it. More than 512 filters throws `ArgumentOutOfRangeException`.

## Cosine transforms

`VulkanDct` matches `CudaDct` for `float` and `double`. DCT-III is DCT-II with the forward and inverse swapped. DCT-IV is its own unnormalized inverse. DCT-I accepts lengths from 2 through 512 and always uses the cosine matrix. Its inverse equals the forward transform.

Power-of-two lengths above 1 use the FFT. `n == 1` and every other length up to 512 use a cosine matrix. A length above 512 that is not a power of two throws `ArgumentException`. The complex inverse inside inverse DCT-II is unnormalized; the public `VulkanFft.ComplexInverse` still divides by `n`.

An MDCT of length `n` reads `2n` samples and writes `n`. Normalized forms apply the same scales as `Dct2Fp32`, `Dct4Fp32`, and `MdctFp32`. `n == 1` inverse MDCT writes zeros.

## Spectral estimates

The estimators and cepstra on `VulkanSpectral` match the signatures and exceptions of `CudaSpectral`. `T` is `float` or `double`.

| Method | Contract |
|---|---|
| `ComplexCepstrum` | Length at least 2 and a power of two. After the forward transform the phase is unwrapped, the real part is `ln(magnitude + epsilon)`, the imaginary part is the unwrapped phase, then a complex inverse runs. `normalize` true keeps the `1/n`. The return value is `round(unwrapped[n/2] / π)`, and double returns that delay as `float` |
| `InverseComplexCepstrum` | The FFT length is the next power of two of the larger of the input, the output, and 2. `exp(real)` is multiplied by the linear phase restored from `delay` |
| `PowerCepstrum` | Natural log of magnitude plus `epsilon`, inverse transform, then `4 * x²` |
| `PhaseCepstrum` | Complex cepstrum written as the squared difference against the reversed index |
| `Hartley`, `HartleyInverse`, `HartleyNorm` | Real minus imaginary of an unnormalized forward FFT |
| `HartleyInverseNorm` | That result divided by `n` |
| `Goertzel` | Each output bin is an independent recurrence. A short input is zero-padded and a long input uses its leading samples. `fftSize` need not be a power of two |
| `Pmtm` | Window, hop, taper count, and FFT length follow the CUDA defaults. DPSS is the host sine-kernel iteration with 20 Jacobi sweeps, then an upload |
| `Pyulear`, `Pburg`, `Pcov` | The mean is removed first. The order is at least 1 and shorter than half the record. The spectrum is the power of the autoregressive polynomial at each bin |
| `LombScargle` | Times and samples have the same length. Mean removal and energy normalization are optional |

A covariance solve whose status is not 0 throws `InvalidOperationException`. Phase unwrapping, Levinson, Burg, and the covariance elimination run as one serial loop. Float Burg and covariance run on the host with the same loop as the main package, because the device's float accumulation does not meet the spectrum tolerance. The double forms of those two solvers stay on the device. Sine and cosine for the autoregressive spectrum are computed on the host and uploaded: `MathF` for float and `Math` for double. The other double transcendentals still round to float first.

`Pmtm` runs six adaptive-combine iterations. A positive sampling rate divides the spectrum, and every bin except DC and Nyquist is doubled. Hartley length is a power of two, and a multiple of that length is transformed row by row. `HartleyInverse` matches the forward transform.

## Frame features

`VulkanFeatures` follows `CudaFeatures`. Complete frames only, so the frame count is `(length - frameSize) / hop + 1`. A signal shorter than one frame throws. Output is frame-major. `FilterbankSpectrum` and `FilterbankNonlinearity` are public.

| Method | Contract |
|---|---|
| `Lpc` | Each frame writes `[error, a1, ..., a_order]`. Window and pre-emphasis come first, then the device sum `r(k) = Σ x[n] x[n-k]`, then Levinson |
| `Lpcc` | `order <= 0` uses `featureCount - 1`. Cepstral coefficients recur from the LPC coefficients. `lifterSize > 0` multiplies by the sine lifter |
| `Chroma` | `FilterBanks.Chroma` is evaluated in float on the host and uploaded. The spectrum is unnormalized power |
| `FilterbankFeatures` | Weights are row-major `[filters, bins]`. A null window is rectangular. A supplied window is applied when `rectangular` is false |

The nonlinearity is the raw value, a natural log, log10, `10 log10`, or a cube root. The cube root is `exp(0.33 * ln)`. Double logarithms and the lifter sine go through the float builtin. The autocorrelation products stay in the element type, so double is float64.

Pre-emphasis applies when the coefficient is greater than `1e-10`. The first sample of a frame that starts at 0 uses 0 as the previous sample. Later frames use the sample immediately before the frame start. A rectangular window is not multiplied. Frames are processed in blocks of at most 32. `Frames` returns the complete-frame count. Logarithms first raise the energy to the floor. The default floor is `float.Epsilon`, or `double.Epsilon` for double. Decibel conversion defaults to a floor of `1e-10`.

## Resampling

`VulkanResampler` uses the same length formulas as `CudaResampler`. The default low-pass is `DesignFilter.FirWinLp`. A kernel shorter than 64 uses `VulkanFir.Direct`. A longer kernel uses `VulkanBlockConvolver.OverlapSave`, with the FFT length rounded up from `4 * kernel length`.

| Method | Contract |
|---|---|
| `Interpolate` | Insert zeros, scale by the factor, then low-pass. Factor 1 copies |
| `Decimate` | Low-pass, then keep every `factor`-th sample |
| `Resample` | A lower rate is filtered with a 101-tap low-pass, then a windowed sinc. Nearly equal rates copy |
| `ResampleUpDown` | When both `up` and `down` are greater than 20 this calls `Resample`. Otherwise it inserts zeros, low-passes, and decimates |

`InterpolateLength`, `DecimateLength`, `ResampleLength`, and `ResampleUpDownLength` give the output length. A kernel supplied to decimation is applied before the stride. `Resample` defaults to order 15. The low-pass used while lowering the rate is 101 taps.

## What this package does not do

No `Half` or `BFloat16`. No dense linear algebra. No multi-queue submission, timeline semaphores, or sharing the device with a graphics renderer. No MoltenVK path. No GPU mode on `ComputingContext`. Arbitrary-length DFTs stay on the FFTW extension. NVIDIA spectral work stays on the CUDA extension.

# Vorcyc® Mathematics

High-performance **.NET 10** math library: SIMD/parallel CPU numerics, signal processing, deep learning, machine learning, statistics, linear algebra, and calculus.

![VMath logo](https://raw.githubusercontent.com/vorcyc/Vorcyc.Mathematics/main/docs/logos/logo1.png)

**Version:** 0.12.2 · **TFM:** `net10.0` · **NuGet:** `Vorcyc.Mathematics`

[中文](readme_zh.md)

Vorcyc® Mathematics targets **.NET 10+**, emphasizing SIMD and parallel CPU performance, accurate numerics, and modular APIs for DSP, deep learning, and classical ML.

> **Minimum target: .NET 10.0**

---

## Features

- SIMD-accelerated CPU execution
- CPU dispatch via `ComputingContext` (`Auto`, `Scalar`, `PreferSimd`, `PreferParallel`)
- Generic math (`INumber`, spans, tensors)
- **No GPU in the main package** — CPU-only; ILGPU removed (see [GPU policy](wiki/wiki_en/Module_GPU_Policy.md))

## Dependencies

- `System.Numerics.Tensors` 10.0.9

---

## Modules

**Core** — arrays, constants, RNG, trigonometry, pinnable buffers.  
→ [wiki/wiki_en/Module_Core.md](wiki/wiki_en/Module_Core.md)

**ComputingContext** (`Vorcyc.Mathematics.Dispatch`) — CPU preference (`Auto`, `Scalar`, `PreferSimd`, `PreferParallel`) and `ComputingScope`. Integrated into FFT, statistics, linear algebra, calculus, signal analysis, control, identification, geometry, graphs, curve fitting, machine learning, and `Trainer.Fit*` numerical kernels. A null or omitted context keeps resolving: explicit argument, then `ComputingScope`, then the context installed by `Configure` (initially `Auto`). `Auto` uses each method's cut points (built-in, or a host-installed `DispatchBenchmark` profile). `Scalar` never starts threads and runs the scalar kernel. `PreferSimd` never starts threads. `PreferParallel` uses a parallel kernel when one exists and ignores the size line. Neural layers do not accept these four modes; batch loops stay on `NeuralParallel` and go parallel by work size. `ForEach` uses one shared `foreach` parallel line. GPU packages do not read this type. Precision is the type argument written by the caller. A wider computation writes `<double>`. Dedicated double kernels exist for the transforms and signal surfaces listed in [docs/精度入口.md](docs/精度入口.md).  
→ [wiki/wiki_en/Module_ComputingContext.md](wiki/wiki_en/Module_ComputingContext.md)

**Deep learning (0.9)** — `BatchTensor` (NHWC), `BatchSequential` / `Sequential`, 20+ batch layers, `Trainer.Fit*`, `ModelSerializer` v3.  
→ [wiki/wiki_en/Module_DeepLearning.md](wiki/wiki_en/Module_DeepLearning.md)

**Linear algebra**  
→ [wiki/wiki_en/Module_LinearAlgebra.md](wiki/wiki_en/Module_LinearAlgebra.md)

**Machine learning (0.9+)** — classifiers, regressors, pipelines, trees/forests, boosting, CV, grid search; Isolation Forest + JSON snapshots (0.10.11) & GPR `PredictStd` (0.10.10); CurveFitting SIMD large-N `StackOverflow` fix (0.10.16); classic `CurveFitter` methods take `CancellationToken` (0.10.17); `PCA<T>` out-of-sample `Transform` (0.10.18). **0.11.0:** one-class SVM, local outlier factor, ECOC, kernel naive Bayes, neural-network classifier, and a cross-validated classifier that can `Predict`.  
→ [wiki/wiki_en/Module_MachineLearning.md](wiki/wiki_en/Module_MachineLearning.md)

**Signal processing** — **`SignalFp32` / `SignalSegmentFp32`** as primary time-domain APIs; FFT (`TransformToFrequencyDomain` uses SoA `FftButterflyFp32` from 0.10.12), generic `Fft<T>` / `RealFft<T>` / `HilbertTransform<T>` facades (0.10.18), `Convolver<T>` / `OlaBlockConvolver<T>` / `ComplexConvolver<T>` / `Operation.Convolve<T>` (0.10.19), empty zpk `ZpToTf([])` → `[1]` (0.10.20), mode decomposition stays in `T` (0.10.18), `IirFilter<T>` / `FirFilter<T>` / `ZiFilter<T>` / FDA-in-`T` (0.10.18), Welch (`AveragePeriodogram` complete windows + `ComputingContext` from 0.10.13; SciPy onesided scale / periodic windows / spectrum helpers from 0.10.14), `FrequencyDomainFp32.IndexToFrequency` uses FFT `TransformLength` (0.10.15), pink noise via Paul Kellet (`PinkNoiseGeneratorFp32`, 0.10.14), filters, MFCC, effects. **0.11.0:** `cpsd` / `mscohere` / `tfestimate`, multitaper and parametric spectra (`pmtm`, `pyulear`, `pburg`, `pcov`), and system identification (`IdDataFp32`, `arx` / `armax` / `oe` / `bj`, `n4sid` / `ssest`, `tfest`, `compare` / `resid` / `sim`). **0.11.1:** adaptive filters (`Filters.Adaptive`: fixed `RlsFilterFp32` / `NlmsFilterFp32` and 30+ algorithms — LMS family, RLS / QRD-RLS / least-squares lattice / sliding-window RLS, frequency-domain, complex-valued, multichannel, Volterra and kernel filters, line enhancer, adaptive notch, hum canceller, FxLMS), plus fixes in the `Change…` methods (`Tf` out of sync), `TransferFunctionFp32.NormalizeAt` (NaN in single precision), the argument checks of the pole-filter designs (and the order of every prototype) and the band-stop / band-pass designs (found while re-checking Chebyshev II); the adaptive filters validate their numeric arguments and ignore non-finite samples. **0.11.2:** Kalman trend filter and smoother (`Filters.Kalman`: `KalmanTrendFp32.Filter` / `Smooth` for the local-level and local-trend models — causal and fixed-interval (RTS) estimates, missing samples, an outlier gate that gives way to a real level change, automatic measurement variance, state standard deviation / slope / standardized innovations, equivalent-window helpers — and the streaming `KalmanTrendFilterFp32`). **0.11.3:** sine, cosine, square, sawtooth and triangle generators compute the phase in double precision and still write `float` samples, so a long tone no longer loses its fractional phase after about 2^24 samples.  
→ [wiki/wiki_en/Module_SignalProcessing.md](wiki/wiki_en/Module_SignalProcessing.md)

**Numerics** — extended integer/float/complex/rational types.  
→ [wiki/wiki_en/Module_Numerics.md](wiki/wiki_en/Module_Numerics.md)

**Statistics** — reductions, distributions, time series (Holt / Holt–Winters terminal state + `ForecastHolt` recurrence, 0.10.18), extreme values. **0.11.0:** Holt model that estimates smoothing weights, multiplicative Holt–Winters, ARIMA / SARIMA, GARCH, and VAR.  
→ [wiki/wiki_en/Module_Statistics.md](wiki/wiki_en/Module_Statistics.md)

**Calculus** — integration, derivatives, ODEs, root finding, series.  
→ [wiki/wiki_en/Module_Calculus.md](wiki/wiki_en/Module_Calculus.md)

The module pages also describe the strengthened numerical interfaces. Arbitrary-length FFT reuses the power-of-two transform, and other lengths use Bluestein. Null space, eigenvectors, partial decompositions, and complex eigenvalues follow the corrected linear-algebra results. Sparse matrices add triplet construction, element access, addition, subtraction, conjugate gradient, and GMRES. Complex matrices add determinant, inverse, and singular value decomposition. Control analysis uses the Hamiltonian Riccati solution, negative feedback, interpolated margins, and directional step overshoot, and it adds continuous step response, the transfer-function matrix, controllability, observability, observer gain, and continuous-to-discrete conversion. Multi-input state-space identification estimates `A`, `B`, `C`, and `D` from data. Signal analysis adds complex continuous-wavelet coefficients, scale-weighted inverse reconstruction, complex-spectrum reassignment, instantaneous-frequency synchrosqueezing, constrained passband FIR design, wavelet-packet levels, and wavelet reconstruction. Cone and semidefinite search use interior-point iteration and report the constraint residual. Linear models report covariance, the coefficient of determination, and t statistics. Generalized linear models report standard errors, deviance, and convergence. Regression forests report out-of-bag error. Heat and wave solvers accept boundary conditions. Sequence layers include bidirectional LSTM, bidirectional GRU, and multi-head attention. Named double-precision types include `TensorFp64`, `Tensor4DFp32`, `Tensor4DFp64`, `SignalFp64`, `ComplexDiscreteSignalFp64`, `IdDataFp64`, `PolynomialModelFp64`, and `StateSpaceModelFp64`.

Further numerical interfaces cover generalized eigenvalues and left eigenvectors, sparse and banded factorizations, complex sparse matrices, matrix norms, and the discrete Lyapunov equation. Polynomials add discrete partial fractions and rational approximation. Interpolation adds grid splines, Makima interpolation, and smoothing splines. Delay, boundary-value, event, and dense-output solvers gain the corresponding remaining methods, together with a one-dimensional parabolic system and planar finite elements. Signal analysis adds the chirp Z transform, the Walsh-Hadamard transform, cross-covariance, N-dimensional convolution, and the remaining wavelet transforms. Statistics and learning add mixed-effects, stepwise, robust, and quantile regression, kernel density, additional tests, survival models, matrix factorization, multidimensional scaling, support vector regression, and least-squares boosting. Control analysis adds discretization methods, responses, Nichols data, singular-value responses, all margin crossings, PID tuning, Kalman gain, model reduction, LQG, and H2 and H-infinity state feedback. Identification adds parameter covariance, order selection from the singular-value gap, and grey-box estimation. Geometry adds three-dimensional hulls, tetrahedralization, Voronoi cells, alpha shapes, and polygon intersection, union, and difference. Graphs add all-pairs shortest paths, maximum flow, minimum cut, topological order, strongly connected components, and PageRank. Methods whose independent work can be split by element or by row accept an optional `ComputingContext` where the signature provides one, and that work follows the context.

---

## Extension packages

**FFTW** (`Vorcyc.Mathematics.Extensions.FFTW`, 0.12.2) — native FFTW bindings for high-performance DFTs (package version aligned; no FFTW API change).  
→ [wiki/wiki_en/Module_Extensions_FFTW.md](wiki/wiki_en/Module_Extensions_FFTW.md)

**CUDA** (`Vorcyc.Mathematics.Extensions.Cuda`, 0.12.2) — optional GPU path for `float`, `double`, `Half`, and `BFloat16`. Loads `nvcuda.dll` and JITs embedded PTX. No CUDA Toolkit. Explicit `CudaBuffer`, `CudaFft`, `CudaOps`, `CudaFir`, and `CudaDct` (FIR, DCT, MDCT, MFCC, cross spectrum, resampling, spectral estimation, and LPC). `ComputingContext` stays CPU-only. NVIDIA stays on this package.  
→ [wiki/wiki_en/Module_Extensions_Cuda.md](wiki/wiki_en/Module_Extensions_Cuda.md)

**Vulkan** (`Vorcyc.Mathematics.Extensions.Vulkan`, 0.12.2) — optional float and double DSP for a Vulkan 1.2 compute device. Double needs `shaderFloat64`. Loads `vulkan-1.dll` and runs embedded SPIR-V. No Vulkan SDK at runtime. Explicit `VulkanBuffer<T>`, `VulkanFft`, `VulkanOps`, `VulkanFir`, `VulkanSpectral`, `VulkanDct`, `VulkanFeatures`, and `VulkanResampler` (FIR, DCT, MDCT, MFCC, cross spectrum, resampling, spectral estimation, cepstra, Hartley, Goertzel, and LPC). `ComputingContext` stays CPU-only.  
→ [wiki/wiki_en/Module_Extensions_Vulkan.md](wiki/wiki_en/Module_Extensions_Vulkan.md)

---

## Quick start

```powershell
dotnet add package Vorcyc.Mathematics

dotnet build targets/dotNET10_Portable/dotNET10_Portable.csproj -c Release
dotnet run --project Examples/Core_example -c Release
```

```powershell
dotnet run --project TESTS/core_module_test/core_module_test.csproj -c Release
dotnet run --project TESTS/DL_module_test/DL_module_test.csproj -c Release
```

---

## Solution layout

| Path | Purpose |
|------|---------|
| `shared projects/` | Shared `.projitems` compiled into the portable package |
| `targets/dotNET10_Portable/` | Main NuGet project (`Vorcyc.Mathematics`) |
| `targets/dotNET10_Portable_Extensions_FFTW/` | Optional FFTW native extension |
| `targets/dotNET10_Portable_Extensions_Cuda/` | Optional CUDA extension (driver + embedded PTX) |
| `targets/dotNET10_Portable_Extensions_Vulkan/` | Optional Vulkan extension (driver `vulkan-1.dll` + embedded SPIR-V) |
| `TESTS/` | Module test executables |
| `Examples/` | Standalone sample apps (not on NuGet) |
| `benchmarks/` | BenchmarkDotNet projects |
| `wiki/wiki_en/` | English wiki (`HOME.md`; packed as NuGet README) |
| `wiki/wiki_hans/` | Simplified Chinese wiki (independent) |
| `docs/` | Architecture, conventions, license, logos |

Open `Vorcyc.Mathematics.slnx` in Visual Studio or build individual projects with `dotnet`.

---

## Examples

Standalone projects under `Examples/` (not shipped on NuGet):

| Project | Focus | Command |
|---------|--------|---------|
| `Core_example` | ComputingContext, matrix multiply, VectorSpan | `dotnet run --project Examples/Core_example` |
| `SignalProcessing_example` | SignalFp32, FFT, MFCC, filters | `dotnet run --project Examples/SignalProcessing_example` |
| `DeepLearning_example` | Training, CNN+MLP, serialization | `dotnet run --project Examples/DeepLearning_example` |
| `Audio_example` | NAudio WAV I/O, MFCC classifier | `dotnet run --project Examples/Audio_example` |
| `MachineLearning_example` | Tabular ML pipelines | `dotnet run --project Examples/MachineLearning_example` |
| `Calculus_example` | Integration, ODE, root finding | `dotnet run --project Examples/Calculus_example` |
| `Colorization_example` | ColorNet / ChromaGAN (Emgu.CV, Windows) | `dotnet run --project Examples/Colorization_example` |
| `Cuda_example` | CUDA FFT, spectral DSP, dense linear algebra | `dotnet run --project Examples/Cuda_example` |
| `Vulkan_example` | Vulkan FFT, estimators, decimation | `dotnet run --project Examples/Vulkan_example` |
| `FFTW_example` | FFTW complex DFT and Hilbert transform | `dotnet run --project Examples/FFTW_example` |

→ [wiki/wiki_en/Module_Examples.md](wiki/wiki_en/Module_Examples.md)

---

## Documentation

| Document | Role |
|----------|------|
| **README.md** (this file) | English solution overview |
| **readme_zh.md** | Chinese solution overview |
| **[docs/文档.md](docs/文档.md)** | Documentation map |
| **[docs/架构.md](docs/架构.md)** | Repository structure, precision layers, dispatch spine |
| **[docs/约定.md](docs/约定.md)** | Cross-cutting conventions: precision entries, ComputingContext, benchmark cuts, neural batch loops |
| **[docs/精度入口.md](docs/精度入口.md)** | Float / double / generic entries and SIMD hot spots |
| **wiki/wiki_en/HOME.md** | English wiki home — full API manuals (NuGet README source) |
| **wiki/wiki_hans/HOME_zh.md** | Chinese wiki home — full API manuals |

The two wikis are maintained independently. This solution README is a separate entry point and does not replace the wikis.

---

## License

See [docs/License.txt](docs/License.txt).

# Vorcyc® Mathematics — CUDA

Optional GPU path for [Vorcyc® Mathematics](https://www.nuget.org/packages/Vorcyc.Mathematics) 0.12.3. It loads `nvcuda.dll` from the NVIDIA driver and JITs embedded PTX. It does not ship the CUDA Toolkit, cuFFT, cuBLAS, NVRTC, or a bundled runtime.

`ComputingContext` stays a CPU policy. These types do not replace `FftFp32` or `RealFftFp32`.

Without a driver the assembly still loads. `CudaDevice.IsAvailable` is false, and a compute call throws `CudaException`.

## Element types

`CudaBuffer<T>`, `CudaFft`, `CudaOps`, `CudaSpectral`, `CudaFir`, `CudaDct`, `CudaResampler`, and `CudaFeatures` accept `float`, `double`, `System.Half`, and `BFloat16`. Any other `T` throws `NotSupportedException` before the driver is used.

`Half` and `BFloat16` are storage formats. Values are widened to `float`, the float kernels run, and the result is rounded back. `BFloat16` needs compute capability 8.0. Float, double, and half keep working on older devices that can load the `sm_75` image.

`CudaLinear` accepts `float` and `double` only. Half and bfloat16 dense products throw before the device is touched.

## What is included

- Power-of-two complex and real FFT. `ComplexInverse` and `RealInverse` divide by `n`.
- Elementwise math, reductions, unfold, and overlap-add.
- Spectral helpers: STFT magnitude and phase, Griffin–Lim, Welch, cross spectrum, coherence, transfer-function estimate, Hilbert, cepstra, Hartley, Goertzel, multitaper and autoregressive spectra, Lomb–Scargle, convolution, cross-correlation, filter banks, and MFCC.
- Direct FIR and overlap-add / overlap-save block convolution.
- DCT-I, DCT-II, DCT-III, DCT-IV, and MDCT, each with an unnormalized and a normalized form.
- Resampling: interpolate, decimate, windowed sinc, and up-then-down.
- Frame features: LPC, LPCC, chroma, and a caller-supplied filter bank.
- Dense products, transpose, Cholesky, partial-pivot LU, and normal-equation least squares.

An FFT length that is not a power of two stays on `Vorcyc.Mathematics.Extensions.FFTW`. There is no IIR, no QR or SVD, and no neural-network training in this package.

## Quick start

```csharp
using Vorcyc.Mathematics.Extensions.Cuda;

if (!CudaDevice.IsAvailable)
    return;

using var source = new CudaBuffer<float>(host.Length);
using var destination = new CudaBuffer<float>(host.Length);
source.Upload(host);
CudaOps.Scale(source, destination, 2f);
destination.Download(scaled);
```

Calls share one primary context and run one after another.

## Documentation

- [CUDA extension](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_en/Module_Extensions_Cuda.md)
- [CUDA 扩展](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_hans/Module_Extensions_Cuda_zh.md)
- [GPU policy](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_en/Module_GPU_Policy.md)

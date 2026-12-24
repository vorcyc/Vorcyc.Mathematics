# Vorcyc® Mathematics — Vulkan

Optional GPU path for [Vorcyc® Mathematics](https://www.nuget.org/packages/Vorcyc.Mathematics) 0.12.2. It runs float and double DSP on a Vulkan 1.2 compute device: it loads `vulkan-1.dll` from the driver and executes embedded SPIR-V. It does not ship a loader, a shader compiler, validation layers, or a third-party binding.

`ComputingContext` stays a CPU policy. These types do not replace `FftFp32` or `RealFftFp32`. NVIDIA spectral work stays on `Vorcyc.Mathematics.Extensions.Cuda`. This package can still run when an NVIDIA driver exposes Vulkan. It does not switch that device over to CUDA.

Without a loader or an eligible device the assembly still loads. `VulkanDevice.IsAvailable` is false, and a compute call throws `VulkanException`. `VORCYC_VULKAN_DISABLE=1` hides the device even when one is present.

## Element types

`VulkanBuffer<T>` holds `float` or `double`. Any other `T` throws `NotSupportedException` before the device is touched. There is no `Half` or `BFloat16`.

Double needs `shaderFloat64`. A device without that feature stays available for float. A double call then throws `VulkanException`. `VulkanDevice.Info.SupportsDouble` reports whether a double FFT pipeline was created.

The default device is the discrete GPU with the most device-local memory. `VulkanDevice.UseDevice(index)` selects an eligible device and must run before the first probe. CPU and virtual devices are skipped.

## What is included

- Power-of-two complex and real FFT. `ComplexInverse` and `RealInverse` divide by `n`.
- Elementwise math, reductions, unfold, and overlap-add.
- Direct FIR and overlap-add / overlap-save block convolution.
- Spectral helpers: STFT magnitude and phase, Griffin–Lim, Welch, cross spectrum, coherence, transfer-function estimate, Hilbert, cepstra, Hartley, Goertzel, multitaper and autoregressive spectra, Lomb–Scargle, convolution, cross-correlation, filter banks, and MFCC.
- DCT-I, DCT-II, DCT-III, DCT-IV, and MDCT.
- Frame features: LPC, LPCC, chroma, and a caller-supplied filter bank.
- Resampling: interpolate, decimate, windowed sinc, and up-then-down.

There is no dense linear algebra in this package. An FFT length that is not a power of two stays on `Vorcyc.Mathematics.Extensions.FFTW`.

## Quick start

```csharp
using Vorcyc.Mathematics.Extensions.Vulkan;

if (!VulkanDevice.IsAvailable)
    return;

using var source = new VulkanBuffer<float>(host.Length);
using var destination = new VulkanBuffer<float>(host.Length);
source.Upload(host);
VulkanOps.Scale(source, destination, 2d);
destination.Download(scaled);
```

Calls share one compute queue and run one after another.

## Documentation

- [Vulkan extension](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_en/Module_Extensions_Vulkan.md)
- [Vulkan 扩展](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_hans/Module_Extensions_Vulkan_zh.md)
- [GPU policy](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_en/Module_GPU_Policy.md)

# Vorcyc® Mathematics — FFTW

.NET wrapper over FFTW for [Vorcyc® Mathematics](https://www.nuget.org/packages/Vorcyc.Mathematics) 0.12.3. It uses `PinnableArray<T>`, `ComplexFp32`, and `System.Numerics.Complex` from the main library.

The managed wrapper is MIT-licensed. This package does not ship FFTW. Install the native FFTW libraries yourself:

- `libfftw3f-3.dll` — single precision
- `libfftw3-3.dll` — double precision

On Windows, put both DLLs next to the application executable, or add their directory to `PATH`. Official builds are at [https://www.fftw.org/](https://www.fftw.org/). If the loader cannot find the DLL, the first call throws `DllNotFoundException`.

FFTW is licensed under the GNU GPL. See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) and [COPYING](COPYING).

Lengths do not have to be powers of two. That is the path to use when `Vorcyc.Mathematics.Extensions.Cuda` or `Vorcyc.Mathematics.Extensions.Vulkan` cannot take the size. These types do not replace `FftFp32` or `RealFftFp32`.

## Transforms

`Dft1D`, `Dft2D`, `Dft3D`, and `DftND` are static partial classes. The same names cover single and double precision.

| Precision | Complex element | Real element |
|---|---|---|
| Single | `ComplexFp32` | `float` |
| Double | `Complex` | `double` |

One dimension accepts complex-to-complex, real-to-complex, and complex-to-real, in place and out of place. Two and three dimensions are complex-to-complex. N dimensions accepts all three layouts. Overloads take `Span<T>`, a pinned `PinnableArray<T>`, or a pointer. The default planner flag is `fftw_flags.Estimate`.

A real-to-complex transform writes `N/2+1` bins. The matching complex-to-real inverse reads that half spectrum and writes `N` real samples. Its overloads take an optional scale.

`RealToRealTransforms` covers half-complex (`R2HC` / `HC2R`), the discrete Hartley transform, and 2D, 3D, and N-D real-to-real kinds.

FFTW does not divide by `N`. After a complex inverse, scale the buffer yourself. `PinnableArray<T>.ScaleInPlace`, in `Vorcyc.Mathematics.Extensions.FFTW.Helpers`, multiplies by `1/N`.

The methods are not safe to call at the same time on buffers that overlap.

## Other entry points

- `HilbertTransformFp32.ComputeHilbertTransform` builds the analytic signal for a `float` or `double` span. `Hilbert(cos)` of an integer number of cycles is `sin`.
- `EnvelopeComputer.ComputeHilbertEnvelope` returns the upper and lower envelopes. `LowerEnvelopeMode.Symmetric` negates the upper envelope. `Independent` runs the transform on the negated signal.
- `SignalExtension.TransformToFrequencyDomainFFTW` accepts `SignalFp32`, `SignalSegmentFp32`, and `ModifiableTimeDomainSignalFp32`, with an optional window.
- `Utilities` measures the adds, multiplies, and fused multiply-adds of a one-dimensional complex plan (`MeasureFlopsFor1DComplexForward_Single` and the double and backward twins) and prints that plan (`PrintPlan1DComplexForward_Single` and the matching twins).

## Quick start

```csharp
using Vorcyc.Mathematics.Extensions.FFTW;
using Vorcyc.Mathematics.Numerics;

var input = new ComplexFp32[n];
var spectrum = new ComplexFp32[n];
var back = new ComplexFp32[n];

Dft1D.Forward(input, spectrum);
Dft1D.Inverse(spectrum, back);

float scale = 1f / n;
for (int i = 0; i < n; i++)
{
    back[i] = new ComplexFp32(back[i].Real * scale, back[i].Imaginary * scale);
}
```

## Documentation

- [FFTW extension](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_en/Module_Extensions_FFTW.md)
- [FFTW 扩展](https://github.com/vorcyc/Vorcyc.Mathematics/blob/main/wiki/wiki_hans/Module_Extensions_FFTW_zh.md)

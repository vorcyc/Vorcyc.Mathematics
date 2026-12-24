Location: [Home](HOME) / [Signal processing](Module_SignalProcessing) / [System identification](Module_SignalProcessing_Identification)

# Signal processing module
## System identification (0.11.0)

`Vorcyc.Mathematics.SignalProcessing.Identification` estimates single-input, single-output discrete models from an input and an output record. Nonparametric spectra stay on [Operation](Module_SignalProcessing_Operations#19-spectral-estimates-0110): `TfEstimate` is `Pxy / Pxx`, and `Tfest` below is a parametric output-error transfer function.

> All types below are in namespace: `Vorcyc.Mathematics.SignalProcessing.Identification`

`Arx`, `Armax`, `Oe`, `Bj`, `N4Sid`, and the other estimators have one generic body. The existing `float` methods (`Arx(IdDataFp32)` and the rest) call `<float>` and are the same path. Precision is the type argument written by the caller.

`float` phase loses its fraction after about 2^24 samples. `float` power sums, least squares, inverse correlation matrices, and Kalman covariances stay in `float`. That differs from the previous double-then-cast results. Under weak excitation a `float` inverse correlation matrix hits its growth limit sooner. `Compare(IdDataFp32)` still returns `double` by converting the single `float` percentage.

Precision is the type argument written by the caller. A wider solve writes `<double>`. The library does not widen a `float` path. FFT other than `float` or `double` needs `FftBackend<T>.Register`. Small identification matrices stay scalar.

---

:ledger: Contents
- :bookmark: [IdDataFp32](#iddata32)
- :bookmark: [Polynomial models](#polynomial-models)
- :bookmark: [State-space models](#state-space-models)
- :bookmark: [SystemIdentification](#systemidentification)

---

## IdDataFp32

A session holds the output, an optional input of the same length, and a sample time greater than zero.

- `public IdDataFp32(float[] output, float[]? input, float sampleTime)`
- `public static IdDataFp32 TimeSeries(float[] output, float sampleTime = 1f)` — output only.
- `public static IdDataFp32 FromInputOutput(float[] input, float[] output, float sampleTime = 1f)`
- `Output`, `Input`, `SampleTime` (`float` seconds), `Samples`

`IdData<T>(T[] output, T[]? input, double sampleTime)` is the generic session. `SampleTime` stays `double` on `IdData<T>` (a clock interval). `Arx<T>(IdData<T>)` is the generic body. Precision is the type argument written by the caller.

Polynomial estimators need an input. A time-series session is for simulation and residual checks of a model that already exists.

## Polynomial models

`PolynomialModelFp32` is the plant `A y = B/F u + C/D e`.

`A = [1, a1, …]` means `y + a1 y(t-1) + …`. The same left-side convention is used for `F` and `D`. `B` and `C` are the usual right-side coefficients. `Delay` is the input lag `nk`.

- `public static PolynomialModelFp32 Arx(IdDataFp32 data, int na, int nb, int nk = 1)`
- `public static PolynomialModelFp32 Armax(IdDataFp32 data, int na, int nb, int nc, int nk = 1)` — extended least squares, 8 iterations.
- `public static PolynomialModelFp32 Oe(IdDataFp32 data, int nb, int nf, int nk = 1)` — seeded from ARX, then 12 output-error iterations; the lowest simulation error is kept.
- `public static PolynomialModelFp32 Bj(IdDataFp32 data, int nb, int nc, int nd, int nf, int nk = 1)` — output-error plant, then an ARMA fit of the simulation residual for `C` and `D`.
- `public float[] Simulate(IdDataFp32 data)` — noise-free. The denominator is `F` when it has more than one coefficient, otherwise `A`. The first `max(order, delay)` measured outputs are copied as the initial condition.

`Kind`, `A`, `B`, `C`, `D`, `F`, and `Delay` are the estimated pieces. The same four estimators are also on `SystemIdentification`.

## State-space models

`StateSpaceModelFp32` is `x(t+1) = A x + B u`, `y = C x + D u`.

- `public StateSpaceModelFp32(float[,] a, float[,] b, float[,] c, float[,] d)`
- `public int Order`
- `public static StateSpaceModelFp32 N4Sid(IdDataFp32 data, int order)` — subspace estimate. The record must be at least `4 * max(order + 1, 2 * order)` samples. A spectral radius above 0.98 scales `A` by `0.98 / ρ`.
- `public float[] Simulate(IdDataFp32 data)` — the initial state is estimated from the measured output of that session, then the input is applied.

## SystemIdentification

- `Arx`, `Armax`, `Oe`, `Bj`, `N4Sid` — the estimators above.
- `public static StateSpaceModelFp32 Ssest(IdDataFp32 data, int order)` — keeps the N4SID model unless an output-error model with `nf = order` and `nk = 0` has a higher `Compare`. The output-error winner is returned in controllable canonical form, with the delay as leading zeros in the numerator.
- `public static TransferFunctionFp32 Tfest(IdDataFp32 data, int poles, int zeros, int delay = 0)` — output-error model with `nb = zeros + 1` and `nf = poles`. `delay` defaults to 0, so a one-sample delay has to be passed in. The numerator is `b0 + b1 z^{-1} + …`, with a leading zero for each delay sample.
- `public static float[] Sim(IIdentifiedModelFp32 model, IdDataFp32 data)`
- `public static float[] Resid(IIdentifiedModelFp32 model, IdDataFp32 data)` — measured output minus the simulation.
- `public static double Compare(IIdentifiedModelFp32 model, IdDataFp32 data)` — `100 * (1 - ||y - ŷ|| / ||y - mean(y)||)`.

```csharp
using Vorcyc.Mathematics.SignalProcessing.Identification;

var data = IdDataFp32.FromInputOutput(input, output, sampleTime: 1f);
PolynomialModelFp32 arx = SystemIdentification.Arx(data, na: 1, nb: 1, nk: 1);
double fit = SystemIdentification.Compare(arx, data);
float[] residual = SystemIdentification.Resid(arx, data);

var tf = SystemIdentification.Tfest(data, poles: 1, zeros: 0, delay: 1);
var ss = SystemIdentification.N4Sid(data, order: 2);
float[] simulated = SystemIdentification.Sim(ss, data);
```

## Multi-input identification

MimoIdData<T> stores inputs and outputs indexed by sample and channel. MimoIdDataFp32 and MimoIdDataFp64 are the named types.

MimoIdentification.Arx estimates a multi-input ARX model. TransferFunctionEstimate returns numerators and denominators. StateSpaceEstimate estimates `A`, `B`, `C`, and `D` from the input and output records, using Markov-parameter regression and the singular value decomposition of the block Hankel matrix. The estimated models have single-precision and double-precision named types. The ARX result includes parameter covariance, and the state-space result includes the covariance of the Markov coefficients. `StateSpaceEstimateByGap` selects the order from the largest singular-value gap. The specified-order entry is unchanged. `GreyBoxIdentify` estimates parameters of a given state equation by prediction error.

`Arx`, `TransferFunctionEstimate`, `StateSpaceEstimate`, `StateSpaceEstimateByGap`, and `GreyBoxIdentify` accept an optional `ComputingContext`. Independent covariance column solves follow that context. Each solve stays sequential internally. Grey-box Gram construction follows the context by column. Prediction residual writes and state-component updates follow the context. Simulation stays sequential. Order selection forwards the context to the estimate. If balancing fails, the fallback diagonal extraction follows the context. A null context is unspecified and resolves the explicit argument, then `ComputingScope`, then the context installed by `Configure` (initially `Auto`).

IdDataFp64, PolynomialModelFp64, and StateSpaceModelFp64 are the double-precision named types. They forward to `IdData<double>`, `PolynomialModel<double>`, and `StateSpaceModel<double>`. IdDataFp32, PolynomialModelFp32, and StateSpaceModelFp32 remain the single-precision named types.

ContinuousTransfer is the continuous-time identification entry. It estimates numerator and denominator coefficients from sampled input and output.

The existing single-input IdData<T> estimators are unchanged.

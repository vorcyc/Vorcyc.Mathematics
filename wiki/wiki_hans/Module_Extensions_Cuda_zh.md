Location: [首页](HOME_zh) / [CUDA 扩展](Module_Extensions_Cuda_zh)

# CUDA 扩展

`Vorcyc.Mathematics.Extensions.Cuda` 是可选包。它加载 NVIDIA 驱动（`nvcuda.dll`）并 JIT 内嵌 PTX，不携带 CUDA Toolkit、cuFFT、cuBLAS、NVRTC，也不捆绑运行时。没有驱动时类型仍可加载，计算调用抛出 `CudaException`。

> 程序集名：Vorcyc.Mathematics.Extensions.Cuda  
> 命名空间：Vorcyc.Mathematics.Extensions.Cuda  
> 包版本：0.12.2  
> 依赖：Vorcyc.Mathematics。没有本地 DLL。

主包仍然只在 CPU 上计算。`ComputingContext` 没有改，也没有 GPU 模式。这些类型不替换 `FftFp32` 或 `RealFftFp32`。主包不带 CUDA 的原因见 [GPU 策略说明](Module_GPU_Policy_zh)。

---

## 设备

`CudaDevice.IsAvailable` 探测一次驱动并缓存。`CudaDevice.Info` 给出名称、算力、多处理器数量和驱动版本。`CudaBuffer<T>` 是显存分配，可以上传、下载和清零。调用串行在同一个主上下文上。

## 元素类型

`CudaFft`、`CudaOps`、`CudaSpectral`、`CudaFir`、`CudaDct`、`CudaResampler`、`CudaFeatures` 是泛型。`T` 可以是 `float`、`double`、`System.Half` 或 `BFloat16`。其他类型在接触驱动之前抛出 `NotSupportedException`。传入 `CudaBuffer<float>` 时 `T` 仍由参数推断，原来的 float 调用不用改写法。

`float` 和 `double` 按各自宽度运算。`Half` 和 `BFloat16` 只作为存储格式：读入时提升到 `float`，走 float 的核，写回时按向偶数舍入收到该格式。调用方的缓冲区仍是 16 位。`BFloat16` 是本包里的 2 字节结构。half 使用 `System.Half`。

主映像的目标是 `sm_75`，里面包含 half 与 float 的转换，Turing 及更新的卡可以加载。bfloat16 的转换在第二份映像里，目标是 `sm_80`。设备算力低于 8.0 时，`BFloat16` 调用抛出 `CudaException`，这份映像不会加载。float、double 和 half 照常可用。

TF32、FP8、FP6、FP4 不是元素类型。TF32 在这里没有独立的数组元素。后三种是子字节或张量核格式，对不上按元素寻址的缓冲区。

在消费级显卡上，double 比 float 慢很多。多出来的精度在变换里，不在第二套窗函数里：窗仍来自 float 的 `WindowBuilder`，上传前再转换成 `T`。

## 变换

`CudaFft` 只做 2 的幂次。

| 方法 | 约定 |
|---|---|
| `ComplexForward` | 不归一化，负指数 |
| `ComplexInverse` | 除以 `n` |
| `RealForward` | `n/2+1` 个频点，直流和 Nyquist 的虚部清零 |
| `RealInverse` | 除以 `n`，正变换再反变换还原信号 |

`n == 1` 是恒等。批量按行优先排列。

能放进默认 48KB 共享内存的长度用一次 radix-4 Stockham，长度不是 4 的幂时末级再用一次 radix-2。复数 float 到 4096。复数 double 到 2048。half 和 bfloat16 提升之后走 float 的这一档，不按 2 字节重算共享内存。更长的变换做一次 four-step：列 FFT、乘旋转因子、行 FFT，再转置回正常顺序。float 到 2^24。double 到 2^22。旋转因子在主机上用 double 算好，再按运算宽度存储。

实数变换把偶奇样本打包成半长复数 FFT，再做与 `RealFftFp32` 相同的后处理。反变换除以 `n`。

## 逐元素、归约、分帧

`CudaOps` 包括缩放、相乘、复数相乘、模、模平方、带下限的对数、atan2、sin、cos、极坐标、求和、最大值、超过阈值的计数、按列求和、由种子决定的随机相位、unfold 和 overlap-add。float 和两种窄格式走 float 运算。double 有自己的 sin、cos、对数、atan2 和归约。窄格式的归约在 float 中完成，标量结果再舍入。

`RandomPhase` 把相位填进 `[0, 2π)`。相同的种子和索引得到相同的值。

## 频谱辅助

`CudaSpectral` 把中间频谱留在显存里。

| 方法 | 约定 |
|---|---|
| `MagnitudePhase` / `InverseMagnitudePhase` | `StftFp32` 的幅相谱和反变换，包含末尾那个不完整帧 |
| `GriffinLim` | 迭代重建。第一次迭代用 `initial` 或 `seed` |
| `Welch` | 只用完整窗，缩放与 `Operation.Welch` 相同 |
| `Cpsd` | 平均 `conj(X) Y`，再走同样的 Welch 缩放，直流和 Nyquist 再乘 1/2 |
| `Mscohere` | 缩放前的 `|Pxy|² / (Pxx Pyy)`。自功率不大于 0 的频点写 0 |
| `TfEstimate` | 缩放前的 `Pxy / Pxx`。输入自功率不大于 0 的频点写 0 |
| `Analytic` / `AnalyticMagnitude` | `HilbertTransformFp32.AnalyticSignal` |
| `RealCepstrum` | `CepstralTransformFp32.RealCepstrum`，自然对数 |
| `Convolve` | 线性卷积 |
| `CrossCorrelate` | 把第二个缓冲区反转再卷积。不改输入 |
| `ApplyFilterbank` | 行优先权重 `[filters, bins]`。可选自然对数或 log10，先做下限 |
| `Mfcc` | 只保留完整帧。Hamming、未归一化功率谱、HTK Mel、log10、归一化 DCT-II |
| `Pmtm` | Thomson 多窗谱，对齐 `Operation.Pmtm` |
| `Pyulear` / `Pburg` / `Pcov` | 自回归谱，对齐同名的 `Operation` 方法 |
| `LombScargle` | 每个频率一个值。可选减均值和归一化 |
| `ComplexCepstrum` | 自然对数。返回循环延迟 |
| `InverseComplexCepstrum` | 由复倒谱和延迟还原信号 |
| `PowerCepstrum` / `PhaseCepstrum` | 功率倒谱和相位倒谱，自然对数 |
| `Hartley` / `HartleyInverse` / `HartleyNorm` / `HartleyInverseNorm` | Hartley 变换。归一化逆变换再除以长度 |
| `GoertzelFp32` | 每个频点一次递推。写出实部和虚部 |

重建和卷积内部的实数反变换会乘上系数，以对齐未归一化的 `RealFftFp32.Inverse`。`CudaFft.RealInverse` 本身仍是归一化的。

`Cpsd`、`Mscohere` 和 `TfEstimate` 要求两条信号等长，完整窗数与 `Welch` 相同。短于一窗时输出清零。相干和频率响应用的是 Welch 缩放之前的平均周期图。

`Mfcc` 的帧数是 `(length - frameSize) / hop + 1`。短于一帧会抛异常。窗只乘帧内样本，FFT 块的其余部分补零。功率是 `re² + im²`，不除以 `n`。Mel 权重来自 `FilterBanks.MelBands` 和 `FilterBanks.Triangular`（HTK，`HerzToMel`），再按 `T` 上传。double 用的也是这份 float 权重。归一化 DCT-II 保留前 `coefficients` 个。没有预加重、lifter、能量系数、分贝和立方根。

`Pmtm` 在宿主上计算 DPSS 窗，再按 `T` 上传。每帧用原始样本的方差，自适应合并做 6 次。`Pyulear`、`Pburg`、`Pcov` 先减均值，再求自回归谱。协方差方程组奇异时抛 `InvalidOperationException`。`LombScargle` 每个频率写一个值。采样率为正时，谱再除以该采样率。

Hartley 的长度必须是 2 的幂。输入长度是该长度的整数倍时按行变换。逆变换与正变换相同。GoertzelFp32 每个频点写出一个实部和一个虚部。输入短于 FFT 长度时后面补零，长于 FFT 长度时只用前面的样本。

## FIR 与分块卷积

`CudaFir.Direct` 做全长线性卷积，写出 `signal.Length + kernel.Length - 1` 个样本，和 `FirFilter<T>.ApplyDifferenceEquation` 是同一个和。核变长时也不会改走 FFT。

`CudaBlockConvolver<T>.OverlapAdd` 和 `OverlapSave` 把核频谱和重叠尾留在显存里。核只做一次 FFT。`fftSize` 向上取 2 的幂，而且不能短于核。`HopSize` 是 `fftSize - kernelLength + 1`。`Apply` 先重置，结果与 `ApplyTo` 相同，包括尾部补零。`Process` 保留重叠尾。输入长度必须是跳距的整数倍，输出与输入等长。分块卷积调用已经除以 `n` 的 `RealInverse`，不再乘 `1/n`。Half 和 bfloat16 的重叠状态留在 float 里，写出时再舍入。

## DCT 与 MDCT

`CudaDct` 提供 DCT-II、DCT-III、DCT-IV、DCT-I 和 MDCT，各有未归一化和归一化的正变换、反变换。DCT-III 就是对调方向的 DCT-II。DCT-IV 的未归一化反变换等于它自己。MDCT 读 `2n` 个样本，写 `n` 个。DCT-I 的长度至少为 2，最多 512。逆变换与对应的正变换相同。

大于 1 的 2 的幂走 FFT。这条路径上的复数反变换不除以 `n`。`CudaFft.ComplexInverse` 仍然要除。其余长度在 512 以内用与 `Dct2Fp32`、`Dct3Fp32`、`Dct4Fp32` 相同公式的余弦矩阵。更大且不是 2 的幂会抛 `ArgumentException`。`n = 1` 走矩阵。`n = 1` 的逆 MDCT 把输出清零，因为 `MdctFp32` 的循环只到 `n/2`，一次也不写。

## 重采样

`CudaResampler` 的默认滤波对齐 `Resampler`。系数来自 `DesignFilter.FirWinLp`。短于 64 的核走直接卷积。更长的核走重叠保留，FFT 长度由核长的四倍向上取到 2 的幂。

| 方法 | 约定 |
|---|---|
| `Interpolate` | 插零，乘以因子，再低通。因子为 1 时拷贝 |
| `Decimate` | 先低通，再每隔 factor 取一个样本。传入的核会在抽取前参与滤波 |
| `Resample` | 窗化 sinc。降低采样率时先做 101 阶低通。采样率不变时拷贝 |
| `ResampleUpDown` | 先插值，再滤波，再抽取。两个因子都大于 20 时改走 sinc |

`InterpolateLength`、`DecimateLength`、`ResampleLength` 和 `ResampleUpDownLength` 给出输出长度。

## 分帧特征

`CudaFeatures` 只保留完整帧。帧数是 `(length - frameSize) / hop + 1`。短于一帧会抛异常。输出按帧排列。分帧按块处理，每块最多 32 帧。LPC 的自相关在设备上做，`r(k) = Σ x[n] x[n-k]`，`n` 从 `k` 到帧尾。

| 方法 | 约定 |
|---|---|
| `Lpc` | 每帧写出 `[error, a1, ..., a_order]`。默认窗是矩形窗 |
| `Lpcc` | LPC 倒谱。阶数为 0 时用 `featureCount - 1`。lifter 大于 0 时乘 lifter |
| `Chroma` | 未归一化功率谱。权重来自 `FilterBanks.Chroma` |
| `FilterbankFeatures` | 调用方提供行优先权重。频谱可以是功率或幅度，也可以再除以 FFT 长度 |

预加重系数大于 `1e-10` 时生效。从 0 开始的那一帧，前一个样本按 0 处理。之后每帧用该帧起点前一个样本。矩形窗不乘。其他窗只乘帧内样本，FFT 块其余位置保持为 0。

`FilterbankFeatures` 可以保持频带能量，也可以做自然对数、log10、分贝或立方根。对数前先把能量抬到下限。默认下限是 `float.Epsilon`，double 用 `double.Epsilon`。分贝的默认下限是 `1e-10`。

## 稠密线性代数

`CudaLinear` 把行主序的 `float` 和 `double` 留在设备上。下标是 `row * columns + column`。`Half` 和 `BFloat16` 在接触驱动前抛 `NotSupportedException`。没有一批互相独立的矩阵。单个很小的乘积不是这条路径要赢的场景。矩阵乘和 `Matrix<T>.Multiply` 的累加顺序不同，对拍用容差。转置和 `Matrix<T>.Transpose` 逐项相同。

| 方法 | 约定 |
|---|---|
| `Multiply` | `C = A * B` |
| `Transpose` | 写出 `columns × rows`，不改输入 |
| `Cholesky` / `CholeskySolve` | 就地写下三角，`A = L Lᵀ`。对角非正时抛异常。一次分解可以解多列行主序右端项 |
| `LuFactor` / `LuSolve` | 打包的部分主元 LU。主元规则和阈值与 `FactorLu` 相同。比较的是解，不是分开存放的 L、U |
| `LeastSquares` | 设备上的法方程。先 Cholesky，失败再 LU。两步都失败则抛异常。没有 SVD 回退 |
| `Ridge` | 法方程形成后把 lambda 加到对角。`regularizeIntercept` 为 false 时从下标 1 开始，与 `SolveRidgeLeastSquares` 相同 |

主库的 `Matrix<T>.Multiply` 和 `LinearEquationSolver` 仍在 CPU 上。`ComputingContext` 不增加 GPU 模式。CPU 在条件数超过 `1e10` 时会改走薄 SVD，设备结果不要求与那条结果相同。

## 这个包不做的事

没有非 2 的幂长度的 FFT，没有 IIR 和自适应滤波，也没有 Slaney Mel。没有 TF32、FP8、FP6、FP4 元素类型，没有 CUDA graph 和额外的流。没有 QR、SVD、特征值、稀疏分解，也没有一批互相独立的小矩阵。没有神经网络训练、统计或微积分。那些仍在 CPU 上。`CudaLinear` 不替换主包里的求解器。任意长度的 DFT 仍走 FFTW 扩展。

Location: [首页](HOME_zh) / [Vulkan 扩展](Module_Extensions_Vulkan_zh)

# Vulkan 扩展

`Vorcyc.Mathematics.Extensions.Vulkan` 是可选包，在 Vulkan 1.2 计算设备上做 float 和 double DSP。它只加载驱动里的 `vulkan-1.dll`，运行内嵌的 SPIR-V。不携带加载器、着色器编译器、验证层或第三方绑定。没有加载器或没有合格设备时，类型仍可加载，`VulkanDevice.IsAvailable` 为 false，计算调用抛出 `VulkanException`。

> 程序集名：Vorcyc.Mathematics.Extensions.Vulkan  
> 命名空间：Vorcyc.Mathematics.Extensions.Vulkan  
> 包版本：0.12.2  
> 依赖：Vorcyc.Mathematics。不捆绑本地 DLL。

主包仍然只在 CPU 上计算。`ComputingContext` 没有改，也没有 GPU 模式。这些类型不替换 `FftFp32` 或 `RealFftFp32`。NVIDIA 上的频谱仍走 [`Vorcyc.Mathematics.Extensions.Cuda`](Module_Extensions_Cuda_zh)。NVIDIA 驱动如果暴露了 Vulkan，这个包也能跑。它不拒绝那张卡，也不会自动改走 CUDA。见 [GPU 策略说明](Module_GPU_Policy_zh)。

---

## 设备

`VulkanDevice.IsAvailable` 探测一次并缓存。`UnavailableReason` 说明失败原因。`Info` 给出名称、厂商、PCI 厂商号、API 版本、驱动版本、是否独显、设备本地显存、共享内存上限、最大工作组线程数、float FFT 的单次长度，以及是否打开了 `shaderFloat64`。只有设备报告了该特性、并且 double FFT 管线创建成功时，`SupportsDouble` 才为 true，`DoubleTile` 才是最长的一次 double FFT。`EligibleCount` 是带计算队列、且 API 至少 1.2 的核显和独显数量。CPU 设备和虚拟设备会跳过。

double 依赖 `shaderFloat64`。探测在创建逻辑设备之前读取这个特性，设备报告有它时才打开这一位。没有该特性时整张卡仍然可用：float 的分配和计算照常进行，任何 double 调用抛出 `VulkanException`。没有 `shaderFloat64` 的核显只能用 float。

默认设备是设备本地显存最大的独显。`UseDevice(index)` 按枚举顺序选择一张合格设备，必须在第一次探测之前调用。`VORCYC_VULKAN_DISABLE=1` 即使机器上有设备也报告不可用。

`VulkanBuffer<T>` 保存一段连续的 `float` 或 `double`。其他 `T` 在接触设备之前抛出 `NotSupportedException`。可以上传、下载和清零。第二次释放不做任何事。调用串行在一个计算队列上。参数走一套复用的 storage-buffer 描述符集。不要求 buffer device address，也不要求 push descriptor。double 标量放进现有 32 字节 push constant，拆成两个 `uint`，着色器里再拼回去。

## 变换

`VulkanFft` 的长度是 2 的幂。`T` 是 `float` 或 `double`。

| 方法 | 约定 |
|---|---|
| `ComplexForward` | 不归一化，负指数 |
| `ComplexInverse` | 除以 `n` |
| `RealForward` | `n/2+1` 个频点。不写输入 |
| `RealInverse` | 除以 `n`。不写频谱 |

`n == 1` 是恒等。批量按行优先排列。float 在 CPU 上对拍 `FftFp32` 和 `RealFftFp32.InverseNorm`。double 对拍 `FftFp64` 和 `RealFftFp64.InverseNorm`。

float 的单次长度是设备放得下的最大一档：4096、2048、1024 或 512。取共享内存、工作组线程上限和工作组尺寸都放得下、并且驱动能创建管线的最大一档。32 KB 共享内存、1024 线程的设备用 4096。同一共享内存预算下，double 的单次长度是它的一半：2048、1024、512 或 256，因为每个样本在共享内存里占 16 字节而不是 8。不超过这一档的长度用 radix-4 Stockham，长度不是 4 的幂时末级再用一次 radix-2。更长的变换做一次 four-step：列 FFT、乘旋转因子、行 FFT，再转置回正常顺序。上限是 `tile * tile`。float 的 4096 这一档到 2^24。double 最大一档到 2^22。旋转因子在主机上用 double 算好，再按元素宽度写入设备。变换里的归约是工作组内的树形归约，不用全局原子加。

实数变换把偶奇样本打包成半长复数 FFT。正变换的后处理与 `RealFftFp32` / `RealFftFp64` 相同。反变换在半长复数逆变换里除以半长，效果是实信号除以 `n`。

## 逐元素、归约、分帧

`VulkanOps` 只保留卷积会用到的部分。

| 方法 | 约定 |
|---|---|
| `Scale` | `factor * source`。目标可以就是源 |
| `Multiply` | 逐元素相乘 |
| `ComplexMultiply` | 逐元素复数相乘。目标可以与某个输入是同一块缓冲 |
| `Magnitude` | `sqrt(re² + im²)` |
| `Power` | `re² + im²` |
| `Sum` / `Max` | 一个标量。全是负数时，最大值是其中最大的那个，不是 0 |
| `CountAbove` | 严格大于阈值的元素个数。工作组树归约，不用全局原子加 |
| `SumColumns` | 行优先矩阵的每一列一个和 |
| `Unfold` | 第 `f` 帧第 `s` 个样本读 `input[f * hop + s]`，再乘窗 |
| `OverlapAdd` | 每个输出样本是落在它上面的帧样本之和 |
| `Log` | `ln(max(x, floor))`。`floor` 必须是有限正数 |
| `Atan2`、`Sin`、`Cos` | 与 `MathF` 或 `Math` 的同名函数一致 |
| `Polar` | `magnitude * (cos(phase) + i sin(phase))` |
| `MultiplyReal` | 复数的实部和虚部同乘一块实掩码 |
| `RandomPhase` | 相位落在 `[0, 2π)`。哈希是 `h = index * 0x9E3779B9 + seed`，三次移位异或后再右移 9 位 |

求和与最大值在共享内存里合并。重叠相加不使用全局原子加。float 的三角函数和对数调用 GLSL 内建。SPIR-V 没有 float64 的 `sin`、`cos`、`log`、`atan`，所以 double 形式先把值舍入成 float，调用这个内建，再拓宽回去。平方根和其余 double 算术仍是 float64。Griffin–Lim 用的平方根不公开。

## FIR 与分块卷积

`VulkanFir.Direct` 写出完整线性卷积，长度是 `signal.Length + kernel.Length - 1`，与 `FirFilter<T>.ApplyDifferenceEquation` 同和。

`VulkanFir.OverlapAdd` 和 `OverlapSave` 返回 `VulkanBlockConvolver<T>`。核频谱留在设备上。`FftSize` 向上取到 2 的幂，并且必须盖住核。`HopSize` 是 `FftSize - KernelLength + 1`。`Apply` 先清重叠，再写出 `signal.Length + 核长度 - 1` 个样本，包含冲出来的尾部。`Process` 保留重叠。输入长度必须是 hop 的正整数倍，写出同样个数的样本。每一块先写出自己的样本，重叠部分再做一次确定的相加。实数反变换已经除以 `n`。

## 频谱辅助

`VulkanSpectral<T>` 的帧数公式与 CUDA 频谱辅助相同。窗和 Mel 权重在主机上用 `WindowBuilder`、`FilterBanks` 以 float 算好，double 调用在上传前再转成 double。

| 方法 | 约定 |
|---|---|
| `SpectrogramFrames` | 完整帧再加上末尾不完整的一帧 |
| `WelchFrames` | 只用完整窗。信号短于窗时为 0 |
| `InverseLength` | `frames * hop + windowSize` |
| `MfccFrames` | 只用完整帧。信号必须盖住一帧 |
| `MagnitudePhase` | 行优先的幅度和相位，每帧 `fftSize / 2 + 1` 个频点，包含末尾不完整帧 |
| `InverseMagnitudePhase` | 先做归一化实数逆变换，再乘 `fftSize`，对齐未归一化的 `RealFft.Inverse`。完美重建除以窗长；否则增益是 `hop / (fftSize * 窗能量)`，再按窗重叠和做归一 |
| `GriffinLim` | 给了 `initial` 时第一次迭代用它，否则用 `seed` |
| `Welch`、`Cpsd` | 直流和 Nyquist 先乘 1/2，再乘 Welch 缩放 |
| `Mscohere`、`TfEstimate` | 用缩放前的平均谱。自功率不大于 0 的频点写 0 |
| `Analytic`、`AnalyticMagnitude` | 与 `HilbertTransform<T>.AnalyticSignalInPlace` 同一套掩码 |
| `RealCepstrum` | 自然对数 |
| `Convolve` | 线性卷积。归一化实数逆变换就是直接求和 |
| `CrossCorrelate` | 反转第二个输入的副本。不改原来的缓冲 |
| `ApplyFilterbank` | 行优先权重 `[filters, bins]`。可选自然对数或 log10 |
| `Mfcc` | Hamming、未归一化功率、HTK Mel、log10，再取归一化 DCT-II 的前 `coefficients` 个值。没有预加重、倒谱提升、能量系数、分贝或立方根 |

MFCC 内部的 DCT 仍然不公开。滤波器个数不超过 512 时，主机按归一化 DCT-II 做余弦矩阵，设备上做矩阵向量乘。超过 512 抛出 `ArgumentOutOfRangeException`。

## 余弦变换

`VulkanDct` 的 float 和 double 与 `CudaDct` 相同。DCT-III 是 DCT-II 的正逆对调。DCT-IV 的逆就是它自己。DCT-I 的长度是 2 到 512，始终走余弦矩阵，逆变换等于正变换。

大于 1 的 2 的幂走 FFT。`n == 1` 以及其余不超过 512 的长度走余弦矩阵。大于 512 且不是 2 的幂抛出 `ArgumentException`。逆 DCT-II 内部的复数逆变换不除以 `n`。公开的 `VulkanFft.ComplexInverse` 仍然除以 `n`。

长度为 `n` 的 MDCT 读 `2n` 个样本，写 `n` 个。归一化系数与 `Dct2Fp32`、`Dct4Fp32`、`MdctFp32` 相同。`n == 1` 的逆 MDCT 写出 0。

## 频谱估计

`VulkanSpectral` 的估计器和倒谱与 `CudaSpectral` 的签名、异常相同。`T` 只接受 `float` 和 `double`。

| 方法 | 约定 |
|---|---|
| `ComplexCepstrum` | 长度至少 2，并且是 2 的幂。正变换后展开相位，实部是 `ln(幅度 + epsilon)`，虚部是展开后的相位，再做复数逆变换。`normalize` 为 true 时保留 `1/n`。返回值是 `round(展开相位[n/2] / π)`，double 也以 `float` 返回 |
| `InverseComplexCepstrum` | FFT 长度是输入、输出和 2 里最大者向上的 2 的幂。`exp(实部)` 乘上由 `delay` 补回的线性相位 |
| `PowerCepstrum` | 幅度加 `epsilon` 后取自然对数，逆变换，再写成 `4 * x²` |
| `PhaseCepstrum` | 复倒谱写成与反序样本之差的平方 |
| `Hartley`、`HartleyInverse`、`HartleyNorm` | 未归一化正 FFT 的实部减虚部 |
| `HartleyInverseNorm` | 再除以 `n` |
| `Goertzel` | 每个输出箱独立递推。短输入补零，长输入只用开头。`fftSize` 不必是 2 的幂 |
| `Pmtm` | 窗长、跳距、锥个数和 FFT 长度与 CUDA 的默认值相同。DPSS 在主机上按正弦核和 20 次 Jacobi 计算后上传 |
| `Pyulear`、`Pburg`、`Pcov` | 先去均值。阶数至少 1，并且小于记录长度的一半。谱是自回归多项式在各频点上的功率 |
| `LombScargle` | 时间和样本等长。可选去均值，可选用能量归一 |

协方差法的状态不为 0 时抛 `InvalidOperationException`。相位展开、Levinson、Burg 和协方差消元是串行的。float 的 Burg 和协方差在主机上按主包的同一套循环计算，因为设备上的 float 累加顺序对不上这条谱的容差。double 的这两步留在设备上。自回归谱用的正弦和余弦在主机上算好再上传：float 用 `MathF`，double 用 `Math`。其余 double 超越函数仍先舍入成 float。

`Pmtm` 的自适应合并做 6 次。采样率大于 0 时，谱再除以采样率；直流和 Nyquist 之外乘 2。Hartley 的长度必须是 2 的幂，输入长度是该长度的整数倍时按行变换。`HartleyInverse` 与正变换相同。

## 帧特征

`VulkanFeatures` 对齐 `CudaFeatures`。只保留完整帧，帧数是 `(length - frameSize) / hop + 1`。短于一帧抛异常。输出按帧排列。`FilterbankSpectrum` 和 `FilterbankNonlinearity` 一起公开。

| 方法 | 约定 |
|---|---|
| `Lpc` | 每帧写出 `[误差, a1, ..., a_order]`。先加窗和预加重，再在设备上求 `r(k) = Σ x[n] x[n-k]`，然后做 Levinson |
| `Lpcc` | `order <= 0` 时用 `featureCount - 1`。倒谱由 LPC 系数递推。`lifterSize > 0` 时乘正弦提升 |
| `Chroma` | 权重用 `FilterBanks.Chroma` 在主机上以 float 算好再上传。频谱是未归一化功率 |
| `FilterbankFeatures` | 权重是行优先 `[filters, bins]`。空窗当矩形窗。给出的窗在 `rectangular` 为 false 时才乘上去 |

非线性是原值、自然对数、log10、`10 log10` 和立方根。立方根走 `exp(0.33 * ln)`。double 的对数和提升正弦经过 float 内建。自相关的乘加保持元素类型，double 是 float64。

预加重系数大于 `1e-10` 时生效。从 0 开始的那一帧，前一个样本按 0 处理。之后每帧用该帧起点前一个样本。矩形窗不乘。分帧按块处理，每块最多 32 帧。`Frames` 给出完整帧数。对数前先把能量抬到下限。默认下限是 `float.Epsilon`，double 用 `double.Epsilon`。分贝的默认下限是 `1e-10`。

## 重采样

`VulkanResampler` 的长度公式和 `CudaResampler` 相同。默认低通是 `DesignFilter.FirWinLp`。核短于 64 用 `VulkanFir.Direct`，否则用 `VulkanBlockConvolver.OverlapSave`，FFT 长度是 `4 * 核长` 向上的 2 的幂。

| 方法 | 约定 |
|---|---|
| `Interpolate` | 插零后乘上因子，再低通。因子为 1 时直接复制 |
| `Decimate` | 先低通，再每 `factor` 个样本留一个 |
| `Resample` | 降采样先做 101 阶低通，再用窗 sinc。采样率几乎相等时直接复制 |
| `ResampleUpDown` | `up` 和 `down` 都大于 20 时改走 `Resample`。否则插零、低通、抽取 |

`InterpolateLength`、`DecimateLength`、`ResampleLength` 和 `ResampleUpDownLength` 给出输出长度。传入的抽取核会在抽取前参与滤波。`Resample` 的阶数默认是 15。降采样时的低通是 101 阶。

## 这一版不做

没有 `Half`、`BFloat16`。没有稠密线性代数。没有多队列、时间线信号量，也不和图形渲染共用设备。没有 MoltenVK。`ComputingContext` 没有 GPU 模式。任意长度的 DFT 仍走 FFTW 扩展。NVIDIA 上的频谱仍走 CUDA 扩展。

# Vorcyc® Mathematics

面向 **.NET 10** 的高性能数学库：SIMD/并行 CPU 数值计算、信号处理、深度学习、机器学习、统计、线性代数与微积分。

![VMath logo](https://raw.githubusercontent.com/vorcyc/Vorcyc.Mathematics/main/docs/logos/logo1.png)

**版本：** 0.12.2 · **目标框架：** `net10.0` · **NuGet：** `Vorcyc.Mathematics`

[English readme](README.md)

Vorcyc® Mathematics 是一套主要面向 .NET 的数学库，旨在充分利用 .NET 最新特性并提供高性能和准确度的数学函数与运算，可用 C# 在任何 .NET 应用程序中使用。

主要目标：

1. 充分利用 .NET 最新特性以获得最佳性能（SIMD 串行/并行、`Span<T>` / `Memory<T>`、托管指针与内存池等）。
2. 补充 .NET 内建常用数学函数的不足。
3. 提供额外的数学算法与运算。

> ***面向 .NET 10.0 及以上版本。***

---

## 特性

- SIMD 加速的 CPU 串行计算
- CPU 分发（`ComputingContext`：`Auto`、`Scalar`、`PreferSimd`、`PreferParallel`）
- 泛型数学
- **主包不含 GPU 加速** — 已移除 ILGPU 与实验性 `CudaFFT`，默认仅在 CPU 上计算  
  → [wiki/wiki_hans/Module_GPU_Policy_zh.md](wiki/wiki_hans/Module_GPU_Policy_zh.md)

## 依赖项

- `System.Numerics.Tensors` 10.0.9

---

## 模块

**核心模块** — 数组操作、常量、随机数、三角函数、可固定数组等基础运算。  
→ [wiki/wiki_hans/Module_Core_zh.md](wiki/wiki_hans/Module_Core_zh.md)

**计算上下文（ComputingContext，`Vorcyc.Mathematics.Dispatch`）** — CPU 偏好（`Auto`、`Scalar`、`PreferSimd`、`PreferParallel`）与 `ComputingScope`。已接入 FFT、统计、线性代数、微积分、信号分析、控制、辨识、几何、图算法、曲线拟合、机器学习，以及 `Trainer.Fit*` 里会解析 context 的数值核。context 为 null 或省略时继续解析：显式参数，然后是 `ComputingScope`，然后是 `Configure` 安装的那一份（初始是 `Auto`）。`Auto` 用该方法自己的切点（内建常数，或宿主安装的 `DispatchBenchmark` 测评）。`Scalar` 不开线程，直接走标量核。`PreferSimd` 不开线程。`PreferParallel` 有并行核就不守尺寸线。神经网络的层不接受这四档，批循环走 `NeuralParallel`，按工作量直接并行。`ForEach` 使用共用的 `foreach` 并行线。GPU 扩展不读这个类型。精度是调用方写出的类型参数。更宽的计算写出 `<double>`。重要变换和信号主表面的专门 double 入口见 [docs/精度入口.md](docs/精度入口.md)。  
→ [wiki/wiki_hans/Module_ComputingContext_zh.md](wiki/wiki_hans/Module_ComputingContext_zh.md)

**深度学习（0.9）** — `BatchTensor`（NHWC）、`BatchSequential` / `Sequential`、20+ 批处理层、`Trainer.Fit*`、**ModelSerializer v3**。  
→ [wiki/wiki_hans/Module_DeepLearning_zh.md](wiki/wiki_hans/Module_DeepLearning_zh.md)

**线性代数**  
→ [wiki/wiki_hans/Module_LinearAlgebra_zh.md](wiki/wiki_hans/Module_LinearAlgebra_zh.md)

**机器学习（0.9+）** — 分类/回归流水线、树与森林、提升、交叉验证、网格搜索、聚类与降维等；Isolation Forest + JSON 快照（0.10.11）与 GPR `PredictStd`（0.10.10）；曲线拟合 SIMD 大 N `StackOverflow` 修复（0.10.16）；经典 `CurveFitter` 接入 `CancellationToken`（0.10.17）；`PCA<T>` 样本外 `Transform`（0.10.18）。**0.11.0：** 单类支持向量机、局部离群因子、ECOC、核朴素贝叶斯、神经网络分类器，以及训完可以 `Predict` 的交叉验证分类器。  
→ [wiki/wiki_hans/Module_MachineLearning_zh.md](wiki/wiki_hans/Module_MachineLearning_zh.md)

**信号处理** — **0.9 起以 `SignalFp32` / `SignalSegmentFp32` 为时域主 API**；FFT（0.10.12 起 `TransformToFrequencyDomain` 走 SoA `FftButterflyFp32`）、泛型门面 `Fft<T>` / `RealFft<T>` / `HilbertTransform<T>`（0.10.18）、`Convolver<T>` / `OlaBlockConvolver<T>` / `ComplexConvolver<T>` / `Operation.Convolve<T>`（0.10.19）、空 zpk `ZpToTf([])` → `[1]`（0.10.20）、模态分解样本缓冲保持在 `T`（0.10.18）、`IirFilter<T>` / `FirFilter<T>` / `ZiFilter<T>` / FDA 留在 `T`（0.10.18）、Welch（0.10.13 完整窗 + `ComputingContext`；0.10.14 onesided 缩放 / 周期窗 / 频谱特性）、`FrequencyDomainFp32.IndexToFrequency` 按 FFT `TransformLength`（0.10.15）、粉红噪声（0.10.14 Paul Kellet `PinkNoiseGeneratorFp32`）、滤波、MFCC、音效等。**0.11.0：** `cpsd` / `mscohere` / `tfestimate`、多窗与参数谱（`pmtm`、`pyulear`、`pburg`、`pcov`），以及系统辨识（`IdDataFp32`、`arx` / `armax` / `oe` / `bj`、`n4sid` / `ssest`、`tfest`、`compare` / `resid` / `sim`）。**0.11.1：** 自适应滤波器（`Filters.Adaptive`：修复 `RlsFilterFp32` / `NlmsFilterFp32`，新增 30 余种算法——LMS 族、RLS / QRD-RLS / 最小二乘格型 / 滑动窗口 RLS、频域、复数值、多通道、Volterra 与核滤波器、谱线增强器、自适应陷波、工频干扰消除、FxLMS），以及 `Change…` 方法（`Tf` 不同步）、`TransferFunctionFp32.NormalizeAt`（单精度出现 NaN）、极点型滤波器设计的参数检查（以及每个原型的阶数检查）与带阻 / 带通设计的修复（复查 Chebyshev II 时发现），自适应滤波器会校验数值参数并忽略非有限样本。**0.11.2：** Kalman 趋势滤波与平滑（`Filters.Kalman`：`KalmanTrendFp32.Filter` / `Smooth`，局部水平与局部趋势两种模型——因果估计与固定区间（RTS）平滑、缺失样本、遇到真实水平变化会让路的离群门限、自动测量方差、状态标准差 / 斜率 / 标准化新息、等效窗长换算——以及流式 `KalmanTrendFilterFp32`）。**0.11.3：** 正弦、余弦、方波、锯齿和三角波生成器在 double 里计算相位，写出的样点仍是 `float`，长音在大约 2^24 个样本之后不再丢掉小数相位。  
→ [wiki/wiki_hans/Module_SignalProcessing_zh.md](wiki/wiki_hans/Module_SignalProcessing_zh.md)

**数值模块** — 扩展整数、浮点、复数、有理数等高精度类型。  
→ [wiki/wiki_hans/Module_Numerics_zh.md](wiki/wiki_hans/Module_Numerics_zh.md)

**统计模块** — 极值、均值/方差、分布、时间序列（Holt / Holt–Winters 末状态与 `ForecastHolt` 递推，0.10.18）等。**0.11.0：** 会估计平滑系数的 Holt 模型、乘法 Holt–Winters、ARIMA / SARIMA、GARCH 与 VAR。  
→ [wiki/wiki_hans/Module_Statistics_zh.md](wiki/wiki_hans/Module_Statistics_zh.md)

**微积分** — 积分、导数、ODE、求根、级数展开等。  
→ [wiki/wiki_hans/Module_Calculus_zh.md](wiki/wiki_hans/Module_Calculus_zh.md)

各模块页面还说明了强化后的数值接口。任意长度 FFT 在长度为 2 的幂时复用现成变换，其他长度使用 Bluestein。零空间、特征向量、部分分解和复特征值按修正后的线性代数结果计算。稀疏矩阵增加按行、列、值构造，以及元素读取、加法、减法、共轭梯度和 GMRES。复数矩阵增加行列式、逆矩阵和奇异值分解。控制分析使用 Hamiltonian 形式的 Riccati 解、负反馈、插值裕度和沿终值方向的阶跃超调，并增加连续阶跃响应、传递函数矩阵、可控性、可观性、观测器增益和连续到离散的转换。多输入状态空间辨识由数据估计 `A`、`B`、`C` 和 `D`。信号分析增加复数连续小波系数、按尺度加权的逆重构、复数谱重排、按瞬时频率的同步压缩、通带约束 FIR、小波包各层系数和小波重构。锥规划和半定规划使用内点迭代，并返回约束残差。线性模型给出协方差、决定系数和 t 统计量。广义线性模型给出标准误、偏差和是否收敛。回归森林给出袋外误差。热方程和波动方程可以指定边界条件。序列层包括双向 LSTM、双向 GRU 和多头注意力。具名双精度类型包括 `TensorFp64`、`Tensor4DFp32`、`Tensor4DFp64`、`SignalFp64`、`ComplexDiscreteSignalFp64`、`IdDataFp64`、`PolynomialModelFp64` 和 `StateSpaceModelFp64`。

其余数值接口包括广义特征值和左特征向量、稀疏与带状分解、复数稀疏矩阵、矩阵范数和离散 Lyapunov 方程。多项式增加离散部分分式和有理逼近。插值增加网格样条、Makima 插值和平滑样条。延迟、边值、事件和稠密输出求解器补上对应方法，并增加一维抛物型方程组和平面有限元。信号分析增加线性调频 Z 变换、Walsh-Hadamard 变换、互协方差、N 维卷积和其余小波变换。统计与学习增加混合效应、逐步、稳健和分位数回归、核密度、补充检验、生存模型、矩阵分解、多维尺度分析、支持向量回归和最小二乘提升。控制分析增加离散化方法、响应、Nichols 数据、奇异值响应、全部裕度穿越、PID 整定、卡尔曼增益、模型降阶、LQG，以及 H2 和 H-infinity 状态反馈。辨识增加参数协方差、按奇异值间隙选择阶次，以及灰箱估计。几何增加三维凸包、四面体剖分、Voronoi 单元、Alpha 形状，以及多边形的交、并和差。图算法增加全源最短路、最大流、最小割、拓扑排序、强连通分量和 PageRank。可按元素或按行拆分的独立工作，在签名提供可选 `ComputingContext` 时遵循该 context。

---

## 扩展包

**FFTW 扩展**（`Vorcyc.Mathematics.Extensions.FFTW`，0.12.2）— 基于 FFTW 本地库的高性能 DFT 封装（版本与主包对齐；FFTW API 无变更）。  
→ [wiki/wiki_hans/Module_Extensions_FFTW_zh.md](wiki/wiki_hans/Module_Extensions_FFTW_zh.md)

**CUDA 扩展**（`Vorcyc.Mathematics.Extensions.Cuda`，0.12.2）— 可选的 GPU 路径，元素类型为 `float`、`double`、`Half` 和 `BFloat16`。加载 `nvcuda.dll` 并 JIT 内嵌 PTX，不需要 CUDA Toolkit。API 为显式的 `CudaBuffer`、`CudaFft`、`CudaOps`、`CudaFir` 和 `CudaDct`（FIR、DCT、MDCT、MFCC、互谱、重采样、频谱估计和 LPC）。`ComputingContext` 仍只描述 CPU。NVIDIA 仍走这个包。  
→ [wiki/wiki_hans/Module_Extensions_Cuda_zh.md](wiki/wiki_hans/Module_Extensions_Cuda_zh.md)

**Vulkan 扩展**（`Vorcyc.Mathematics.Extensions.Vulkan`，0.12.2）— 可选的 float 和 double DSP，面向 Vulkan 1.2 计算设备。double 需要 `shaderFloat64`。加载 `vulkan-1.dll` 并运行内嵌 SPIR-V，运行时不需要 Vulkan SDK。API 为显式的 `VulkanBuffer<T>`、`VulkanFft`、`VulkanOps`、`VulkanFir`、`VulkanSpectral`、`VulkanDct`、`VulkanFeatures` 和 `VulkanResampler`（FIR、DCT、MDCT、MFCC、互谱、重采样、频谱估计、倒谱、Hartley、Goertzel 和 LPC）。`ComputingContext` 仍只描述 CPU。  
→ [wiki/wiki_hans/Module_Extensions_Vulkan_zh.md](wiki/wiki_hans/Module_Extensions_Vulkan_zh.md)

---

## 快速开始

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

## 解决方案结构

| 路径 | 说明 |
|------|------|
| `shared projects/` | 编入主 NuGet 包的共享 `.projitems` |
| `targets/dotNET10_Portable/` | 主 NuGet 工程（`Vorcyc.Mathematics`） |
| `targets/dotNET10_Portable_Extensions_FFTW/` | 可选 FFTW 原生扩展 |
| `targets/dotNET10_Portable_Extensions_Cuda/` | 可选 CUDA 扩展（驱动 + 内嵌 PTX） |
| `targets/dotNET10_Portable_Extensions_Vulkan/` | 可选 Vulkan 扩展（驱动 `vulkan-1.dll` + 内嵌 SPIR-V） |
| `TESTS/` | 各模块测试可执行程序 |
| `Examples/` | 独立示例（不随 NuGet 发布） |
| `benchmarks/` | BenchmarkDotNet 基准工程 |
| `wiki/wiki_en/HOME.md` | 英文 Wiki 首页（独立维护） |
| `wiki/wiki_hans/HOME_zh.md` | 简体中文 Wiki 首页（独立维护） |
| `docs/` | 架构、约定、许可证、Logo |

使用 Visual Studio 打开 `Vorcyc.Mathematics.slnx`，或对单个工程执行 `dotnet build` / `dotnet run`。

---

## 示例

`Examples/` 目录提供独立可运行工程（不随 NuGet 发布）：

| 工程 | 内容 | 命令 |
|------|------|------|
| `Core_example` | ComputingContext、矩阵乘、VectorSpan | `dotnet run --project Examples/Core_example` |
| `SignalProcessing_example` | SignalFp32、FFT、MFCC、滤波 | `dotnet run --project Examples/SignalProcessing_example` |
| `DeepLearning_example` | 训练、CNN+MLP、序列化 | `dotnet run --project Examples/DeepLearning_example` |
| `Audio_example` | NAudio WAV、MFCC 分类 | `dotnet run --project Examples/Audio_example` |
| `MachineLearning_example` | 表格 ML 流水线 | `dotnet run --project Examples/MachineLearning_example` |
| `Calculus_example` | 积分、ODE、求根 | `dotnet run --project Examples/Calculus_example` |
| `Colorization_example` | ColorNet / ChromaGAN（Emgu.CV，Windows） | `dotnet run --project Examples/Colorization_example` |
| `Cuda_example` | CUDA FFT、频谱和稠密线性代数 | `dotnet run --project Examples/Cuda_example` |
| `Vulkan_example` | Vulkan FFT、估计器和抽取 | `dotnet run --project Examples/Vulkan_example` |
| `FFTW_example` | FFTW 复数 DFT 和 Hilbert 变换 | `dotnet run --project Examples/FFTW_example` |

→ [wiki/wiki_hans/Module_Examples_zh.md](wiki/wiki_hans/Module_Examples_zh.md)

---

## 文档

| 文档 | 用途 |
|------|------|
| **README.md** | 英文解决方案说明 |
| **readme_zh.md**（本文件） | 中文解决方案说明 |
| **[docs/文档.md](docs/文档.md)** | 文档地图 |
| **[docs/架构.md](docs/架构.md)** | 仓库结构、精度分层、分发脊柱 |
| **[docs/约定.md](docs/约定.md)** | 跨主题约定：精度入口、ComputingContext、测评切点、神经网络批循环 |
| **[docs/精度入口.md](docs/精度入口.md)** | 各数值 API 的 float / double / 泛型入口，以及 SIMD 热点 |
| **wiki/wiki_en/HOME.md** | 英文 Wiki 首页（NuGet 包 README 来源） |
| **wiki/wiki_hans/HOME_zh.md** | 中文 Wiki 首页 |

中英文 Wiki **各自独立维护**；本解决方案 README 为单独入口，不替代 Wiki 全文。

---

## 许可证

见 [docs/License.txt](docs/License.txt)。

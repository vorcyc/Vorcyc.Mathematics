# VMath 升级方案：DL 提速补强 + 可选 CUDA 扩展包（草案）

> 性质：升级方案草案，不含版本号。起草日期：2026-10-03。
> 来源：Vorcyc Signal Studio（VSS）要去掉 TorchSharp，把 NN 与 GPU 加速落到 VMath。
> 本文自包含，可直接据此在 VMath 侧开工。文中"现状"均来自起草当日对源码和文档的阅读，动手前请以仓库当前状态为准。VSS 参考代码给出了绝对路径，需要时可直接读取。

## 0. 一句话

在 VMath 里做两件事：

- **A. 核心包**：把 DL 的 MLP 路径做成真正的 GEMM，补齐 Sine 激活、残差块、初始化选项，使其能顶替 TorchSharp 的 CPU 训练。
- **B. 新扩展包 `Vorcyc.Mathematics.Extensions.Cuda`（暂名）**：只依赖 NVIDIA 驱动（`nvcuda.dll`）加内嵌 PTX，提供 FFT 系列的 GPU 原语。主包保持零 CUDA 依赖，符合现有 GPU Policy。

## 1. 背景与目标

背景：VSS 现用 `TorchSharp` 加 `TorchSharp-cuda-windows`，发布体积巨大。libtorch CUDA 12.8 的 16 个分片 nupkg 压缩后合计约 2.7 GB，CPU 版仅 76 MB。VSS 里 TorchSharp 只有两类用途：

- 基于 cuFFT 的 DSP 加速。
- 3 类小型神经网络（曲线拟合、滑窗预测、重构自编码器）。

目标：

1. VSS 彻底去掉 TorchSharp（CPU 与 CUDA 版都不再携带）。
2. NN 的 CPU 训练在 VMath DL 上跑，速度可接受（见 4.7）。
3. 有 N 卡驱动时 DSP 热路径走 CUDA，没有则走 CPU。探测不加载任何 GB 级库。
4. 不破坏 VMath 既定定位：主包纯 .NET，无原生驱动依赖。

非目标：

- 不做 NN 的 GPU 训练。GPU Policy 已评估为接近独立产品线，首期不碰。
- 不做非 2 的幂的 GPU FFT，这类情况回退 CPU。
- 不把 GPU 接入核心 `ComputingContext`，它只描述 CPU 模式，扩展包用自己的 API。
- 不引入 ILGPU、cuFFT、cuBLAS、cuDNN。

## 2. 现状盘点（均已核对源码和文档）

### 2.1 GPU Policy

`wiki/wiki_en/Module_GPU_Policy.md` 的立场：

- 主包不含 GPU。ILGPU 依赖和 `CudaFFT` 已删，原因是结果错误。
- 未来若要 GPU，只能做成 `Vorcyc.Mathematics.Extensions.*` 可选扩展包，仿 FFTW 扩展。
- 对自定义 DL 栈做 GPU 训练的评估是"接近独立产品线"。

本方案与该政策一致，但要同步修订该文档（见第 6 节）。

### 2.2 DL 现状

| 项 | 现状 |
|---|---|
| `FullyConnectedLayer<T>` | 前向和反向是 b/o/i 标量三重循环，经 `Tensor<T>` 索引器访问。不读取 `ComputingScope`，所以 `MlpTrainingOptions.ComputingContext` 对它无效。Xavier 均匀初始化，bias 为 0。权重 `Tensor<T>(1,out,in)`，`Values[o*in+i]` 与 PyTorch `[out,in]` 行主序一致 |
| `BatchFullyConnectedLayer<T>` | 前向用 `BatchNormMath.AccumulateDotSimd` 加按样本并行。反向两个 race-free kernel，内层仍是标量索引器循环 |
| `MatrixMultiply`（内部） | 分块（32）、转置 B、`VectorSpan.Dot` 短向量点积。并行路径 `MultiplyParallel` 的内层是标量循环。不是寄存器块微内核 |
| `AdamOptimizer<T>` | 带 bias correction，默认超参与 PyTorch 一致。`Step` 逐元素标量，参数量小时可忽略 |
| `MeanSquaredErrorLoss<T>` | 损失为 `0.5 * mean((p-t)^2)`，梯度为 `(p-t)/N`。`Compute` 用 `T` 逐个累加，N 到百万级有舍入误差。口径与 PyTorch `mse_loss`（无 0.5）差 2 倍 |
| `Trainer.FitBatched` | 可做全批量。只有 `onEpochEnd` 回调，没有取消参数 |
| `MlpRegressor` / `MlpTrainingOptions` | 已为曲线拟合设计：Sgd/Adam、LR scheduler、RandomSeed |
| 缺口 | 没有 Sine 激活、没有 MLP 版跳连、没有 PyTorch 式初始化 |
| `ModelArchitectureCatalog` | 未知层回落到类型名，新层必须登记才能序列化和重建 |

### 2.3 测试约定的真实含义

README、wiki 和作者手记写的是并行与串行"逐位一致"。但 `TESTS/DL_module_test/ComputingContext_equivalence_test.cs` 实际用容差比较（`Tol=1e-4`，训练 `TrainTol=5e-3`）。

结论：

- GEMM 微内核不与现有测试冲突。
- 新 GEMM 仍应做到"同一内核下并行与串行逐位一致"（见 4.2）。
- 文档措辞要与测试对齐，或补一组真正的逐位测试。

### 2.4 扩展包模板（FFTW）

- `extension shared projects/FFTW/`（`.shproj` 和 `.projitems`）。
- `targets/dotNET10_Portable_Extensions_FFTW/*.csproj`：`ProjectReference` 主包，`Import` 共享项目。
- `Vorcyc.Mathematics.slnx` 按文件夹登记项目。
- `TESTS/*` 是可执行控制台程序。
- wiki 中英两套独立维护。

## 3. VSS 对 VMath 的具体需求

### 3.1 NN（float32、全批量、Adam、MSE）

| 用途 | 结构 |
|---|---|
| 曲线拟合：MLP | `Linear -> ReLU -> ... -> Linear` |
| 曲线拟合：残差 MLP | 隐层输入输出同维时 `h = h + ReLU(Linear(h))`，不同维时 `h = ReLU(Linear(h))`，末层 Linear |
| 曲线拟合：SIREN | `h = sin(w0 * Linear(h))`，w0 默认 30，末层 Linear。初始化沿用默认 Linear，VSS 现状未做 SIREN 专用初始化 |
| 滑窗预测 | `Linear -> ReLU` 堆叠，末层 Linear，输入 `[B, window]`，输出 `[B, horizon]` |
| 重构自编码器 | 编码器 `Linear -> ReLU ... -> Linear(latent)`，解码器 `Linear -> ReLU ... -> Linear(input)` |

共同点：

- Adam，lr 默认 1e-3，无调度器、无权重衰减、无梯度裁剪。
- 全批量，无 mini-batch。
- 训练中周期性算验证损失和 MAE。
- 每个 epoch 检查取消。
- 训练后序列化权重。

规模：几千点到百万点（长记录是整段一轮），宽度 32 到 256，3 到 4 层。epochs 默认值：曲线拟合 10000（预览不超过 120），滑窗预测 800，自编码器 400。百万点乘以宽度 256，每层激活约 1 GB（float），与 TorchSharp autograd 同量级。

VSS 参考源码：`E:\cyclone projects\Signal Studio\VSS 2\main\src\Algorithms\Vorcyc.SignalStudio.Algorithms\NeuralNetworks\*.cs` 和同级的 `NeuralNetworkCurveFitter.cs`。

### 3.2 GPU DSP 原语

参考实现：`E:\cyclone projects\Signal Studio\VSS 2\main\src\Algorithms\Vorcyc.SignalStudio.Algorithms\Cuda\CudaDsp.cs`（约 1200 行）。

约束：

- 所有 FFT 调用点先补零到 2 的幂；UI 的 nfft 候选 128 到 4096 全是 2 的幂。
- 单次频谱 FFT 不超过 2^20（更长的段改走固定 2^16 的 Welch 平均）。Hilbert：通用路径上限 2^16，CUDA 路径（相位噪声）上限 2^20。卷积、相关按 `NextPowerOf2(outLen)` 补零，取决于输入长度，可到 2^21 以上，超出 GPU 支持范围时回退 CPU。
- 现状是分块上传（约 32 MB 一块），显存不足时分块缩小为 1/4 重试，最多 4 次。
- 中间量尽量留在显存；`StftFrameGain` 回调需要回主机改幅值再上传。
- 任何失败必须可回退 CPU，由调用方 try/catch。
- 验收基线：VSS 的 `E:\cyclone projects\Signal Studio\VSS 2\main\tests\Vorcyc.SignalStudio.Algorithms.Tests\CudaParity*Tests.cs`（CPU 与 CUDA 对拍）。

算子到原语的映射见附录 A。

## 4. 方案 A：核心包（DL 补强）

### 4.1 范围

| 项 | 内容 |
|---|---|
| GEMM 内核 | 内部新增，先只用于 DL |
| 层 | `SineActivation<T>`、`ResidualFcBlock<T>`，`FullyConnectedLayer` 的初始化选项 |
| 数值质量 | Loss 和梯度归约精度 |
| Trainer | 取消支持 |
| 序列化 | 新层登记 |
| 测试与基准 | 见 4.7 |

### 4.2 GEMM 内核

- **形态**：NT（前向 `Y = X * W^T`）、NN（反向 `dX = dY * W`）、TN（反向 `dW = dY^T * X`）。float 优先，double 走较简单实现，其他 `T` 保留现有泛型路径。
- **微内核**：`Vector256<float>` 加 FMA（有条件时用 `Vector512`），寄存器块如 6x16，A/B 面板 packing，缓存分块 MC/KC/NC 由基准调参，保留标量回退。
- **确定性**：每个输出元素的 K 维累加顺序固定，与线程数无关。并行沿 M/N 切块。
- **TN 的特殊情况**：K 是样本数，可达百万，而 M*N 很小，需要沿 K 并行。用"固定块长的 K 分块，按块序顺序归约"，这样 Parallel 与 Serial 逐位一致，且与线程数无关。
- **分发**：沿用 `ComputingContext` 和现有阈值（`ParallelMatrixMultiplyThreshold`）。小矩阵走旧路径。
- **接入点**：先接 `FullyConnectedLayer`（`Sequential`，`1xNxF` 打包）和 `BatchFullyConnectedLayer`。让 `FullyConnectedLayer` 读取 `ComputingScope`。直接在 `Values` Span 上操作，不走 `[0,b,i]` 索引器。
- **暂缓**：`MatrixFp32.Multiply` 和 `Matrix<T>.Multiply` 影响所有下游，建议第二步再评估是否换新内核。

### 4.3 新层与初始化

**`SineActivation<T>(omega0)`**

- 前向 `y = sin(w0 * x)`，反向 `dx = g * w0 * cos(w0 * x)`。
- 向量化可用 `TensorPrimitives.Sin/Cos`，`System.Numerics.Tensors` 已是主包依赖。
- 注意 `w0 * x` 数值较大时的范围缩减精度，验收见 4.7。

**`ResidualFcBlock<T>(width)`**

- 语义：`y = x + ReLU(FC(x))`，输入输出同维。
- 设计取舍：推荐专用块而不是通用 `SkipConnection` 包装。现有 `LayerDescriptor` 只有 int/double 参数，无法描述嵌套子层，专用块一个 `width` 参数就能序列化。
- VSS 的残差 MLP：同维隐层用该块，不同维直接 `FC + ReLU`。

**初始化选项**（`FullyConnectedLayer`，均接受 `Random`）

- `XavierUniform`：默认，保持现状，保护下游。
- `KaimingUniformLinear`：PyTorch Linear 默认，W 和 b 均服从 U(-1/sqrt(fan_in), 1/sqrt(fan_in))。
- `Siren`（可选）：首层 U(-1/in, 1/in)，其后 U(-sqrt(6/in)/w0, sqrt(6/in)/w0)。

### 4.4 数值质量

- `MeanSquaredErrorLoss.Compute` 和各梯度归约：改为固定块长分块加 double 累加（或成对求和）。
- 验收：N=1e6 时，loss 与 double 参考值的相对误差小于 1e-6。
- 口径：保持现有 0.5 系数，不要改（下游已依赖），在文档里写明与 PyTorch 差 2 倍。

### 4.5 Trainer 取消

- `FitBatched`、`MlpRegressor.TrainBatched` 新增带 `CancellationToken` 的重载（不改旧签名）。
- 每个 epoch 开头检查并抛 `OperationCanceledException`，粒度与 VSS 现状一致。

### 4.6 序列化登记

- `ModelArchitectureCatalog.DescribeSequentialLayer` 与 `ModelArchitectureBuilder` 同步登记。
- TypeId 建议：`Sine`（DoubleParameters 为 `[w0]`）、`ResidualFcBlock`（IntParameters 为 `[width]`）。
- 补 `ModelArchitectureV3_test` 用例。

### 4.7 测试与基准

测试：

- GEMM 对拍朴素实现和 double 参考，覆盖形态 NT/NN/TN。
- 尺寸覆盖退化与非整齐：0 行或 0 列、1x1、1、2、3、7、17，以及不是向量宽度整数倍的尺寸；再加 K 很大的 TN。（历史上边界尺寸反复出问题，这一项不要省。）
- 新层的前向和反向做数值梯度检查。
- `Sine` 对拍 double 精度的 sin，记录最大绝对误差（含 `w0 * x` 达几百弧度的情形）。
- `ComputingContext_equivalence_test` 增加新层与新 GEMM 用例。
- 补"同一内核下 Parallel 与 Serial 逐位一致"的断言。

基准（沿用 `benchmarks/basic_benchmark`）：

- N 取 1e4、1e5、1e6。
- 网络：MLP 128-64-32（输入维 1 和 129 两档）、SIREN 256x3、残差 128x3。
- epochs=100，度量 s/epoch 与 GFLOPS。

初定目标，需基准校准：

- 相对现状 `FullyConnectedLayer` 提速不低于 50 倍。
- 同机对比 TorchSharp CPU，不低于其 40%。

## 5. 方案 B：CUDA 扩展包

### 5.1 定位

- 包名暂定 `Vorcyc.Mathematics.Extensions.Cuda`，目录结构仿 FFTW 扩展（shared project 加 targets csproj，登记进 slnx）。
- 只含托管代码加嵌入的 PTX，没有 native DLL。运行时只依赖用户机器上的 `nvcuda.dll`（NVIDIA 驱动自带）。
- 不依赖 cuFFT、cuBLAS、NVRTC、ILGPU。

### 5.2 设备层

- **探测**：`NativeLibrary.TryLoad("nvcuda")`，然后 `cuInit(0)`、`cuDriverGetVersion`、`cuDeviceGetCount`、设备名、算力、显存。全部 try/catch，失败返回 false，进程内只探测一次并缓存，不加载任何其他 DLL。
- **上下文**：`cuDevicePrimaryCtxRetain`，调用线程用 `cuCtxSetCurrent`（线程池线程友好）。
- **内存**：`CudaBuffer<T>` 封装 `cuMemAlloc/Free`、H2D、D2H、D2D、Memset。可选大小分桶缓存分配器。
- **同步**：首期用默认流加显式 `Synchronize`，不做多流。
- **模块**：`cuModuleLoadDataEx` 加载 PTX，JIT 日志取回，内核句柄缓存，首次加载放后台预热。
- **错误**：`CudaException(CUresult)`，显存不足单独成类型，供调用方降块重试。
- **WDDM TDR**：默认 2 秒超时。单次 launch 控制在几十毫秒内，大 N FFT 分 pass，大数组逐元素 kernel 分段。

### 5.3 PTX 构建流水线

- 内核用 CUDA C++ 写。`.cu` 源码、生成脚本、产物 PTX 都入库，构建机不需要 GPU 或 CUDA。
- 开发机需要把 CUDA C 编成 PTX 的工具，nvcc 或 NVRTC 均可。本机 NuGet 缓存的 libtorch-cuda 包里带 `nvrtc64_120_0.dll`，开发期可借用，不随包分发。
- 虚拟架构取所用工具链支持的最低值，以便驱动 JIT 到更新的卡，需要时再追加高架构专用版本。
- PTX 作为嵌入资源，运行时用驱动 JIT。

### 5.4 内核清单

| 类别 | 内容 |
|---|---|
| FFT | 批量 R2C、批量 C2R、单行 C2C，仅 2 的幂 |
| 逐元素 | 复数模、atan2、log（带下限）、sin/cos、复数乘复数、复数乘实掩码、乘窗、极坐标转复数 |
| 规约 | 沿批维求和、全局 max、阈值计数 |
| 帧与重叠 | unfold（时域到帧，含加窗）、overlap-add（帧到时域，用输出位置 gather 或 atomicAdd） |
| 随机 | 随机相位，按 seed，Philox 或 xorshift |

### 5.5 FFT 设计要点

- 小 N（共享内存放得下）：每个 block 处理一行或多行，Stockham 以 radix-4 为主，末级 radix-2。
- 大 N：four-step（N = N1*N2，列 FFT、乘旋转因子、转置、行 FFT）或全局内存多 pass。目标先到 2^22，再按需求扩到 2^24。
- R2C 和 C2R：N/2 点复数 FFT 加后处理，与 VMath CPU 的 `RealFftFp32` 同款技巧。
- 旋转因子：用 double 预计算后转 float 存表，不在 kernel 里用快速 `__sinf/__cosf`。
- 归一化约定与 VMath CPU 的 `FastFourierTransform` 对齐，并在文档中写明。
- 已知重灾区（`CudaFFT` 曾因结果错误被删）：旋转因子精度、位反转和步长索引、尺寸边界（2、4、8）、批量非整齐、C2R 的 Hermitian 处理（DC 和 Nyquist 的虚部）。

### 5.6 公共 API 草案

```csharp
namespace Vorcyc.Mathematics.Extensions.Cuda;

public static class CudaDevice
{
    public static bool IsAvailable { get; }       // 进程内探测一次并缓存
    public static CudaDeviceInfo? Info { get; }   // 名称、算力、显存、驱动支持的 CUDA 版本
}

public sealed class CudaBuffer<T> : IDisposable where T : unmanaged
{
    public CudaBuffer(int length);
    public int Length { get; }
    public void Upload(ReadOnlySpan<T> host, int offset = 0);
    public void Download(Span<T> host, int offset = 0);
}

public static class CudaFft
{
    public static void RealForward(CudaBuffer<float> input, CudaBuffer<float> re, CudaBuffer<float> im, int n, int batch);
    public static void RealInverse(CudaBuffer<float> re, CudaBuffer<float> im, CudaBuffer<float> output, int n, int batch);
    public static void ComplexForward(CudaBuffer<float> re, CudaBuffer<float> im, int n);
    public static void ComplexInverse(CudaBuffer<float> re, CudaBuffer<float> im, int n);
}

public static class CudaOps { /* 逐元素、规约、unfold、overlap-add、随机相位 */ }
// 高层封装（可后补）：CudaStft / CudaWelch / CudaConvolution
```

取舍：中层 API（`CudaBuffer`、`CudaFft`、`CudaOps`）必须公开，因为 VSS 需要把中间量留在显存，并在中间回主机做增益回调。高层封装可以后补。

### 5.7 验收标准

- **基线**：VMath CPU `FastFourierTransform` 和 FFTW 扩展，双基线对拍。
- **FFT 扫描**：尺寸 2^1 到 2^24；batch 取 1、2、3、17 等；信号取随机、单频、冲激、全零、常数、Nyquist 交替、大动态范围。
- **指标**：相对 L2 误差（float32）、Parseval、往返 `irfft(rfft(x))` 约等于 x。
- **高层**：STFT 幅相、ISTFT、Griffin-Lim、Welch、Hilbert、倒谱、互相关，对拍 VMath CPU 实现，并跑 VSS 的 `CudaParity*Tests`。
- **性能**：记录与 FFTW（及机器上有 cuFFT 时与之）的吞吐，不设硬指标，但给出出厂分发阈值建议。
- **无 GPU 环境**：测试程序检测不到驱动时打印 SKIP 并返回成功。

## 6. 文档与政策

- 修订 GPU Policy（`wiki_en` 和 `wiki_hans` 两套）：改为"主包仍不含 GPU，提供可选 CUDA 扩展包"，并保留历史教训。
- README、HOME、`docs/PROJECT_OVERVIEW.md` 的 GPU 章节同步。
- 新增扩展包 wiki 页（仿 FFTW 页）；DL wiki 增补新层、GEMM、初始化选项。
- 修正"逐位一致"措辞，与测试实际保证对齐。

## 7. 对下游的影响与收尾

**VSS**

- 去掉 TorchSharp 两个包引用，引用新版 VMath 与 Cuda 扩展。
- `CudaRuntimeHelper` 改调 `CudaDevice`，删除 `TorchCudaMemory`。
- `CudaDsp` 内部改调扩展原语，公共签名不变，调用点不动。
- NN 三类改用 VMath DL。迁移注意：
  - loss 口径要乘 2，或 VSS 自行计算 MSE。
  - 默认初始化不同，VSS 显式选 `KaimingUniformLinear`。
  - 种子由 `torch.manual_seed(42)` 换成 `Random(42)`，数值不可与旧版逐位对应。
  - 标准化和 Fourier 特征留在 VSS。
  - 旧工程里保存的权重 bin：`weight[out,in]` 可直接拷到 `Values`，`bias[out]` 对应 `[0,0,o]`，需要一次性导入器。
- `LocalComputeBenchmark` 中直接调 torch 的基准段（约第 992 到 1731 行）重写。
- UI 设备选项、四语本地化、用户手册、架构.md、约定.md 同步。

**Offlet、Runnel**

- 升级核心包并回归。
- 若用到 `FullyConnectedLayer` 或 `MatrixFp32.Multiply`，GEMM 接入后会有容差内的尾数差异，重点回归数值类用例。
- 不引用 Cuda 扩展则无影响。

**VMath 自身**

- 第 6 节的文档修订。
- `DL_module_test` 增补，新增 `Cuda_module_test`，`slnx` 登记。

## 8. 风险

| 风险 | 缓解 |
|---|---|
| GPU FFT 结果错误（历史教训） | 双基线对拍加尺寸、batch、信号全扫描，再跑 VSS 的 CudaParity 测试 |
| FFT 性能不及 cuFFT | 估计为其 30% 到 70%，只作为加速路径；出厂分发阈值要按本机重新测评 |
| CPU GEMM 达不到目标 | 先基准后定接入范围；VSS 的预览训练（不超过 120 轮、抽稀）作为最低可用线 |
| 驱动 JIT 失败或老卡不支持 | 失败即回退 CPU，调用点已有 try/catch；初始化时做一次小 kernel 自检 |
| TDR 超时 | 单次 launch 限时，大 N 分 pass |
| 没有 NN 回归测试（VSS 侧） | VSS 测试项目里临时引用 TorchSharp-cpu 做对拍参照，不进发布物 |
| 核心包改动牵连下游 | 新增能力只做加法，旧签名不改；默认初始化保持 Xavier |

## 9. 里程碑（顺序，不含时间）

1. **核心包 DL 补强**：GEMM，再层与初始化，再数值质量、取消、序列化，最后测试与基准。
2. **VSS 迁移 NN 并去掉 TorchSharp**：此时 GPU 加速暂时关闭，但体积问题已彻底解决。
3. **Cuda 扩展包**：设备层与探测，再逐元素与规约，再 FFT，再高层与对拍，最后 VSS 接入、恢复 GPU 加速。
4. **（可选）NN 的 GPU 训练**：窄场景（MLP、Adam、MSE、全批量、数据常驻显存）约 6 到 8 个 kernel 加一个 tiled GEMM。

## 10. 待决策

1. NN 首期仅 CPU，可以吗？
2. `MatrixFp32.Multiply` 是否同步换新 GEMM？建议先只在 DL 内部使用。
3. `Trainer` 取消用新增重载还是可选参数？建议新增重载。
4. 扩展包是否同时提供 CPU 参考实现，用于对拍和回退？
5. 残差块用专用 `ResidualFcBlock`（推荐）还是通用 `SkipConnection`（需扩展 `LayerDescriptor` 支持嵌套）？

## 附录 A：CudaDsp 算子到扩展原语的映射

| CudaDsp 方法 | 用到的原语 |
|---|---|
| `RfftPacked`、`ForwardReal`、`IrfftPacked` | R2C、C2R（单行） |
| `MagnitudePhaseSpectrogram` | 帧加窗，再批量 R2C，再复数模与 atan2 |
| `ReconstructMagnitudePhase` | 极坐标转复数，C2R，乘窗，overlap-add，窗平方和归一（下限 1e-12） |
| `ReconstructApplyingGain`、`GriffinLim`、`GriffinLimApplyingGain` | STFT，回主机施增益，极坐标，C2R，overlap-add。相位更新用 unfold、乘窗、R2C、atan2。含随机相位 |
| `OccupancyAccumulate` | R2C，模平方除以 N，全局 max，阈值计数沿批维求和 |
| `WelchMeanPower`、`AccumulateWelchCrossSpectra` | R2C，模平方与 Re/Im 交叉项，沿批维求和 |
| `AnalyticSignal`、`AnalyticMagnitude` | C2C，乘 Hilbert 掩码，C2C 逆 |
| `RealCepstrum` | R2C，复数模，下限 1e-20，log，C2R |
| `ConvolveFull`、`CorrelateFull` | 补零到 2 的幂，R2C 两次，复数乘，C2R |

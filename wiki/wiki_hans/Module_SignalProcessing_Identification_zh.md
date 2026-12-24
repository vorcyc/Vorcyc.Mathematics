当前位置 : [首页](HOME_zh)/[信号处理模块](Module_SignalProcessing_zh)/[系统辨识](Module_SignalProcessing_Identification_zh)

# 信号处理模块
## 系统辨识（0.11.0）

`Vorcyc.Mathematics.SignalProcessing.Identification` 从一对输入、输出记录估计单输入单输出的离散模型。非参数谱仍在 [常用操作](Module_SignalProcessing_Operations_zh#19-谱估计0110)：`TfEstimate` 是 `Pxy / Pxx`，下面的 `Tfest` 是输出误差传递函数。

> 以下类型均位于命名空间：`Vorcyc.Mathematics.SignalProcessing.Identification`

`Arx`、`Armax`、`Oe`、`Bj`、`N4Sid` 以及其余估计器各有一套泛型实现。精度是调用方写出的类型参数。

`float` 相位在大约 2^24 个样本后丢掉小数。`float` 的功率累加、最小二乘、逆相关矩阵和 Kalman 协方差按 `float` 计算。这与改动前在 `double` 里算完再收成 `float` 的结果不同。弱激励下 `float` 的逆相关矩阵会更早触及增长限制。`Compare(IdDataFp32)` 仍返回 `double`，它只把那一个 `float` 百分比转成 `double`。

精度是调用方写出的类型参数。更宽的求解写出 `<double>`。库不在 `float` 路径里暗中加宽。`float` 和 `double` 以外的 FFT 需要 `FftBackend<T>.Register`。辨识里的小矩阵保持标量。

---

:ledger: 目录
- :bookmark: [IdDataFp32](#iddata32)
- :bookmark: [多项式模型](#多项式模型)
- :bookmark: [状态空间模型](#状态空间模型)
- :bookmark: [SystemIdentification](#systemidentification)

---

## IdDataFp32

一次辨识会话包含输出、可选的等长输入，以及大于零的采样时间。

- `public IdDataFp32(float[] output, float[]? input, float sampleTime)`
- `public static IdDataFp32 TimeSeries(float[] output, float sampleTime = 1f)` — 只有输出。
- `public static IdDataFp32 FromInputOutput(float[] input, float[] output, float sampleTime = 1f)`
- `Output`、`Input`、`SampleTime`（`float` 秒）、`Samples`

`IdData<T>(T[] output, T[]? input, double sampleTime)` 是泛型会话。`IdData<T>` 上的 `SampleTime` 保持 `double`（时钟间隔）。`Arx<T>(IdData<T>)` 是泛型实现。精度是调用方写出的类型参数。

多项式估计需要输入。只有输出的会话用来对已经得到的模型做仿真和残差。

## 多项式模型

`PolynomialModelFp32` 表示 `A y = B/F u + C/D e`。

`A = [1, a1, …]` 表示 `y + a1 y(t-1) + …`。`F` 和 `D` 用同一套左侧约定。`B` 和 `C` 是右侧系数。`Delay` 是输入滞后 `nk`。

- `public static PolynomialModelFp32 Arx(IdDataFp32 data, int na, int nb, int nk = 1)`
- `public static PolynomialModelFp32 Armax(IdDataFp32 data, int na, int nb, int nc, int nk = 1)` — 扩展最小二乘，8 次迭代。
- `public static PolynomialModelFp32 Oe(IdDataFp32 data, int nb, int nf, int nk = 1)` — 先用 ARX 播种，再做 12 次输出误差迭代，保留仿真误差最小的一次。
- `public static PolynomialModelFp32 Bj(IdDataFp32 data, int nb, int nc, int nd, int nf, int nk = 1)` — 先估计输出误差对象，再对仿真残差做 ARMA，得到 `C` 和 `D`。
- `public float[] Simulate(IdDataFp32 data)` — 无噪声仿真。分母在 `F` 长度大于 1 时用 `F`，否则用 `A`。开头 `max(阶数, 延迟)` 个测量输出被复制为初值。

`Kind`、`A`、`B`、`C`、`D`、`F`、`Delay` 是估计结果。这四个估计器在 `SystemIdentification` 上同样可用。

## 状态空间模型

`StateSpaceModelFp32` 是 `x(t+1) = A x + B u`，`y = C x + D u`。

- `public StateSpaceModelFp32(float[,] a, float[,] b, float[,] c, float[,] d)`
- `public int Order`
- `public static StateSpaceModelFp32 N4Sid(IdDataFp32 data, int order)` — 子空间估计。记录长度至少要有 `4 * max(order + 1, 2 * order)`。谱半径大于 0.98 时，`A` 按 `0.98 / ρ` 缩放。
- `public float[] Simulate(IdDataFp32 data)` — 初态由该次会话的测量输出估计，然后再施加输入。

## SystemIdentification

- `Arx`、`Armax`、`Oe`、`Bj`、`N4Sid` — 上面这些估计器。
- `public static StateSpaceModelFp32 Ssest(IdDataFp32 data, int order)` — 默认留下 N4SID。若 `nf = order`、`nk = 0` 的输出误差模型 `Compare` 更高，则改用那个模型，并转成可控标准型；延迟写成分子前导零。
- `public static TransferFunctionFp32 Tfest(IdDataFp32 data, int poles, int zeros, int delay = 0)` — 输出误差模型，`nb = zeros + 1`，`nf = poles`。`delay` 默认是 0，一点延迟要显式传入。分子是 `b0 + b1 z^{-1} + …`，每个延迟样本对应一个前导零。
- `public static float[] Sim(IIdentifiedModelFp32 model, IdDataFp32 data)`
- `public static float[] Resid(IIdentifiedModelFp32 model, IdDataFp32 data)` — 测量输出减去仿真。
- `public static double Compare(IIdentifiedModelFp32 model, IdDataFp32 data)` — `100 * (1 - ||y - ŷ|| / ||y - mean(y)||)`。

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

## 多输入辨识

MimoIdData<T> 按样本和通道存放输入和输出。MimoIdDataFp32 和 MimoIdDataFp64 是具名类型。

MimoIdentification.Arx 估计多输入 ARX 模型。TransferFunctionEstimate 返回分子和分母。StateSpaceEstimate 由输入输出数据估计 A、B、C 和 D，使用 Markov 参数回归和块 Hankel 矩阵的奇异值分解。估计得到的模型具有单精度和双精度具名类型。ARX 结果包含参数协方差，状态空间结果包含 Markov 系数的协方差。`StateSpaceEstimateByGap` 按最大奇异值间隙选择阶次。指定阶次的入口保持不变。`GreyBoxIdentify` 用预测误差估计给定状态方程中的参数。

`Arx`、`TransferFunctionEstimate`、`StateSpaceEstimate`、`StateSpaceEstimateByGap` 和 `GreyBoxIdentify` 接受可选的 `ComputingContext`。相互独立的协方差列求解遵循该 context。每次求解在内部保持顺序。灰箱的 Gram 构造按列遵循 context。预测残差写入和状态分量更新遵循 context。仿真保持顺序。阶次选择把 context 转给估计。平衡失败时，回退的对角提取遵循 context。context 为 null 表示未指定，解析顺序是显式参数，然后是 `ComputingScope`，然后是 `Configure` 安装的那一份（初始是 `Auto`）。

ContinuousTransfer 是连续时间辨识入口。它从采样的输入和输出估计分子和分母系数。

现有的单输入 IdData<T> 估计方法保持不变。

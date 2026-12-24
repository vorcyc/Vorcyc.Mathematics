# ComputingContext 分发测试报告

日期：2026-12-17。处理器数量：32。并行列有计时，报告可以安装。

## 命令

| 命令 | 退出码 |
| --- | --- |
| `dotnet run --project TESTS\SP_module_test\SP_module_test.csproj -p:GeneratePackageOnBuild=false -- dispatch` | 0 |
| `dotnet run --project TESTS\ML_module_test\ML_module_test.csproj -p:GeneratePackageOnBuild=false -- dispatch-fit` | 0 |
| `dotnet run --project TESTS\SP_module_test\SP_module_test.csproj -p:GeneratePackageOnBuild=false -- dispatch-benchmark` | 0 |
| `dotnet run --project TESTS\SP_module_test\SP_module_test.csproj -p:GeneratePackageOnBuild=false` | 0 |
| `dotnet run --project TESTS\ML_module_test\ML_module_test.csproj -p:GeneratePackageOnBuild=false` | 0 |
| `dotnet run --project Examples\Core_example\Core_example.csproj -p:GeneratePackageOnBuild=false -- context` | 0 |
| `dotnet run --project Examples\MachineLearning_example\MachineLearning_example.csproj -p:GeneratePackageOnBuild=false -- computing` | 0 |

`dispatch-benchmark` 不在默认套件里。默认套件各自包含分发决策、三核数值和曲线拟合。

## 结果

| 项目 | 结果 |
| --- | --- |
| 分发决策 | 通过 |
| 三核数值 | 通过 |
| SP 默认套件 | 通过 |
| ML 默认套件 | 通过 |
| `Examples/Core_example context` | 通过 |
| `Examples/MachineLearning_example computing` | 通过 |
| `DispatchBenchmark.Run` | 通过 |

分发决策覆盖偏好、切点、作用域与 `Configure`、嵌套、神经批循环、缓存 RMS，以及 `UseProfile` / `UseBuiltin`。输出为 `Dispatch decisions OK`。

三核数值覆盖复数与实数 FFT 的正变换和逆变换（float、double，长度 1024、8192、16384、32768），向量、统计、加窗（两种精度），时域四项和质心（只有 float），以及短时傅里叶变换两种偏好的谱。曲线拟合覆盖线性、多项式、指数、对数、幂（64、4096、65536）和正弦、LOWESS、移动平均、GPR（64、256、512），两种精度都跑了。输出为 `Dispatch kernels OK` 和 `CurveFitting_Dispatch_test OK`。

复数 FFT 的 float 绝对差按 2e-2 比较，double 按 1e-6。实数逆变换写出的是半长蝶形的 2 倍。32768 点实数 float 逆变换里，SIMD 相对标量的最大绝对差测到 0.033203125，高于 0.02。这条比较的容差取 0.04 后通过。前向实数 FFT 仍用 0.02。

默认套件以 `SP_module_test done.` 结束，并打印了 `Dispatch_test OK`。ML 默认套件以 `CurveFitting_Dispatch_test OK` 结束。两份输出里都没有失败记录。

## 测评

`DispatchBenchmark.Run` 耗时约 62 秒，49 行，全部 `complete=True`。调用前后 `fft.complex` 仍是内建切点 (8192, 16384)，`Run` 没有调用 `UseProfile`。32 个处理器下 `CanInstall=True`。测试随后装上返回的 profile，再 `UseBuiltin`，`fft.complex` 回到内建切点。

每个点都有标量、SIMD、并行三列，三列都是有限非负毫秒。变换阶梯最大长度 131072，越过 8192 和 16384。归约阶梯最大长度 131072，越过 65536。建议线只出现 0、某个实测长度，或 `int.MaxValue`。`int.MaxValue` 表示测满后该列仍未稳定获胜。0 表示从测到的最小长度起就稳定获胜。

时域四项和质心只有 float，没有 double 行。正弦、LOWESS、GPR、移动平均的长度是分发用的工作量：正弦为 n×48，LOWESS 和单列 GPR 为 n×n，移动平均为 n×5。

| 键 | float SIMD | float 并行 | double SIMD | double 并行 |
| --- | --- | --- | --- | --- |
| fft.complex | int.MaxValue | 4096 | int.MaxValue | 1024 |
| fft.real | int.MaxValue | 32768 | int.MaxValue | 131072 |
| vector.dot | 0 | 32768 | 0 | 24576 |
| vector.sum | 0 | 32768 | 0 | 4096 |
| vector.add | 0 | 32768 | int.MaxValue | 2048 |
| vector.subtract | 0 | 49152 | int.MaxValue | 1536 |
| vector.axpy | 0 | 32768 | int.MaxValue | 2048 |
| vector.scale | 0 | int.MaxValue | 65536 | 3072 |
| vector.exp | int.MaxValue | 1024 | int.MaxValue | 1024 |
| stats.sum | 0 | 4096 | 0 | 3072 |
| stats.variance | 0 | 4096 | int.MaxValue | 1536 |
| stats.average | 0 | 3072 | 0 | 1536 |
| time.amplitude | 0 | int.MaxValue | 只有 float | 只有 float |
| time.power | 0 | 4096 | 只有 float | 只有 float |
| time.zerocrossing | 0 | 49152 | 只有 float | 只有 float |
| time.entropy | 0 | 3072 | 只有 float | 只有 float |
| freq.centroid | int.MaxValue | 3072 | 只有 float | 只有 float |
| window.apply | 256 | 2048 | int.MaxValue | 2048 |
| fit.linear | 0 | 1536 | 0 | 1024 |
| fit.polynomial | int.MaxValue | 192 | int.MaxValue | 384 |
| fit.exponential | int.MaxValue | 384 | int.MaxValue | 768 |
| fit.logarithmic | 0 | 768 | int.MaxValue | 256 |
| fit.power | 0 | 768 | int.MaxValue | 384 |
| fit.sinusoidal | 0 | int.MaxValue | 3072 | int.MaxValue |
| fit.lowess | 0 | 0 | 0 | 0 |
| fit.movingaverage | int.MaxValue | 640 | int.MaxValue | 960 |
| fit.gpr | 0 | 0 | int.MaxValue | 0 |

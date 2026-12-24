当前位置 : [首页](HOME_zh)/[符号计算模块](Module_Symbolic_zh)

# 符号计算模块

`Vorcyc.Mathematics.Symbolic.SymbolicAlgebra` 是一个能力有界的符号计算子集。它覆盖有理运算、初等函数、多项式微积分、少量变换条目、常系数常微分方程和十进制求值。超出这些形式的表达式会抛出异常。它不是通用计算机代数系统。

## 入口

- `Simplify`、`Expand`、`Combine`、`Negate`、`Apply`、`Substitute`
- `Differentiate`、`Integrate`、`Limit`、`Taylor`
- `Solve`、`LinearSolve`、`VpaSolve`、`Vpa`
- `Laplace`、`InverseLaplace`、`Fourier`、`InverseFourier`、`ZTransform`、`InverseZ`
- `DSolve`、`SymSum`、`Symbols`

不支持的形式抛出 `InvalidOperationException`，调用方可以看到这一有限能力边界。

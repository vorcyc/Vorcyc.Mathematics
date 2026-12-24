Location: [Home](HOME) / [Symbolic module](Module_Symbolic)

# Symbolic module

`Vorcyc.Mathematics.Symbolic.SymbolicAlgebra` is a bounded computer-algebra subset. It covers rational arithmetic, elementary functions, polynomial calculus, a few transform rows, constant-coefficient ordinary differential equations, and decimal evaluation. Expressions outside these forms throw. This is not a general computer algebra system.

## Entry points

- `Simplify`, `Expand`, `Combine`, `Negate`, `Apply`, `Substitute`
- `Differentiate`, `Integrate`, `Limit`, `Taylor`
- `Solve`, `LinearSolve`, `VpaSolve`, `Vpa`
- `Laplace`, `InverseLaplace`, `Fourier`, `InverseFourier`, `ZTransform`, `InverseZ`
- `DSolve`, `SymSum`, `Symbols`

Unsupported forms raise `InvalidOperationException` and leave the finite capability boundary visible to the caller.

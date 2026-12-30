using basic_benchmark;
using BenchmarkDotNet.Running;

BenchmarkSwitcher.FromAssembly(typeof(ComparisonComplexFftFp32).Assembly).Run(args);

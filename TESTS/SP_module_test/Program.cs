using SP_module_test;
using Vorcyc.Mathematics.Framework.Utilities;

if (args is ["dispatch"])
{
    Dispatch_test.Go();
    return;
}

if (args is ["precision"])
{
    PrecisionDispatch_test.Go();
    return;
}

if (args is ["dispatch-benchmark"])
{
    Dispatch_test.Benchmark();
    return;
}

if (args is ["spectral-011"])
{
    Spectral_011_test.Go();
    return;
}

if (args is ["analysis"])
{
    AnalysisAlgorithms_test.Go();
    return;
}

if (args is ["sysid-011"])
{
    SysId_011_test.Go();
    return;
}

if (args is ["adaptive-011"])
{
    Adaptive_011_test.Go();
    return;
}

if (args is ["adaptive-ext-011"])
{
    AdaptiveExt_011_test.Go();
    return;
}

if (args is ["cheby2-011"])
{
    Cheby2_011_test.Go();
    return;
}

if (args is ["iir-design-011"])
{
    IirDesign_011_test.Go();
    return;
}

if (args is ["adaptive-robust-011"])
{
    AdaptiveRobust_011_test.Go();
    return;
}

if (args is ["kalman-011"])
{
    Kalman_011_test.Go();
    return;
}

if (args is ["bit-fft"])
{
    BitAndPad_test.Go();
    FFT_test.Go();
    return;
}

EMD_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
VMD_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
HHT_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
ExtendedModeDecomposition_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
ZLaplace_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
BitAndPad_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
FFT_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Welch_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
IIR_018_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Filter_018_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Conv_019_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Tf_020_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Audit_023_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Audit_023_core_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Audit_024_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Spectral_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
AnalysisAlgorithms_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
SysId_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Adaptive_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
AdaptiveExt_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Cheby2_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
IirDesign_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
AdaptiveRobust_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
Kalman_011_test.Go();
new string('-', 30).PrintLine(ConsoleColor.Green);
SignalGap_test.Go();
ControlGap_test.Go();
RemainingSignalControl_test.Go();
Dispatch_test.Go();
PrecisionDispatch_test.Go();
Console.WriteLine("SP_module_test done.");

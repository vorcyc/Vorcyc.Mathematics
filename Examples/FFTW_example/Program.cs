using Vorcyc.Mathematics.Extensions.FFTW;
using Vorcyc.Mathematics.Numerics;

namespace FFTW_example;

/// <summary>
/// FFTW 的逆变换不除以 N，对照前要自己缩放。Hilbert(cos) 对照 sin。
/// 找不到本地库时捕获异常并返回 0。任意长度的 DFT 留在这个示例，不放进 GPU 示例。
/// </summary>
internal static class Program
{
    public static int Main(string[] args)
    {
        try
        {
            string command = args.Length == 0 ? "overview" : args[0].ToLowerInvariant();
            return command switch
            {
                "overview" or "all" => Run(),
                "help" or "-h" or "--help" => Help(),
                _ => Unknown(command),
            };
        }
        catch (DllNotFoundException ex)
        {
            Console.WriteLine("跳过，找不到 FFTW 本地库: " + ex.Message);
            return 0;
        }
        catch (TypeInitializationException ex) when (ex.InnerException is DllNotFoundException missing)
        {
            Console.WriteLine("跳过，找不到 FFTW 本地库: " + missing.Message);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static int Run()
    {
        Console.WriteLine("=== Vorcyc.Mathematics.Extensions.FFTW ===\n");
        const int n = 32;
        var input = new ComplexFp32[n];
        var spectrum = new ComplexFp32[n];
        var back = new ComplexFp32[n];
        for (int i = 0; i < n; i++)
            input[i] = new ComplexFp32(MathF.Cos(2 * MathF.PI * 3 * i / n), MathF.Sin(2 * MathF.PI * i / n));

        Dft1D.Forward(input, spectrum);
        Dft1D.Inverse(spectrum, back);
        // 逆变换未归一化。
        float scale = 1f / n;
        double error = 0;
        for (int i = 0; i < n; i++)
        {
            error = Math.Max(error, Math.Abs(back[i].Real * scale - input[i].Real));
            error = Math.Max(error, Math.Abs(back[i].Imaginary * scale - input[i].Imaginary));
        }

        Console.WriteLine($"复数正变换再逆变换，除以 {n} 后最大差 {error:E3}");

        var cosine = new float[n];
        var sine = new float[n];
        for (int i = 0; i < n; i++)
        {
            cosine[i] = MathF.Cos(2 * MathF.PI * 4 * i / n);
            sine[i] = MathF.Sin(2 * MathF.PI * 4 * i / n);
        }

        float[] hilbert = HilbertTransformFp32.ComputeHilbertTransform(cosine);
        double hilbertError = 0;
        for (int i = 0; i < n; i++)
            hilbertError = Math.Max(hilbertError, Math.Abs(hilbert[i] - sine[i]));
        Console.WriteLine($"cos 的 Hilbert 变换对照 sin，最大差 {hilbertError:E3}");
        return 0;
    }

    static int Help()
    {
        Console.WriteLine("""
            Vorcyc.Mathematics — FFTW 示例

            用法:
              dotnet run --project Examples/FFTW_example

            演示一维复数正逆变换，以及余弦的 Hilbert 变换。
            需要自行安装 FFTW：把 libfftw3-3.dll 和 libfftw3f-3.dll 放到程序目录，或加入 PATH。
            找不到 FFTW 本地库时打印原因并以 0 退出。
            """);
        return 0;
    }

    static int Unknown(string command)
    {
        Console.Error.WriteLine($"未知命令: {command}");
        Help();
        return 1;
    }
}

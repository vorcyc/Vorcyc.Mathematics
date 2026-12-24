using Vorcyc.Mathematics.Extensions.Vulkan.Interop;

namespace Vorcyc.Mathematics.Extensions.Vulkan.Internal;

/// <summary>
/// Shared-memory radix-4 Stockham, with one radix-2 stage when the length is not a power of four.
/// Lengths above the device tile use a four-step factorization.
/// </summary>
internal static class FftPlan
{
    internal static void Require(int n, int width)
    {
        int tile = width == 8 ? Session.DoubleTile : Session.Tile;
        if (tile < 1)
            throw new VulkanException("This device does not support shaderFloat64.");
        long limit = (long)tile * tile;
        if (n > limit)
            throw new ArgumentOutOfRangeException(nameof(n), "Length exceeds " + limit.ToString() + " on this device.");
    }

    internal static void Complex(GpuBuffer real, GpuBuffer imag, int n, int batch, bool inverse, bool normalize = true)
    {
        int count = checked(n * batch);
        if (n == 1)
            return;
        if (!inverse)
        {
            Forward(real, imag, n, batch);
            return;
        }

        Session.Scale(imag, imag, -1.0, count);
        Forward(real, imag, n, batch);
        Session.Scale(imag, imag, -1.0, count);
        if (!normalize)
            return;
        Session.Scale(real, real, 1.0 / n, count);
        Session.Scale(imag, imag, 1.0 / n, count);
    }

    internal static void RealForward(GpuBuffer input, GpuBuffer real, GpuBuffer imag, int n, int batch)
    {
        int full = checked(n * batch);
        if (n == 1)
        {
            Session.Copy(input, 0, real, 0, full);
            Session.Clear(imag, 0, full);
            return;
        }

        int half = n / 2;
        int width = input.Width;
        Session.Scratch(full, width, out GpuBuffer dataReal, out GpuBuffer dataImag, out _, out _);
        int total = half * batch;
        Session.Dispatch(Session.Named(width, "pack_pairs"), Session.Groups(total), new PushConstants { A = (uint)n, B = (uint)total }, input, dataReal, dataImag);
        Forward(dataReal, dataImag, half, batch);
        int spectrum = half + 1;
        GpuBuffer coeff = Session.RealCoefficients(n, width);
        Session.Dispatch(
            Session.Named(width, "real_post"),
            Session.Groups(total),
            new PushConstants { A = (uint)half, B = (uint)spectrum, C = (uint)total },
            dataReal, dataImag, real, imag, coeff);
    }

    internal static void RealInverse(GpuBuffer real, GpuBuffer imag, GpuBuffer output, int n, int batch)
    {
        int full = checked(n * batch);
        if (n == 1)
        {
            Session.Copy(real, 0, output, 0, full);
            return;
        }

        int half = n / 2;
        int spectrum = half + 1;
        int total = half * batch;
        int width = real.Width;
        Session.Scratch(full, width, out GpuBuffer dataReal, out GpuBuffer dataImag, out _, out _);
        GpuBuffer coeff = Session.RealCoefficients(n, width);
        Session.Dispatch(
            Session.Named(width, "real_pre"),
            Session.Groups(total),
            new PushConstants { A = (uint)half, B = (uint)spectrum, C = (uint)total },
            real, imag, dataReal, dataImag, coeff);
        Complex(dataReal, dataImag, half, batch, inverse: true);
        Session.Dispatch(Session.Named(width, "unpack_pairs"), Session.Groups(total), new PushConstants { A = (uint)n, B = (uint)total }, dataReal, dataImag, output);
    }

    static void Forward(GpuBuffer real, GpuBuffer imag, int n, int batch)
    {
        int tile = real.Width == 8 ? Session.DoubleTile : Session.Tile;
        if (n <= tile)
        {
            Stockham(real, imag, n, stride: 1, span: n, pitch: 0, group: 1, rows: batch);
            return;
        }

        int log = int.TrailingZeroCount(n);
        int cap = int.TrailingZeroCount(tile);
        int log1 = Math.Min(cap, log / 2);
        if (log - log1 > cap)
            log1 = log - cap;
        int n1 = 1 << log1;
        int n2 = n / n1;
        Stockham(real, imag, n1, stride: n2, span: n, pitch: 1, group: n2, rows: batch * n2);
        FourTwiddle(real, imag, n2, n, batch * n);
        Stockham(real, imag, n2, stride: 1, span: n, pitch: n2, group: n1, rows: batch * n1);
        Session.Scratch(batch * n, real.Width, out _, out _, out GpuBuffer swapReal, out GpuBuffer swapImag);
        Transpose(real, swapReal, n1, n2, batch * n);
        Transpose(imag, swapImag, n1, n2, batch * n);
        Session.Copy(swapReal, 0, real, 0, batch * n);
        Session.Copy(swapImag, 0, imag, 0, batch * n);
    }

    static void Stockham(GpuBuffer real, GpuBuffer imag, int length, int stride, int span, int pitch, int group, int rows)
    {
        Session.Rotation(length, real.Width, out GpuBuffer twiddleReal, out GpuBuffer twiddleImag);
        var push = new PushConstants
        {
            A = (uint)length,
            B = (uint)stride,
            C = (uint)span,
            D = (uint)pitch,
            E = (uint)group
        };
        string shader = Session.Named(real.Width, "stockham" + (real.Width == 8 ? Session.DoubleTile : Session.Tile).ToString());
        for (int done = 0; done < rows;)
        {
            int chunk = Math.Min(rows - done, Session.MaxGroups);
            push.F = (uint)done;
            Session.Dispatch(shader, chunk, push, real, imag, twiddleReal, twiddleImag);
            done += chunk;
        }
    }

    static void FourTwiddle(GpuBuffer real, GpuBuffer imag, int n2, int span, int total)
    {
        Session.Rotation(span, real.Width, out GpuBuffer twiddleReal, out GpuBuffer twiddleImag);
        Session.Dispatch(
            Session.Named(real.Width, "four_twiddle"),
            Session.Groups(total),
            new PushConstants { A = (uint)n2, B = (uint)span, C = (uint)total },
            real, imag, twiddleReal, twiddleImag);
    }

    static void Transpose(GpuBuffer source, GpuBuffer destination, int n1, int n2, int total)
    {
        Session.Dispatch(
            Session.Named(source.Width, "transpose"),
            Session.Groups(total),
            new PushConstants { A = (uint)n1, B = (uint)n2, C = (uint)total },
            source, destination);
    }
}

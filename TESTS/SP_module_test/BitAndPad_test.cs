using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Fourier;

namespace SP_module_test;

internal static class BitAndPad_test
{
    public static void Go()
    {
        PadLonger();
        PadShorterFails();
        ExplicitIfLarger();
        AtLeastEdges();
        RoundUpEdges();
        RequireEdges();
        SignedPowerOfTwoClamp();
        Console.WriteLine("BitAndPad_test: PASS");
    }

    static void PadLonger()
    {
        int[] source = [1, 2, 3];
        int[] padded = source.PadZeros(6);
        if (padded.Length != 6 || padded[0] != 1 || padded[1] != 2 || padded[2] != 3)
            throw new InvalidOperationException("PadZeros<T> did not keep the source.");
        if (padded[3] != 0 || padded[4] != 0 || padded[5] != 0)
            throw new InvalidOperationException("PadZeros<T> did not zero the tail.");
    }

    static void PadShorterFails()
    {
        try
        {
            _ = new int[] { 1, 2, 3 }.PadZeros(2);
        }
        catch (ArgumentException)
        {
            return;
        }

        throw new InvalidOperationException("PadZeros<T> accepted a destination shorter than the source.");
    }

    static void ExplicitIfLarger()
    {
        Expect(FftSize.ExplicitIfLarger(16, 16), 16, "equal frame that is already a power of two");
        Expect(FftSize.ExplicitIfLarger(10, 10), 16, "equal frame rounds up");
        Expect(FftSize.ExplicitIfLarger(12, 8), 12, "larger request is kept");
        Expect(FftSize.ExplicitIfLarger(0, 8), 8, "zero request uses the frame");
        Expect(FftSize.ExplicitIfLarger(1, 1), 1, "one stays one");
    }

    static void AtLeastEdges()
    {
        Expect(FftSize.AtLeast(16, 16), 16, "at least keeps an equal power of two");
        Expect(FftSize.AtLeast(10, 10), 10, "at least keeps an equal non-power");
        Expect(FftSize.AtLeast(12, 8), 12, "at least keeps a larger request");
        Expect(FftSize.AtLeast(0, 8, minimum: 2), 8, "zero request rounds the window");
        Expect(FftSize.AtLeast(0, 1, minimum: 2), 2, "one is raised to the minimum");
        Expect(FftSize.AtLeast(0, 0), 0, "stft keeps a zero request that covers a zero window");
    }

    static void RoundUpEdges()
    {
        Expect(FftSize.RoundUp(16, 16), 16, "round-up keeps an equal power of two");
        Expect(FftSize.RoundUp(10, 10), 16, "round-up raises an equal non-power");
        Expect(FftSize.RoundUp(12, 8), 16, "round-up raises a larger non-power");
        Expect(FftSize.RoundUp(0, 8), 8, "round-up of zero uses the window");
        Expect(FftSize.RoundUp(1, 1), 2, "round-up raises one to two");
        Expect(FftSize.RoundUp(0, 0, minimum: 1), 1, "phasor floor can stay at one");
    }

    static void RequireEdges()
    {
        Expect(FftSize.Require(8), 8, "require accepts a power of two");
        Throws(() => FftSize.Require(0));
        Throws(() => FftSize.Require(1));
        Throws(() => FftSize.Require(12));
    }

    static void SignedPowerOfTwoClamp()
    {
        const int highest = 1 << 30;
        Expect(highest.NextPowerOf2, highest, "2^30 stays 2^30");
        Expect((highest + 1).NextPowerOf2, highest, "above 2^30 clamps to 2^30");
        Expect(int.MaxValue.NextPowerOf2, highest, "int max clamps to 2^30");
        Expect((highest >> 1).NextPowerOf2, highest >> 1, "2^29 stays 2^29");
        Expect(((highest >> 1) + 1).NextPowerOf2, highest, "just above 2^29 rounds to 2^30");
        Expect(highest.PreviousPowerOf2, highest, "previous of 2^30 stays 2^30");
        Expect(int.MaxValue.PreviousPowerOf2, highest, "previous of int max is 2^30");
        Expect((highest - 1).PreviousPowerOf2, highest >> 1, "previous just below 2^30 is 2^29");
        Throws(() => _ = (-1).NextPowerOf2);
    }

    static void Expect(int actual, int expected, string name)
    {
        if (actual != expected)
            throw new InvalidOperationException($"{name}: expected {expected}, got {actual}.");
    }

    static void Throws(Action action)
    {
        try
        {
            action();
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }

        throw new InvalidOperationException("Expected ArgumentOutOfRangeException.");
    }
}

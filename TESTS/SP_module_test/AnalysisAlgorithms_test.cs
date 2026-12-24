using System.Numerics;
using Vorcyc.Mathematics;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Operations;

namespace SP_module_test;

internal static class AnalysisAlgorithms_test
{
    static int _failures;

    public static void Go()
    {
        _failures = 0;
        Console.WriteLine("Testing analysis algorithms...");
        DetrendRemovesLinearTrend();
        PeakFindsLocalMaximum();
        BandEnergyCoversTone();
        EyeAndConstellation();
        MatchedFilterPeaksAtAlignment();
        InstantaneousFrequencyTracksTone();
        PhaserFindsTone();
        ModulationAndOccupancy();
        PhaseNoiseAndCwt();
        DftResampleKeepsConstant();
        H2MatchesIdentity();
        ModesAgree();
        ExplicitNormalIgnoresOuterParallel();
        HalfWithoutBackendThrows();
        if (_failures != 0)
            throw new InvalidOperationException($"AnalysisAlgorithms: {_failures} assertion(s) failed.");
        Console.WriteLine("AnalysisAlgorithms_test: PASS");
    }

    static void DetrendRemovesLinearTrend()
    {
        var samples = new float[64];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = 2f + 0.25f * i;
        float[] residual = Detrend.Apply(samples, DetrendMode.Linear);
        float max = residual.Max(Math.Abs);
        Expect(max < 1e-4f, $"linear detrend residual {max}");

        var wide = samples.Select(v => (double)v).ToArray();
        double[] residual64 = Detrend.Apply<double>(wide, DetrendMode.Linear);
        Expect(residual64.Max(Math.Abs) < 1e-10, "double linear detrend stays in double");

        var curve = new float[48];
        for (int i = 0; i < curve.Length; i++)
        {
            float x = 2f * i / (curve.Length - 1) - 1f;
            curve[i] = 1f + 0.5f * x + 0.25f * x * x;
        }

        float[] poly = Detrend.Apply(curve, DetrendMode.Polynomial, 2);
        Expect(poly.Max(Math.Abs) < 2e-3f, $"polynomial detrend residual {poly.Max(Math.Abs)}");
    }

    static void PeakFindsLocalMaximum()
    {
        float[] samples = [0, 1, 0, 0.2f, 3, 0.1f, 0];
        var peaks = PeakDetection.Find(samples, maxima: true, minima: false);
        Expect(peaks.Any(p => p.Index == 1 && p.IsMaximum), "peak at index 1");
        Expect(peaks.Any(p => p.Index == 4 && p.IsMaximum), "peak at index 4");
    }

    static void BandEnergyCoversTone()
    {
        var magnitudes = new float[17];
        magnitudes[4] = 1f;
        float ratio = SpectrumBandEnergy.Ratio(magnitudes, 32f, 3f, 6f);
        Expect(ratio > 0.9f, $"band energy ratio {ratio}");
    }

    static void EyeAndConstellation()
    {
        var samples = new float[256];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * i / 16f);
        var eye = EyeDiagram.Fold(samples, 16f, 1f, pointsPerTrace: 16, maxTraces: 8);
        Expect(eye.TraceCount > 0 && eye.PointsPerTrace == 16, "eye diagram traces");

        var q = samples.Select(v => MathF.Cos(MathF.Asin(Math.Clamp(v, -1f, 1f)))).ToArray();
        var points = ConstellationSampling.Sample(samples, q, 16f, 1f, maxPoints: 8);
        Expect(points.Length > 0, "constellation samples");
    }

    static void MatchedFilterPeaksAtAlignment()
    {
        float[] chirp = MatchedFilter.MakeLfmChirp(1000f, 0.032f, 40f, 180f);
        var signal = new float[chirp.Length + 40];
        chirp.CopyTo(signal, 20);
        float[] compressed = MatchedFilter.Compress(signal, chirp);
        int peak = 0;
        for (int i = 1; i < compressed.Length; i++)
        {
            if (Math.Abs(compressed[i]) > Math.Abs(compressed[peak]))
                peak = i;
        }

        Expect(Math.Abs(peak - 20) <= 2, $"matched filter peak at {peak}");
    }

    static void InstantaneousFrequencyTracksTone()
    {
        const int n = 256;
        const float fs = 1000f;
        const float f0 = 80f;
        var samples = new float[n];
        for (int i = 0; i < n; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * f0 * i / fs);
        float[] frequency = InstantaneousFrequency.Estimate(samples, fs);
        float mean = frequency.Skip(20).Take(n - 40).Average();
        Expect(Math.Abs(mean - f0) < 8f, $"instantaneous frequency {mean}");
    }

    static void PhaserFindsTone()
    {
        const int n = 256;
        const float fs = 256f;
        var samples = new float[n];
        for (int i = 0; i < n; i++)
            samples[i] = MathF.Cos(2f * MathF.PI * 16f * i / fs);
        var phasor = PhaserAnalysis.Estimate(samples, fs, 256);
        Expect(Math.Abs(phasor.FrequencyHz - 16f) < 2f, $"phasor frequency {phasor.FrequencyHz}");
        Expect(phasor.Magnitude > 0.2f, $"phasor magnitude {phasor.Magnitude}");
    }

    static void ModulationAndOccupancy()
    {
        var samples = new float[512];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (1f + 0.5f * MathF.Sin(2f * MathF.PI * 4f * i / 512f)) * MathF.Sin(2f * MathF.PI * 40f * i / 512f);
        float[] modulation = ModulationSpectrum.Compute(samples);
        Expect(modulation.Length > 4 && modulation.Max() > 0f, "modulation spectrum");

        var occupancy = SpectrumOccupancy.Estimate(samples, 512f, windowSize: 64, hopSize: 32);
        Expect(occupancy.Percent.Length > 0, "occupancy bins");
    }

    static void PhaseNoiseAndCwt()
    {
        var samples = new float[512];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * 32f * i / 512f);
        var noise = PhaseNoise.Estimate(samples, 512f, windowSize: 128, hopSize: 64);
        Expect(noise.Decibels.Length > 0, "phase noise bins");

        var cwt = MorletCwt.Transform(samples, 512f, scaleCount: 8);
        Expect(cwt.Magnitudes.GetLength(0) == samples.Length && cwt.Scales.Length == 8, "morlet cwt shape");
        float peak = 0f;
        foreach (float value in cwt.Magnitudes)
            peak = Math.Max(peak, value);
        Expect(peak > 0f, "morlet cwt energy");
    }

    static void DftResampleKeepsConstant()
    {
        var samples = Enumerable.Repeat(1.5f, 32).ToArray();
        float[] same = DftResampler.Resample(samples, 32);
        Expect(same.All(v => Math.Abs(v - 1.5f) < 1e-4f), "dft resample identity length");
        float[] longer = DftResampler.Resample(samples, 64);
        float mean = longer.Average();
        Expect(Math.Abs(mean - 1.5f) < 0.05f, $"dft resample mean {mean}");
    }

    static void H2MatchesIdentity()
    {
        var samples = new float[1024];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = MathF.Sin(2f * MathF.PI * 8f * i / 128f);
        Complex<float>[] h2 = Operation.TfEstimateH2(samples, samples, windowSize: 128, hopSize: 64);
        float mag = h2.Skip(1).Take(8).Average(v => v.Magnitude);
        Expect(Math.Abs(mag - 1f) < 0.25f, $"H2 identity magnitude {mag}");
    }

    static void ModesAgree()
    {
        var samples = new float[2048];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = 0.01f * i + MathF.Sin(i * 0.1f);
        float[] normal = Detrend.Apply(samples, DetrendMode.Linear, context: ComputingContext.PreferSimd);
        float[] simd = Detrend.Apply(samples, DetrendMode.Linear, context: ComputingContext.PreferSimd);
        float[] parallel = Detrend.Apply(samples, DetrendMode.Linear, context: ComputingContext.PreferParallel);
        for (int i = 0; i < samples.Length; i += 64)
        {
            Expect(Math.Abs(normal[i] - simd[i]) < 1e-5f, $"detrend simd {i}");
            Expect(Math.Abs(normal[i] - parallel[i]) < 1e-5f, $"detrend parallel {i}");
        }

        var tone = new float[512];
        for (int i = 0; i < tone.Length; i++)
            tone[i] = MathF.Sin(2f * MathF.PI * 20f * i / 512f);
        var occNormal = SpectrumOccupancy.Estimate(tone, 512f, 64, 32, context: ComputingContext.PreferSimd);
        var occParallel = SpectrumOccupancy.Estimate(tone, 512f, 64, 32, context: ComputingContext.PreferParallel);
        for (int i = 0; i < occNormal.Percent.Length; i++)
            Expect(Math.Abs(occNormal.Percent[i] - occParallel.Percent[i]) < 1e-4f, $"occupancy mode {i}");
    }

    static void ExplicitNormalIgnoresOuterParallel()
    {
        var samples = new float[128];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = 3f + 0.1f * i;
        float[] baseline = Detrend.Apply(samples, DetrendMode.Mean, context: ComputingContext.PreferSimd);
        float[] scoped;
        using (ComputingScope.Enter(ComputingContext.PreferParallel))
            scoped = Detrend.Apply(samples, DetrendMode.Mean, context: ComputingContext.PreferSimd);
        for (int i = 0; i < baseline.Length; i++)
            Expect(baseline[i] == scoped[i], $"explicit normal detrend {i}");
    }

    static void HalfWithoutBackendThrows()
    {
        var samples = new Half[64];
        for (int i = 0; i < samples.Length; i++)
            samples[i] = (Half)MathF.Sin(i * 0.2f);
        try
        {
            _ = PhaserAnalysis.Estimate<Half>(samples, (Half)64);
            Expect(false, "Half phasor should require an FFT backend");
        }
        catch (NotSupportedException ex)
        {
            Expect(ex.Message.Contains("Half", StringComparison.Ordinal), $"Half exception names the type: {ex.Message}");
        }
    }

    static void Expect(bool condition, string message)
    {
        if (condition)
            return;
        _failures++;
        Console.WriteLine("FAIL: " + message);
    }
}

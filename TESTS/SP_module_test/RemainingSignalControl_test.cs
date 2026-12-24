using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Identification;
using Vorcyc.Mathematics.SignalProcessing.Operations;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Wavelets;

namespace SP_module_test;

internal static class RemainingSignalControl_test
{
    public static void Go()
    {
        var walsh = SignalGap.WalshHadamard(new double[] { 1, 2, 3, 4 });
        var inverseWalsh = SignalGap.InverseWalshHadamard(walsh);
        double[] expected = [1, 2, 3, 4];
        for (int i = 0; i < 4; i++)
            if (Math.Abs(inverseWalsh[i] - expected[i]) > 1e-8)
                throw new InvalidOperationException("walsh-hadamard");

        var chirp = SignalGap.ChirpZ(new double[] { 1, 2, 3, 4 }, null, 4, 0.0, -2 * Math.PI / 4);
        var inverseChirp = SignalGap.InverseChirpZ(chirp.Real, chirp.Imag);
        for (int i = 0; i < 4; i++)
            if (Math.Abs(inverseChirp.Real[i] - expected[i]) > 1e-8)
                throw new InvalidOperationException($"chirp z {inverseChirp.Real[i]}");

        var covariance = SignalGap.CrossCovariance(new double[] { 1, 2, 3 }, new double[] { 1, 2, 3 });
        if (covariance.Length != 5)
            throw new InvalidOperationException("cross covariance");
        var convolution = SignalGap.ConvolveN(new double[] { 1, 2 }, [2], new double[] { 3, 4 }, [2]);
        if (convolution.Values.Length != 3 || Math.Abs(convolution.Values[0] - 3) > 1e-12 || Math.Abs(convolution.Values[1] - 10) > 1e-12 || Math.Abs(convolution.Values[2] - 8) > 1e-12)
            throw new InvalidOperationException("n-dimensional convolution");

        var reconstruction = SignalGap.ModwtMra(new double[] { 1, 2, 3, 4 }, 2);
        var rebuilt = new double[4];
        foreach (var part in reconstruction)
            for (int i = 0; i < 4; i++)
                rebuilt[i] += part[i];
        for (int i = 0; i < 4; i++)
            if (Math.Abs(rebuilt[i] - expected[i]) > 1e-6)
                throw new InvalidOperationException("modwt reconstruction");

        var biorthogonal = new Wavelet(WaveletFamily.Biorthogonal, 2);
        if (biorthogonal.Name != "bior2.2")
            throw new InvalidOperationException($"biorthogonal {biorthogonal.Name}");
        var meyer = new Wavelet(WaveletFamily.DiscreteMeyer);
        if (meyer.LoD.Length != 62)
            throw new InvalidOperationException($"discrete meyer {meyer.LoD.Length}");

        var plant = new StateSpaceSystem<double>(
            new Matrix<double>(new double[,] { { -1 } }),
            new Matrix<double>(new double[,] { { 1 } }),
            new Matrix<double>(new double[,] { { 1 } }),
            new Matrix<double>(new double[,] { { 0 } }));
        var discrete = ControlAnalysis.ContinuousToDiscrete(plant, 0.1, "zoh");
        if (Math.Abs(discrete.A[0, 0] - Math.Exp(-0.1)) > 1e-8 || Math.Abs(discrete.B[0, 0] - (1 - Math.Exp(-0.1))) > 1e-6)
            throw new InvalidOperationException("zero-order hold");
        var continuous = ControlAnalysis.DiscreteToContinuous(discrete, 0.1, "zoh");
        if (Math.Abs(continuous.A[0, 0] + 1) > 1e-4 || Math.Abs(continuous.B[0, 0] - 1) > 1e-3)
            throw new InvalidOperationException($"discrete to continuous {continuous.A[0, 0]}, {continuous.B[0, 0]}");
        var tustin = ControlAnalysis.ContinuousToDiscrete(plant, 0.1, "tustin");
        var tustinBack = ControlAnalysis.DiscreteToContinuous(tustin, 0.1, "tustin");
        if (Math.Abs(tustinBack.A[0, 0] + 1) > 1e-6)
            throw new InvalidOperationException($"tustin {tustinBack.A[0, 0]}");

        var initial = ControlAnalysis.DiscreteInitialResponse(discrete, [1.0], 3);
        if (Math.Abs(initial.Output[0, 0] - 1) > 1e-12 || Math.Abs(initial.Output[1, 0] - Math.Exp(-0.1)) > 1e-6)
            throw new InvalidOperationException("discrete initial response");
        var continuousInitial = ControlAnalysis.ContinuousInitialResponse(plant, [1.0], 3, 0.1);
        if (Math.Abs(continuousInitial.Output[1, 0] - Math.Exp(-0.1)) > 1e-4)
            throw new InvalidOperationException("continuous initial response");

        var transfer = new TransferFunction<double>([1.0], [1.0, 1.0]);
        var nichols = ControlAnalysis.Nichols(transfer, [0.1, 1.0, 10.0]);
        if (nichols.MagnitudeDb.Length != 3)
            throw new InvalidOperationException("nichols");
        var singular = ControlAnalysis.SingularValueResponse(plant, [0.0, 1.0]);
        if (Math.Abs(singular[0, 0] - 1) > 1e-6 || Math.Abs(singular[1, 0] - 1 / Math.Sqrt(2)) > 1e-5)
            throw new InvalidOperationException($"singular values {singular[0, 0]}, {singular[1, 0]}");

        var crossing = new TransferFunction<double>([1.0], [1.0, 3.0, 3.0, 1.0]);
        var frequencies = new double[80];
        for (int i = 0; i < frequencies.Length; i++)
            frequencies[i] = Math.Pow(10, -1 + 2.0 * i / 79);
        var margins = ControlAnalysis.AllMargins(ControlAnalysis.Bode(crossing, frequencies));
        if (margins.GainMargins.Length == 0 && margins.PhaseMargins.Length == 0)
            throw new InvalidOperationException("all margins");
        var tuned = ControlAnalysis.TunePid(transfer, 2.0, 60.0);
        if (!double.IsFinite(tuned.Proportional))
            throw new InvalidOperationException("pid tuning");

        var kalman = ControlAnalysis.KalmanGain(discrete.A, discrete.C, new Matrix<double>(new double[,] { { 0.01 } }), new Matrix<double>(new double[,] { { 0.1 } }));
        if (kalman[0, 0] <= 0 || kalman[0, 0] >= 1)
            throw new InvalidOperationException($"kalman {kalman[0, 0]}");

        var stable = new StateSpaceSystem<double>(
            new Matrix<double>(new double[,] { { 0.5, 0 }, { 0, 0.2 } }),
            new Matrix<double>(new double[,] { { 1 }, { 1 } }),
            new Matrix<double>(new double[,] { { 1, 1 } }),
            new Matrix<double>(new double[,] { { 0 } }));
        var gramian = ControlAnalysis.ControllabilityGramian(stable, discrete: true);
        if (gramian[0, 0] <= 0)
            throw new InvalidOperationException("controllability gramian");
        var balanced = ControlAnalysis.BalancedRealization(stable, discrete: true);
        if (balanced.HankelSingularValues[0] < balanced.HankelSingularValues[1])
            throw new InvalidOperationException("balanced realization");
        if (ControlAnalysis.BalancedReduction(stable, 1, discrete: true).A.Rows != 1)
            throw new InvalidOperationException("balanced reduction");
        if (ControlAnalysis.MinimalRealization(stable).A.Rows is < 1 or > 2)
            throw new InvalidOperationException("minimal realization");
        var lqg = ControlAnalysis.Lqg(stable.A, stable.B, stable.C, Matrix<double>.Eye(2), new Matrix<double>(new double[,] { { 1 } }), Matrix<double>.Eye(2) * 0.01, new Matrix<double>(new double[,] { { 0.1 } }));
        if (lqg.Regulator.Columns != 2 || lqg.Estimator.Rows != 2)
            throw new InvalidOperationException("lqg");
        var h2 = ControlAnalysis.H2StateFeedback(stable.A, stable.B, Matrix<double>.Eye(2), new Matrix<double>(new double[,] { { 1 } }), discrete: true);
        if (h2.Columns != 2)
            throw new InvalidOperationException("h2");
        var hinfinity = ControlAnalysis.HInfinityStateFeedback(stable.A, stable.B, null, Matrix<double>.Eye(2), new Matrix<double>(new double[,] { { 1 } }), 2.0, discrete: true);
        if (hinfinity.Columns != 2 || !double.IsFinite(hinfinity[0, 0]))
            throw new InvalidOperationException("h infinity");

        var inputs = new double[40, 1];
        var outputs = new double[40, 1];
        double state = 0;
        for (int i = 0; i < 40; i++)
        {
            inputs[i, 0] = Math.Sin(i * 0.2);
            outputs[i, 0] = state;
            state = 0.5 * state + inputs[i, 0];
        }

        var data = new MimoIdData<double>(inputs, outputs, 1.0);
        var arx = MimoIdentification.Arx(data, 1, 1);
        if (arx.ParameterCovariance.Length != 1 || arx.ParameterCovariance[0].GetLength(0) != arx.Coefficients[0].Length)
            throw new InvalidOperationException("parameter covariance");
        var gap = MimoIdentification.StateSpaceEstimateByGap(data, 3);
        if (gap.System.A.Rows < 1 || gap.ParameterCovariance.GetLength(0) == 0)
            throw new InvalidOperationException("order gap");
        var grey = MimoIdentification.GreyBoxIdentify((t, x, u, p) => [-p[0] * x[0] + u[0]], [0.2], inputs, outputs, 1.0, [0.0]);
        if (Math.Abs(grey[0] - 0.5) > 0.15)
            throw new InvalidOperationException($"grey box {grey[0]}");
    }
}

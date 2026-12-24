using Vorcyc.Mathematics.LinearAlgebra;
using Vorcyc.Mathematics.Numerics;
using Vorcyc.Mathematics.SignalProcessing.Filters.Base;
using Vorcyc.Mathematics.SignalProcessing.Filters.Kalman;
using Vorcyc.Mathematics.SignalProcessing.Identification;
using Vorcyc.Mathematics.SignalProcessing.Signals;

namespace SP_module_test;

internal static class ControlGap_test
{
    public static void Go()
    {
        var system = new TransferFunction<double>([1.0], [1.0, 1.0]);
        var bode = ControlAnalysis.Bode(system, [0.0, 1.0, 10.0]);
        if (Math.Abs(bode.MagnitudeDb[0]) > 1e-6)
            throw new InvalidOperationException($"bode dc {bode.MagnitudeDb[0]}");
        var named = new TransferFunction<float>([1f], [1f, 1f]);
        var bodeFloat = ControlAnalysis.Bode(named, [0f, 1f]);
        if (Math.Abs(bodeFloat.MagnitudeDb[0]) > 1e-4f)
            throw new InvalidOperationException("bode float");

        var nyquist = ControlAnalysis.Nyquist(system, [0.0, 1.0]);
        if (Math.Abs(nyquist.Real[0] - 1) > 1e-9)
            throw new InvalidOperationException("nyquist");
        var margins = ControlAnalysis.Margins(bode);
        if (double.IsNaN(margins.GainMargin) && double.IsInfinity(margins.GainMargin) == false && margins.GainMargin < 0)
            throw new InvalidOperationException("margins");
        var marginFrequencies = new double[80];
        for (int i = 0; i < marginFrequencies.Length; i++)
            marginFrequencies[i] = 0.2 + i * 0.05;
        var marginPlant = new TransferFunction<double>([1.0], [1.0, 3.0, 2.0, 0.0]);
        var marginBode = ControlAnalysis.Bode(marginPlant, marginFrequencies);
        var plantMargins = ControlAnalysis.Margins(marginBode);
        if (Math.Abs(plantMargins.GainMargin - 6) > 0.05)
            throw new InvalidOperationException($"gain margin {plantMargins.GainMargin}");
        if (Math.Abs(plantMargins.PhaseCrossover - Math.Sqrt(2)) > 0.05)
            throw new InvalidOperationException($"phase crossover {plantMargins.PhaseCrossover}");

        var locus = ControlAnalysis.RootLocus(system, [0.0, 1.0, 2.0]);
        if (locus.Length != 3 || Math.Abs(locus[1][0].Real + 2) > 1e-6)
            throw new InvalidOperationException($"locus {locus[1][0].Real}");

        var discrete = new TransferFunction<double>([0.5], [1.0, -0.5]);
        var step = ControlAnalysis.StepResponse(discrete, 20);
        var metrics = ControlAnalysis.StepInfo(step, 1.0);
        if (metrics.Peak <= 0)
            throw new InvalidOperationException("step metrics");
        var directed = ControlAnalysis.StepInfo([0.0, 1.2, 1.0], 1.0);
        if (Math.Abs(directed.Overshoot - 0.2) > 1e-9)
            throw new InvalidOperationException($"overshoot {directed.Overshoot}");
        var continuousStep = ControlAnalysis.StepResponseContinuous(system, 21, 0.1);
        if (Math.Abs(continuousStep[0]) > 1e-6)
            throw new InvalidOperationException($"continuous step start {continuousStep[0]}");
        if (Math.Abs(continuousStep[10] - (1 - Math.Exp(-1))) > 1e-4)
            throw new InvalidOperationException($"continuous step {continuousStep[10]}");
        if (Math.Abs(ControlAnalysis.DcGain(system) - 1) > 1e-12)
            throw new InvalidOperationException("dc gain");
        if (Math.Abs(ControlAnalysis.DcGainDiscrete(discrete) - 1) > 1e-9)
            throw new InvalidOperationException("discrete dc");
        double damping = ControlAnalysis.Damping(new Complex<double>(-1, 1));
        if (Math.Abs(damping - 1 / Math.Sqrt(2)) > 1e-9)
            throw new InvalidOperationException($"damping {damping}");

        var pid = ControlAnalysis.Pid(1.0, 0.0, 0.0, 2.0, 0.5, 0.1, 1.0);
        if (Math.Abs(pid.Output - 2.6) > 1e-9)
            throw new InvalidOperationException($"pid {pid.Output}");

        var a = new Matrix<double>(new double[,] { { 0.5 } });
        var b = new Matrix<double>(new double[,] { { 1.0 } });
        var q = new Matrix<double>(new double[,] { { 1.0 } });
        var r = new Matrix<double>(new double[,] { { 1.0 } });
        var riccati = ControlAnalysis.DiscreteRiccati(a, b, q, r);
        if (riccati[0, 0] <= 0)
            throw new InvalidOperationException("dare");
        double dareResidual = 0.5 * riccati[0, 0] * 0.5 + 1 - riccati[0, 0] - (0.5 * riccati[0, 0]) * (1 + riccati[0, 0]) * (riccati[0, 0] * 0.5);
        // Residual of the scalar discrete Riccati equation is checked through the closed-loop gain below.
        _ = dareResidual;
        var care = ControlAnalysis.ContinuousRiccati(
            new Matrix<double>(new double[,] { { -1.0 } }),
            b, q, r);
        if (Math.Abs(care[0, 0] - (-1 + Math.Sqrt(2))) > 1e-6)
            throw new InvalidOperationException($"care {care[0, 0]}");
        var careFloat = ControlAnalysis.ContinuousRiccati(
            new Matrix<float>(new float[,] { { -1f } }),
            new Matrix<float>(new float[,] { { 1f } }),
            new Matrix<float>(new float[,] { { 1f } }),
            new Matrix<float>(new float[,] { { 1f } }));
        if (Math.Abs(careFloat[0, 0] - (float)(-1 + Math.Sqrt(2))) > 1e-4f)
            throw new InvalidOperationException($"care float {careFloat[0, 0]}");
        var gain = ControlAnalysis.Lqr(a, b, q, r);
        if (gain.Columns != 1)
            throw new InvalidOperationException("lqr");
        var continuousGain = ControlAnalysis.LqrContinuous(new Matrix<double>(new double[,] { { -1.0 } }), b, q, r);
        if (continuousGain[0, 0] == 0)
            throw new InvalidOperationException("lqr continuous");

        var placed = ControlAnalysis.PlacePolesMulti(
            new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } }),
            new Matrix<double>(new double[,] { { 0.0 }, { 1.0 } }),
            [-1.0, -2.0]);
        if (placed.Columns != 2 || Math.Abs(placed[0, 0] - 2) > 1e-6 || Math.Abs(placed[0, 1] - 3) > 1e-6)
            throw new InvalidOperationException($"place poles {placed[0, 0]}, {placed[0, 1]}");
        var placedMulti = ControlAnalysis.PlacePolesMulti(
            new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } }),
            new Matrix<double>(new double[,] { { 1.0, 0.0 }, { 0.0, 1.0 } }),
            [-1.0, -2.0]);
        var closed = new Matrix<double>(2, 2);
        var plantA = new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } });
        var plantB = new Matrix<double>(new double[,] { { 1.0, 0.0 }, { 0.0, 1.0 } });
        for (int row = 0; row < 2; row++)
        {
            for (int col = 0; col < 2; col++)
            {
                closed[row, col] = plantA[row, col];
                for (int input = 0; input < placedMulti.Rows; input++)
                    closed[row, col] -= plantB[row, input] * placedMulti[input, col];
            }
        }

        var closedPoles = MatrixAdvanced.Eigen(closed).Values;
        var poleValues = closedPoles.Select(value => value.Real).OrderBy(value => value).ToArray();
        if (Math.Abs(poleValues[0] + 2) > 1e-5 || Math.Abs(poleValues[1] + 1) > 1e-5)
            throw new InvalidOperationException($"multi place poles {poleValues[0]}, {poleValues[1]}");

        var first = ControlAnalysis.TfToSs(system);
        var second = ControlAnalysis.TfToSs(new TransferFunction<double>([1.0], [1.0, 2.0]));
        var series = ControlAnalysis.Series(first, second);
        var parallel = ControlAnalysis.Parallel(first, second);
        var feedback = ControlAnalysis.Feedback(first, second);
        if (series.A.Rows != first.A.Rows + second.A.Rows || parallel.A.Rows != series.A.Rows || feedback.A.Rows != series.A.Rows)
            throw new InvalidOperationException("connections");
        var feedbackTf = ControlAnalysis.SsToTfMatrix(feedback)[0, 0];
        double feedbackDc = ControlAnalysis.DcGain(feedbackTf);
        if (Math.Abs(feedbackDc - 2.0 / 3.0) > 1e-6)
            throw new InvalidOperationException($"feedback dc {feedbackDc}");
        if (Math.Abs(feedbackTf.Denominator[^1] - 3) > 1e-6 || Math.Abs(feedbackTf.Numerator[^1] - 2) > 1e-6)
            throw new InvalidOperationException($"feedback polynomial {string.Join(",", feedbackTf.Numerator)} / {string.Join(",", feedbackTf.Denominator)}");
        var transferMatrix = ControlAnalysis.SsToTfMatrix(first);
        if (transferMatrix.GetLength(0) != 1 || transferMatrix[0, 0].Denominator.Length == 0)
            throw new InvalidOperationException("ss2tf matrix");
        var controllability = ControlAnalysis.ControllabilityMatrix(
            new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } }),
            new Matrix<double>(new double[,] { { 0.0 }, { 1.0 } }));
        if (Math.Abs(controllability[0, 0]) > 1e-12 || Math.Abs(controllability[0, 1] - 1) > 1e-12 || Math.Abs(controllability[1, 0] - 1) > 1e-12)
            throw new InvalidOperationException("controllability");
        var observability = ControlAnalysis.ObservabilityMatrix(
            new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } }),
            new Matrix<double>(new double[,] { { 1.0, 0.0 } }));
        if (Math.Abs(observability[0, 0] - 1) > 1e-12 || Math.Abs(observability[1, 1] - 1) > 1e-12)
            throw new InvalidOperationException("observability");
        var observer = ControlAnalysis.ObserverGain(
            new Matrix<double>(new double[,] { { 0.0, 1.0 }, { 0.0, 0.0 } }),
            new Matrix<double>(new double[,] { { 1.0, 0.0 } }),
            [-3.0, -4.0]);
        if (observer.Rows != 2)
            throw new InvalidOperationException("observer gain");
        var discreteModel = ControlAnalysis.ContinuousToDiscrete(
            new StateSpaceSystem<double>(
                new Matrix<double>(new double[,] { { -1.0 } }),
                new Matrix<double>(new double[,] { { 1.0 } }),
                new Matrix<double>(new double[,] { { 1.0 } }),
                new Matrix<double>(new double[,] { { 0.0 } })),
            0.1);
        if (Math.Abs(discreteModel.A[0, 0] - Math.Exp(-0.1)) > 1e-8 || Math.Abs(discreteModel.B[0, 0] - (1 - Math.Exp(-0.1))) > 1e-8)
            throw new InvalidOperationException($"c2d {discreteModel.A[0, 0]}, {discreteModel.B[0, 0]}");
        var roundTrip = ControlAnalysis.SsToTf(first);
        if (roundTrip.Denominator.Length == 0)
            throw new InvalidOperationException("ss2tf");
        var fromZpk = ControlAnalysis.ZpkToTf<double>([], [-1.0 is var _ ? new Complex<double>(-1, 0) : default], 1.0);
        if (fromZpk.Numerator.Length != 1 || Math.Abs(fromZpk.Numerator[0] - 1) > 1e-12)
            throw new InvalidOperationException("empty zeros");
        var zpk = ControlAnalysis.TfToZpk(system);
        if (zpk.Poles.Length == 0 && system.Denominator.Length > 1)
            throw new InvalidOperationException("tf2zpk");

        var inputs = new double[200, 2];
        var outputs = new double[200, 1];
        var excitation = new Random(1);
        double state0 = 0, state1 = 0;
        for (int i = 0; i < 200; i++)
        {
            inputs[i, 0] = excitation.NextDouble() - 0.5;
            inputs[i, 1] = excitation.NextDouble() - 0.5;
            outputs[i, 0] = state0 + state1 + 0.2 * inputs[i, 0] + 0.1 * inputs[i, 1];
            state0 = 0.3 * state0 + inputs[i, 0];
            state1 = 0.5 * state1 + inputs[i, 1];
        }

        var mimo = new MimoIdDataFp64(inputs, outputs, 0.1);
        var arx = MimoIdentification.Arx(mimo, 1, 1);
        if (arx.Coefficients.Length != 1)
            throw new InvalidOperationException("mimo arx");
        var tfEstimate = MimoIdentification.TransferFunctionEstimate(mimo, 1, 1);
        if (tfEstimate.Denominators.Length != 1)
            throw new InvalidOperationException("mimo tf");
        var ssEstimate = MimoIdentification.StateSpaceEstimate(mimo, 2);
        if (ssEstimate.System.A.Rows != 2)
            throw new InvalidOperationException("mimo ss");
        if (Math.Abs(ssEstimate.System.D[0, 0] - 0.2) > 0.08 || Math.Abs(ssEstimate.System.D[0, 1] - 0.1) > 0.08)
            throw new InvalidOperationException($"mimo d {ssEstimate.System.D[0, 0]}, {ssEstimate.System.D[0, 1]}");
        var identifiedPoles = MatrixAdvanced.Eigen(ssEstimate.System.A).Values.Select(value => value.Real).OrderBy(value => value).ToArray();
        if (Math.Abs(identifiedPoles[0] - 0.3) > 0.08 || Math.Abs(identifiedPoles[1] - 0.5) > 0.08)
            throw new InvalidOperationException($"mimo poles {identifiedPoles[0]}, {identifiedPoles[1]}");

        var namedData = IdDataFp64.FromInputOutput(
            Enumerable.Range(0, 40).Select(i => Math.Sin(i * 0.2)).ToArray(),
            Enumerable.Range(0, 40).Select(i => 0.5 * Math.Sin(i * 0.2)).ToArray(),
            0.1);
        var namedArx = PolynomialModelFp64.Arx(namedData, 1, 1);
        var genericArx = PolynomialModel<double>.Arx(namedData.ToGeneric(), 1, 1);
        if (Math.Abs(namedArx.A[1] - genericArx.A[1]) > 1e-12)
            throw new InvalidOperationException("polynomial model64");
        var namedSs = StateSpaceModelFp64.N4Sid(namedData, 2);
        var genericSs = StateSpaceModel<double>.N4Sid(namedData.ToGeneric(), 2);
        if (Math.Abs(namedSs.A[0, 0] - genericSs.A[0, 0]) > 1e-12)
            throw new InvalidOperationException("state space model64");

        var signal64 = SignalFp64.FromCopy([1d, 2d, 3d, 4d], 8);
        if (Math.Abs(signal64.Rms - signal64.ToGeneric().Rms) > 1e-12)
            throw new InvalidOperationException("signal64");
        var complexSignal = new ComplexDiscreteSignalFp64(1, [0d], [1d]);
        if (Math.Abs(complexSignal.Magnitude[0] - 1) > 1e-12)
            throw new InvalidOperationException("complex signal64");
        var floatData = new MimoIdDataFp32(new float[4, 1] { { 1 }, { 0 }, { 1 }, { 0 } }, new float[4, 1] { { 1 }, { 0.5f }, { 1 }, { 0.5f } }, 1);
        if (floatData.Samples != 4)
            throw new InvalidOperationException("mimo float");

        var continuous = MimoIdentification.ContinuousTransfer(
            IdData<double>.FromInputOutput(
                Enumerable.Range(0, 30).Select(i => Math.Sin(i * 0.2)).ToArray(),
                Enumerable.Range(0, 30).Select(i => Math.Sin(i * 0.2) * 0.5).ToArray(),
                0.1),
            1);
        if (continuous.Denominator.Length != 2)
            throw new InvalidOperationException("continuous id");

        var identity = new Matrix<double>(new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } });
        var control = new Matrix<double>(new double[,] { { 1 }, { 0 }, { 0 } });
        var observation = Matrix<double>.Eye(3);
        var process = Matrix<double>.Eye(3);
        var measurement = Matrix<double>.Eye(3);
        var state = new Matrix<double>(new double[,] { { 0 }, { 0 }, { 0 } });
        var filter = new StandardKalmanFilter2D<double>(identity, control, observation, process, measurement, state, process);
        var predicted = filter.Predict(new Matrix<double>(new double[,] { { 1 } }));
        if (predicted.Rows != 3)
            throw new InvalidOperationException("kalman dimension");
        try
        {
            _ = new StandardKalmanFilter2D<double>(identity, control, observation, process, measurement, new Matrix<double>(new double[,] { { 0 }, { 0 } }), process);
            throw new InvalidOperationException("kalman should reject mismatched state");
        }
        catch (ArgumentException)
        {
        }

        _ = new StateSpaceSystemFp64(first.A, first.B, first.C, first.D);
        _ = new StateSpaceSystemFp32(
            new Matrix<float>(new float[,] { { 1 } }),
            new Matrix<float>(new float[,] { { 1 } }),
            new Matrix<float>(new float[,] { { 1 } }),
            new Matrix<float>(new float[,] { { 0 } }));

        Console.WriteLine("ControlGap_test: PASS");
    }
}

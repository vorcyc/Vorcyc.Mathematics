using System.Numerics;

namespace Vorcyc.Mathematics.Calculus.NumericalMethods;

public static partial class AdvancedOdeSolvers
{
    internal static OdeSolution<T> IntegrateBogacki<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, int maxSteps) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y0.Length;
        T[] y = Clone(y0);
        T[] k1 = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        T h = ClampStep(InitialStep(t0, tEnd, y, k1, relTol, 3, 0.1, 1e-6), maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        var stage = new T[n];
        T start = t0;
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            if (!TryBogacki(field, t0, y, h, k1, relTol, absTol, stage, out T[] y3, out T[] k4, out T err))
            {
                h *= RejectFactor(err, 3);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode23 step size became too small.");
                continue;
            }

            t0 += h;
            y = y3;
            k1 = k4;
            h = ClampStep(h * AcceptFactor(err, 3, 0.2, 5), maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode23 did not reach the end of tspan.");
        _ = start;
        return PackSolution(times, series);
    }

    static bool TryBogacki<T>(
        OdeSystemFunction<T> field, T t, T[] y, T h, T[] k1, T relTol, T absTol, T[] stage,
        out T[] y3, out T[] k4, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        T[] k2 = Evaluate(field, t + Num<T>(0.5) * h, Combine(y, h, stage, (0.5, k1)));
        T[] k3 = Evaluate(field, t + Num<T>(0.75) * h, Combine(y, h, stage, (0.75, k2)));
        y3 = Combine(y, h, stage, (2.0 / 9, k1), (1.0 / 3, k2), (4.0 / 9, k3));
        k4 = Evaluate(field, t + h, y3);
        T[] y2 = Combine(y, h, stage, (7.0 / 24, k1), (0.25, k2), (1.0 / 3, k3), (0.125, k4));
        err = ScaledError(y, y3, y2, relTol, absTol, T.One);
        return err <= T.One && AllFinite(y3);
    }

    static T[] Combine<T>(T[] y, T h, T[] scratch, params (double A, T[] K)[] terms)
        where T : struct, IFloatingPointIeee754<T>
    {
        for (int i = 0; i < y.Length; i++)
        {
            T s = y[i];
            foreach (var (a, k) in terms)
                s += h * Num<T>(a) * k[i];
            scratch[i] = s;
        }

        return Clone(scratch);
    }

    internal static OdeSolution<T> IntegrateDop853<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, int maxSteps) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y0.Length;
        T[] y = Clone(y0);
        T[] k0 = Evaluate(field, t0, y);
        int dir = Direction(tEnd - t0);
        if (dir == 0)
            throw new InvalidOperationException("ode78 tspan endpoints must be distinct.");
        T h = ClampStep(InitialStep(t0, tEnd, y, k0, relTol, 8, 0.2, 1e-4), maxStep);
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        var slopes = new T[12][];
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            if (!TryDop(field, t0, y, h, k0, relTol, absTol, slopes, out T[] yNew, out T err))
            {
                h *= RejectFactor(err, 8);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode78 step size became too small.");
                continue;
            }

            t0 += h;
            y = yNew;
            k0 = Evaluate(field, t0, y);
            h = ClampStep(h * AcceptFactor(err, 8, 0.2, 2), maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode78 did not reach the end of tspan.");
        _ = n;
        return PackSolution(times, series);
    }

    static readonly double[] DopC =
    [
        0, 5.26001519587677318785587544488e-2, 7.89002279381515978178381316732e-2,
        0.118350341907227396726757197510, 0.281649658092772603273242802490, 0.333333333333333333333333333333,
        0.25, 0.307692307692307692307692307692, 0.651282051282051282051282051282, 0.6,
        0.857142857142857142857142857142, 1,
    ];

    static readonly double[][] DopA =
    [
        [],
        [5.26001519587677318785587544488e-2],
        [1.97250569845378994544595329183e-2, 5.91751709536136983633785987549e-2],
        [2.95875854768068491816892993775e-2, 0, 8.87627564304205475450678981324e-2],
        [2.41365134159266685502369798665e-1, 0, -8.84549479328286085344864962717e-1, 9.24834003261792003115737966543e-1],
        [3.7037037037037037037037037037e-2, 0, 0, 1.70828608729473871279604482173e-1, 1.25467687566822425016691814123e-1],
        [3.7109375e-2, 0, 0, 1.70252211019544039314978060272e-1, 6.02165389804559606850219397283e-2, -1.7578125e-2],
        [3.70920001185047927108779319836e-2, 0, 0, 1.70383925712239993810214054705e-1, 1.07262030446373284651809199168e-1, -1.53194377486244017527936158236e-2, 8.27378916381402288758473766002e-3],
        [6.24110958716075717114429577812e-1, 0, 0, -3.36089262944694129406857109825, -8.68219346841726006818189891453e-1, 2.75920996994467083049415600797e1, 2.01540675504778934086186788979e1, -4.34898841810699588477366255144e1],
        [4.77662536438264365890433908527e-1, 0, 0, -2.48811461997166764192642586468, -5.90290826836842996371446475743e-1, 2.12300514481811942347288949897e1, 1.52792336328824235832596922938e1, -3.32882109689848629194453265587e1, -2.03312017085086261358222928593e-2],
        [-9.3714243008598732571704021658e-1, 0, 0, 5.18637242884406370830023853209, 1.09143734899672957818500254654, -8.14978701074692612513997267357, -1.85200656599969598641566180701e1, 2.27394870993505042818970056734e1, 2.49360555267965238987089396762, -3.0467644718982195003823669022],
        [2.27331014751653820792359768449, 0, 0, -1.05344954667372501984066689879e1, -2.00087205822486249909675718444, -1.79589318631187989172765950534e1, 2.79488845294199600508499808837e1, -2.85899827713502369474065508674, -8.87285693353062954433549289258, 1.23605671757943030647266201528e1, 6.43392746015763530355970484046e-1],
    ];

    static readonly double[] DopB =
    [
        5.42937341165687622380535766363e-2, 0, 0, 0, 0,
        4.45031289275240888144113950566, 1.89151789931450038304281599044, -5.8012039600105847814672114227,
        3.1116436695781989440891606237e-1, -1.52160949662516078556178806805e-1, 2.01365400804030348374776537501e-1,
        4.47106157277725905176885569043e-2,
    ];

    static readonly double[] DopE5 =
    [
        0.1312004499419488073250102996e-1, 0, 0, 0, 0,
        -0.1225156446376204440720569753e+1, -0.4957589496572501915214079952, 0.1664377182454986536961530415e+1,
        -0.3503288487499736816886487290, 0.3341791187130174790297318841, 0.8192320648511571246570742613e-1,
        -0.2235530786388629525884427845e-1,
    ];

    static bool TryDop<T>(
        OdeSystemFunction<T> field, T t, T[] y, T h, T[] k0, T relTol, T absTol, T[][] slopes,
        out T[] yNew, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        int n = y.Length;
        slopes[0] = k0;
        var stage = new T[n];
        for (int s = 1; s < 12; s++)
        {
            Array.Copy(y, stage, n);
            double[] row = DopA[s];
            for (int j = 0; j < row.Length; j++)
            {
                if (row[j] == 0)
                    continue;
                T a = Num<T>(row[j]);
                T[] kj = slopes[j];
                for (int i = 0; i < n; i++)
                    stage[i] += h * a * kj[i];
            }

            slopes[s] = Evaluate(field, t + Num<T>(DopC[s]) * h, stage);
            if (!AllFinite(slopes[s]))
            {
                yNew = y;
                err = T.PositiveInfinity;
                return false;
            }
        }

        yNew = new T[n];
        var low = new T[n];
        for (int i = 0; i < n; i++)
        {
            T acc = T.Zero, e = T.Zero;
            for (int j = 0; j < 12; j++)
            {
                acc += Num<T>(DopB[j]) * slopes[j][i];
                e += Num<T>(DopE5[j]) * slopes[j][i];
            }

            yNew[i] = y[i] + h * acc;
            low[i] = yNew[i] - h * e;
        }

        if (!AllFinite(yNew))
        {
            err = T.PositiveInfinity;
            return false;
        }

        err = ScaledError(y, yNew, low, relTol, absTol, T.One);
        return err <= T.One;
    }

    internal static OdeSolution<T> IntegrateAdams<T>(
        OdeSystemFunction<T> field, T t0, T[] y0, T tEnd, T relTol, T absTol,
        T[]? hits, T maxStep, int maxSteps, int maxOrder) where T : struct, IFloatingPointIeee754<T>
    {
        if (maxOrder < 1 || maxOrder > 12)
            throw new ArgumentOutOfRangeException(nameof(maxOrder));
        T[] y = Clone(y0);
        T[] f0 = Evaluate(field, t0, y);
        var history = new List<(T Time, T[] Slope)> { (t0, f0) };
        int dir = Direction(tEnd - t0);
        T h = ClampStep(InitialStep(t0, tEnd, y, f0, relTol, 2, 0.1, 1e-6), maxStep);
        int order = 1;
        var times = new List<T> { t0 };
        var series = new List<T[]> { Clone(y) };
        int hit = 1;
        for (int step = 0; step < maxSteps && (tEnd - t0) * Num<T>(dir) > Ahead(t0, tEnd); step++)
        {
            T remain = tEnd - t0;
            if (T.Abs(h) > T.Abs(remain))
                h = remain;
            h = ShortenToHit(h, t0, hits, hit, dir);
            h = ClampStep(h, maxStep);
            order = Math.Min(order, Math.Min(maxOrder, history.Count));
            if (!TryAdams(field, t0, y, h, history, order, relTol, absTol, out T[] accepted, out T[] slope, out T err))
            {
                order = Math.Max(1, order - 1);
                h *= Num<T>(0.5);
                if (T.Abs(h) < Num<T>(1e-14) * T.Max(T.One, T.Abs(t0)))
                    throw new InvalidOperationException("ode113 step size became too small.");
                continue;
            }

            t0 += h;
            y = accepted;
            history.Add((t0, slope));
            if (history.Count > maxOrder)
                history.RemoveAt(0);
            if (err < Num<T>(0.2) && order < maxOrder && order < history.Count)
                order++;
            h = ClampStep(h * AcceptFactor(err, order + 1, 0.5, 1.5), maxStep);
            if (ShouldRecord(hits, ref hit, t0))
            {
                times.Add(t0);
                series.Add(Clone(y));
            }

            if ((tEnd - t0) * Num<T>(dir) <= Ahead(t0, tEnd))
                break;
        }

        if ((tEnd - t0) * Num<T>(dir) > Num<T>(1e-8) * T.Max(T.One, T.Abs(tEnd)))
            throw new InvalidOperationException("ode113 did not reach the end of tspan.");
        return PackSolution(times, series);
    }

    static readonly double[] GaussNode =
    [
        -0.9602898564975363, -0.7966664774136267, -0.5255324099163290, -0.1834346424956498,
        0.1834346424956498, 0.5255324099163290, 0.7966664774136267, 0.9602898564975363,
    ];

    static readonly double[] GaussWeight =
    [
        0.1012285362903763, 0.2223810344533745, 0.3137066458778873, 0.3626837833783620,
        0.3626837833783620, 0.3137066458778873, 0.2223810344533745, 0.1012285362903763,
    ];

    static bool TryAdams<T>(
        OdeSystemFunction<T> field, T t, T[] y, T h, List<(T Time, T[] Slope)> history, int order,
        T relTol, T absTol, out T[] accepted, out T[] slope, out T err) where T : struct, IFloatingPointIeee754<T>
    {
        var predTau = new T[order];
        var predF = new T[order][];
        for (int j = 0; j < order; j++)
        {
            var sample = history[^ (1 + j)];
            predTau[j] = sample.Time - t;
            predF[j] = sample.Slope;
        }

        T[] predicted = Advance(y, predF, AdamsWeights(predTau, h));
        T[] predictedSlope = Evaluate(field, t + h, predicted);
        var corTau = new T[order];
        var corF = new T[order][];
        corTau[0] = h;
        corF[0] = predictedSlope;
        for (int j = 1; j < order; j++)
        {
            corTau[j] = predTau[j - 1];
            corF[j] = predF[j - 1];
        }

        accepted = Advance(y, corF, AdamsWeights(corTau, h));
        if (!AllFinite(accepted))
        {
            slope = predictedSlope;
            err = T.PositiveInfinity;
            return false;
        }

        slope = Evaluate(field, t + h, accepted);
        err = ScaledError(y, accepted, predicted, relTol, absTol, Num<T>(order));
        return err <= T.One && AllFinite(slope);
    }

    static T[] Advance<T>(T[] y, T[][] slopes, T[] weight) where T : struct, IFloatingPointIeee754<T>
    {
        var next = new T[y.Length];
        for (int i = 0; i < y.Length; i++)
        {
            T value = y[i];
            for (int j = 0; j < weight.Length; j++)
                value += slopes[j][i] * weight[j];
            next[i] = value;
        }

        return next;
    }

    static T[] AdamsWeights<T>(T[] tau, T h) where T : struct, IFloatingPointIeee754<T>
    {
        int q = tau.Length;
        var bary = new T[q];
        for (int j = 0; j < q; j++)
        {
            T w = T.One;
            for (int m = 0; m < q; m++)
            {
                if (m == j)
                    continue;
                T gap = tau[j] - tau[m];
                if (gap == T.Zero)
                    throw new InvalidOperationException("ode113 step size became too small.");
                w /= gap;
            }

            if (!T.IsFinite(w))
                throw new InvalidOperationException("ode113 step size became too small.");
            bary[j] = w;
        }

        var weight = new T[q];
        for (int g = 0; g < GaussNode.Length; g++)
        {
            T s = Num<T>(0.5) * h * (T.One + Num<T>(GaussNode[g]));
            T ds = Num<T>(0.5) * h * Num<T>(GaussWeight[g]);
            int hit = -1;
            for (int j = 0; j < q; j++)
            {
                if (T.Abs(s - tau[j]) <= Num<T>(1e-14) * (T.One + T.Abs(tau[j])))
                {
                    hit = j;
                    break;
                }
            }

            if (hit >= 0)
            {
                weight[hit] += ds;
                continue;
            }

            T sum = T.Zero;
            var terms = new T[q];
            for (int j = 0; j < q; j++)
            {
                terms[j] = bary[j] / (s - tau[j]);
                sum += terms[j];
            }

            if (sum == T.Zero || !T.IsFinite(sum))
                throw new InvalidOperationException("ode113 step size became too small.");
            for (int j = 0; j < q; j++)
                weight[j] += terms[j] / sum * ds;
        }

        return weight;
    }
}

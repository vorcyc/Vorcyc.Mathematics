using Vorcyc.Mathematics;
using Vorcyc.Mathematics.SignalProcessing.Transforms.Base;

namespace Vorcyc.Mathematics.SignalProcessing.Transforms.Wavelets;

/// <summary>
/// Represents Fast Wavelet Transform (FWT).
/// </summary>
public class FwtFp64 : ITransformFp64
{
    /// <summary>
    /// Gets FWT size.
    /// </summary>
    public int Size { get; protected set; }

    /// <summary>
    /// The length of the mother wavelet.
    /// </summary>
    protected int _waveletLength;

    /// <summary>
    /// LP coefficients for decomposition.
    /// </summary>
    protected double[] _loD;

    /// <summary>
    /// HP coefficients for decomposition.
    /// </summary>
    protected double[] _hiD;

    /// <summary>
    /// LP coefficients for reconstruction.
    /// </summary>
    protected double[] _loR;

    /// <summary>
    /// HP coefficients for reconstruction.
    /// </summary>
    protected double[] _hiR;

    /// <summary>
    /// Temporary internal buffer.
    /// </summary>
    protected double[] _temp;

    /// <summary>
    /// Constructs FWT transformer.
    /// </summary>
    /// <param name="size">FWT size</param>
    /// <param name="wavelet">Mother wavelet</param>
    public FwtFp64(int size, Wavelet wavelet)
    {
        Size = size;

        _waveletLength = wavelet.Length;

        _loD = wavelet.LoD64.Reverse().ToArray(); // reverse due to a specific processing later
        _hiD = wavelet.HiD64.Reverse().ToArray();
        _loR = wavelet.LoR64;           // in orthonormal case: loR = loD and hiR = hiD
        _hiR = wavelet.HiR64;
        
        _temp = new double[size];

        // For future:
        // - reserve memory for all modes of signal extension
        //   (so far only 'periodization' mode is coded)

        //var halflen = (int)((size + _waveletLength - 1) * 0.5); // convolution length: N + M - 1
        //_temp = new double[halflen * 2];
    }

    /// <summary>
    /// Does Fast Wavelet Transform (decomposition).
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void Direct(double[] input, double[] output)
    {
        Direct(input, output, 0);
    }

    /// <summary>
    /// Does normalized Fast Wavelet Transform (decomposition). 
    /// Identical to <see cref="Direct(double[], double[])"/>.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void DirectNorm(double[] input, double[] output)
    {
        Direct(input, output, 0);
    }

    /// <summary>
    /// Does inverse Fast Wavelet Transform (reconstruction).
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void Inverse(double[] input, double[] output)
    {
        Inverse(input, output, 0);
    }

    /// <summary>
    /// Does normalized inverse Fast Wavelet Transform (reconstruction). 
    /// Identical to <see cref="Inverse(double[], double[])"/>.
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    public void InverseNorm(double[] input, double[] output)
    {
        Inverse(input, output, 0);
    }

    /// <summary>
    /// Does Fast Wavelet Transform (decomposition).
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    /// <param name="level">FWT level</param>
    public void Direct(double[] input, double[] output, int level) => Direct(input, output, level, null);

    /// <summary>
    /// Does Fast Wavelet Transform (decomposition). Levels stay serial because each level consumes the previous one.
    /// </summary>
    public void Direct(double[] input, double[] output, int level, ComputingContext? context = null)
    {
        var maxLevel = MaxLevel(input.Length);

        if (level <= 0)
        {
            level = maxLevel;
        }
        else if (level > maxLevel)
        {
            throw new ArgumentException($"Specified level is too large for input array. Max level is {maxLevel}");
        }

        input.FastCopyTo(_temp, input.Length);

        bool pad = (_waveletLength / 2) % 2 == 0;  // according to MATLAB and pyWavelets implementations,
                                                   // convolution in case of db3, db5, db7, etc. runs through another samples;
                                                   // essentially, we're convolving kernel with signal [x_n-1, x0, x1, ..., x_n-2]

                                                   // NOTE. We are emulating the 'periodization' mode of MATLAB/pywt.
        var h = input.Length;

        for (var l = 0; l < level && h >= _waveletLength; l++, h /= 2)
        {
            var halfLen = h / 2;
            var padding = pad ? h - 1 : 0;
            var start = (_waveletLength - 1) / 4;

            int start0 = start;
            ComputingContextExecution.ForEach(context, 0, halfLen, i =>
            {
                int at = start0 + i;
                if (at >= halfLen)
                    at -= halfLen;

                output[at] = output[at + halfLen] = 0;

                for (int j = 0; j < _waveletLength; j++)
                {
                    var k = (i * 2 + j + padding) % h;

                    output[at] += _temp[k] * _loD[j];
                    output[at + halfLen] += _temp[k] * _hiD[j];
                }
            }, _waveletLength);

            output.FastCopyTo(_temp, h);
        }
    }

    /// <summary>
    /// Does inverse Fast Wavelet Transform (reconstruction).
    /// </summary>
    /// <param name="input">Input data</param>
    /// <param name="output">Output data</param>
    /// <param name="level">FWT level</param>
    /// <summary>
    /// Reconstruction. Scattered overlap-adds share output bins, so the sample loop stays serial.
    /// </summary>
    public void Inverse(double[] input, double[] output, int level)
    {
        var maxLevel = MaxLevel(input.Length);

        if (level <= 0)
        {
            level = maxLevel;
        }
        else if (level > maxLevel)
        {
            throw new ArgumentException($"Specified level is too large for input array. Max level is {maxLevel}");
        }

        input.FastCopyTo(_temp, input.Length);

        bool pad = (_waveletLength / 2) % 2 == 0;

        var h = (int)(input.Length / Math.Pow(2, level - 1));

        for (; h <= input.Length; h *= 2)
        {
            Array.Clear(output, 0, output.Length);

            var halfLen = h / 2;
            var padding = pad ? h - 1 : 0;
            var start = (_waveletLength - 1) / 4;

            for (int i = 0; i < halfLen; i++, start++)
            {
                if (start == halfLen) start = 0;

                for (int j = 0; j < _waveletLength; j++)
                {
                    var k = (i * 2 + j + padding) % h;

                    output[k] += _temp[start] * _loR[j] + _temp[start + halfLen] * _hiR[j];
                }
            }

            output.FastCopyTo(_temp, h);
        }
    }

    /// <summary>
    /// Evaluates maximum decomposition level from input <paramref name="length"/>.
    /// </summary>
    /// <param name="length">Input length</param>
    public int MaxLevel(int length) => (int)Math.Log(length / (_waveletLength - 1), 2);
}

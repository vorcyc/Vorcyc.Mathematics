namespace Audio_example;

/// <summary>
/// 训练和推理共用的采样率、MFCC 维数和类别目录名。改这里时两条路径要一起改。
/// </summary>
internal static class PitchClassifierConfig
{
    public const int TargetSampleRate = 8000;
    public const int FeatureCount = 13;
    public const int HiddenUnits = 16;
    public const int NumClasses = 2;

    public const string ClassLowDir = "class_low";
    public const string ClassHighDir = "class_high";
    public static readonly string[] ClassNames = ["low", "high"];

    public static string DefaultModelPath =>
        Path.Combine(AppContext.BaseDirectory, "models", "pitch_mfcc.vmdl");

    public static string DataRoot =>
        Path.Combine(AppContext.BaseDirectory, "data");
}

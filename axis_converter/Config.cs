using System.Text.Json;
using System.Text.Json.Serialization;

namespace AxisConverterClient;

/// <summary>設定ファイルの内容。キー名は移植元(STARS_AxisConverter_Client)と同じ。</summary>
internal class ApplicationConfig
{
    const int MaxDecimalPlaces = 10;

    public StarsConfig StarsConfig { get; set; } = new();

    public List<AxisConvertConfig> AxisConvertList { get; set; } = new();

    /// <summary>このコマンドを受けると終了する。</summary>
    public string TerminationCommand { get; set; } = "Terminate";

    /// <summary>工学値の小数点以下の桁数。軸ごとの指定がないときに使う。</summary>
    public int DecimalPlaces { get; set; } = 3;

    /// <summary>設定ファイルが無いときに書き出す内容。</summary>
    public static ApplicationConfig CreateDefault() => new()
    {
        AxisConvertList =
        {
            new AxisConvertConfig { NodeName = "pm16main.ch0", AxisName = "x" },
            new AxisConvertConfig { NodeName = "pm16main.ch1", AxisName = "z" },
        },
    };

    public static ApplicationConfig Load(string path)
    {
        var config = JsonSerializer.Deserialize<ApplicationConfig>(File.ReadAllText(path))
            ?? throw new InvalidDataException("The config file is empty.");
        config.Validate();
        return config;
    }

    /// <summary>書き込みの途中で止まっても元のファイルが壊れないように、別名で書いてから置き換える。</summary>
    public void Save(string path)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, path, overwrite: true);
    }

    void Validate()
    {
        static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidDataException(message);
        }

        static bool IsName(string? name) => !string.IsNullOrEmpty(name) && !name.Any(c => char.IsWhiteSpace(c) || c == '>');

        Require(StarsConfig != null && IsName(StarsConfig.NodeName), "StarsConfig.NodeName is missing or invalid.");
        Require(StarsConfig!.ServerPort is >= 1 and <= 65535, "StarsConfig.ServerPort must be from 1 to 65535.");
        Require(IsName(TerminationCommand), "TerminationCommand is missing or invalid.");
        Require(DecimalPlaces is >= 0 and <= MaxDecimalPlaces, $"DecimalPlaces must be from 0 to {MaxDecimalPlaces}.");
        Require(AxisConvertList is { Count: > 0 }, "AxisConvertList has no axis.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var axis in AxisConvertList!)
        {
            Require(axis != null, "AxisConvertList has an empty entry.");
            Require(IsName(axis!.AxisName) && !axis.AxisName.Contains('.'), $"AxisName '{axis.AxisName}' is invalid.");
            Require(names.Add(axis.AxisName), $"AxisName '{axis.AxisName}' is used more than once.");
            Require(IsName(axis.NodeName), $"{axis.AxisName}: NodeName is missing or invalid.");
            Require(axis.PulseParameter_mm != 0, $"{axis.AxisName}: PulseParameter_mm must not be 0.");
            Require(axis.LimitMinimum <= axis.LimitMaximum, $"{axis.AxisName}: LimitMinimum is greater than LimitMaximum.");
            Require(axis.DecimalPlaces is null or (>= 0 and <= MaxDecimalPlaces), $"{axis.AxisName}: DecimalPlaces must be from 0 to {MaxDecimalPlaces}.");
        }
    }
}

internal class StarsConfig
{
    public string ServerAddress { get; set; } = "127.0.0.1";
    public int ServerPort { get; set; } = 6057;
    public string NodeName { get; set; } = "aconv";
    public string KeyFilename { get; set; } = "";
    public string KeyWordString { get; set; } = "stars";
    public bool UseKeyWord { get; set; } = true;
}

internal class AxisConvertConfig
{
    /// <summary>変換元の軸ノード。</summary>
    public string NodeName { get; set; } = "pm16main.ch0";

    /// <summary>1 パルスあたりの工学値。</summary>
    public decimal PulseParameter_mm { get; set; } = 0.002m;

    /// <summary>工学値が 0 になるパルス位置。Preset で書き換わる。</summary>
    public long ZeroPositionPulse { get; set; } = 0;

    /// <summary>このクライアントでの軸名。"ノード名.軸名" で公開する。</summary>
    public string AxisName { get; set; } = "x";

    public bool UseSoftLimit { get; set; } = false;
    public decimal LimitMinimum { get; set; } = -10000m;
    public decimal LimitMaximum { get; set; } = 10000m;

    /// <summary>この軸の小数点以下の桁数。省略すると全体の指定に従う。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DecimalPlaces { get; set; }
}

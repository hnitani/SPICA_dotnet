using System.Text.Json;

namespace ErxcConfigClient;

/// <summary>実行ファイルと同じフォルダの JSON に保存する接続設定。Keyword は平文で保存される。</summary>
public sealed class Settings
{
    static string FilePath => Path.Combine(AppContext.BaseDirectory, "erxc_config.settings.json");

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 6057;
    public string NodeName { get; set; } = "er4cgui";
    public bool UseKeyWord { get; set; } = true;
    /// <summary>UseKeyWord が true ならキーワード、false ならキーファイルのパス。</summary>
    public string KeyWord { get; set; } = "stars";
    /// <summary>設定対象の erxc ノード名 (er4c / er2c など)。</summary>
    public string ErxcNode { get; set; } = "er4c";
    public bool AutoRefresh { get; set; } = false;
    public int RefreshSeconds { get; set; } = 2;

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opt)); }
        catch { /* 保存できなくても動作は続ける */ }
    }
}

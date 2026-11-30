using System.Text.Json;

namespace ManagerCntrl;

/// <summary>実行ファイルと同じフォルダの JSON に保存する接続設定。Keyword は平文で保存される。</summary>
public sealed class Settings
{
    static string FilePath => Path.Combine(AppContext.BaseDirectory, "managercntrl.settings.json");

    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 6057;
    public string NodeName { get; set; } = "manager-cntrl";
    public bool UseKeyWord { get; set; } = false;
    /// <summary>UseKeyWord が true ならキーワード、false ならキーファイルのパス (相対パスは実行ファイルのフォルダ基準)。</summary>
    public string KeyWord { get; set; } = "manager-cntrl.key";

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

using System.Text;
using System.Text.Json;

namespace StarsSyslogger;

/// <summary>syslogger.json の内容。</summary>
public class SysloggerConfig
{
    public string STARS_IP = "127.0.0.1";
    public string STARS_Node = "Debugger";
    public int STARS_Port = 6057;
    public string STARS_Keyword = "stars";
    public string STARS_Keyfile = "";

    public string Logfile_Path = @"D:\Temp";

    /// <summary>1 件のログに残すメッセージの最大文字数 (0 は無制限)。</summary>
    public int MaxLogLengthLimit = 0;

    /// <summary>無視ワード。いずれかを含むメッセージは記録しない。</summary>
    public List<string> IgnoreWords = new();

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, IncludeFields = true };

    /// <summary>設定ファイルを読む。内容に誤りがあるときは <see cref="JsonException"/>。</summary>
    public static SysloggerConfig Load(string path)
    {
        var config = JsonSerializer.Deserialize<SysloggerConfig>(File.ReadAllText(path), JsonOptions)
                     ?? throw new JsonException("The top level must be an object.");
        // 空文字はすべてのメッセージに一致してしまうので除く
        config.IgnoreWords = config.IgnoreWords?.Where(word => !string.IsNullOrEmpty(word)).ToList() ?? new();
        return config;
    }

    /// <summary>設定ファイルの更新を見つけるための値 (更新時刻と大きさ)。ファイルが無ければ大きさは -1。</summary>
    public static (DateTime LastWrite, long Length) SignatureOf(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : (default, -1);
    }

    public void Save(string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions), new UTF8Encoding(false));
}

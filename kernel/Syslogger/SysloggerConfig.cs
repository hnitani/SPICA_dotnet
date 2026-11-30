using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace StarsKernel.Syslogger;

/// <summary>
/// 組み込みの syslogger の syslogger.json(実行ファイルと同じフォルダ。--lib で変更)。
/// 単体の syslogger と同じ項目で、STARS_IP / STARS_Port / STARS_Keyword / STARS_Keyfile は無視する
/// (自身に鍵なしで接続する)。コメント(// /* */)と末尾カンマを許す。未知のキーはエラー(綴り間違いの検出)。
/// </summary>
internal sealed class SysloggerConfig
{
    public const string FileName = "syslogger.json";

    public string STARS_Node { get; set; } = "syslogger";
    // kernel 組み込みでは使わない(単体の syslogger の設定ファイルをそのまま読めるように残している)
    public string? STARS_IP { get; set; }
    public int STARS_Port { get; set; }
    public string? STARS_Keyword { get; set; }
    public string? STARS_Keyfile { get; set; }

    /// <summary>ログの出力先。相対パスは実行ファイルのフォルダが基準。空なら実行ファイルのフォルダ。</summary>
    public string? Logfile_Path { get; set; } = "syslog";
    /// <summary>1 件のログに残すメッセージの最大文字数(0 は無制限)。</summary>
    public int MaxLogLengthLimit { get; set; }
    /// <summary>無視ワード。いずれかを含むメッセージは記録しない。</summary>
    public List<string> IgnoreWords { get; set; } = new();

    [JsonIgnore] public string LogDirectory { get; private set; } = "";

    private static readonly Regex NodeNameRegex = new(@"^[a-zA-Z_0-9.\-]+$");

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>読み込み+検証。失敗時は null と error を返す。</summary>
    public static SysloggerConfig? Load(string path, out string error)
    {
        error = "";
        SysloggerConfig? c;
        try { c = JsonSerializer.Deserialize<SysloggerConfig>(File.ReadAllText(path), Options); }
        catch (JsonException ex)
        {
            error = $"Bad config file '{path}': {ex.Message}";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not read '{path}': {ex.Message}";
            return null;
        }
        if (c == null) { error = $"Config file '{path}' is empty."; return null; }

        if (c.STARS_Node == null || !NodeNameRegex.IsMatch(c.STARS_Node) ||
            c.STARS_Node.Equals("System", StringComparison.OrdinalIgnoreCase))
        {
            error = $"Bad config file '{path}': bad STARS_Node '{c.STARS_Node}'";
            return null;
        }
        // 空文字はすべてのメッセージに一致してしまうので除く
        c.IgnoreWords = c.IgnoreWords?.Where(w => !string.IsNullOrEmpty(w)).ToList() ?? new();
        try
        {
            c.LogDirectory = Path.GetFullPath(
                string.IsNullOrWhiteSpace(c.Logfile_Path) ? "." : c.Logfile_Path, AppContext.BaseDirectory);
        }
        catch (ArgumentException ex)
        {
            error = $"Bad config file '{path}': bad Logfile_Path. {ex.Message}";
            return null;
        }
        return c;
    }

    /// <summary>既定の内容の syslogger.json を作る。</summary>
    public static void WriteDefault(string path) =>
        File.WriteAllText(path, DefaultText.ReplaceLineEndings("\r\n"), new UTF8Encoding(false));

    private const string DefaultText = """
        {
          // 組み込みの syslogger の設定(kernel.json の "Syslogger": 1 で有効)。保存すると自動で読み直す。
          // 単体の syslogger の STARS_IP / STARS_Port / STARS_Keyword / STARS_Keyfile は書いても無視する。

          "STARS_Node": "syslogger",   // 接続するノード名(変更は再起動後に反映)
          "Logfile_Path": "syslog",    // ログの出力先(相対パスは実行ファイルのフォルダが基準)
          "MaxLogLengthLimit": 0,      // 1 件に残す最大文字数。0 は無制限
          "IgnoreWords": []            // いずれかを含むメッセージは記録しない
        }

        """;
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarsKernel;

/// <summary>
/// kernel.json の内容。コメント(// /* */)と末尾カンマを許す。未知のキーはエラー(綴り間違いの検出)。
/// </summary>
internal sealed class KernelConfig
{
    public const string FileName = "kernel.json";

    // ---- 起動時の設定(コマンドライン引数があればそちらが優先。変更の反映は再起動後)
    public int Port { get; set; } = 6057;
    /// <summary>鍵ファイルのフォルダ。相対パスは実行ファイルのフォルダが基準。</summary>
    public string? KeyDir { get; set; } = "keys";
    /// <summary>1 で組み込みの manager(manager.json)を動かす。</summary>
    public int Manager { get; set; }
    /// <summary>1 で組み込みの syslogger(syslogger.json)を動かす。</summary>
    public int Syslogger { get; set; }
    /// <summary>ログファイルのフォルダ。空ならコンソールのみ。相対パスは実行ファイルのフォルダが基準。</summary>
    public string? LogDir { get; set; }
    /// <summary>ログファイルを残す日数。null なら無制限。</summary>
    public int? LogKeep { get; set; }
    public int LogLevel { get; set; } = (int)StarsKernel.LogLevel.Info;
    public string? LogFormat { get; set; } = "text";

    // ---- アクセス制御など(書き換えると自動で読み直す)
    /// <summary>接続を許可するホスト(正規表現。* は任意の文字列)。空ならすべて拒否。</summary>
    public List<string> AllowHosts { get; set; } = new();
    /// <summary>ノードごとの接続元の制限(ノード名 → 正規表現の一覧)。指定の無いノードは制限しない。</summary>
    public Dictionary<string, List<string>> NodeAllowHosts { get; set; } = new();
    public List<string> CommandDeny { get; set; } = new();
    public List<string> CommandAllow { get; set; } = new();
    public List<string> ReconnectableDeny { get; set; } = new();
    public List<string> ReconnectableAllow { get; set; } = new();
    /// <summary>別名 → 実ノード名。</summary>
    public Dictionary<string, string> Aliases { get; set; } = new();
    public List<string> ShareNodes { get; set; } = new();
    public List<string> DebuggerNodes { get; set; } = new();
    public List<string> AdminNodes { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>読み込み+検証。失敗時は null と error を返す。</summary>
    public static KernelConfig? Load(string path, out string error)
    {
        error = "";
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex)
        {
            error = $"Could not read '{path}': {ex.Message}";
            return null;
        }

        KernelConfig? c;
        try { c = JsonSerializer.Deserialize<KernelConfig>(text, Options); }
        catch (JsonException ex)
        {
            error = $"Bad config file '{path}': {ex.Message}";
            return null;
        }
        if (c == null) { error = $"Config file '{path}' is empty."; return null; }

        var problem = c.Normalize();
        if (problem != null) { error = $"Bad config file '{path}': {problem}"; return null; }
        return c;
    }

    /// <summary>null を空にそろえて、値を検証する。問題が無ければ null。</summary>
    private string? Normalize()
    {
        AllowHosts = Clean(AllowHosts);
        CommandDeny = Clean(CommandDeny);
        CommandAllow = Clean(CommandAllow);
        ReconnectableDeny = Clean(ReconnectableDeny);
        ReconnectableAllow = Clean(ReconnectableAllow);
        ShareNodes = Clean(ShareNodes);
        DebuggerNodes = Clean(DebuggerNodes);
        AdminNodes = Clean(AdminNodes);
        Aliases ??= new();
        NodeAllowHosts ??= new();

        if (Port is < 1 or > 65535) return $"Port must be between 1 and 65535 (got {Port})";
        if (Manager is not (0 or 1)) return $"Manager must be 0 or 1 (got {Manager})";
        if (Syslogger is not (0 or 1)) return $"Syslogger must be 0 or 1 (got {Syslogger})";
        if (LogKeep is < 1) return $"LogKeep must be 1 or more, or null (got {LogKeep})";
        if (!Enum.IsDefined(typeof(StarsKernel.LogLevel), LogLevel)) return $"LogLevel must be 0-3 (got {LogLevel})";
        LogFormat = string.IsNullOrEmpty(LogFormat) ? "text" : LogFormat;
        if (!IsLogFormat(LogFormat)) return $"LogFormat must be text or json (got {LogFormat})";

        var nodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in NodeAllowHosts.Keys.ToList())
        {
            if (!nodes.Add(node)) return $"NodeAllowHosts: '{node}' is defined twice";
            NodeAllowHosts[node] = Clean(NodeAllowHosts[node]);
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (alias, real) in Aliases)
        {
            if (string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(real)) return "Aliases: empty name";
            if (!names.Add(alias)) return $"Aliases: '{alias}' is defined twice";
        }
        return null;
    }

    private static List<string> Clean(List<string>? list) =>
        list?.Where(s => !string.IsNullOrWhiteSpace(s)).ToList() ?? new();

    public static bool IsLogFormat(string v) =>
        v.Equals("text", StringComparison.OrdinalIgnoreCase) || v.Equals("json", StringComparison.OrdinalIgnoreCase);

    /// <summary>既定の内容の kernel.json を作る。</summary>
    public static void WriteDefault(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, DefaultText.ReplaceLineEndings("\r\n"), new UTF8Encoding(false));
    }

    private const string DefaultText = """
        {
          // STARS Kernel の設定。// と /* */ のコメント、末尾カンマが使える。

          // ---- 起動時の設定: コマンドライン引数を指定すると、そちらが優先される。変更は再起動後に反映。
          "Port": 6057,
          "KeyDir": "keys",        // 鍵ファイルのフォルダ(相対パスは実行ファイルのフォルダが基準)
          "Manager": 0,            // 1: 組み込みの manager(manager.json)を動かす
          "Syslogger": 0,          // 1: 組み込みの syslogger(syslogger.json)を動かす
          "LogDir": "",            // ログファイルのフォルダ。空ならコンソールのみ
          "LogKeep": null,         // ログを残す日数。null は無制限
          "LogLevel": 1,           // 0=debug, 1=info, 2=warn, 3=error
          "LogFormat": "text",     // text または json

          // ---- 以下は書き換えると自動で読み直す。
          // 接続を許可するホスト(正規表現。* は任意の文字列)。空ならすべて拒否。例: "192.168.11.*"
          "AllowHosts": [ "127.0.0.1", "localhost" ],
          // ノードごとの接続元の制限(AllowHosts に加えて確認する)。指定の無いノードは制限しない。
          // 例: { "term1": [ "192.168.11.104", "beamline-pc" ] }
          "NodeAllowHosts": {},
          // "送信元>宛先 コマンド" の正規表現。例: ".*>System disconnect"
          "CommandDeny": [],
          "CommandAllow": [],
          // 同名ノードの後からの接続で置き換えてよいか。"ノード名" または "ノード名 ホスト名"
          "ReconnectableDeny": [],
          "ReconnectableAllow": [],
          // "別名": "実ノード名"
          "Aliases": {},
          // 同じ名前で複数接続できるノード(<名前>.<yyyyMMddHHmmss> として登録される)
          "ShareNodes": [],
          // すべてのメッセージのコピーを受け取るノード
          "DebuggerNodes": [ "Debugger" ],
          // System disconnect を実行できるノード
          "AdminNodes": [ "Debugger" ]
        }

        """;
}

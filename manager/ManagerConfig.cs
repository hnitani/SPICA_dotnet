using System.Text.Json;
using System.Text.Json.Serialization;

namespace StarsManager;

/// <summary>1 コマンド分の設定。</summary>
internal sealed class DeviceConfig
{
    /// <summary>実行するコマンド行。</summary>
    public string Command { get; set; } = "";
    /// <summary>作業ディレクトリ。</summary>
    public string? Dir { get; set; }
    /// <summary>終了していたら自動再起動するか (terminate で停止した場合を除く)。</summary>
    public bool AutoRestart { get; set; }
    /// <summary>自動再起動の確認間隔(ミリ秒)。0 以下なら 15000。</summary>
    public int CheckInterval { get; set; }
    /// <summary>このコマンドだけに設定する環境変数(全体の Env を上書き)。</summary>
    public Dictionary<string, string> Env { get; set; } = new();
}

/// <summary>
/// manager.json。コメント(// /* */)と末尾カンマを許す。未知のキーはエラー(綴り間違いの検出)。
/// 項目の意味は README.md を参照。
/// </summary>
internal sealed class ManagerConfig
{
    /// <summary>待ち秒数(AutoRun の数字・execute の数字)の上限。</summary>
    public const int MaxWaitSec = 86400;

    public string NodeName { get; set; } = "manager";
    public string StarsServer { get; set; } = "localhost";
    public int StarsPort { get; set; } = 6057;
    public string? StarsKey { get; set; }
    /// <summary>AutoRestart などの確認間隔(ミリ秒)。</summary>
    public int StarsInterval { get; set; } = 5000;
    /// <summary>接続の失敗・切断で終了せず、再接続を繰り返す。</summary>
    public bool Retry { get; set; }

    public bool Logging { get; set; }
    public string? Logdir { get; set; }

    public bool UseKill { get; set; }
    /// <summary>UseKill が false のとき、標準入力を閉じてから子の終了を待つ時間(ミリ秒)。過ぎたら強制終了する。</summary>
    public int StopTimeout { get; set; } = 3000;
    /// <summary>操作を許可するノード名。</summary>
    public List<string> MasterNode { get; set; } = new();

    /// <summary>起動時に実行するコマンド名。数字だけの要素("3")はその秒数の待ち。</summary>
    public List<string> AutoRun { get; set; } = new();

    /// <summary>全コマンドに設定する環境変数 (例: PERL5LIB, PERL_USE_UNSAFE_INC)。</summary>
    public Dictionary<string, string> Env { get; set; } = new();

    public Dictionary<string, DeviceConfig> Devices { get; set; } = new();

    [JsonIgnore] public int StarsIntervalMs => StarsInterval > 0 ? StarsInterval : 5000;
    [JsonIgnore] public string[] DeviceNames => Devices.Keys.Order(StringComparer.Ordinal).ToArray();

    public bool IsMaster(string node) => MasterNode.Contains(node);
    public DeviceConfig? Device(string name) => Devices.TryGetValue(name, out var d) ? d : null;

    /// <summary>"3" のような数字だけの文字列を待ち秒数として解釈する。数字だけでなければ false。範囲外は sec=-1。</summary>
    public static bool TryParseWait(string s, out int sec)
    {
        sec = 0;
        if (s.Length == 0 || !s.All(char.IsAsciiDigit)) return false;
        sec = int.TryParse(s, out var v) && v <= MaxWaitSec ? v : -1;
        return true;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    /// <summary>
    /// 設定ファイルの場所を決める。絶対パス・カレントにあるものはそのまま、
    /// 無ければ実行ファイルのフォルダも探す(別の場所から起動しても同梱の設定が見つかるように)。
    /// </summary>
    public static string Resolve(string path)
    {
        if (Path.IsPathRooted(path) || File.Exists(path)) return path;
        string alt = Path.Combine(AppContext.BaseDirectory, path);
        return File.Exists(alt) ? alt : path;
    }

    /// <summary>読み込み+検証。失敗時は null と error を返す。</summary>
    public static ManagerConfig? Load(string path, out string error)
    {
        error = "";
        path = Resolve(path);
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception)
        {
            error = $"Could not open Def file '{path}'.";
            return null;
        }

        ManagerConfig? c;
        try { c = JsonSerializer.Deserialize<ManagerConfig>(text, Options); }
        catch (JsonException ex)
        {
            error = $"Bad Def file '{path}': {ex.Message}";
            return null;
        }
        if (c == null) { error = $"Def file '{path}' is empty."; return null; }

        var problem = c.Validate();
        if (problem != null) { error = $"Bad Def file '{path}': {problem}"; return null; }
        return c;
    }

    /// <summary>内容の検証。問題が無ければ null。</summary>
    public string? Validate()
    {
        foreach (var (name, dev) in Devices)
        {
            if (name.Length == 0 || name.Any(char.IsWhiteSpace)) return $"Devices: invalid name '{name}'";
            if (string.IsNullOrWhiteSpace(dev.Command)) return $"Devices.{name}: Command is empty";
        }
        foreach (var item in AutoRun)
        {
            if (TryParseWait(item, out var sec))
            {
                if (sec < 0) return $"AutoRun: wait '{item}' is too long (max {MaxWaitSec} sec)";
            }
            else if (!Devices.ContainsKey(item)) return $"AutoRun: '{item}' is not defined in Devices";
        }
        return null;
    }
}

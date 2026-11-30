using System.Text.Json;
using System.Text.Json.Nodes;

namespace NctxClient;

internal sealed class NctxException : Exception
{
    public NctxException(string message) : base(message) { }
}

/// <summary>コントローラ 1 台分の接続先 (旧 NCT08Register の引数)。省略した項目は空。</summary>
internal sealed class RegisterSpec
{
    public string Host = "";
    public int Port;                    // 0 は省略
    public string NodeName = "";
    public string CounterTag = "";
    public int? NodeNo;
    public string[] ChName = [];
}

/// <summary>
/// 設定ファイル (旧 config.pl の置き換え)。JSON 形式。書式は nctx.json と README 参照。
/// トップレベルのキーがノード名で、"Common" は全ノード共通の既定値。
/// コメント (// /* */) と末尾カンマを書ける。項目名の大文字小文字は区別しない。
/// </summary>
internal sealed class NctxConfig
{
    private const int DefaultDevicePort = 7777;

    public string Server = "localhost";
    public int StarsPort = 6057;
    public string? KeyFile;

    public string DeviceIpAddr = "";
    public int DevicePort = DefaultDevicePort;

    public string ReadValueFormat = "";
    public string OverflowValue = "";
    public bool ChangedValue;
    public bool StopOverflow;
    public int Flushdata;
    public bool RawEnable;

    public string[] ChName = [];                    // カウンタ名 (末尾はタイマ)。空なら C00.. TMR
    public List<RegisterSpec> Registers = new();    // 読み込み後は必ず 1 件以上で、接続先が埋まっている

    private const string CommonSection = "Common";

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>nodeName のセクションを読む。ファイルが無い/セクションが無い/不正な値なら NctxException。</summary>
    public static NctxConfig Load(string path, string nodeName)
    {
        string? file = null;
        foreach (var cand in new[] { path, Path.Combine(AppContext.BaseDirectory, path) })
            if (File.Exists(cand)) { file = cand; break; }
        if (file == null) throw new NctxException($"Config file '{path}' not found.");

        var cfg = new NctxConfig();
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: DocOptions) as JsonObject
                       ?? throw new NctxException($"{file}: top level must be an object.");
            if (nodeName == CommonSection || root[nodeName] is not JsonObject mine)
                throw new NctxException($"Bad node name. ('{nodeName}' is not in {file})");

            // Common を先に、ノード固有の値で上書き
            var items = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
            if (root[CommonSection] is JsonObject common)
                foreach (var kv in common) items[kv.Key] = kv.Value;
            foreach (var kv in mine) items[kv.Key] = kv.Value;

            foreach (var (key, node) in items) cfg.Apply(file, key, node);
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new NctxException($"{file}: {ex.Message}");
        }

        // Register が無ければコントローラは 1 台。省略した接続先はノードの値を使う
        if (cfg.Registers.Count == 0) cfg.Registers.Add(new RegisterSpec());
        foreach (var r in cfg.Registers)
        {
            if (r.Host.Length == 0) r.Host = cfg.DeviceIpAddr;
            if (r.Port == 0) r.Port = cfg.DevicePort;
            if (r.Host.Length == 0) throw new NctxException($"{file}: DeviceIpAddr is not set for '{nodeName}'.");
        }
        return cfg;
    }

    private void Apply(string file, string key, JsonNode? node)
    {
        switch (key.ToLowerInvariant())
        {
            case "starsserver": Server = Str(file, key, node); break;
            case "starsport": StarsPort = Int(file, key, node, 0, 65535); break;
            case "starskey": KeyFile = Str(file, key, node); break;
            case "deviceipaddr": DeviceIpAddr = Str(file, key, node); break;
            case "deviceport": DevicePort = Int(file, key, node, 1, 65535); break;
            case "readvalueformat": ReadValueFormat = Str(file, key, node); break;
            case "overflowvalue":
                OverflowValue = node is JsonValue v && v.GetValueKind() == JsonValueKind.Number
                    ? v.ToJsonString()
                    : Str(file, key, node);
                break;
            case "changedvalue": ChangedValue = Bool(file, key, node); break;
            case "stopoverflow": StopOverflow = Bool(file, key, node); break;
            case "flushdata": Flushdata = Int(file, key, node, 0, int.MaxValue); break;
            case "rawenable": RawEnable = Bool(file, key, node); break;
            case "chname": ChName = Names(file, key, node); break;
            case "register":
                if (node is not JsonArray list) throw new NctxException($"{file}: {key} must be an array.");
                Registers = list.Select(x => Register(file, x)).ToList();
                break;
            case "comment": break;
            default: throw new NctxException($"{file}: unknown item '{key}'");
        }
    }

    private static RegisterSpec Register(string file, JsonNode? node)
    {
        if (node is not JsonObject obj) throw new NctxException($"{file}: each Register entry must be an object.");
        var r = new RegisterSpec();
        foreach (var (key, v) in obj)
        {
            switch (key.ToLowerInvariant())
            {
                case "deviceipaddr": r.Host = Str(file, key, v); break;
                case "deviceport": r.Port = Int(file, key, v, 1, 65535); break;
                case "nodename": r.NodeName = Str(file, key, v); break;
                case "countertag": r.CounterTag = Str(file, key, v); break;
                case "nodeno": r.NodeNo = Int(file, key, v, 0, int.MaxValue); break;
                case "chname": r.ChName = Names(file, key, v); break;
                case "comment": break;
                default: throw new NctxException($"{file}: unknown item 'Register[].{key}'");
            }
        }
        return r;
    }

    /// <summary>名前の配列。空白区切りの文字列でもよい。</summary>
    private static string[] Names(string file, string key, JsonNode? n) =>
        n is JsonArray arr
            ? arr.Select(x => Str(file, key + "[]", x)).ToArray()
            : Str(file, key, n).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new NctxException($"{file}: {key} must be a string.");

    private static int Int(string file, string key, JsonNode? n, int min, int max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out int i) && i >= min && i <= max ? i
            : throw new NctxException($"{file}: bad {key}.");

    private static bool Bool(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>()
            : throw new NctxException($"{file}: {key} must be true or false.");
}

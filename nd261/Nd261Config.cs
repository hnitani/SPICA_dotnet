using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nd261Client;

internal sealed class Nd261Exception : Exception
{
    public Nd261Exception(string message) : base(message) { }
}

/// <summary>
/// 設定ファイル (旧スクリプト冒頭の設定値とオプションの置き換え)。JSON 形式。書式は nd261.json と README 参照。
/// トップレベルのキーがノード名で、"Common" は全ノード共通の既定値。コメント (// /* */) と末尾カンマを読み込める。
/// </summary>
internal sealed class Nd261Config
{
    public string Server = "localhost";
    public int StarsPort = 6057;
    public string? KeyFile;

    public string DeviceIpAddr = "";
    public int DevicePort = 4001;
    /// <summary>装置応答の受信待ち上限 (秒)。</summary>
    public double DeviceTimeout = 2;

    public int AverageCount = 1;
    public int DigitNum = 4;
    public bool Invert;

    private const string CommonSection = "Common";
    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new Nd261Exception($"{file}: {key} must be a string.");

    private static int Int(string file, string key, JsonNode? n, int min, int max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out int i) && i >= min && i <= max ? i
            : throw new Nd261Exception($"{file}: bad {key}.");

    /// <summary>nodeName のセクションを読む。ファイルが無い/セクションが無ければ Nd261Exception。</summary>
    public static Nd261Config Load(string path, string nodeName)
    {
        string? file = null;
        foreach (var cand in new[] { path, Path.Combine(AppContext.BaseDirectory, path) })
            if (File.Exists(cand)) { file = cand; break; }
        if (file == null) throw new Nd261Exception($"Config file '{path}' not found.");

        JsonObject root;
        try
        {
            root = JsonNode.Parse(File.ReadAllText(file), documentOptions: DocOptions) as JsonObject
                   ?? throw new Nd261Exception($"{file}: top level must be an object.");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new Nd261Exception($"{file}: {ex.Message}");
        }
        if (nodeName == CommonSection || root[nodeName] is not JsonObject mine)
            throw new Nd261Exception($"Bad node name. ('{nodeName}' is not in {file})");

        // Common を先に、ノード固有の値で上書き (キーは大文字小文字を区別しない)
        var items = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        if (root[CommonSection] is JsonObject common)
            foreach (var kv in common) items[kv.Key] = kv.Value;
        foreach (var kv in mine) items[kv.Key] = kv.Value;

        var cfg = new Nd261Config();
        foreach (var (key, node) in items)
        {
            switch (key.ToLowerInvariant())
            {
                case "starsserver": cfg.Server = Str(file, key, node); break;
                case "starsport": cfg.StarsPort = Int(file, key, node, 0, 65535); break;
                case "starskey": cfg.KeyFile = Str(file, key, node); break;
                case "deviceipaddr": cfg.DeviceIpAddr = Str(file, key, node); break;
                case "deviceport": cfg.DevicePort = Int(file, key, node, 0, 65535); break;
                case "devicetimeout":
                    if (node is not JsonValue tv || tv.GetValueKind() != JsonValueKind.Number
                        || !tv.TryGetValue(out cfg.DeviceTimeout) || !(cfg.DeviceTimeout > 0) || cfg.DeviceTimeout > 60)
                        throw new Nd261Exception($"{file}: bad DeviceTimeout");
                    break;
                case "averagecount": cfg.AverageCount = Int(file, key, node, 1, 10000); break;
                case "digitnum": cfg.DigitNum = Int(file, key, node, 1, 15); break;
                case "invert":
                    cfg.Invert = node is JsonValue iv && iv.TryGetValue(out bool b) ? b
                        : throw new Nd261Exception($"{file}: {key} must be true or false.");
                    break;
                case "comment": break;
                default:
                    throw new Nd261Exception($"{file}: unknown item '{key}'");
            }
        }
        if (cfg.DeviceIpAddr.Length == 0) throw new Nd261Exception($"{file}: DeviceIpAddr is not set for '{nodeName}'.");
        return cfg;
    }
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pm16c04Client;

internal sealed class Pm16cException : Exception
{
    public Pm16cException(string message) : base(message) { }
}

/// <summary>
/// 設定ファイル (旧 config.pl の置き換え)。JSON 形式。書式は pm16c04.json と README 参照。
/// トップレベルのキーがノード名で、"Common" は全ノード共通の既定値。
/// コメント (// /* */) と末尾カンマを書ける。項目名の大文字小文字は区別しない。
/// </summary>
internal sealed class Pm16cConfig
{
    public string Server = "localhost";
    public int StarsPort = 6057;
    public string? KeyFile;

    public string DeviceIpAddr = "";
    public int DevicePort = 7777;

    public string[] MotorName = [];
    public bool RawEnable;
    public bool TestEnable;

    private const string CommonSection = "Common";

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>nodeName のセクションを読む。ファイルが無い/セクションが無い/不正な値なら Pm16cException。</summary>
    public static Pm16cConfig Load(string path, string nodeName)
    {
        string? file = null;
        foreach (var cand in new[] { path, Path.Combine(AppContext.BaseDirectory, path) })
            if (File.Exists(cand)) { file = cand; break; }
        if (file == null) throw new Pm16cException($"Config file '{path}' not found.");

        var items = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: DocOptions) as JsonObject
                       ?? throw new Pm16cException($"{file}: top level must be an object.");
            if (nodeName == CommonSection || root[nodeName] is not JsonObject mine)
                throw new Pm16cException($"Bad node name. ('{nodeName}' is not in {file})");

            // Common を先に、ノード固有の値で上書き
            if (root[CommonSection] is JsonObject common)
                foreach (var kv in common) items[kv.Key] = kv.Value;
            foreach (var kv in mine) items[kv.Key] = kv.Value;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new Pm16cException($"{file}: {ex.Message}");
        }

        var cfg = new Pm16cConfig();
        foreach (var (key, node) in items)
        {
            switch (key.ToLowerInvariant())
            {
                case "starsserver": cfg.Server = Str(file, key, node); break;
                case "starsport": cfg.StarsPort = Port(file, key, node); break;
                case "starskey": cfg.KeyFile = Str(file, key, node); break;
                case "deviceipaddr": cfg.DeviceIpAddr = Str(file, key, node); break;
                case "deviceport": cfg.DevicePort = Port(file, key, node); break;
                case "chname":
                    cfg.MotorName = node is JsonArray arr
                        ? arr.Select(x => Str(file, "ChName[]", x)).ToArray()
                        : Str(file, key, node).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    break;
                case "rawenable": cfg.RawEnable = Bool(file, key, node); break;
                case "testenable": cfg.TestEnable = Bool(file, key, node); break;
                case "comment": break;
                default: throw new Pm16cException($"{file}: unknown item '{key}'");
            }
        }

        if (cfg.DeviceIpAddr.Length == 0) throw new Pm16cException($"{file}: DeviceIpAddr is not set for '{nodeName}'.");
        if (cfg.MotorName.Length != 16)
            throw new Pm16cException($"{file}: ChName needs 16 names (found {cfg.MotorName.Length}) for '{nodeName}'.");
        if (cfg.MotorName.Distinct(StringComparer.Ordinal).Count() != 16)
            throw new Pm16cException($"{file}: ChName has duplicate names for '{nodeName}'.");
        return cfg;
    }

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new Pm16cException($"{file}: {key} must be a string.");

    private static int Port(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out int i) && i >= 0 && i <= 65535 ? i
            : throw new Pm16cException($"{file}: bad {key}.");

    private static bool Bool(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>()
            : throw new Pm16cException($"{file}: {key} must be true or false.");
}

using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pm16c16Client;

internal sealed class Pm16cException : Exception
{
    public Pm16cException(string message) : base(message) { }
}

/// <summary>
/// 設定ファイル (旧 config.cfg の置き換え)。JSON 形式。書式は pm16c16.json と README 参照。
/// トップレベルのキーがノード名で、"Common" は全ノード共通の既定値。
/// コメント (// /* */) と末尾カンマを書ける。項目名の大文字小文字は区別しない。
/// </summary>
internal static class AppConfig
{
    private const string CommonSection = "Common";

    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>nodeName のセクションを読む。ファイルが無い/セクションが無い/不正な値なら Pm16cException。</summary>
    public static Options Load(string path, string nodeName, bool debug)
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

        var o = new Options { NodeName = nodeName, Debug = debug };
        string deviceHost = "";
        foreach (var (key, node) in items)
        {
            switch (key.ToLowerInvariant())
            {
                case "starsserver": o.StarsServerHost = Str(file, key, node); break;
                case "starsport": o.StarsServerPort = Int(file, key, node, 65535); break;
                case "starskey": o.StarsKey = Str(file, key, node); break;
                case "deviceipaddr": deviceHost = Str(file, key, node); break;
                case "deviceport": o.DevicePort = Int(file, key, node, 65535); break;
                case "chname": o.ChannelNames = Names(file, key, node); break;
                case "limitstatuschannellist":
                    var list = Names(file, key, node);
                    if (list.Contains("*")) o.LimitStatusAll = true;
                    else o.LimitStatusChannels = new HashSet<string>(list, StringComparer.Ordinal);
                    break;
                case "pm16c04compatible": o.Pm16c04Compatible = Bool(file, key, node); break;
                case "rawenable": o.RawEnable = Bool(file, key, node); break;
                case "allreplyenable": o.AllReplyEnable = Bool(file, key, node); break;
                case "comment": break;
                default: throw new Pm16cException($"{file}: unknown item '{key}'");
            }
        }

        if (deviceHost.Length == 0) throw new Pm16cException($"{file}: DeviceIpAddr is not set for '{nodeName}'.");
        o.DeviceHost = deviceHost;
        if (o.ChannelNames.Length != o.ChannelNames.Distinct(StringComparer.Ordinal).Count())
            throw new Pm16cException($"{file}: ChName has duplicate names.");
        return o;
    }

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new Pm16cException($"{file}: {key} must be a string.");

    private static int Int(string file, string key, JsonNode? n, int max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out int i) && i >= 0 && i <= max ? i
            : throw new Pm16cException($"{file}: bad {key}.");

    private static bool Bool(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>()
            : throw new Pm16cException($"{file}: {key} must be true or false.");

    /// <summary>名前の配列 (数値も可)、または空白・カンマ区切りの文字列。</summary>
    private static string[] Names(string file, string key, JsonNode? n) =>
        n is JsonArray arr
            ? arr.Select(x => x is JsonValue v && v.GetValueKind() is JsonValueKind.String or JsonValueKind.Number
                ? v.ToString()
                : throw new Pm16cException($"{file}: {key} must contain only names.")).ToArray()
            : Str(file, key, n).Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries);
}

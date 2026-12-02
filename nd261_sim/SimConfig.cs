using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Nd261Sim;

internal sealed class SimException : Exception
{
    public SimException(string message) : base(message) { }
}

/// <summary>設定ファイル (JSON)。書式は nd261_sim.json と README 参照。すべて省略できる。</summary>
internal sealed class SimConfig
{
    public IPAddress ListenAddress { get; private set; } = IPAddress.Loopback;
    public int Port { get; set; } = 4001;
    public double InitialValue { get; private set; }     // 起動時の測定値
    public double Rate { get; private set; }             // 測定値の変化の速さ (単位/秒)
    public int Decimals { get; private set; } = 4;       // 小数点以下の桁数
    public char Unit { get; private set; } = ' ';        // 単位: ' ' = mm, '"' = inch, '?' = fault
    public char Sorting { get; private set; } = '=';     // 判定: '<' '>' '=' '?' または ' '
    public char Series { get; private set; } = 'A';      // 測定の種類: 'S' 'A' 'G' 'D' または ' '

    public static SimConfig Load(string path)
    {
        string file = File.Exists(path) ? path : Path.Combine(AppContext.BaseDirectory, path);
        var cfg = new SimConfig();
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(file), documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) as JsonObject ?? throw new SimException($"{file}: top level must be an object.");

            foreach (var (key, node) in root)
            {
                switch (key.ToLowerInvariant())
                {
                    case "listenaddress":
                        if (!IPAddress.TryParse(Str(file, key, node), out var a)) throw new SimException($"{file}: bad {key}.");
                        cfg.ListenAddress = a;
                        break;
                    case "port": cfg.Port = (int)Whole(file, key, node, 0, 65535); break;
                    case "initialvalue": cfg.InitialValue = Real(file, key, node, 1e6); break;
                    case "rate": cfg.Rate = Real(file, key, node, 1e6); break;
                    case "decimals": cfg.Decimals = (int)Whole(file, key, node, 0, 6); break;
                    case "unit":
                        cfg.Unit = Str(file, key, node) switch
                        {
                            "mm" => ' ',
                            "inch" => '"',
                            "fault" => '?',
                            _ => throw new SimException($"{file}: {key} must be \"mm\", \"inch\" or \"fault\"."),
                        };
                        break;
                    case "sorting": cfg.Sorting = OneOf(file, key, node, " <>=?"); break;
                    case "series": cfg.Series = OneOf(file, key, node, " SAGD"); break;
                    case "comment": break;
                    default: throw new SimException($"{file}: unknown item '{key}'");
                }
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new SimException($"{file}: {ex.Message}");
        }
        return cfg;
    }

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new SimException($"{file}: {key} must be a string.");

    /// <summary>1 文字の文字列で、chars のどれか (空の文字列は ' ' とみなす)。</summary>
    private static char OneOf(string file, string key, JsonNode? n, string chars)
    {
        string s = Str(file, key, n);
        char c = s.Length == 0 ? ' ' : s[0];
        return s.Length <= 1 && chars.Contains(c)
            ? c
            : throw new SimException($"{file}: {key} must be one of '{chars.Trim()}' (or blank).");
    }

    private static long Whole(string file, string key, JsonNode? n, long min, long max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out long i) && i >= min && i <= max
            ? i
            : throw new SimException($"{file}: bad {key}.");

    private static double Real(string file, string key, JsonNode? n, double limit) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out double d) && Math.Abs(d) <= limit
            ? d
            : throw new SimException($"{file}: bad {key}.");
}

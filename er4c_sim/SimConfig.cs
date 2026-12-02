using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Er4cSim;

internal sealed class SimException : Exception
{
    public SimException(string message) : base(message) { }
}

/// <summary>仮想装置の 1 チャネル分の設定。</summary>
internal sealed record ChannelSettings
{
    public long InitialCount { get; init; }
    public double Rate { get; init; }            // カウント/秒
    public double ZDelay { get; init; } = 2;     // ZC から Z 相が届くまでの秒数 (負なら届かない)
}

/// <summary>設定ファイル (JSON)。書式は er4c_sim.json と README 参照。すべて省略できる。</summary>
internal sealed class SimConfig
{
    public IPAddress ListenAddress { get; private set; } = IPAddress.Loopback;
    public int Port { get; set; } = 7777;
    public string Version { get; private set; } = "1.00 20-10-06 ER4C-04A";   // VER? の応答
    public string HardwareVersion { get; private set; } = "HD-Ver.01";        // VERH? の応答
    public int ChannelCount { get; private set; } = 4;                        // ER2C は 2

    private ChannelSettings _default = new();
    private readonly Dictionary<char, ChannelSettings> _channels = new();

    public ChannelSettings Channel(char letter) => _channels.TryGetValue(letter, out var c) ? c : _default;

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

            JsonObject? channels = null;
            var common = new List<(string key, JsonNode? node)>();
            foreach (var (key, node) in root)
            {
                if (Is(key, "ListenAddress"))
                {
                    if (!IPAddress.TryParse(Str(file, key, node), out var a)) throw new SimException($"{file}: bad {key}.");
                    cfg.ListenAddress = a;
                }
                else if (Is(key, "Port")) cfg.Port = (int)Whole(file, key, node, 0, 65535);
                else if (Is(key, "Version")) cfg.Version = Str(file, key, node);
                else if (Is(key, "HardwareVersion")) cfg.HardwareVersion = Str(file, key, node);
                else if (Is(key, "ChannelCount")) cfg.ChannelCount = (int)Whole(file, key, node, 1, 4);
                else if (Is(key, "Channels")) channels = node as JsonObject
                    ?? throw new SimException($"{file}: {key} must be an object.");
                else if (!Is(key, "Comment")) common.Add((key, node));
            }
            foreach (var (key, node) in common) cfg._default = Apply(cfg._default, file, key, node);

            foreach (var (name, node) in channels ?? [])
            {
                if (name is not ("A" or "B" or "C" or "D") || node is not JsonObject items)
                    throw new SimException($"{file}: Channels needs objects keyed by A-D ('{name}').");
                var s = cfg._default;
                foreach (var (key, v) in items)
                    if (!Is(key, "Comment")) s = Apply(s, file, key, v);
                cfg._channels[name[0]] = s;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new SimException($"{file}: {ex.Message}");
        }
        return cfg;
    }

    private static bool Is(string key, string name) => key.Equals(name, StringComparison.OrdinalIgnoreCase);

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new SimException($"{file}: {key} must be a string.");

    private static long Whole(string file, string key, JsonNode? n, long min, long max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out long i) && i >= min && i <= max
            ? i
            : throw new SimException($"{file}: bad {key}.");

    private static double Real(string file, string key, JsonNode? n, double limit) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out double d) && Math.Abs(d) <= limit
            ? d
            : throw new SimException($"{file}: bad {key}.");

    private static ChannelSettings Apply(ChannelSettings s, string file, string key, JsonNode? node) =>
        key.ToLowerInvariant() switch
        {
            "initialcount" => s with { InitialCount = Whole(file, key, node, int.MinValue, int.MaxValue) },
            "rate" => s with { Rate = Real(file, key, node, 1e8) },
            "zdelay" => s with { ZDelay = Real(file, key, node, 86400) },
            _ => throw new SimException($"{file}: unknown item '{key}'"),
        };
}

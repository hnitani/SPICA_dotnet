using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Pm16c04Sim;

internal sealed class SimException : Exception
{
    public SimException(string message) : base(message) { }
}

/// <summary>仮想装置の 1 チャネル分の初期値。</summary>
internal sealed record ChannelSettings
{
    public long InitialPosition { get; init; }
    public long CwLimit { get; init; } = 1_000_000;
    public long CcwLimit { get; init; } = -1_000_000;
    public long HomePosition { get; init; } = -5000;
    public int LowSpeed { get; init; } = 10;
    public int MiddleSpeed { get; init; } = 650;
    public int HighSpeed { get; init; } = 3700;
}

/// <summary>設定ファイル (JSON)。書式は pm16c04_sim.json と README 参照。すべて省略できる。</summary>
internal sealed class SimConfig
{
    public IPAddress ListenAddress { get; private set; } = IPAddress.Loopback;
    public int Port { get; set; } = 7777;
    public string Version { get; private set; } = "1.00 06-10-14 PM16C-04X";   // VER? の応答
    public string HardwareVersion { get; private set; } = "HD-VER2";           // VERH? の応答 (2 は XDL)

    private ChannelSettings _default = new();
    private readonly Dictionary<int, ChannelSettings> _channels = new();

    public ChannelSettings Channel(int no) => _channels.TryGetValue(no, out var c) ? c : _default;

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
                else if (Is(key, "Port")) cfg.Port = (int)Num(file, key, node, 0, 65535);
                else if (Is(key, "Version")) cfg.Version = Str(file, key, node);
                else if (Is(key, "HardwareVersion")) cfg.HardwareVersion = Str(file, key, node);
                else if (Is(key, "Channels")) channels = node as JsonObject
                    ?? throw new SimException($"{file}: {key} must be an object.");
                else if (!Is(key, "Comment")) common.Add((key, node));
            }
            foreach (var (key, node) in common) cfg._default = Apply(cfg._default, file, key, node);

            foreach (var (no, node) in channels ?? [])
            {
                if (!int.TryParse(no, NumberStyles.None, CultureInfo.InvariantCulture, out int ch) || ch > 15
                    || node is not JsonObject items)
                    throw new SimException($"{file}: Channels needs objects keyed by channel number 0-15 ('{no}').");
                var s = cfg._default;
                foreach (var (key, v) in items)
                    if (!Is(key, "Comment")) s = Apply(s, file, key, v);
                cfg._channels[ch] = s;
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

    private static long Num(string file, string key, JsonNode? n, long min, long max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out long i) && i >= min && i <= max
            ? i
            : throw new SimException($"{file}: bad {key}.");

    private static ChannelSettings Apply(ChannelSettings s, string file, string key, JsonNode? node)
    {
        long Pulse() => Num(file, key, node, -2147483647, 2147483647);
        int Speed() => (int)Num(file, key, node, 1, 5_000_000);

        return key.ToLowerInvariant() switch
        {
            "initialposition" => s with { InitialPosition = Pulse() },
            "cwlimit" => s with { CwLimit = Pulse() },
            "ccwlimit" => s with { CcwLimit = Pulse() },
            "homeposition" => s with { HomePosition = Pulse() },
            "lowspeed" => s with { LowSpeed = Speed() },
            "middlespeed" => s with { MiddleSpeed = Speed() },
            "highspeed" => s with { HighSpeed = Speed() },
            _ => throw new SimException($"{file}: unknown item '{key}'"),
        };
    }
}

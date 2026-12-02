using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Ctxx01fSim;

internal sealed class SimException : Exception
{
    public SimException(string message) : base(message) { }
}

/// <summary>仮想装置の 1 チャネル分の設定。</summary>
internal sealed record ChannelSettings
{
    public double Rate { get; init; } = 1000;    // 入力パルス (カウント/秒)
    public long InitialCount { get; init; }
}

/// <summary>設定ファイル (JSON)。書式は ctxx01f_sim.json と README 参照。すべて省略できる。</summary>
internal sealed class SimConfig
{
    public IPAddress ListenAddress { get; private set; } = IPAddress.Loopback;
    public int Port { get; set; } = 7777;
    public string Version { get; private set; } = "1.08 19-11-07 CT08-01F";   // VER? の応答
    public string HardwareVersion { get; private set; } = "HD-VER 4";         // VERH の応答
    public int ChannelCount { get; private set; } = 8;                        // Version の型式から決まる
    public double ClearTime { get; private set; } = 30;                       // CLGSAL にかかる秒数
    public long GateOnTime { get; private set; } = 10000;                     // 外部ゲート信号の ON 時間 (us)
    public long GateOffTime { get; private set; } = 10000;                    // 同 OFF 時間 (us)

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
                else if (Is(key, "Port")) cfg.Port = (int)Whole(file, key, node, 0, 65535);
                else if (Is(key, "Version")) cfg.Version = Str(file, key, node);
                else if (Is(key, "HardwareVersion")) cfg.HardwareVersion = Str(file, key, node);
                else if (Is(key, "ClearTime")) cfg.ClearTime = Real(file, key, node, 0, 3600);
                else if (Is(key, "GateOnTime")) cfg.GateOnTime = Whole(file, key, node, 1, uint.MaxValue);
                else if (Is(key, "GateOffTime")) cfg.GateOffTime = Whole(file, key, node, 0, uint.MaxValue);
                else if (Is(key, "Channels")) channels = node as JsonObject
                    ?? throw new SimException($"{file}: {key} must be an object.");
                else if (!Is(key, "Comment")) common.Add((key, node));
            }
            foreach (var (key, node) in common) cfg._default = Apply(cfg._default, file, key, node);

            // チャネル数は VER? の応答の型式 (CT08-01F など) で決まる
            var m = Regex.Match(cfg.Version, @"CT(08|16|32|48|64)\b");
            if (!m.Success) throw new SimException($"{file}: Version needs a model name CT08, CT16, CT32, CT48 or CT64.");
            cfg.ChannelCount = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);

            foreach (var (no, node) in channels ?? [])
            {
                if (!int.TryParse(no, NumberStyles.None, CultureInfo.InvariantCulture, out int ch) || ch >= cfg.ChannelCount
                    || node is not JsonObject items)
                    throw new SimException($"{file}: Channels needs objects keyed by channel number 0-{cfg.ChannelCount - 1} ('{no}').");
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

    private static long Whole(string file, string key, JsonNode? n, long min, long max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out long i) && i >= min && i <= max
            ? i
            : throw new SimException($"{file}: bad {key}.");

    private static double Real(string file, string key, JsonNode? n, double min, double max) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out double d) && d >= min && d <= max
            ? d
            : throw new SimException($"{file}: bad {key}.");

    private static ChannelSettings Apply(ChannelSettings s, string file, string key, JsonNode? node) =>
        key.ToLowerInvariant() switch
        {
            "rate" => s with { Rate = Real(file, key, node, 0, 3e8) },
            "initialcount" => s with { InitialCount = Whole(file, key, node, 0, uint.MaxValue) },
            _ => throw new SimException($"{file}: unknown item '{key}'"),
        };
}

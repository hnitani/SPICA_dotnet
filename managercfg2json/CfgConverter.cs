using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace StarsManagerCfg2Json;

/// <summary>Perl 版 manager.cfg の内容を、.NET 版 manager の manager.json の内容に変換する。</summary>
internal static class CfgConverter
{
    private const string Header =
        "// STARS manager 設定ファイル (manager.cfg から managercfg2json で変換)\n";

    private static readonly string[] GlobalKeys =
    {
        "NodeName", "StarsServer", "StarsPort", "StarsKey", "StarsInterval",
        "Logging", "Logdir", "UseKill", "MasterNode", "AutoRestart", "AutoRun",
    };

    /// <summary>変換する。確認が必要な点は warnings に追加する。</summary>
    public static string Convert(IEnumerable<string> lines, List<string> warnings)
    {
        var vars = new Dictionary<string, string>(StringComparer.Ordinal);
        var devices = new List<string>();   // 定義順を保つ

        int number = 0;
        foreach (var raw in lines)
        {
            number++;
            var line = raw.TrimEnd('\r');
            if (line.Trim().Length == 0 || line[0] == '#') continue;

            int eq = line.IndexOf('=');
            if (eq < 0) { warnings.Add($"line {number}: no '=', ignored: {line.Trim()}"); continue; }
            string key = line[..eq].Trim();
            string value = line[(eq + 1)..].Trim();
            if (vars.ContainsKey(key)) warnings.Add($"line {number}: '{key}' is defined again; the last value is used.");
            vars[key] = value;

            if (key.StartsWith("Dev:", StringComparison.Ordinal))
            {
                var parts = key.Split(':', 3);
                bool known = parts.Length == 2
                    || parts[2] is "Dir" or "AutoRestart" or "AutoRestart:CheckInterval";
                if (!known) warnings.Add($"line {number}: unknown key '{key}', ignored.");
                else if (!devices.Contains(parts[1])) devices.Add(parts[1]);
            }
            else if (!GlobalKeys.Contains(key))
            {
                warnings.Add($"line {number}: unknown key '{key}', ignored.");
            }
        }

        string? Get(string key) => vars.TryGetValue(key, out var v) && v.Length > 0 ? v : null;
        bool Yes(string key) => string.Equals(Get(key), "yes", StringComparison.OrdinalIgnoreCase);

        var root = new JsonObject();
        void AddText(JsonObject o, string name, string? v) { if (v != null) o[name] = v; }
        void AddInt(JsonObject o, string name, string key)
        {
            var v = Get(key);
            if (v == null) return;
            if (int.TryParse(v, out var n)) o[name] = n;
            else warnings.Add($"'{key}' is not an integer ('{v}'), ignored.");
        }
        static string[] Words(string? s) => (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        static JsonArray ToArray(string[] items) => new(items.Select(i => (JsonNode?)JsonValue.Create(i)).ToArray());

        // 指定が無い項目は書き出さない (manager の既定値が使われる)
        AddText(root, "NodeName", Get("NodeName"));
        AddText(root, "StarsServer", Get("StarsServer"));
        AddInt(root, "StarsPort", "StarsPort");
        AddText(root, "StarsKey", Get("StarsKey"));
        AddInt(root, "StarsInterval", "StarsInterval");
        root["Retry"] = false;          // .NET 版で追加した項目
        root["Logging"] = Yes("Logging");
        AddText(root, "Logdir", Get("Logdir"));
        root["UseKill"] = Yes("UseKill");
        root["StopTimeout"] = 3000;     // .NET 版で追加した項目
        root["MasterNode"] = ToArray(Words(Get("MasterNode")));
        var autoRun = Words(Get("AutoRun"));
        root["AutoRun"] = ToArray(autoRun);

        var devs = new JsonObject();
        foreach (var name in devices)
        {
            var command = Get($"Dev:{name}");
            if (command == null)
            {
                warnings.Add($"'{name}' has no command (Dev:{name}), not converted.");
                continue;
            }
            if (name.Length == 0 || name.Any(char.IsWhiteSpace))
                warnings.Add($"'{name}': manager does not accept this name.");
            if (command.IndexOfAny(new[] { '|', '<', '>', '&', ';', '$', '`' }) >= 0)
                warnings.Add($"'{name}': the command is not run through a shell; check '{command}'.");

            var dev = new JsonObject { ["Command"] = command };
            AddText(dev, "Dir", Get($"Dev:{name}:Dir"));
            dev["AutoRestart"] = Yes($"Dev:{name}:AutoRestart");
            AddInt(dev, "CheckInterval", $"Dev:{name}:AutoRestart:CheckInterval");
            devs[name] = dev;
        }
        root["Devices"] = devs;

        // 全体の AutoRestart は書き出さない (.NET 版では廃止)。
        // Perl 版で再起動されなかったコマンドが再起動されるようになる場合は知らせる
        var newlyRestarted = devs
            .Where(d => (bool)d.Value!["AutoRestart"]! && !(Yes("AutoRestart") && autoRun.Contains(d.Key)))
            .Select(d => d.Key)
            .ToArray();
        if (newlyRestarted.Length > 0)
            warnings.Add("AutoRestart now depends only on each device. These are restarted, unlike manager.cfg: "
                + string.Join(' ', newlyRestarted));

        // manager は AutoRun の未定義の名前をエラーにする
        foreach (var item in autoRun)
            if (!item.All(char.IsAsciiDigit) && !devs.ContainsKey(item))
                warnings.Add($"AutoRun: '{item}' is not defined; manager will reject the file.");

        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // 日本語などをそのまま書く
        };
        return Header + root.ToJsonString(options) + Environment.NewLine;
    }
}

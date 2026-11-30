using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ErxcClient;

internal sealed class ErxcException : Exception
{
    public ErxcException(string message) : base(message) { }
}

/// <summary>1 チャンネル分の設定 (GetValue の計算に使う)。</summary>
internal sealed class ChannelSpec
{
    public string Name = "";
    public string CalcText = "INPUT*FACTOR+OFFSET";
    public Expr Calc = Expr.Parse("INPUT*FACTOR+OFFSET", "INPUT", "FACTOR", "OFFSET");
    public double Factor = 1;
    /// <summary>GetValue (Factor サブノード) で返す式の文字列。</summary>
    public string FactorText = "1";
    public double Offset;
    /// <summary>GetOffset で返す文字列 (SetOffset で受けた文字列をそのまま返す Perl 版に合わせる)。</summary>
    public string OffsetText = "0";
    public string Format = "%.4f";
    public int Average = 1;
}

/// <summary>
/// 設定ファイル (旧 config.pl の置き換え)。JSON 形式。書式は erxc.json と README 参照。
/// トップレベルのキーがノード名 (er4c / er2c など) で、"Common" は全ノード共通の既定値。
/// コメント (// /* */) と末尾カンマは読み込めるが、実行中に値を書き戻すとコメントは消える。
/// </summary>
internal sealed class ErxcConfig
{
    public string Server = "localhost";
    public int StarsPort = 6057;
    public string? KeyFile;

    public string DeviceIpAddr = "";
    public int DevicePort = 7777;
    public bool LongData;
    /// <summary>装置応答の受信待ち上限 (秒)。</summary>
    public double DeviceTimeout = 1;

    public List<ChannelSpec> Channels = new();

    /// <summary>読み込んだ設定ファイルと、使っているセクション名 (値の書き戻し用)。</summary>
    public string FilePath = "";
    public string SectionName = "";

    private const string CommonSection = "Common";
    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // + < > を \uXXXX にしない
    };

    private static JsonObject ReadRoot(string file)
    {
        try
        {
            return JsonNode.Parse(File.ReadAllText(file), documentOptions: DocOptions) as JsonObject
                   ?? throw new ErxcException($"{file}: top level must be an object.");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            throw new ErxcException($"{file}: {ex.Message}");
        }
    }

    private static string? FindKey(JsonObject o, string name) =>
        o.Select(kv => kv.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 設定ファイルの [SectionName].Channels.&lt;チャンネル名&gt;.&lt;item&gt; (Offset / Factor / Average / Calc) を書き換える (無ければ追加)。
    /// JSON 全体を書き直す (コメントは残らない)。一時ファイル経由で置き換える。失敗したら例外。
    /// </summary>
    public void SaveItem(string item, string chName, string text)
    {
        var root = ReadRoot(FilePath);
        if (root[SectionName] is not JsonObject sec)
            throw new ErxcException($"{FilePath}: section '{SectionName}' not found.");
        if (FindKey(sec, "Channels") is not { } chsKey || sec[chsKey] is not JsonObject chs)
        {
            chs = new JsonObject();
            sec["Channels"] = chs;
        }
        if (FindKey(chs, chName) is not { } chKey || chs[chKey] is not JsonObject ch)
        {
            ch = new JsonObject();
            chs[chName] = ch;
        }

        JsonNode value = item switch
        {
            "Offset" => JsonValue.Create(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)),
            "Average" => JsonValue.Create(int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture)),
            _ => JsonValue.Create(text),
        };
        ch[FindKey(ch, item) ?? item] = value;

        string tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, root.ToJsonString(WriteOptions) + Environment.NewLine, new UTF8Encoding(false));
        File.Move(tmp, FilePath, overwrite: true);
    }

    private static string Str(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.ToString()
            : throw new ErxcException($"{file}: {key} must be a string.");

    /// <summary>数値または文字列 (式) をテキストで取る。</summary>
    private static string NumOrStr(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? v.ToString()
            : throw new ErxcException($"{file}: {key} must be a number or a string.");

    private static int Int(string file, string key, JsonNode? n) =>
        n is JsonValue v && v.GetValueKind() == JsonValueKind.Number && v.TryGetValue(out int i) && i >= 0 ? i
            : throw new ErxcException($"{file}: bad {key}.");

    /// <summary>nodeName のセクションを読む。ファイルが無い/セクションが無ければ ErxcException。</summary>
    public static ErxcConfig Load(string path, string nodeName)
    {
        string? file = null;
        foreach (var cand in new[] { path, Path.Combine(AppContext.BaseDirectory, path) })
            if (File.Exists(cand)) { file = cand; break; }
        if (file == null) throw new ErxcException($"Config file '{path}' not found.");

        var root = ReadRoot(file);
        if (nodeName == CommonSection || root[nodeName] is not JsonObject mine)
            throw new ErxcException($"Bad node name. ('{nodeName}' is not in {file})");

        // Common を先に、ノード固有の値で上書き (キーは大文字小文字を区別しない)
        var items = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        if (root[CommonSection] is JsonObject common)
            foreach (var kv in common) items[kv.Key] = kv.Value;
        foreach (var kv in mine) items[kv.Key] = kv.Value;

        var cfg = new ErxcConfig { FilePath = Path.GetFullPath(file), SectionName = nodeName };
        string[]? names = null;
        JsonObject? channels = null;
        foreach (var (key, node) in items)
        {
            switch (key.ToLowerInvariant())
            {
                case "chname":
                    names = node switch
                    {
                        JsonArray arr => arr.Select(x => Str(file, "ChName[]", x)).ToArray(),
                        _ => Str(file, key, node).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries),
                    };
                    break;
                case "starsserver": cfg.Server = Str(file, key, node); break;
                case "starsport": cfg.StarsPort = Int(file, key, node); break;
                case "starskey": cfg.KeyFile = Str(file, key, node); break;
                case "deviceipaddr": cfg.DeviceIpAddr = Str(file, key, node); break;
                case "deviceport": cfg.DevicePort = Int(file, key, node); break;
                case "devicetimeout":
                    if (node is not JsonValue tv || tv.GetValueKind() != JsonValueKind.Number
                        || !tv.TryGetValue(out cfg.DeviceTimeout) || !(cfg.DeviceTimeout > 0) || cfg.DeviceTimeout > 60)
                        throw new ErxcException($"{file}: bad DeviceTimeout");
                    break;
                case "datalengthoption": cfg.LongData = Str(file, key, node).Equals("L", StringComparison.OrdinalIgnoreCase); break;
                case "channels":
                    channels = node as JsonObject ?? throw new ErxcException($"{file}: Channels must be an object.");
                    break;
                case "comment": break;
                default:
                    throw new ErxcException($"{file}: unknown item '{key}'");
            }
        }

        if (names == null || names.Length == 0) throw new ErxcException($"{file}: ChName is not set for '{nodeName}'.");
        if (names.Length > 4) throw new ErxcException($"{file}: ChName has more than 4 channels.");
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            throw new ErxcException($"{file}: ChName has duplicate names.");
        if (cfg.DeviceIpAddr.Length == 0) throw new ErxcException($"{file}: DeviceIpAddr is not set for '{nodeName}'.");
        foreach (var n in names) cfg.Channels.Add(new ChannelSpec { Name = n });

        foreach (var (chName, chNode) in channels ?? new JsonObject())
        {
            var ch = cfg.Channels.Find(c => c.Name == chName)
                     ?? throw new ErxcException($"{file}: Channels.{chName}: no such channel.");
            if (chNode is not JsonObject chObj)
                throw new ErxcException($"{file}: Channels.{chName} must be an object.");
            foreach (var (item, node) in chObj)
            {
                string label = $"{chName}.{item}";
                try
                {
                    switch (item.ToLowerInvariant())
                    {
                        case "calc":
                            ch.CalcText = Str(file, label, node);
                            ch.Calc = Expr.Parse(ch.CalcText, "INPUT", "FACTOR", "OFFSET");
                            break;
                        case "factor":
                            ch.FactorText = NumOrStr(file, label, node);
                            ch.Factor = Expr.Parse(ch.FactorText).Eval();
                            break;
                        case "offset":
                            ch.Offset = Expr.Parse(NumOrStr(file, label, node)).Eval();
                            ch.OffsetText = ch.Offset.ToString("G15", CultureInfo.InvariantCulture);
                            break;
                        case "format":
                            ch.Format = Str(file, label, node);
                            Formatter.Check(ch.Format);
                            break;
                        case "average":
                            ch.Average = Int(file, label, node);
                            if (ch.Average < 1) throw new ErxcException($"{file}: bad {label}");
                            break;
                        case "comment": break;
                        default:
                            throw new ErxcException($"{file}: unknown item '{label}'");
                    }
                }
                catch (ErxcException ex) when (!ex.Message.StartsWith(file, StringComparison.Ordinal))
                {
                    throw new ErxcException($"{file}: {label}: {ex.Message}");
                }
            }
        }
        return cfg;
    }
}

/// <summary>Perl の sprintf("%.4f", x) 相当 (%[.N]f / %[.N]e / %[.N]g / %d だけ対応)。</summary>
internal static class Formatter
{
    private static readonly System.Text.RegularExpressions.Regex Re =
        new(@"^(?<pre>[^%]*)%(?<prec>\.\d+)?(?<conv>[fdeg])(?<post>[^%]*)$");

    public static void Check(string fmt)
    {
        if (!Re.IsMatch(fmt)) throw new ErxcException($"unsupported format '{fmt}'");
    }

    public static string Format(string fmt, double x)
    {
        var m = Re.Match(fmt);
        int prec = m.Groups["prec"].Success ? int.Parse(m.Groups["prec"].Value[1..], CultureInfo.InvariantCulture) : 6;
        string body = m.Groups["conv"].Value switch
        {
            "f" => x.ToString("F" + prec, CultureInfo.InvariantCulture),
            "e" => x.ToString((prec == 0 ? "0" : "0." + new string('0', prec)) + "e+00", CultureInfo.InvariantCulture),
            "g" => x.ToString("G" + Math.Max(prec, 1), CultureInfo.InvariantCulture),
            _ => Math.Truncate(x).ToString("F0", CultureInfo.InvariantCulture),
        };
        return m.Groups["pre"].Value + body + m.Groups["post"].Value;
    }
}

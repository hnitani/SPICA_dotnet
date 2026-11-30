using System.Text;
using System.Text.Json;

namespace MonoClient;

/// <summary>
/// mono.json の "gratings" セクションの書き換え。コメントや書式を残すため、ファイル全体を作り直さず、
/// 該当する箇所の文字だけを置き換える (位置は Utf8JsonReader で調べる)。
/// 書き換えた内容は <paramref name="validate"/> に通してから書き込み、直前の内容は "ファイル名.bak" に残す。
/// 失敗は <see cref="InvalidDataException"/> / <see cref="IOException"/> / <see cref="UnauthorizedAccessException"/>。
/// </summary>
internal static class GratingFile
{
    private static readonly byte[] Bom = { 0xEF, 0xBB, 0xBF };

    /// <summary>1 つのグレーティングの位置 (すべて BOM を除いたバイト位置)。</summary>
    private sealed class Section
    {
        public string Name = "";
        public int NameStart;                 // 名前の開き引用符
        public int End;                       // "}" の次
        public readonly Dictionary<string, (int start, int length)> Values = new();
    }

    /// <summary>gratings.&lt;grating&gt;.&lt;key&gt; の値を number (JSON の数値表記) にする。</summary>
    public static void SetValue(string path, string grating, string key, string number, Action<string> validate) =>
        Edit(path, validate, (data, sections) =>
        {
            var s = Find(sections, grating, path);
            if (!s.Values.TryGetValue(key, out var v))
                throw new InvalidDataException($"{path}: gratings.{grating}.{key} がありません");
            return Splice(data, v.start, v.length, number);
        });

    /// <summary>gratings の末尾にグレーティングを追加する。values は (名前, JSON の数値表記) の並び。</summary>
    public static void AddSection(string path, string grating, IEnumerable<(string key, string number)> values, Action<string> validate) =>
        Edit(path, validate, (data, sections) =>
        {
            if (sections.Any(s => s.Name == grating))
                throw new InvalidDataException($"{path}: gratings.{grating} は既にあります");
            if (sections.Count == 0) throw new InvalidDataException($"{path}: gratings が空です");
            var last = sections[^1];
            string newLine = data.AsSpan().IndexOf("\r\n"u8) >= 0 ? "\r\n" : "\n";
            int lineStart = LineStart(data, last.NameStart);
            string indent = IsBlank(data, lineStart, last.NameStart)
                ? Encoding.UTF8.GetString(data, lineStart, last.NameStart - lineStart) : "    ";
            string entry = $"\"{grating}\": {{ " + string.Join(", ", values.Select(v => $"\"{v.key}\": {v.number}")) + " }";

            // 直前の項目の後ろにカンマが無ければ足し、その行の次に新しい行を入れる (行末のコメントは動かさない)
            int comma = SkipSpaces(data, last.End);
            bool hasComma = comma < data.Length && data[comma] == ',';
            int afterItem = hasComma ? comma + 1 : last.End;
            int lineEnd = LineEnd(data, afterItem);
            int rest = SkipSpaces(data, afterItem);
            bool restIsComment = rest >= lineEnd || (data[rest] == '/' && rest + 1 < data.Length && data[rest + 1] == '/');
            if (!restIsComment)                       // 同じ行に "}" などが続く書き方
                return Splice(data, last.End, 0, ", " + entry);

            var result = Splice(data, lineEnd, 0, newLine + indent + entry + (hasComma ? "," : ""));
            return hasComma ? result : Splice(result, last.End, 0, ",");
        });

    /// <summary>グレーティングを削除する。</summary>
    public static void RemoveSection(string path, string grating, Action<string> validate) =>
        Edit(path, validate, (data, sections) =>
        {
            var s = Find(sections, grating, path);
            int index = sections.IndexOf(s);
            int start = s.NameStart, end = s.End;
            int comma = SkipSpaces(data, end);
            bool hasComma = comma < data.Length && data[comma] == ',';
            if (hasComma) end = comma + 1;

            // 項目だけの行なら、行ごと (行末のコメントも) 削除する
            int lineStart = LineStart(data, start);
            int lineEnd = LineEnd(data, end);
            int rest = SkipSpaces(data, end);
            bool restIsComment = rest >= lineEnd || (data[rest] == '/' && rest + 1 < data.Length && data[rest + 1] == '/');
            if (IsBlank(data, lineStart, start) && restIsComment)
            {
                start = lineStart;
                end = lineEnd;
                if (end < data.Length && data[end] == '\r') end++;
                if (end < data.Length && data[end] == '\n') end++;
            }
            var result = Splice(data, start, end - start, "");

            // 末尾の項目を消したときは、1 つ前の項目のカンマも消す
            if (!hasComma && index > 0)
            {
                int prev = SkipSpaces(result, sections[index - 1].End);
                if (prev < result.Length && result[prev] == ',') result = Splice(result, prev, 1, "");
            }
            return result;
        });

    private static void Edit(string path, Action<string> validate, Func<byte[], List<Section>, byte[]> change)
    {
        byte[] file = File.ReadAllBytes(path);
        bool bom = file.AsSpan().StartsWith(Bom);
        byte[] data = bom ? file[Bom.Length..] : file;

        List<Section> sections;
        try { sections = Scan(data); }
        catch (JsonException ex) { throw new InvalidDataException($"{path}: JSON の書式が正しくありません ({ex.Message})"); }

        byte[] changed = change(data, sections);

        string temp = path + ".tmp";
        try
        {
            using (var w = File.Create(temp))
            {
                if (bom) w.Write(Bom);
                w.Write(changed);
            }
            validate(temp);                                   // 起動時と同じ検査に通る内容だけを書き込む
            File.Copy(path, path + ".bak", overwrite: true);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static Section Find(List<Section> sections, string grating, string path) =>
        sections.Find(s => s.Name == grating) ?? throw new InvalidDataException($"{path}: gratings.{grating} がありません");

    /// <summary>最上位の "gratings" の中の各グレーティングと値の位置を調べる。</summary>
    private static List<Section> Scan(byte[] data)
    {
        var reader = new Utf8JsonReader(data, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });
        var sections = new List<Section>();
        bool inGratings = false;
        string topName = "", key = "";
        Section? current = null;
        while (reader.Read())
        {
            int depth = reader.CurrentDepth;
            int start = (int)reader.TokenStartIndex;
            switch (reader.TokenType)
            {
                case JsonTokenType.PropertyName:
                    if (depth == 1) topName = reader.GetString()!;
                    else if (inGratings && depth == 2) current = new Section { Name = reader.GetString()!, NameStart = start };
                    else if (inGratings && depth == 3) key = reader.GetString()!;
                    break;
                case JsonTokenType.StartObject:
                    if (depth == 1 && topName == "gratings") inGratings = true;
                    break;
                case JsonTokenType.EndObject:
                    if (inGratings && depth == 2 && current != null)
                    {
                        current.End = (int)reader.BytesConsumed;
                        sections.Add(current);
                        current = null;
                    }
                    else if (depth == 1) inGratings = false;
                    break;
                case JsonTokenType.Number:
                    if (inGratings && depth == 3 && current != null) current.Values[key] = (start, reader.ValueSpan.Length);
                    break;
            }
        }
        return sections;
    }

    private static byte[] Splice(byte[] data, int start, int length, string text) =>
        [.. data.AsSpan(0, start), .. Encoding.UTF8.GetBytes(text), .. data.AsSpan(start + length)];

    private static int LineStart(byte[] data, int pos)
    {
        while (pos > 0 && data[pos - 1] != '\n') pos--;
        return pos;
    }

    /// <summary>pos のある行の改行文字の位置 (改行が無ければ末尾)。</summary>
    private static int LineEnd(byte[] data, int pos)
    {
        while (pos < data.Length && data[pos] != '\r' && data[pos] != '\n') pos++;
        return pos;
    }

    private static int SkipSpaces(byte[] data, int pos)
    {
        while (pos < data.Length && (data[pos] == ' ' || data[pos] == '\t')) pos++;
        return pos;
    }

    private static bool IsBlank(byte[] data, int start, int end) => SkipSpaces(data, start) >= end;
}

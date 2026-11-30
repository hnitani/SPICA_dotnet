using System.Text;
using System.Text.RegularExpressions;

namespace StarsKernel;

/// <summary>Perl の挙動(split, 正規表現, ファイル行処理)を再現する補助関数群。</summary>
internal static class PerlCompat
{
    /// <summary>ソケット/ファイルのバイト列をそのまま文字列として扱うためのエンコーディング。</summary>
    public static readonly Encoding Bytes = Encoding.Latin1;

    /// <summary>Perl の \s (ASCII) 相当。</summary>
    public const string Ws = @"[ \t\n\r\f\v]";

    private static readonly Regex WsRun = new(Ws + "+", RegexOptions.Compiled);

    /// <summary>split(/\s+/, $s) 相当。先頭の空フィールドは残り、末尾の空フィールドは捨てる。</summary>
    public static List<string> SplitWs(string s)
    {
        var parts = new List<string>(WsRun.Split(s));
        while (parts.Count > 0 && parts[^1].Length == 0) parts.RemoveAt(parts.Count - 1);
        return parts;
    }

    /// <summary>ユーザー入力の正規表現を安全に評価する(Perlでは die するケースは不一致扱い)。</summary>
    public static bool IsMatch(string input, string pattern, RegexOptions options = RegexOptions.None)
    {
        try { return Regex.IsMatch(input, pattern, options); }
        catch (ArgumentException ex)
        {
            Logger.Warn("invalid_regex", ("pattern", pattern), ("error", ex.Message));
            return false;
        }
    }

    /// <summary>
    /// 設定ファイルを行として読み込む(区切りは CRLF または LF。行末の改行は含めない)。
    /// 最終行に改行が無くてもその行は有効。開けない場合は null。
    /// 更新日時とサイズが変わらない限りキャッシュを返す(返す一覧は読み取り専用として扱う)。
    /// </summary>
    public static IReadOnlyList<string>? ReadLines(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                FileCache.Remove(path);
                return null;
            }
            if (FileCache.TryGetValue(path, out var hit) &&
                hit.ModifiedUtc == info.LastWriteTimeUtc && hit.Length == info.Length)
                return hit.Lines;

            string text = File.ReadAllText(path, Bytes);
            // UTF-8 の BOM(Latin1 で読むと "ï»¿")は 1 行目に紛れ込むので取り除く
            if (text.StartsWith("\u00EF\u00BB\u00BF", StringComparison.Ordinal)) text = text[3..];
            var lines = new List<string>(text.Replace("\r\n", "\n").Split('\n'));
            if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            FileCache[path] = new CachedFile(info.LastWriteTimeUtc, info.Length, lines);
            return lines;
        }
        catch (Exception)
        {
            FileCache.Remove(path);
            return null;
        }
    }

    private sealed record CachedFile(DateTime ModifiedUtc, long Length, List<string> Lines);
    private static readonly Dictionary<string, CachedFile> FileCache = new();

    /// <summary>perl の -e 相当。</summary>
    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);
}

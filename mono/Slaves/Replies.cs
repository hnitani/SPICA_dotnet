using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>各スレーブの Reply ハンドラで共通に使う文字列処理 (Perl版は各所で同じ s/// を繰り返している)。</summary>
internal static class Replies
{
    private static readonly Regex TailRe = Perl.Re(@"\.([^.\s]+)$");
    private static readonly Regex TwoRe = Perl.Re(@"^([^.\s]+)\.([^.\s]+)$");
    private static readonly Regex SetHeadRe = Perl.Re(@"^@SetValue\s\S+(.*)");
    private static readonly Regex GetValueHeadRe = Perl.Re(@"^@GetValue(\s|$)");

    /// <summary>
    /// "arg.from.fromcmd" 形式 (DOT で '.' を逃がしてある) の宛先を分解する。
    /// 成功すると to は元の from ノード名、val は元の引数、fromcmd は元のコマンド名になる。
    /// </summary>
    public static bool SplitSetTo(ref string to, out string val, out string fromcmd)
    {
        val = ""; fromcmd = "";
        var m1 = TailRe.Match(to);
        if (!m1.Success) return false;
        fromcmd = m1.Groups[1].Value;
        string rest = to[..m1.Index];
        var m2 = TwoRe.Match(rest);
        if (!m2.Success) return false;
        val = Perl.UnDot(m2.Groups[1].Value);
        to = Perl.UnDot(m2.Groups[2].Value);
        return true;
    }

    /// <summary>"@SetValue 値 以降" の「値」の部分を newVal に、コマンド名を cmd に置き換える。</summary>
    public static string RewriteSetValue(string mess, string cmd, string newVal) =>
        SetHeadRe.Replace(mess, m => $"@{cmd} {newVal}{m.Groups[1].Value}", 1);

    /// <summary>mess が "@GetValue" で始まっていれば、その後ろの本文を rest に入れて true。</summary>
    public static bool IsGetValue(string mess, out string rest)
    {
        var m = GetValueHeadRe.Match(mess);
        rest = m.Success ? mess[m.Length..] : "";
        return m.Success;
    }

    /// <summary>"^prefix\.(\S+)$" に一致すれば後ろの部分を rest に入れる (Perl: $to =~ s/^prefix\.(\S+)$/$1/)。</summary>
    public static bool StripPrefix(string to, string prefix, out string rest)
    {
        var m = Perl.Match(to, "^" + Regex.Escape(prefix) + @"\.(\S+)$");
        rest = m.Success ? m.Groups[1].Value : "";
        return m.Success;
    }

    /// <summary>to の中の最初の "prefix." を取り除く (Perl: $to =~ s/prefix\.//)。</summary>
    public static bool RemoveFirst(ref string to, string text)
    {
        int i = to.IndexOf(text, StringComparison.Ordinal);
        if (i < 0) return false;
        to = to.Remove(i, text.Length);
        return true;
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>Perl の数値/文字列/正規表現まわりの挙動を再現する補助関数群。</summary>
internal static class Perl
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly Regex NumPrefix =
        new(@"^\s*([-+]?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?)", RegexOptions.ECMAScript);

    /// <summary>文字列の数値化。先頭の数値部分だけを使い、数値で始まらなければ 0 (Perl の暗黙変換)。</summary>
    public static double Num(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        var m = NumPrefix.Match(s);
        if (!m.Success) return 0;
        return double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out double d) ? d : 0;
    }

    /// <summary>数値を文字列へ。Perl 既定の "%.15g" 相当 (12.0 → "12", 1e-5 → "1e-05")。</summary>
    public static string Str(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "Inf";
        if (double.IsNegativeInfinity(d)) return "-Inf";
        return d.ToString("G15", Inv).Replace('E', 'e');
    }

    /// <summary>sprintf("%.Nf") 相当。</summary>
    public static string F(double d, int digits) => d.ToString("F" + digits, Inv);

    /// <summary>ECMAScript モードの正規表現 (\s \d \w を ASCII に限定し、Perl の非 utf8 文字列と同じ扱いにする)。</summary>
    public static Regex Re(string pattern) => new(pattern, RegexOptions.ECMAScript);

    public static bool IsMatch(string input, string pattern) =>
        Regex.IsMatch(input, pattern, RegexOptions.ECMAScript);

    public static Match Match(string input, string pattern) =>
        Regex.Match(input, pattern, RegexOptions.ECMAScript);

    /// <summary>$s =~ s/\./DOT/g</summary>
    public static string Dot(string s) => s.Replace(".", "DOT");

    /// <summary>$s =~ s/DOT/\./g</summary>
    public static string UnDot(string s) => s.Replace("DOT", ".");

    /// <summary>time() 相当 (整数秒)。</summary>
    public static long Time() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>Perl の cInt: 四捨五入 (パルス換算係数が負の場合に合わせた境界処理)。</summary>
    public static double CInt(double n)
    {
        double s = Math.Truncate(n);
        double p = n - s;
        if (p <= -0.5) return s - 1;
        if (p > 0.5) return s + 1;
        return s;
    }

    /// <summary>バイト列をそのまま文字列として扱うためのエンコーディング(Shift-JIS 等もそのまま素通しする)。</summary>
    public static readonly System.Text.Encoding Bytes = System.Text.Encoding.Latin1;
}

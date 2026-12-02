using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Er4cSim;

/// <summary>
/// 仮想の ER4C-04A / ER2C-04A 本体。装置コマンドを 1 つ受けて応答を返す。通信は SimServer。
/// コマンドの書式と応答は ER4C-04A, ER2C-04A 取扱説明書による。書式に合わないコマンドは無視する。
/// エンコーダの代わりに、カウント値は指定した速度で変化し、Z 相信号は ZC の後に指定した時間で届く。
/// 状態はメモリだけに持つ。スレッドセーフではない (SimServer の 1 本のスレッドから使う)。
/// </summary>
internal sealed class VirtualEr4c
{
    private const string Letters = "ABCD";

    /// <summary>1 チャネル分の状態。</summary>
    private sealed class Counter
    {
        public long Base;                  // Since の時点のカウント値
        public long Since = Stopwatch.GetTimestamp();
        public double Rate;                // カウント/秒 (エンコーダの回転の代わり)
        public double ZDelay;              // ZC から Z 相が届くまでの秒数 (負なら届かない)
        public long? ZAt;                  // クリア待ちのとき、Z 相が届く時刻 (届かないなら long.MaxValue)
        public char ZTiming = 'U';         // クリアのタイミング U: 立上り D: 立下り
        public char ZPolarity = 'N';       // N: 正論理 R: 負論理
        public decimal Multiplier = 1m;    // スケーリングの乗数
        public long Offset;                // スケーリングのオフセット
    }

    private readonly Counter[] _ch;
    private readonly string _version;
    private readonly string _hardwareVersion;
    private string _rom = "FROM0";

    public VirtualEr4c(SimConfig cfg)
    {
        _version = cfg.Version;
        _hardwareVersion = cfg.HardwareVersion;
        _ch = new Counter[cfg.ChannelCount];
        for (int i = 0; i < _ch.Length; i++)
        {
            var c = cfg.Channel(Letters[i]);
            _ch[i] = new Counter { Base = c.InitialCount, Rate = c.Rate, ZDelay = c.ZDelay };
        }
    }

    /// <summary>コマンドを 1 つ実行する。応答が無ければ null。</summary>
    public string? Handle(string cmd)
    {
        long now = Stopwatch.GetTimestamp();
        foreach (var c in _ch) ApplyZ(c, now);

        switch (cmd)
        {
            case "VER?": return _version;
            case "VERH?": return _hardwareVersion;
            case "FROM?": return _rom;
            case "FROM0":
            case "FROM1":
                _rom = cmd;                // 実機は次の電源投入で切り替わる
                return null;
        }

        Match m;
        // ---- カウント値の読み出し S2x: 下位 7 桁 / S3x: 10 桁 (x = 0,2,4,6 が A,B,C,D) ----
        if ((m = M(cmd, "S(?<k>[23])(?<n>[0246])")).Success)
        {
            int i = (m.Groups["n"].Value[0] - '0') / 2;
            if (i >= _ch.Length) return null;
            long v = Count(_ch[i], now);
            return "R" + Letters[i] + (m.Groups["k"].Value == "2" ? Signed(v % 10_000_000, 7) : Signed(v, 10));
        }

        // ---- プリセット (範囲を超えた値は最大 / 最小になる) ----
        if ((m = M(cmd, "S(?<c>[A-D])(?<v>[+-]\\d{1,10})")).Success)
        {
            if (Ch(m) is { } c) Set(c, Math.Clamp(Long(m), int.MinValue, int.MaxValue), now);
            return null;
        }

        // ---- Z 相によるカウンタクリア ----
        if ((m = M(cmd, "Z(?<k>[CN])(?<c>[A-D])")).Success)
        {
            if (Ch(m) is { } c)
                c.ZAt = m.Groups["k"].Value == "N" ? null
                    : c.ZDelay < 0 ? long.MaxValue : now + (long)(c.ZDelay * Stopwatch.Frequency);
            return null;
        }
        if ((m = M(cmd, "ZT(?<c>[A-D])(?<v>[UD])")).Success)
        {
            if (Ch(m) is { } c) c.ZTiming = m.Groups["v"].Value[0];
            return null;
        }
        if ((m = M(cmd, "ZS(?<c>[A-D])")).Success)
            return Ch(m) is { } c ? $"Z{m.Groups["c"].Value}{(c.ZAt != null ? 'C' : 'N')}{c.ZTiming}" : null;

        // ---- Z 相の論理 ----
        if ((m = M(cmd, "ZP(?<c>[A-D])(?<v>[NR?])")).Success)
        {
            if (Ch(m) is not { } c) return null;
            if (m.Groups["v"].Value == "?") return $"ZP{m.Groups["c"].Value}{c.ZPolarity}";
            c.ZPolarity = m.Groups["v"].Value[0];
            return null;
        }

        // ---- スケーリング: 換算値 = (カウント値 + オフセット) × 乗数 ----
        if ((m = M(cmd, "MW(?<c>[A-D])(?<v>[+-]\\d{3}\\.\\d{6})")).Success)
        {
            decimal v = decimal.Parse(m.Groups["v"].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture);
            if (Ch(m) is { } c && v != 0) c.Multiplier = v;
            return null;
        }
        if ((m = M(cmd, "MR(?<c>[A-D])")).Success)
            return Ch(m) is { } c ? $"M{m.Groups["c"].Value}{Decimal(c.Multiplier, "000.000000")}" : null;
        if ((m = M(cmd, "OW(?<c>[A-D])(?<v>[+-]?\\d{1,10})")).Success)
        {
            if (Ch(m) is { } c) c.Offset = Math.Clamp(Long(m), -int.MaxValue, int.MaxValue);
            return null;
        }
        if ((m = M(cmd, "OR(?<c>[A-D])")).Success)
            return Ch(m) is { } c ? $"O{m.Groups["c"].Value}{Signed(c.Offset, 10)}" : null;
        if ((m = M(cmd, "D(?<c>[A-D])")).Success)
            return Ch(m) is { } c
                ? $"D{m.Groups["c"].Value}{Decimal((Count(c, now) + c.Offset) * c.Multiplier, "0000000000000.000000")}"
                : null;

        return null;
    }

    private static Match M(string cmd, string pattern) => Regex.Match(cmd, "^(?:" + pattern + @")\z");

    /// <summary>コマンドの指すチャネル。装置に無いチャネル (ER2C の C, D) は null。</summary>
    private Counter? Ch(Match m)
    {
        int i = Letters.IndexOf(m.Groups["c"].Value[0]);
        return i < _ch.Length ? _ch[i] : null;
    }

    private static long Long(Match m) => long.Parse(m.Groups["v"].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    /// <summary>現在のカウント値。32bit を超えると極性が反転する。</summary>
    private static long Count(Counter c, long at) =>
        unchecked((int)(c.Base + (long)(Stopwatch.GetElapsedTime(c.Since, at).TotalSeconds * c.Rate)));

    private static void Set(Counter c, long value, long at)
    {
        c.Base = value;
        c.Since = at;
    }

    /// <summary>Z 相が届いていればカウンタをクリアし、クリア設定を解除する。</summary>
    private static void ApplyZ(Counter c, long now)
    {
        if (c.ZAt is not { } at || at > now) return;
        Set(c, 0, at);
        c.ZAt = null;
    }

    private static string Signed(long v, int digits) =>
        (v < 0 ? "-" : "+") + Math.Abs(v).ToString("D" + digits, CultureInfo.InvariantCulture);

    private static string Decimal(decimal v, string format) =>
        (v < 0 ? "-" : "+") + Math.Abs(v).ToString(format, CultureInfo.InvariantCulture);
}

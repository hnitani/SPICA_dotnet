using System.Diagnostics;
using System.Globalization;

namespace Nd261Sim;

/// <summary>
/// 仮想の HEIDENHAIN ND261 / ND281 本体。RS-232-C の制御文字を 1 バイト受けて応答を返す。通信は SimServer。
/// 通信仕様は ND281 取扱説明書 (RS-232-C/V.24 Interface X31) による。
///   STX (Ctrl B) 測定値の呼び出し → 測定値の 1 行を返す
///   DC3 (Ctrl S) 出力の中断       DC1 (Ctrl Q) 出力の再開
/// 測定値は指定した速度で変化する。状態はメモリだけに持つ。スレッドセーフではない (SimServer の 1 本のスレッドから使う)。
/// </summary>
internal sealed class VirtualNd261
{
    public const byte Stx = 0x02;
    public const byte Dc1 = 0x11;
    public const byte Dc3 = 0x13;

    /// <summary>接続ごとの状態。</summary>
    public sealed class Session
    {
        public bool Paused;     // DC3 で中断中
        public bool Pending;    // 中断中に STX を受けた (DC1 で出力する)
    }

    private readonly SimConfig _cfg;
    private readonly long _start = Stopwatch.GetTimestamp();

    public VirtualNd261(SimConfig cfg) => _cfg = cfg;

    /// <summary>1 バイトを処理する。送る行 (CR LF を除く) があれば返す。</summary>
    public string? Handle(byte b, Session s)
    {
        switch (b)
        {
            case Stx:
                if (!s.Paused) return Measure();
                s.Pending = true;
                return null;
            case Dc3:
                s.Paused = true;
                return null;
            case Dc1:
                s.Paused = false;
                if (!s.Pending) return null;
                s.Pending = false;
                return Measure();
            default:
                return null;       // ENQ (エラーメッセージの呼び出し) などは再現しない
        }
    }

    /// <summary>
    /// 測定値の出力。符号 1 + 数値 10 (小数点つき、上位の 0 は空白) + 空白 + 単位 + 判定 + 測定の種類。
    /// 例: <c>-      5.23 =A</c>(単位の位置は mm なら空白)
    /// </summary>
    private string Measure()
    {
        double v = _cfg.InitialValue + _cfg.Rate * Stopwatch.GetElapsedTime(_start).TotalSeconds;
        char unit = _cfg.Unit;
        string num = Math.Abs(v).ToString("F" + _cfg.Decimals, CultureInfo.InvariantCulture);
        if (num.Length > 10)
        {
            // 表示桁を超えたら、ND と同様に異常を示す (単位が ?)
            unit = '?';
            num = new string('9', 10 - _cfg.Decimals - (_cfg.Decimals > 0 ? 1 : 0)) + (_cfg.Decimals > 0 ? "." + new string('9', _cfg.Decimals) : "");
        }
        char sign = v < 0 && num.Any(c => c is >= '1' and <= '9') ? '-' : '+';
        return sign + num.PadLeft(10) + ' ' + unit + _cfg.Sorting + _cfg.Series;
    }
}

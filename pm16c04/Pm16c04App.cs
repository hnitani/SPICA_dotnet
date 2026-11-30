using System.Globalization;
using System.Text.RegularExpressions;
using Lib_STARS;

namespace Pm16c04Client;

/// <summary>
/// 旧 pm16c04 (Perl) + pm16c04X.pl + pm16c_rawcontrol.pl の C# 移植。
/// ツジ電子 PM16C-04 / 04X パルスモータコントローラを NPort(TCP) 経由で制御し、
/// STARS ノード <c>pm16c04</c> (+ <c>pm16c04.&lt;モータ名&gt;</c>) として公開する常駐クライアント。
/// このファイルは状態・起動・メインループ・共通ヘルパ。
/// コマンド処理は Pm16c04App.Handler.cs、04 本体は Pm16c04App.Motor.cs、
/// 04X 拡張は Pm16c04App.X.cs、raw コマンドは Pm16c04App.Raw.cs。
/// </summary>
internal sealed partial class Pm16c04App : IDisposable
{
    // Perl 版の定数 (ms)
    private const int WaitMemwrite = 40;    // メモリ書き込み待ち
    private const int WaitHoldOn = 100;     // ホールド ON
    private const int WaitHoldOff = 500;    // ホールド OFF
    private const int WaitSelect = 40;      // 選択コマンド
    private const int IntervalStop = 2000;
    private const int IntervalRun = 100;
    private const int RefreshRun = 500;
    private const int WaitBug = 100;        // 位置読み出し不具合対策の待ち
    private const double DeviceTimeout = 2; // 装置の応答待ち (秒)

    private readonly string _nodeName;
    private readonly Pm16cConfig _cfg;
    private readonly bool _debug;
    private readonly bool _test;
    private readonly bool _rawEnable;

    private TcpSerialClient _dev = null!;
    private StarsClient? _tak;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _stop;

    private bool _px;                                // PM16C-04X か
    private int _remote;                             // $::Flg_remote
    private readonly int[] _busy = [-1, -1, -1, -1]; // $::Flg_Busy_A..D (-1 = ''、それ以外は動作中のモータ番号)
    private int _intervalTime = IntervalStop;        // $::Interval_Time (ms)
    private int _bufInterval = RefreshRun / IntervalRun;
    private long _elapsed = Environment.TickCount64; // $::Elaps
    private string _error = "";
    private string _version = "";                    // 起動時の VER? の応答
    private bool _lost;                              // 装置が応答しなくなった
    private bool _unconfirmed;                       // 装置へ送った後、まだ応答を受け取っていない
    private readonly int[] _cancelBacklash = new int[16];

    private string[] _motorName = [];
    private readonly Dictionary<string, int> _motorNo = new(StringComparer.Ordinal);

    public Pm16c04App(string nodeName, Pm16cConfig cfg, bool debug)
    {
        _nodeName = nodeName;
        _cfg = cfg;
        _debug = debug;
        _test = cfg.TestEnable;
        _rawEnable = cfg.RawEnable;
        _motorName = cfg.MotorName;
        for (int i = 0; i < 16; i++) _motorNo[_motorName[i]] = i;
    }

    public void RequestStop() { _stop = true; _signal.Set(); }

    // ------------------------------------------------------------------
    // 起動 / メインループ
    // ------------------------------------------------------------------
    public int Run()
    {
        _dev = TcpSerialClient.Open(_cfg.DeviceIpAddr, _cfg.DevicePort)
               ?? throw new Pm16cException($"Socket: failed to connect {_cfg.DeviceIpAddr}/{_cfg.DevicePort}");
        _dev.RcvTimeout = DeviceTimeout;

        DevRead();   // バッファを空にする
        DevWrite("VER?");
        _version = DevRead();
        if (_version.Contains("PM16C-04X", StringComparison.Ordinal)) _px = true;

        SetHelpList();
        if (_px) AddHelpListX();

        _tak = StarsClient.Connect(_nodeName, _cfg.Server, _cfg.StarsPort, _cfg.KeyFile, _signal);
        if (_tak == null) throw new Pm16cException("Could not connect Stars server");

        if (_debug) Console.WriteLine($"Started with debug mode.{(_px ? " (PM16C-04X)" : "")}");
        FlushData(null);

        if (CtlIsBusy("A") != 0 || CtlIsBusy("B") != 0 || CtlIsBusy("C") != 0 || CtlIsBusy("D") != 0)
            _intervalTime = IntervalRun;

        return MainLoop();
    }

    private int MainLoop()
    {
        while (!_stop)
        {
            long left = _intervalTime - (Environment.TickCount64 - _elapsed);
            _signal.WaitOne((int)Math.Clamp(left, 1, 100));

            bool alive = _tak!.Pump((from, to, mess) =>
            {
                try { Handler(from, to, mess); }
                catch (Exception ex) { Console.Error.WriteLine($"handler error: {ex}"); }
            });
            if (!alive)
            {
                Console.Error.WriteLine("STARS connection closed.");
                return 1;
            }
            if (_dev.IsClosed)
            {
                Console.Error.WriteLine("Device connection closed.");
                return 1;
            }
            if (_lost)
            {
                Console.Error.WriteLine("Device not responding.");
                return 1;
            }

            if (Environment.TickCount64 - _elapsed >= _intervalTime)
            {
                try { RunInterval(); }
                catch (Exception ex) { Console.Error.WriteLine($"interval error: {ex}"); }
            }
        }
        return 0;
    }

    private void RunInterval()
    {
        if (_px) IntervalX(); else Interval();
    }

    // ------------------------------------------------------------------
    // 共通ヘルパ
    // ------------------------------------------------------------------
    private static readonly Dictionary<string, Regex> RxCache = new();

    private static Match? Rx(string input, string pattern)
    {
        if (!RxCache.TryGetValue(pattern, out var rx))
            RxCache[pattern] = rx = new Regex(pattern, RegexOptions.Compiled);
        var m = rx.Match(input);
        return m.Success ? m : null;
    }

    private const int ProbeLines = 8;   // 確認の応答の前に読み飛ばす行数の上限

    private void DevWrite(string cmd)
    {
        _unconfirmed = true;
        if (_lost) return;
        // 遅れて届いた応答を、次の読み出しの値にしない
        _dev.Drain();
        if (_debug) Console.WriteLine($"WT: {cmd}");
        _dev.Out(cmd + "\r\n");
    }

    /// <summary>1 行読む。無い/タイムアウトは ""。timeoutSec&lt;=0 は既定 (DeviceTimeout)。</summary>
    private string DevRead(double timeoutSec = 0)
    {
        if (_lost) return "";
        string rt = _dev.ReadNextLine(timeoutSec <= 0 ? -1 : timeoutSec) ?? "";
        if (rt.Length > 0) _unconfirmed = false;
        if (_debug)
            Console.WriteLine(rt.Length == 0 && _dev.LastError == "Timeout" ? "RD: <Timeout>" : $"RD: {rt}");
        return rt;
    }

    /// <summary>
    /// 問い合わせて応答を返す。応答が無ければ装置の生死を確かめて "" (理由は _error)。
    /// </summary>
    private string DevQuery(string cmd)
    {
        DevWrite(cmd);
        string rt = DevRead();
        if (rt.Length == 0) _error = DeviceAlive() ? "No reply." : DeviceError();
        return rt;
    }

    private string DeviceError() => _dev.IsClosed ? "Device connection closed." : "Device not responding.";

    /// <summary>
    /// 必ず応答のある問い合わせを送り、装置が生きているかを確かめる。先に届いた行は読み捨てる。
    /// 応答が無ければ _lost にする (プログラムは終了コード 1 で終わる)。
    /// </summary>
    private bool DeviceAlive()
    {
        if (_lost) return false;
        // 起動時に VER? の応答があればそれで、無ければ選択チャネルの読み出し (S10) で確かめる
        bool byVersion = _version.Length > 0;
        DevWrite(byVersion ? "VER?" : "S10");
        for (int i = 0; i < ProbeLines; i++)
        {
            string rt = DevRead();
            if (rt.Length == 0) break;
            if (byVersion ? rt == _version : Rx(rt, @"^R[0-9A-F]{4}$") != null) return true;
        }
        if (!_dev.IsClosed) _lost = true;
        _unconfirmed = true;
        return false;
    }

    /// <summary>
    /// 設定や移動のコマンドには装置の応答が無いので、送りっぱなしのときは装置の生死を確かめる。
    /// 確かめられなければ false (理由は _error)。
    /// </summary>
    private bool ConfirmDevice()
    {
        if (!_unconfirmed) return true;
        if (!_lost && !_dev.IsClosed)
        {
            Sleep(WaitMemwrite);
            if (DeviceAlive()) return true;
        }
        _error = DeviceError();
        return false;
    }

    /// <summary>STARS へ送信。termTo があれば "termTo cmd" の形 (stars.pm の Send)。</summary>
    private void StarsSend(string cmd, string? termTo = null)
    {
        string line = string.IsNullOrEmpty(termTo) ? cmd : $"{termTo} {cmd}";
        _tak!.SendLine(line);
        if (_debug) Console.WriteLine($"STARS SND: {line}");
    }

    /// <summary>モータ宛のイベントを System へ送る。</summary>
    private void SendMotorEvent(int mn, string ev, string to = "System")
    {
        StarsSend($"{_nodeName}.{Num2Name(mn)}>{to} {ev}");
    }

    private static void Sleep(int ms)
    {
        if (ms >= 1) Thread.Sleep(ms);
    }

    // ---- Perl の数値まわり ----
    private static readonly Regex NumPrefix = new(@"^\s*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)", RegexOptions.Compiled);

    /// <summary>Perl の `$s + 0` に相当する数値化 (数字で始まらなければ 0)。</summary>
    private static double PNum(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        var m = NumPrefix.Match(s);
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    private static long PInt(string? s) => (long)PNum(s);

    /// <summary>数値の文字列化 (Perl の既定の出力に近い形)。</summary>
    private static string Fmt(double d) => d.ToString("G15", CultureInfo.InvariantCulture);

    /// <summary>Perl の hex(): 先頭の 16進文字列を数値に (不正なら 0)。</summary>
    private static long Hex(string? s)
    {
        if (string.IsNullOrEmpty(s)) return 0;
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        int n = 0;
        while (n < s.Length && Uri.IsHexDigit(s[n])) n++;
        if (n == 0) return 0;
        return long.Parse(s[..n], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }

    private static string PlusSigned(long v) => v >= 0 ? "+" + v.ToString(CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture);

    /// <summary>04X の位置などの整数文字列から先頭の + と 0 を取る (符号必須の方)。</summary>
    private static string CleanNumSigned(string x)
    {
        x = Regex.Replace(x, @"^(\+|\-)0+([^0]\S*)$", "$1$2");
        x = Regex.Replace(x, @"^\+", "");
        x = Regex.Replace(x, @"^0+$", "0");
        return x;
    }

    /// <summary>同上。符号は省略可 ([\+|\-]? の方。'|' も許す Perl 版の正規表現をそのまま)。</summary>
    private static string CleanNum(string x)
    {
        x = Regex.Replace(x, @"^([\+|\-]?)0+([^0]\S*)$", "$1$2");
        x = Regex.Replace(x, @"^\+", "");
        x = Regex.Replace(x, @"^0+$", "0");
        return x;
    }

    private static readonly string[] ChLetter = ["A", "B", "C", "D"];

    /// <summary>A/B/C/D (大小文字不問) → 0..3、それ以外は -1。</summary>
    private static int ChIdx(string? ch) => ch?.ToUpperInvariant() switch
    {
        "A" => 0, "B" => 1, "C" => 2, "D" => 3, _ => -1,
    };

    private static bool BadMotor(int mn) => mn < 0 || mn > 15;

    // ------------------------------------------------------------------
    // モータ名 <-> 番号
    // ------------------------------------------------------------------
    private int Name2Num(string name)
    {
        if (_motorNo.TryGetValue(name, out int n)) return n;
        _error = "Bad motor name.";
        return -1;
    }

    private string Num2Name(int n)
    {
        if (n >= 0 && n <= 15) return _motorName[n];
        _error = "Bad motor number.";
        return "";
    }

    /// <summary>to が "ノード名.モータ名" ならモータ名を返す。違えば null。</summary>
    private string? CheckMotorName(string to)
    {
        string prefix = _nodeName + ".";
        if (!to.StartsWith(prefix, StringComparison.Ordinal)) return null;
        string name = to[prefix.Length..];
        return _motorNo.ContainsKey(name) ? name : null;
    }

    // ------------------------------------------------------------------
    // 速度・加速レート表
    // ------------------------------------------------------------------
    private static readonly int[] Speed =
    [
        5, 10, 25, 50, 75, 100, 150, 200, 250, 300,
        350, 400, 450, 500, 550, 600, 650, 700, 750, 800,
        900, 1000, 1100, 1200, 1300, 1400, 1500, 1600, 1700, 1800,
        1900, 2000, 2100, 2200, 2300, 2400, 2500, 2600, 2700, 2800,
        2900, 3000, 3100, 3200, 3300, 3400, 3500, 3600, 3700, 3800,
        3900, 4000, 4100, 4200, 4300, 4400, 4500, 4600, 4700, 4800,
        4900, 5000, 5100, 5200, 5300, 5400, 5500, 5600, 5700, 5800,
        5900, 6000, 6100, 6200, 6300, 6400, 6500, 6600, 6700, 6800,
        6900, 7000, 7100, 7200, 7300, 7400, 7500, 7600, 7700, 7800,
        7900, 8000, 8200, 8400, 8600, 8800, 9000, 9200, 9400, 9600,
        9800, 10000, 10200, 10400, 10600, 10800, 11010, 11210, 11410, 11600,
        11800, 11990, 12200, 12400, 12600, 12790, 12990, 13200, 13400, 13620,
        13810, 14000, 14200, 14400, 14620, 14830, 15010, 15200, 15390, 15580,
        15770, 15970, 16180, 16400, 16610, 16830, 17060, 17240, 17420, 17600,
        17800, 17990, 18180, 18380, 18660, 18940, 19230, 19530, 19840, 20160,
        20500, 20830, 21190, 12550, 21930, 22320, 22730, 23150, 23590, 24040,   // 12550 は Perl 版のまま
        24510, 25000, 25510, 26040, 26600, 27170, 27620, 28090, 28570, 29070,
        29590, 30120, 30680, 31250, 31850, 32470, 33110, 33780, 34480, 35210,
        35970, 36500, 37040, 37600, 38170, 38760, 39370, 40000,
    ];

    private static readonly double[] Rate = [1000, 800, 600, 500, 400, 300, 200, 150, 125, 100, 75, 50, 30, 20, 15, 10, 7.5, 5, 3];

    private static readonly double[] RateX =
    [
        1000,
        910, 820, 750, 680, 620, 560, 510, 470, 430, 390, 360, 330, 300, 270, 240, 220, 200, 180, 160, 150, 130, 120, 110, 100,
        91, 82, 75, 68, 62, 56, 51, 47, 43, 39, 36, 33, 30, 27, 24, 22, 20, 18, 16, 15, 13, 12, 11, 10,
        9.1, 8.2, 7.5, 6.8, 6.2, 5.6, 5.1, 4.7, 4.3, 3.9, 3.6, 3.3, 3.0, 2.7, 2.4, 2.2, 2.0, 1.8, 1.6, 1.5, 1.3, 1.2, 1.1, 1.0,
        0.91, 0.82, 0.75, 0.68, 0.62, 0.56, 0.51, 0.47, 0.43, 0.39, 0.36, 0.33, 0.30, 0.27, 0.24, 0.22, 0.20, 0.18, 0.16, 0.15, 0.13, 0.12, 0.11, 0.10,
        0.091, 0.082, 0.075, 0.068, 0.062, 0.056, 0.051, 0.047, 0.043, 0.039, 0.036, 0.033, 0.030, 0.027, 0.024, 0.022, 0.020, 0.018, 0.016,
    ];

    // ------------------------------------------------------------------
    // help (旧 get_help_list / set_help_list / add_help_listX)
    // ------------------------------------------------------------------
    private readonly Dictionary<string, string> _helpCntrl = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _helpMotor = new(StringComparer.Ordinal);

    private void SetHelpList() => ParseHelp(HelpData.Base, false);

    private void AddHelpListX()
    {
        _helpMotor.Remove("GetSpeedList");
        _helpCntrl.Remove("GetSpeedList");
        ParseHelp(HelpData.X, true);
    }

    /// <summary>
    /// "Usage: xxx" / "Target: Controller, Motor" の並びを読んで help 表を作る。
    /// 注釈行(#...)は直前の項目の説明に混ざる (Perl 版と同じ)。
    /// </summary>
    private void ParseHelp(string text, bool isX)
    {
        string title = "";
        string buf = "";
        string target = "";

        void Store()
        {
            string b = buf.Replace("\r", "").Replace("\n", "\\n");
            if (target.Contains("Motor", StringComparison.Ordinal)) _helpMotor[title] = b;
            if (target.Contains("Controller", StringComparison.Ordinal)) _helpCntrl[title] = b;
        }

        var lines = text.Split('\n').ToList();
        if (isX)
        {
            // split(/\n/, $data) は末尾の空要素を捨てる
            while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        }
        else if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);   // 最後の "\n" の後ろ
        }

        foreach (string raw in lines)
        {
            string line = raw + "\n";
            var m = Regex.Match(line, @"^(?:Usage|Event): (\w+)( |$)");
            if (m.Success)
            {
                if (title.Length > 0)
                {
                    Store();
                    buf = "";
                }
                title = m.Groups[1].Value;
            }
            var t = Regex.Match(line, @"Target: (.+)");
            if (t.Success)
            {
                target = t.Groups[1].Value.TrimEnd('\r', '\n');
                continue;
            }
            buf += line;
        }
        Store();
    }

    private string GetHelpList(string target, string? cmd)
    {
        var table = target == "Cntrl" ? _helpCntrl : _helpMotor;
        if (string.IsNullOrEmpty(cmd))
            return string.Join(" ", table.Keys.Append("getversion").Distinct().OrderBy(k => k, StringComparer.Ordinal));
        if (cmd.Equals("getversion", StringComparison.OrdinalIgnoreCase)) return "Return this program version.";
        if (!table.TryGetValue(cmd, out var h))
        {
            _error = $"Command \"{cmd}\" not found.";
            return "";
        }
        return h;
    }

    // ------------------------------------------------------------------
    // 終了
    // ------------------------------------------------------------------
    public void Dispose()
    {
        _tak?.Dispose();
        _dev?.Dispose();
        _signal.Dispose();
    }
}

using Lib_STARS;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ErxcClient;

/// <summary>
/// 旧 erxc (Perl) の C# 移植。ツジ電子 ER4C / ER2C エンコーダカウンタを NPort(TCP) 経由で制御し、
/// STARS ノード &lt;ノード名&gt;.&lt;チャンネル名&gt; として公開する。
/// </summary>
internal sealed class ErxcApp : IDisposable
{
    private const int IntervalMs = 500;     // $::Interval_Time
    private const string Letters = "ABCD";

    private readonly string _nodeName;
    private readonly ErxcConfig _cfg;
    private readonly bool _debug;
    private readonly string _getCmd;
    private readonly int _getLen;
    private readonly Regex _getRe;

    private const int MaxBusyFail = 3;
    private const string OffsetSuffix = ".Offset";
    private const string CalcSuffix = ".Calc";
    private const string FactorSuffix = ".Factor";
    private const string AverageSuffix = ".Average";
    private const int MaxAverage = 10000;
    private readonly bool[] _isBusy = new bool[4];
    private readonly int[] _busyFail = new int[4];
    private string _error = "";

    private TcpSerialClient? _enc;
    private StarsClient? _tak;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _stop;

    public ErxcApp(string nodeName, ErxcConfig cfg, bool debug)
    {
        _nodeName = nodeName;
        _cfg = cfg;
        _debug = debug;
        // 2014-05-16: 10 桁データ対応 ('L' なら S3 / 10 桁、それ以外は S2 / 7 桁)
        (_getCmd, _getLen) = cfg.LongData ? ("S3", 10) : ("S2", 7);
        _getRe = new Regex($@"R[ABCD]([+\-]\d{{{_getLen}}})");
    }

    public void RequestStop() { _stop = true; _signal.Set(); }

    private static string Now() => $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss.fff}] ";

    // ------------------------------------------------------------------
    // 起動・メインループ
    // ------------------------------------------------------------------
    public int Run()
    {
        _enc = TcpSerialClient.Open(_cfg.DeviceIpAddr, _cfg.DevicePort);
        if (_enc == null) throw new ErxcException("Could not connect Encoder");
        _enc.RcvTimeout = _cfg.DeviceTimeout;

        if (_debug) Console.WriteLine($"### Connecting to {_cfg.Server} as {_nodeName}.###");
        _tak = StarsClient.Connect(_nodeName, _cfg.Server, _cfg.StarsPort, _cfg.KeyFile, _signal);
        if (_tak == null) throw new ErxcException("Could not connect Stars server");

        long next = Environment.TickCount64 + IntervalMs;
        while (!_stop)
        {
            _signal.WaitOne(10);

            bool alive = _tak.Pump((from, to, mess) =>
            {
                try { Handler(from, to, mess); }
                catch (Exception ex) { Console.Error.WriteLine($"{Now()}handler error: {ex}"); }
            });
            if (!alive)
            {
                Console.Error.WriteLine("STARS connection closed.");
                return 1;
            }
            if (_enc.IsClosed)
            {
                Console.Error.WriteLine("Device connection closed.");
                return 1;
            }

            if (Environment.TickCount64 >= next)
            {
                try { Interval(); }
                catch (Exception ex) { Console.Error.WriteLine($"{Now()}interval error: {ex}"); }
                next = Environment.TickCount64 + IntervalMs;
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------
    // STARS からのコマンド
    // ------------------------------------------------------------------
    private void Send(string s)
    {
        _tak!.Send(s);
        if (_debug) Console.WriteLine($"STARS SND: {s}");
    }

    private int ChIndex(string cname)
    {
        string prefix = _nodeName + ".";
        if (cname.StartsWith(prefix, StringComparison.Ordinal)) cname = cname[prefix.Length..];
        return _cfg.Channels.FindIndex(c => c.Name == cname);
    }

    private static readonly Dictionary<string, string> CommandNames = new[]
    {
        "hello", "help", "listnodes", "getversion",
        "GetValue", "GetRawValue", "SetValue", "Preset", "SetHPMode", "GetHPMode",
        "ScanHome", "StopScan", "IsBusy", "SetOffset", "GetOffset",
    }.ToDictionary(c => c, StringComparer.OrdinalIgnoreCase);

    /// <summary>先頭のコマンド名を正規の綴り (GetValue など) にそろえる。未知の語はそのまま。</summary>
    private static string CanonCommand(string mess)
    {
        int sp = mess.IndexOfAny(new[] { ' ', '	' });
        string head = sp < 0 ? mess : mess[..sp];
        return CommandNames.TryGetValue(head, out var canon) ? canon + (sp < 0 ? "" : mess[sp..]) : mess;
    }

    private bool IsSubNode(string to) =>
        ChIndex(to) >= 0 || new[] { OffsetSuffix, FactorSuffix, AverageSuffix, CalcSuffix }
            .Any(s => to.EndsWith(s, StringComparison.Ordinal) && ChIndex(to[..^s.Length]) >= 0);

    private void Handler(string from, string to, string origMess)
    {
        // コマンド名は大文字小文字を区別しない。返答には受け取った文字列をそのまま使う
        string mess = CanonCommand(origMess);
        if (_debug) Console.WriteLine($"STARS RCV: {from}>{to} {origMess}");

        string? rt;
        int ch;
        _error = "";
        // サブノード (<node>.<ch>、.Offset など) の getversion。ノード本体はファームウェア版数も返す
        if (mess.Equals("getversion", StringComparison.OrdinalIgnoreCase) && IsSubNode(to))
        {
            Send($"{to}>{from} @{origMess} {Program.Version}");
            return;
        }
        if (to == _nodeName)
        {
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion listnodes";
            else if (mess == "listnodes") rt = string.Join(' ', _cfg.Channels.Select(c => c.Name));
            else if (mess == "getversion") rt = GetVersion() is { } v ? $"{Program.Version}, {v}" : null;
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else if ((ch = ChIndex(to)) >= 0)
        {
            Match m;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion GetValue GetRawValue Preset SetHPMode GetHPMode ScanHome StopScan IsBusy SetOffset GetOffset";
            else if (mess == "GetValue") rt = GetValue(ch, false);
            else if (mess == "GetRawValue") rt = GetValue(ch, true);
            else if ((m = Regex.Match(mess, @"^Preset ([+\-]?\d+)\s*$")).Success) rt = Preset(ch, m.Groups[1].Value);
            else if ((m = Regex.Match(mess, @"^SetOffset (\S+)\s*$")).Success) rt = SetOffset(ch, m.Groups[1].Value, false);
            else if (mess == "GetOffset") rt = _cfg.Channels[ch].OffsetText;
            else if ((m = Regex.Match(mess, @"^SetHPMode ([01UuDd])")).Success) rt = SetHPMode(ch, m.Groups[1].Value);
            else if (mess == "ScanHome") rt = ScanHome(ch);
            else if (mess == "StopScan") rt = StopScan(ch);
            else if (mess == "IsBusy") rt = IsBusy(ch);
            else if (mess == "GetHPMode") rt = GetHPMode(ch);
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else if (to.EndsWith(OffsetSuffix, StringComparison.Ordinal)
                 && (ch = ChIndex(to[..^OffsetSuffix.Length])) >= 0)
        {
            // <node>.<ch>.Offset: オフセット値の読み書き用サブノード
            Match m;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion GetValue SetValue";
            else if (mess == "GetValue") rt = _cfg.Channels[ch].OffsetText;
            else if ((m = Regex.Match(mess, @"^SetValue (\S+)\s*$")).Success) rt = SetOffset(ch, m.Groups[1].Value, true);
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else if (to.EndsWith(FactorSuffix, StringComparison.Ordinal)
                 && (ch = ChIndex(to[..^FactorSuffix.Length])) >= 0)
        {
            // <node>.<ch>.Factor: 係数の読み書き用サブノード (式も可)
            Match m;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion GetValue SetValue";
            else if (mess == "GetValue") rt = _cfg.Channels[ch].FactorText;
            else if ((m = Regex.Match(mess, @"^SetValue (.+?)\s*$")).Success) rt = SetFactor(ch, m.Groups[1].Value);
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else if (to.EndsWith(AverageSuffix, StringComparison.Ordinal)
                 && (ch = ChIndex(to[..^AverageSuffix.Length])) >= 0)
        {
            // <node>.<ch>.Average: GetValue の平均回数の読み書き用サブノード
            Match m;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion GetValue SetValue";
            else if (mess == "GetValue") rt = _cfg.Channels[ch].Average.ToString(CultureInfo.InvariantCulture);
            else if ((m = Regex.Match(mess, @"^SetValue (\d+)\s*$")).Success) rt = SetAverage(ch, m.Groups[1].Value);
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else if (to.EndsWith(CalcSuffix, StringComparison.Ordinal)
                 && (ch = ChIndex(to[..^CalcSuffix.Length])) >= 0)
        {
            // <node>.<ch>.Calc: GetValue の変換式の読み書き用サブノード
            Match m;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = "help hello getversion GetValue SetValue";
            else if (mess == "GetValue") rt = _cfg.Channels[ch].CalcText;
            else if ((m = Regex.Match(mess, @"^SetValue (.+?)\s*$")).Success) rt = SetCalc(ch, m.Groups[1].Value);
            else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
            else { _error = "Bad command or parameter."; rt = null; }
        }
        else
        {
            string name = to.StartsWith(_nodeName + ".", StringComparison.Ordinal) ? to[(_nodeName.Length + 1)..] : to;
            Send($"{_nodeName}>{from} @{origMess} Er: {name} is down.");
            return;
        }

        if (string.IsNullOrEmpty(rt) && _error.Length == 0) _error = "Bad command or parameter.";
        if (string.IsNullOrEmpty(rt)) Send($"{to}>{from} @{origMess} Er: {_error}");
        else Send($"{to}>{from} @{origMess} {rt}");
    }

    /// <summary>周期処理: スキャン中のチャンネルが終わったら _ChangedIsBusy 0 を送る。</summary>
    private void Interval()
    {
        for (int ch = 0; ch < _cfg.Channels.Count; ch++)
        {
            if (!_isBusy[ch]) continue;
            string? rt = IsBusy(ch);
            if (rt == "1") { _busyFail[ch] = 0; continue; }
            // 問い合わせ失敗は「不明」。連続 MaxBusyFail 回失敗するまでは停止と判定しない
            if (string.IsNullOrEmpty(rt) && ++_busyFail[ch] < MaxBusyFail) continue;
            _busyFail[ch] = 0;
            Send($"{_nodeName}.{_cfg.Channels[ch].Name}>System _ChangedIsBusy 0");
            _isBusy[ch] = false;
        }
    }

    // ------------------------------------------------------------------
    // 装置とのやり取り
    // ------------------------------------------------------------------
    /// <summary>コマンドを送って 1 行(CRLF まで)の応答を読む。失敗なら null。</summary>
    private string? Wtrd(string cmd)
    {
        _enc!.Drain();      // 前回タイムアウト後に遅れて届いた応答を捨てる(応答の取り違え防止)
        if (_debug) Console.Write($"WT: {cmd}");
        _enc.Out(cmd);
        if (_debug) Console.Write("RD: ");
        string rt = _enc.In("\r\n");
        if (rt.Length == 0)
        {
            if (_debug) Console.WriteLine("Device error.");
            _error = "Device error.";
            return null;
        }
        if (_debug) Console.WriteLine(rt);
        return rt;
    }

    /// <summary>応答を待たないコマンドを送る。</summary>
    private void Write(string cmd)
    {
        if (_debug) Console.Write($"WT: {cmd}");
        _enc!.Out(cmd);
    }

    private string? BadFormat(string rt)
    {
        if (_debug) Console.WriteLine($"Device returned bad format.: {rt}");
        _error = "Device returned bad format.";
        return null;
    }

    private string? GetVersion()
    {
        string? fw = Wtrd("VER?\r\n");
        if (fw == null) return null;
        string? hw = Wtrd("VERH?\r\n");
        if (hw == null) return null;
        return $"Firmware: {fw}, Hardware: {hw}".Replace("\r", "").Replace("\n", "");
    }

    private string? GetValue(int ch, bool raw)
    {
        var spec = _cfg.Channels[ch];
        string cmd = $"{_getCmd}{ch * 2}\r\n";
        long total = 0;
        for (int i = 0; i < spec.Average; i++)
        {
            string? rt = Wtrd(cmd);
            if (rt == null) return null;
            var m = _getRe.Match(rt);
            if (!m.Success) return BadFormat(rt);
            total += long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        }
        long v = total / spec.Average;     // Perl の int(): 0 方向へ切り捨て (C# の整数除算と同じ)

        if (raw) return v.ToString(CultureInfo.InvariantCulture);

        double y = spec.Calc.Eval(v, spec.Factor, spec.Offset);
        if (double.IsNaN(y) || double.IsInfinity(y))
        {
            _error = "Calculation error.";
            return null;
        }
        return Formatter.Format(spec.Format, y);
    }

    private static readonly Regex OffsetRe = new(@"^[+\-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+\-]?\d+)?$");

    /// <summary>オフセットを設定する (SetOffset / &lt;ch&gt;.Offset の SetValue 共通)。save なら erxc.json にも書く。</summary>
    private string? SetOffset(int ch, string text, bool save)
    {
        if (!OffsetRe.IsMatch(text)
            || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double off)
            || !double.IsFinite(off))
        {
            _error = "Bad command or parameter.";
            return null;
        }
        var c = _cfg.Channels[ch];
        string norm = off.ToString("G15", CultureInfo.InvariantCulture);
        if (save)
        {
            // 設定ファイルへ先に書く。失敗したら値は変えない
            try { _cfg.SaveItem("Offset", c.Name, norm); }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"{Now()}config write error: {ex.Message}");
                _error = "Could not write config file.";
                return null;
            }
        }
        c.Offset = off;
        c.OffsetText = norm;
        return "Ok:";
    }

    /// <summary>係数を設定し erxc.json にも書く。数値または 0.002/3600 のような式。</summary>
    private string? SetFactor(int ch, string text)
    {
        double f;
        try { f = Expr.Parse(text).Eval(); }
        catch (ErxcException) { f = double.NaN; }
        if (!double.IsFinite(f))
        {
            _error = "Bad command or parameter.";
            return null;
        }
        var c = _cfg.Channels[ch];
        try { _cfg.SaveItem("Factor", c.Name, text); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{Now()}config write error: {ex.Message}");
            _error = "Could not write config file.";
            return null;
        }
        c.Factor = f;
        c.FactorText = text;
        return "Ok:";
    }

    /// <summary>平均回数 (1〜MaxAverage の整数) を設定し erxc.json にも書く。</summary>
    private string? SetAverage(int ch, string text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) || n < 1 || n > MaxAverage)
        {
            _error = "Out of range.";
            return null;
        }
        var c = _cfg.Channels[ch];
        string norm = n.ToString(CultureInfo.InvariantCulture);
        try { _cfg.SaveItem("Average", c.Name, norm); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{Now()}config write error: {ex.Message}");
            _error = "Could not write config file.";
            return null;
        }
        c.Average = n;
        return "Ok:";
    }

    /// <summary>
    /// 変換式を設定し erxc.json にも書く。INPUT FACTOR OFFSET・数字・指数表記 (1e-3)・演算子 (+ - * /)・括弧・空白以外の文字があればエラー。
    /// </summary>
    private string? SetCalc(int ch, string text)
    {
        string rest = text.Replace("INPUT", "").Replace("FACTOR", "").Replace("OFFSET", "");
        Expr? expr = null;
        if (rest.All(ch2 => ch2 is >= '0' and <= '9' or '.' or 'e' or 'E' or '+' or '-' or '*' or '/' or '(' or ')' or ' ' or '\t'))
        {
            try { expr = Expr.Parse(text, "INPUT", "FACTOR", "OFFSET"); }
            catch (ErxcException) { }
        }
        if (expr == null)
        {
            _error = "Bad expression.";
            return null;
        }
        var c = _cfg.Channels[ch];
        try { _cfg.SaveItem("Calc", c.Name, text); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"{Now()}config write error: {ex.Message}");
            _error = "Could not write config file.";
            return null;
        }
        c.Calc = expr;
        c.CalcText = text;
        return "Ok:";
    }

    private string? Preset(int ch, string text)
    {
        double val = PerlNum(text);
        if (val > 8388607 || val < -8388607)
        {
            _error = "Out of range.";
            return null;
        }
        long n = (long)val;
        // sprintf("S%s%+08d")
        string num = (n < 0 ? "-" : "+") + Math.Abs(n).ToString("D7", CultureInfo.InvariantCulture);
        Write($"S{Letters[ch]}{num}\r\n");
        return "Ok:";
    }

    private string? SetHPMode(int ch, string val)
    {
        char dir = val.Equals("U", StringComparison.OrdinalIgnoreCase) || val == "1" ? 'U' : 'D';
        Write($"ZT{Letters[ch]}{dir}\r\n");
        return "Ok:";
    }

    private string? ScanHome(int ch)
    {
        Write($"ZC{Letters[ch]}\r\n");
        if (!_isBusy[ch])
        {
            Send($"{_nodeName}.{_cfg.Channels[ch].Name}>System _ChangedIsBusy 1");
            _isBusy[ch] = true;
        }
        return "Ok:";
    }

    private string? StopScan(int ch)
    {
        Write($"ZN{Letters[ch]}\r\n");
        return "Ok:";
    }

    private string? IsBusy(int ch)
    {
        string? rt = Wtrd($"ZS{Letters[ch]}\r\n");
        if (rt == null) return null;
        var m = Regex.Match(rt, @"Z[ABCD]([CN])[UD]");
        if (!m.Success) return BadFormat(rt);
        return m.Groups[1].Value == "C" ? "1" : "0";
    }

    private string? GetHPMode(int ch)
    {
        string? rt = Wtrd($"ZS{Letters[ch]}\r\n");
        if (rt == null) return null;
        var m = Regex.Match(rt, @"Z[ABCD][CN]([UD])");
        if (!m.Success) return BadFormat(rt);
        return m.Groups[1].Value == "U" ? "1" : "0";
    }

    /// <summary>Perl の数値化: 先頭の数値部分だけ読み、無ければ 0。</summary>
    private static double PerlNum(string s)
    {
        var m = Regex.Match(s, @"^[+\-]?(\d+\.?\d*|\.\d+)");
        return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    public void Dispose()
    {
        _tak?.Dispose();
        _enc?.Dispose();
    }
}

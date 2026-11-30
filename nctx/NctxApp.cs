using Lib_STARS;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace NctxClient;

/// <summary>
/// 旧 nctx (Perl) の C# 移植。NCT08 / CTxx カウンタを STARS ノードとして公開する。
/// このファイルは状態・登録・初期化・メインループ。
/// コマンド処理は NctxApp.Handler.cs、装置とのやり取りは NctxApp.Device.cs。
/// </summary>
internal sealed partial class NctxApp : IDisposable
{

    // Perl 版の定数。タイムアウトの単位は秒 (Perl 版は ms の名前のまま秒として使っていた)。
    private const double TimeoutDefault = 0.04;     // WAIT_MEMWRITE_DEFAULT/1000
    private const double TimeoutGetValue = 20;      // WAIT_MEMWRITE_GETVALUE
    private const double TimeoutAct = 100;          // WAIT_MEMWRITE_ACT
    private const double WaitResetSec = 60;         // WAIT_RESET (CLGSAL 後にコマンドを止める時間)
    private const double DeviceTimeout = 1;         // nportserv.pm RCVTIMEOUT
    public const int IntervalWatchMs = 100;         // INTERVAL_WATCH

    /// <summary>1 台のコントローラ (Perl 版の %NCT08xxx{nodeno} 群)。</summary>
    private sealed class Ctl
    {
        public int No;
        public string Name = "";
        public TcpSerialClient Dev = null!;
        public string DevType = "";           // NCT08-01 / CT16-xxx ...
        public double DevVersion;
        public int NumCounters = 8;           // カウンタ数 (タイマは別に 1 つ)
        public char ReadFmt = 'D';            // D: RDAL?  X: RDALH?
        public bool HardwareVersionFlag;
        public string BusyState = "";         // "", "0", "1"
        public string[] CounterName = [];     // フルネーム "<tag>.<name>" (タイマ含む)
        public string?[] Currents = [];
        public string?[] Overflows = [];
        public bool Waiting;                  // CLGSAL 後のロック中
        public long WaitStart;
    }

    private readonly string _nodeName;
    private readonly NctxConfig _cfg;
    private readonly bool _debug;
    private readonly bool _rawEnable;

    private bool _isIntervalEnable = true;
    private int _bufInterval;
    private bool _counterResetFlg;
    private string _error = "";
    private int _registered;

    private readonly List<int> _seq = new();                                                    // コントローラ番号(登録順)
    private readonly Dictionary<int, Ctl> _ctl = new();
    private readonly Dictionary<string, int> _ctlNumber = new(StringComparer.Ordinal);          // ノード名 → 番号
    private readonly Dictionary<string, List<string>> _counterSeqName = new(StringComparer.Ordinal);   // タグ → カウンタ名
    private readonly Dictionary<string, (int nodeno, int cno, int cseqno)> _counterNumber = new(StringComparer.Ordinal);

    private StarsClient? _tak;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _stop;

    public NctxApp(string nodeName, NctxConfig cfg, bool debug)
    {
        _nodeName = nodeName;
        _cfg = cfg;
        _debug = debug;
        _rawEnable = cfg.RawEnable;
    }

    public void RequestStop() { _stop = true; _signal.Set(); }

    private bool OverflowValueSet => _cfg.OverflowValue.Length > 0 && _cfg.OverflowValue != "0";

    // ------------------------------------------------------------------
    // 起動
    // ------------------------------------------------------------------
    public int Run()
    {
        // 登録 (config.pl が NCT08Register を呼ぶ部分)
        foreach (var r in _cfg.Registers) Register(r);

        if (_debug)
        {
            Console.WriteLine("### Started with debug mode.###");
            Console.WriteLine("### Option values here.###");
            if (_cfg.Flushdata > 0) Console.WriteLine($"Send _ChangedValue Event in {_cfg.Flushdata}(ms) while busy.");
            else Console.WriteLine("Stop sending _ChangedValue Event while busy.");
        }

        SetHelpList();

        if (_debug) Console.WriteLine($"### Connecting to {_cfg.Server} as {_nodeName}.###");
        _tak = StarsClient.Connect(_nodeName, _cfg.Server, _cfg.StarsPort, _cfg.KeyFile, _signal);
        if (_tak == null) throw new NctxException("Could not connect Stars server");

        Init();
        return MainLoop();
    }

    private int MainLoop()
    {
        long nextInterval = Environment.TickCount64 + IntervalWatchMs;
        while (!_stop)
        {
            _signal.WaitOne(10);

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

            // 装置から勝手に来たデータ (interval_DETECT)
            try { Detect(); }
            catch (Exception ex) { Console.Error.WriteLine($"detect error: {ex}"); }

            foreach (var c in _ctl.Values)
                if (c.Dev.IsClosed)
                {
                    Console.Error.WriteLine($"Device connection closed: {c.Name}");
                    return 1;
                }

            if (Environment.TickCount64 >= nextInterval)
            {
                try { Interval(); }
                catch (Exception ex) { Console.Error.WriteLine($"interval error: {ex}"); }
                nextInterval = Environment.TickCount64 + IntervalWatchMs;
            }
        }
        return 0;
    }

    private void Send(string line)
    {
        _tak!.SendLine(line);
        if (_debug) Console.WriteLine($"STARS SND: {line}");
    }

    // ------------------------------------------------------------------
    // 機種判定
    // ------------------------------------------------------------------
    private static int DevTypeNo(Ctl c)
    {
        return c.DevType switch
        {
            "NCT08-01" => 1,
            "NCT08-02" => 2,
            "NCT08-01A" => 2,
            "NCT08-01B" => 3,
            _ => Regex.IsMatch(c.DevType, @"^(CT\d+\S+|[ND]CT\d+-01F\S*)$") ? 4 : 0,
        };
    }

    /// <summary>(N,D)CT08-64-01F の取扱説明書の機種。</summary>
    private static bool Is01F(Ctl c) => c.DevType.Contains("-01F", StringComparison.Ordinal);

    private static bool ReadFmtX(Ctl c) => char.ToUpperInvariant(c.ReadFmt) == 'X';

    /// <summary>VER? の応答から機種名とカウンタ数を決める (CheckCounterInfo)。</summary>
    private static void CheckCounterInfo(Ctl c, string verstr)
    {
        c.NumCounters = 8;
        Match m;
        if ((m = Regex.Match(verstr, @"(NCT08-02)")).Success) c.DevType = m.Groups[1].Value;
        else if ((m = Regex.Match(verstr, @"(NCT08-01B)")).Success) c.DevType = m.Groups[1].Value;
        else if ((m = Regex.Match(verstr, @"(NCT08-01A)")).Success) c.DevType = m.Groups[1].Value;
        // NIM 型の NCT08-01F と卓上型の DCT。CT で始まらないが、CTxx-01F と同じ機種
        else if ((m = Regex.Match(verstr, @"\s([ND]CT(08|16|32|48|64)-01F\S*)")).Success)
        {
            c.DevType = m.Groups[1].Value;
            c.NumCounters = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        }
        else if ((m = Regex.Match(verstr, @"\s(CT)(08|8|16|32)(-ER\S+)")).Success)
        {
            c.DevType = $"{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}";
            c.NumCounters = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) * 2;
        }
        else if ((m = Regex.Match(verstr, @"\s(CT)(08|8|16|32|48|64)(\S+)")).Success)
        {
            c.DevType = $"{m.Groups[1].Value}{m.Groups[2].Value}{m.Groups[3].Value}";
            c.NumCounters = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        }
        else c.DevType = "NCT08-01";
    }

    // ------------------------------------------------------------------
    // コントローラ登録 (NCT08Register)
    // ------------------------------------------------------------------
    private void Register(RegisterSpec spec)
    {
        _registered++;

        string server = spec.Host;
        int port = spec.Port;
        string nodename = spec.NodeName, counternodetag = spec.CounterTag;
        if (nodename.Length == 0) nodename = _nodeName;
        else if (!(nodename == _nodeName || nodename.StartsWith(_nodeName + ".", StringComparison.Ordinal)))
            throw new NctxException($"Start nodename with {_nodeName}[{nodename}].");
        if (counternodetag.Length == 0) counternodetag = nodename;
        else if (!(counternodetag == _nodeName || counternodetag.StartsWith(_nodeName + ".", StringComparison.Ordinal)))
            throw new NctxException($"Start counternodetag with {_nodeName}[{counternodetag}].");

        int nodeno;
        if (spec.NodeNo == null)
        {
            // 既存の番号が 0,1,2.. と連続していなければ自動採番できない
            for (int i = 0; i < _ctl.Count; i++)
                if (!_ctl.ContainsKey(i)) throw new NctxException("Specify number for controller.");
            nodeno = _ctl.Count;
        }
        else nodeno = spec.NodeNo.Value;

        if (_ctlNumber.ContainsKey(nodename)) throw new NctxException($"Duplicate nodename[{nodename}].");
        if (_ctl.ContainsKey(nodeno)) throw new NctxException($"Duplicate controller number[{nodeno}].");
        if (_counterNumber.ContainsKey(nodename)) throw new NctxException($"Duplicate nodename[{nodename}].");

        if (_debug) Console.WriteLine("### Nodenames here.###");

        var c = new Ctl { No = nodeno, Name = nodename };
        _ctlNumber[nodename] = nodeno;
        _ctl[nodeno] = c;
        _seq.Add(nodeno);
        if (_debug) Console.WriteLine($"Controller-{nodeno} named {nodename}");

        // 装置に接続
        if (_debug) Console.WriteLine($"### Connecting to NCT08({server} / {port}).###");
        c.Dev = TcpSerialClient.Open(server, port) ?? throw new NctxException($"Failed to connect {server}/{port}");
        c.Dev.RcvTimeout = DeviceTimeout;

        string ver = Act(c, "VER?");
        if (ver.Length == 0) throw new NctxException(_error.Length > 0 ? _error : "No reply from device (VER?).");
        if (_debug) Console.WriteLine($"### {_nodeName} Firmware Version: {ver} ###");

        CheckCounterInfo(c, ver);

        // カウンタ名: コントローラ別 → 共通 → 既定(C00.. TMR)
        string[] names;
        if (spec.ChName.Length > 0) names = spec.ChName;
        else if (_cfg.ChName.Length > 0) names = _cfg.ChName;
        else
        {
            var l = new List<string>();
            for (int i = 0; i < c.NumCounters; i++) l.Add($"C{i:00}");
            l.Add("TMR");
            names = l.ToArray();
        }
        if ((names.Length - 1) % 8 != 0)
        {
            if (_debug) Console.WriteLine(string.Join(" ", names));
            throw new NctxException($"Invalid number of ChName[{names.Length - 1}]");
        }

        c.CounterName = new string[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            string name = $"{counternodetag}.{names[i]}";
            if (_counterNumber.ContainsKey(name) || _ctlNumber.ContainsKey(name))
                throw new NctxException($"Duplicate nodename[{name}].");
            if (_debug) Console.WriteLine($"Counter-{i} of Controller-{nodeno} named {name}");
            if (!_counterSeqName.TryGetValue(counternodetag, out var list))
                _counterSeqName[counternodetag] = list = new();
            int cseqno = list.Count;
            list.Add(name);
            _counterNumber[name] = (nodeno, i, cseqno);
            c.CounterName[i] = name;
        }
    }

    // ------------------------------------------------------------------
    // 初期化 (NCT08Init)
    // ------------------------------------------------------------------
    private void Init()
    {
        _bufInterval = ResetInterval();

        foreach (int nodeno in _seq)
        {
            var c = _ctl[nodeno];
            c.BusyState = "";

            c.Currents = new string?[c.NumCounters + 1];
            for (int i = 0; i < c.NumCounters; i++) c.Currents[i] = "-1";
            c.Overflows = new string?[c.NumCounters + 1];

            // バッファが空になるまで読み捨てる
            while (c.Dev.ReadLineWithin(0.02) != "") { }

            string ver = Act(c, "VER?");
            if (ver.Length == 0) throw new NctxException(_error.Length > 0 ? _error : "No reply from device (VER?).");
            var props = Regex.Split(ver, @"\s");

            // RDALH? / RDAL? の選択
            string p0 = Regex.Replace(props[0], "[a-zA-Z]", "");
            double v = ParseLeadingNumber(p0);
            c.ReadFmt = 'D';
            string fmt = _cfg.ReadValueFormat.Trim().ToUpperInvariant();
            if (fmt.Length == 0)
            {
                switch (DevTypeNo(c))
                {
                    case 2 when v >= 1.02: c.ReadFmt = 'X'; break;   // NCT08-02 Ver 1.02 以降
                    case 3 when v >= 1.02: c.ReadFmt = 'X'; break;   // NCT08-01B Ver 1.02 以降
                    case 4: c.ReadFmt = 'X'; break;
                }
            }
            else if (fmt == "D" || fmt == "X") c.ReadFmt = fmt[0];
            else throw new NctxException("ReadValueFormat is unsupported in this program.");

            c.DevVersion = p0.Length == 0 ? 0 : v;

            c.HardwareVersionFlag = false;
            if (DevTypeNo(c) == 3)
            {
                if (v >= 1.04)
                {
                    Out(c, "ALL_REP_DS");       // NCT08-01B Ver 1.04 以降
                    c.HardwareVersionFlag = true;
                }
            }
            else if (DevTypeNo(c) == 4)
            {
                Out(c, "ALL_REP_DS");
                c.HardwareVersionFlag = true;
            }

            if (IsBusy(c, true).Length == 0) throw new NctxException(_error);
        }

        if (_debug)
            foreach (var kv in _counterSeqName)
                for (int i = 0; i < kv.Value.Count; i++)
                    Console.WriteLine($"Counter SeqNo-{i} of {kv.Key} named {kv.Value[i]}");
    }

    private int ResetInterval() => _cfg.Flushdata / IntervalWatchMs;

    // ------------------------------------------------------------------
    // Perl の数値文字列まわり
    // ------------------------------------------------------------------
    private static readonly Regex NumPrefix = new(@"^\s*([+-]?(?:\d+\.?\d*|\.\d+)(?:[eE][+-]?\d+)?)", RegexOptions.Compiled);

    /// <summary>Perl の `$s + 0` に相当する数値化 (数字で始まらなければ 0)。</summary>
    private static string Num(string s)
    {
        var m = NumPrefix.Match(s);
        if (!m.Success) return "0";
        string t = m.Groups[1].Value;
        if (long.TryParse(t, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long l))
            return l.ToString(CultureInfo.InvariantCulture);
        if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
            return d.ToString("G15", CultureInfo.InvariantCulture);
        return "0";
    }

    private static double ParseLeadingNumber(string s)
    {
        var m = NumPrefix.Match(s);
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : 0;
    }

    /// <summary>Perl の hex(): 16進文字列を 10進文字列へ (不正なら 0)。</summary>
    private static string HexToDec(string s)
    {
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        return ulong.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong v)
            ? v.ToString(CultureInfo.InvariantCulture)
            : "0";
    }

    /// <summary>Perl の split(/\s/, s, limit) (limit 個を超える分は最後の要素にまとめる)。</summary>
    private static string[] SplitWs(string s, int limit) => WsRx.Split(s, limit);

    private static readonly Regex WsRx = new(@"\s", RegexOptions.Compiled);

    // ------------------------------------------------------------------
    // help (旧 get_help_list / set_help_list)
    // ------------------------------------------------------------------
    private readonly Dictionary<string, Dictionary<string, string>> _help = new()
    {
        ["Controller"] = new(StringComparer.Ordinal),
        ["Counter"] = new(StringComparer.Ordinal),
        ["NodeName"] = new(StringComparer.Ordinal),
        ["CounterTag"] = new(StringComparer.Ordinal),
    };

    private void SetHelpList()
    {
        string? title = null;
        string buf = "";
        string target = "";

        // 単一コントローラでノード名と同名の場合は、ノード名宛の一覧と重複する項目を載せない
        bool single = _registered == 1;
        bool ctlIsNode = _ctlNumber.ContainsKey(_nodeName);

        void Flush()
        {
            if (title == null) return;
            string b = buf.Replace("\r", "").Replace("\n", "\\n");
            if (target.Contains("NodeName"))
            {
                if (!(single && ctlIsNode)) _help["NodeName"][title] = b;
            }
            if (target.Contains("CTag")) _help["CounterTag"][title] = b;
            if (target.Contains("Controller"))
            {
                if (single && ctlIsNode && target.Contains("ControllerN")) { }
                else if (single && _counterSeqName.ContainsKey(string.Concat(_ctlNumber.Keys.OrderBy(k => k, StringComparer.Ordinal)))
                         && target.Contains("ControllerC")) { }
                else _help["Controller"][title] = b;
            }
            if (target.Contains("Counter")) _help["Counter"][title] = b;
        }

        foreach (string line in HelpData.Text.Split('\n'))
        {
            var m = Regex.Match(line, @"^(?:Usage|Event): (\w+)( |$)");
            if (m.Success)
            {
                Flush();
                buf = "";
                title = m.Groups[1].Value;
            }
            var t = Regex.Match(line, @"Target: (.+)");
            if (t.Success)
            {
                target = t.Groups[1].Value.TrimEnd('\r');
                continue;
            }
            buf += line + "\n";
        }
        Flush();
    }

    private string GetHelpList(string to, string? cmd)
    {
        var (nodeno, cno, _) = Name2Num(to);

        if (string.IsNullOrEmpty(cmd))
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (to == _nodeName) set.UnionWith(_help["NodeName"].Keys);
            if (_counterSeqName.ContainsKey(to)) set.UnionWith(_help["CounterTag"].Keys);
            if (nodeno >= 0)
                set.UnionWith(cno >= 0 ? _help["Counter"].Keys : _help["Controller"].Keys);
            if (set.Count > 0) set.Add("getversion");
            return string.Join(" ", set.OrderBy(k => k, StringComparer.Ordinal));
        }

        if (cmd.Equals("getversion", StringComparison.OrdinalIgnoreCase)) return "Return this program version.";
        if (nodeno >= 0)
        {
            if (cno >= 0)
            {
                if (_help["Counter"].TryGetValue(cmd, out var h)) return h;
            }
            else if (_help["Controller"].TryGetValue(cmd, out var h)) return h;
        }
        if (_counterSeqName.ContainsKey(to) && _help["CounterTag"].TryGetValue(cmd, out var h2)) return h2;
        if (to == _nodeName && _help["NodeName"].TryGetValue(cmd, out var h3)) return h3;

        _error = $"Command \"{cmd}\" not found.";
        return "";
    }

    public void Dispose()
    {
        _tak?.Dispose();
        foreach (var c in _ctl.Values) if (c.Dev is not null) c.Dev.Dispose();
        _signal.Dispose();
    }
}

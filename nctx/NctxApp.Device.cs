using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NctxClient;

// 装置(NCT08/CTxx)とのやり取り。Perl 版の Low / Middle Level Functions。
// 失敗したときは "" を返して _error に理由を入れる (Perl 版の $::Error と同じ流儀)。
internal sealed partial class NctxApp
{
    // ------------------------------------------------------------------
    // Low level
    // ------------------------------------------------------------------
    private bool Locked(Ctl c)
    {
        if (!c.Waiting) return false;
        _error = $"{c.DevType} is locked.";
        return true;
    }

    /// <summary>--debug 表示で装置を区別する部分 (複数台のときだけ付ける)。</summary>
    private string Tag(Ctl c) => _cfg.Registers.Count > 1 ? $"[{c.Name}] " : "";

    private void DevWrite(Ctl c, string cmd)
    {
        c.Dev.Out(cmd + "\r\n");
        if (_debug) Console.WriteLine($"WT: {Tag(c)}{cmd}");
    }

    private string DataError(Ctl c, string cmd, string reply)
    {
        _error = $"Data Error. Sendto={c.Name} Command={cmd} Reply={reply}";
        Send($"{_nodeName}>System _IsError {_error}");
        Console.Error.WriteLine(_error);
        return "";
    }

    private static string StripEol(string s) => s.Replace("\r", "").Replace("\n", "").Replace("|", "");   // Perl: s/[\r|\n]//g

    /// <summary>装置からの 1 行読み (NCT08read)。</summary>
    private string ReadDev(Ctl c, double timeoutSec)
    {
        if (timeoutSec <= 0) timeoutSec = TimeoutDefault;
        string rt = StripEol(c.Dev.ReadLineWithin(timeoutSec));
        if (_debug)
            Console.WriteLine($"RD: {Tag(c)}" + (rt.Length == 0 && c.Dev.LastError == "Timeout" ? "<Timeout>" : rt));
        return rt;
    }

    /// <summary>delim (正規表現) が現れるまでの複数行読み (NCT08readline)。改行はタブにする。</summary>
    private string ReadLineDev(Ctl c, double timeoutSec, string delim)
    {
        if (timeoutSec <= 0) timeoutSec = TimeoutDefault;
        var acc = new StringBuilder();
        while (true)
        {
            string rt = c.Dev.ReadUntil(delim, timeoutSec).Replace("\r", "").Replace('\n', '\t');
            if (_debug) Console.WriteLine($"RD: {Tag(c)}{rt}");
            if (rt.Length == 0) break;
            acc.Append(rt);
            if (Regex.IsMatch(acc.ToString(), delim)) break;
        }
        return Regex.Replace(acc.ToString(), @"\t$", "");
    }

    /// <summary>コマンド送信 (NCT08send)。</summary>
    private string Out(Ctl c, string cmd)
    {
        if (Locked(c)) return "";
        DevWrite(c, cmd);
        return "Ok:";
    }

    /// <summary>Busy でなければコマンド送信 (NCT08sendIfnotBusy)。</summary>
    private string SendIfNotBusy(Ctl c, string cmd)
    {
        if (Locked(c)) return "";
        string busy = IsBusy(c, false);
        if (busy == "1") { _error = "Busy."; return ""; }
        if (busy == "0")
        {
            DevWrite(c, cmd);
            return "Ok:";
        }
        return "";
    }

    /// <summary>送って 1 行の応答を受ける (NCT08act)。</summary>
    private string Act(Ctl c, string cmd, double timeoutSec = 0)
    {
        if (Locked(c)) return "";
        DevWrite(c, cmd);
        return ReadDev(c, timeoutSec);
    }

    // ------------------------------------------------------------------
    // MOD? / RDAL? / ALM?
    // ------------------------------------------------------------------
    /// <summary>MOD? (NCT08actMOD)。busy は "1"/"0"、失敗なら ""。</summary>
    private (string mode, string busy) ActMod(Ctl c, bool force)
    {
        if (Locked(c)) return ("", "");
        string rt = Act(c, "MOD?", TimeoutGetValue);
        var m = Regex.Match(rt, @"R_SN_(T|C|N)_(O|F)");
        if (!m.Success)
        {
            DataError(c, "MOD?", rt);
            return ("", "");
        }
        string mode = m.Groups[1].Value;
        string busy = m.Groups[2].Value == "O" ? "1" : "0";

        if (busy != c.BusyState && force)
        {
            if (_debug) Console.WriteLine($"### {c.Name} IsBusy: {busy} ###");
            Send($"{c.Name}>System _ChangedIsBusy {busy}");
            if (busy == "0")
            {
                if (_cfg.ChangedValue)
                {
                    ActAlm(c, true);
                    ActRdal(c, true);
                }
                _bufInterval = ResetInterval();
            }
            c.BusyState = busy;
        }
        return (mode, busy);
    }

    /// <summary>全カウンタ値 (RDAL?/RDALH?)。空白区切りで返す (NCT08actRDAL)。</summary>
    private string ActRdal(Ctl c, bool force)
    {
        int chmax = c.NumCounters;
        if (Locked(c)) return "";

        bool fmtx = ReadFmtX(c);
        string rt = Act(c, fmtx ? "RDALH?" : "RDAL?", TimeoutGetValue);
        string[] cur = SplitWs(rt, chmax + 1);
        if (cur.Length != chmax + 1)
        {
            DataError(c, "RDAL?", rt);
            return "";
        }

        string[]? ov = null;
        if (OverflowValueSet)
        {
            ov = SplitWs(ActAlm(c, force), chmax + 1);
            if (ov[0] == "") return "";
        }

        for (int i = 0; i <= chmax; i++)
        {
            if (ov != null && i < ov.Length && ov[i] == "1") cur[i] = _cfg.OverflowValue;
            else if (fmtx) cur[i] = HexToDec(cur[i]);
            else cur[i] = Num(cur[i]);

            if (c.Currents[i] != cur[i] && force)
            {
                if (_debug) Console.WriteLine($"### {c.CounterName[i]} Current: {cur[i]} ###");
                Send($"{c.CounterName[i]}>System _ChangedValue {cur[i]}");
                c.Currents[i] = cur[i];
            }
        }
        return string.Join(" ", cur);
    }

    /// <summary>オーバーフロー状態 (ALM?/ALMX?)。"0 1 0 ..." の形で返す (NCT08actALM)。</summary>
    private string ActAlm(Ctl c, bool force)
    {
        int chmax = c.NumCounters;
        if (Locked(c)) return "";

        string rt = Act(c, chmax <= 16 ? "ALM?" : "ALMX?", TimeoutAct);

        Match m = Match.Empty;
        foreach (int n in new[] { 16, 12, 8, 4 })
        {
            m = Regex.Match(rt, $@"^over(\S{{{n}}})(\S\S)$");
            if (m.Success) break;
        }
        if (!m.Success) return DataError(c, "ALM?", rt);

        // 16進 → ビット列(各桁 MSB 先頭)にして全体を反転 → ch0 が先頭
        var bits = new StringBuilder();
        foreach (char ch in m.Groups[1].Value)
        {
            int v = Uri.IsHexDigit(ch) ? Convert.ToInt32(ch.ToString(), 16) : 0;
            bits.Append(Convert.ToString(v, 2).PadLeft(4, '0'));
        }
        var arr = bits.ToString().ToCharArray();
        Array.Reverse(arr);
        string counterbits = new string(arr);
        int l = chmax - counterbits.Length;
        if (l > 0) counterbits += new string('0', l);
        else if (l < 0) counterbits = counterbits[..chmax];
        counterbits += m.Groups[2].Value == "TM" ? "1" : "0";

        for (int i = 0; i <= chmax; i++)
        {
            string o = counterbits[i].ToString();
            if (c.Overflows[i] != o && force)
            {
                if (_debug) Console.WriteLine($"### {c.CounterName[i]} Overflow: {o} ###");
                Send($"{c.CounterName[i]}>System _ChangedIsOverflow {o}");
                c.Overflows[i] = o;
            }
        }
        return string.Join(" ", counterbits.Select(ch => ch.ToString()));
    }

    // ------------------------------------------------------------------
    // Middle level
    // ------------------------------------------------------------------
    private string GetCountMode(Ctl c)
    {
        if (Locked(c)) return "";
        return ActMod(c, false).mode;
    }

    private string IsBusy(Ctl c, bool force) => ActMod(c, force).busy;

    /// <summary>カウンタ値。arrayno: "" = 全部(,区切り) / "n" / "a-b"。</summary>
    private string GetCurrent(Ctl c, string arrayno, bool force)
    {
        int chmax = c.NumCounters;
        if (Locked(c)) return "";
        string[] cur = SplitWs(ActRdal(c, force), chmax + 1);
        if (cur[0] == "") return "";
        return PickValues(c, cur, arrayno, "GetCurrent", checkRange: false);
    }

    private string IsOverflow(Ctl c, string arrayno, bool force)
    {
        int chmax = c.NumCounters;
        if (Locked(c)) return "";
        string[] ov = SplitWs(ActAlm(c, force), chmax + 1);
        if (ov[0] == "") return "";
        return PickValues(c, ov, arrayno, "IsOverflow", checkRange: true);
    }

    private string PickValues(Ctl c, string[] a, string arrayno, string who, bool checkRange)
    {
        int chmax = c.NumCounters;
        Match m;
        if ((m = Regex.Match(arrayno, @"^(\d+)$")).Success && int.Parse(m.Groups[1].Value) <= chmax)
            return a[int.Parse(m.Groups[1].Value)];
        if ((m = Regex.Match(arrayno, @"^(\d+)\-(\d+)$")).Success)
        {
            int s = int.Parse(m.Groups[1].Value), e = int.Parse(m.Groups[2].Value);
            if (e <= chmax && s <= e && (!checkRange || (s < chmax && 1 <= e)))
            {
                var parts = new List<string> { a[s] };
                for (int i = s + 1; i <= e; i++) parts.Add(a[i]);
                return string.Join(",", parts);
            }
        }
        else if (arrayno.Length == 0)
            return string.Join(",", a);

        _error = $"Internal Error. NCT08{who} arrayno={arrayno}\n";
        Send($"{_nodeName}>System _IsError {_error}");
        Console.Error.WriteLine(_error);
        return "";
    }

    private string CountStart(Ctl c)
    {
        if (Locked(c)) return "";
        string busy = IsBusy(c, false);
        if (busy == "1") { _error = "Busy."; return ""; }
        if (busy != "0") return "";

        if (_counterResetFlg)
        {
            if (_cfg.ChangedValue)
            {
                if (ActRdal(c, true).Length == 0) return "";
            }
            _counterResetFlg = false;
        }
        string rt = Out(c, "STRT");
        c.BusyState = "1";
        Send($"{c.Name}>System _ChangedIsBusy 1");
        return rt;
    }

    private string CountStop(Ctl c)
    {
        if (Locked(c)) return "";
        string busy = IsBusy(c, false);
        if (busy == "1") return Out(c, "STOP");
        if (busy == "0") return "Ok:";
        return "";
    }

    private string CounterReset(Ctl c, string cmd)
    {
        if (Locked(c)) return "";
        string rt = Out(c, cmd);
        string busy = IsBusy(c, false);
        if (busy == "1") return rt;
        if (busy == "0") { _counterResetFlg = true; return rt; }
        return "";
    }

    private string CleanGateData(string s)
    {
        s = Regex.Replace(s, @",\s+", ",");
        s = Regex.Replace(s, @"\s,", ",");
        return Regex.Replace(s, @"EOF\s*", "");
    }

    private static bool IsUInt(string? s, out long v)
    {
        v = 0;
        return s != null && Regex.IsMatch(s, @"^\d+$") && long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v);
    }

    /// <summary>
    /// 01F の GSDAL? / GSDRD? はチャネル 0-7 だけを返すので、9 チャネル以上の機種では全チャネル用の
    /// X 付き (GSDALX? / GSDALXH? / GSDRDX? / GSDRDXH?) にする。
    /// </summary>
    private static string AllChannels(Ctl c, string cmd) =>
        Is01F(c) && c.NumCounters > 8
            ? cmd.Replace("GSDAL", "GSDALX").Replace("GSDRD", "GSDRDX")
            : cmd;

    /// <summary>ゲート同期(GateSync)関係のコマンド (NCT08GateSyncCmd)。</summary>
    private string GateSyncCmd(Ctl c, string cmd, params string?[] args)
    {
        string A(int i) => i < args.Length ? args[i] ?? "" : "";
        if (Locked(c)) return "";

        if (cmd.Contains('?'))
        {
            if (cmd == "GT_ACQ?")
            {
                if (DevTypeNo(c) == 4 && c.DevVersion < 1.08)
                {
                    _error = $"Sorry.Unsupported version {c.DevVersion.ToString(CultureInfo.InvariantCulture)}.";
                    return "";
                }
            }
            else if (Regex.IsMatch(cmd, @"^GSDALH?\?"))
            {
                Out(c, AllChannels(c, cmd));
                string r = ReadLineDev(c, 100, "EOF");
                if (r.Length == 0) { _error = "No data."; return ""; }
                return CleanGateData(r);
            }
            else if (Regex.IsMatch(cmd, @"^GSDRDH?\?$"))
            {
                if (!(IsUInt(A(0), out long a) && IsUInt(A(1), out long b) && a <= 9999 && b <= 9999 && b - a >= 0))
                { _error = "Bad parameter."; return ""; }
                cmd = $"{AllChannels(c, cmd)}{a:0000}{b:0000}";
                Out(c, cmd);
                string r = ReadLineDev(c, 100, "EOF");
                if (r.Length == 0) { _error = "No data."; return ""; }
                return CleanGateData(r);
            }
            else if (Regex.IsMatch(cmd, @"^GSCRDH?\?$"))
            {
                if (!(IsUInt(A(0), out long a) && IsUInt(A(1), out long b) && IsUInt(A(2), out long g)
                      && IsUInt(A(3), out long s) && IsUInt(A(4), out long e)
                      && a <= 7 && b <= 7 && b - a >= 0 && (g == 0 || g == 1)
                      && s <= 9999 && e <= 9999 && e - s >= 0))
                { _error = "Bad parameter."; return ""; }
                cmd = $"{cmd}{a}{b}{g}{s:0000}{e:0000}";
                Out(c, cmd);
                string r = ReadLineDev(c, 100, "EOF");
                if (r.Length == 0) { _error = "No data."; return ""; }
                return CleanGateData(r);
            }
            return Act(c, cmd);
        }

        if (IsBusy(c, false) == "1") { _error = "Busy."; return ""; }

        Match m;
        if (Regex.IsMatch(cmd, @"^GS(DN|ED)$"))
        {
            if (!(IsUInt(A(0), out long v) && v <= 9999)) { _error = "Bad parameter."; return ""; }
            cmd = $"{cmd}{v}";
        }
        else if (Regex.IsMatch(cmd, @"^GT_ACQ_(DIF|FUL)$"))
        {
            if (DevTypeNo(c) == 4 && c.DevVersion < 1.08)
            {
                _error = $"Sorry.Unsupported version {c.DevVersion.ToString(CultureInfo.InvariantCulture)}.";
                return "";
            }
        }
        else if (Regex.IsMatch(cmd, @"^GT(RUN|OFF)$"))
        {
            if (!(IsUInt(A(0), out long v) && v <= 4294967295)) { _error = "Bad parameter."; return ""; }
            cmd = $"{cmd}{v}";
        }
        else if (cmd == "CLGSAL")
        {
            string r = Out(c, cmd);
            Out(c, "VER?");
            c.Waiting = true;
            c.WaitStart = System.Diagnostics.Stopwatch.GetTimestamp();
            return r;
        }
        else if ((m = Regex.Match(cmd, @"^(G|GE|GT)STRT$")).Success)
        {
            string r = Out(c, cmd);
            string r2 = Act(c, "GSTS?");
            string kind = m.Groups[1].Value;
            if (kind == "GE" && r2.Contains("Edge")) { }
            else if (kind == "GT" && r2.Contains("Timer")) { }
            else if (kind == "G" && r2.Contains("Gate mode")) { }
            else if (r2.Contains("Hex")) { }
            else
            {
                r = "";
                _error = $"Unable to start gate sync action. [{r2}]";
            }
            return r;
        }
        else
        {
            cmd = $"{cmd}{A(0)}";
        }
        return Out(c, cmd);
    }

    // ------------------------------------------------------------------
    // flushdata: 全状態を読んで _Changed* を送る
    // ------------------------------------------------------------------
    private string FlushData(Ctl c, string tonode)
    {
        int chmax = c.NumCounters;
        if (tonode.Length == 0) tonode = "System";
        if (c.Waiting) { _error = $"{c.DevType} is locked."; return ""; }

        string busy = ActMod(c, false).busy;
        if (busy.Length == 0) return "";
        c.BusyState = busy;
        Send($"{c.Name}>{tonode} _ChangedIsBusy {c.BusyState}");

        string[] ov = SplitWs(ActAlm(c, false), chmax + 1);
        if (ov.Length != chmax + 1) return "";
        for (int i = 0; i <= chmax; i++)
        {
            c.Overflows[i] = ov[i];
            Send($"{c.CounterName[i]}>{tonode} _ChangedIsOverflow {ov[i]}");
        }

        string[] cur = SplitWs(ActRdal(c, false), chmax + 1);
        if (cur.Length != chmax + 1) return "";
        for (int i = 0; i <= chmax; i++)
        {
            c.Currents[i] = cur[i];
            Send($"{c.CounterName[i]}>{tonode} _ChangedValue {cur[i]}");
        }
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // 周期処理 / 装置からの自発データ
    // ------------------------------------------------------------------
    /// <summary>INTERVAL_WATCH ごとの状態監視 (NCT08interval)。</summary>
    private void Interval()
    {
        if (!_isIntervalEnable) return;

        foreach (int nodeno in _seq)
        {
            var c = _ctl[nodeno];
            if (c.Waiting)
            {
                if (System.Diagnostics.Stopwatch.GetElapsedTime(c.WaitStart).TotalSeconds <= WaitResetSec) continue;
                c.Waiting = false;
            }

            string busy = IsBusy(c, true);   // force read
            GateSyncCmd(c, "GSTS?");
            if (busy == "1")
            {
                if (_cfg.StopOverflow)
                {
                    string rt = ActAlm(c, true);
                    if (rt.Length == 0) { Console.Error.WriteLine(_error); return; }
                    if (rt.Contains('1')) { CountStop(c); return; }
                }
                if (_cfg.Flushdata > 0)
                {
                    _bufInterval--;
                    if (_bufInterval <= 0)
                    {
                        _bufInterval = ResetInterval();
                        if (ActRdal(c, true).Length == 0) { Console.Error.WriteLine(_error); return; }
                    }
                }
            }
            else if (busy == "0")
            {
                if (_counterResetFlg)
                {
                    if (_cfg.ChangedValue)
                    {
                        ActAlm(c, true);
                        ActRdal(c, true);
                    }
                    _counterResetFlg = false;
                }
            }
            else
            {
                Console.Error.WriteLine(_error);
                return;
            }
        }
    }

    /// <summary>装置から要求していないデータが届いたら System へ _DataArrived で流す (interval_DETECT)。</summary>
    private void Detect()
    {
        var done = new HashSet<int>();
        foreach (int nodeno in _seq)
        {
            if (!done.Add(nodeno)) continue;
            var c = _ctl[nodeno];
            if (c.Dev.IsClosed || !c.Dev.Readable()) continue;
            string rt = ReadDev(c, 0.01);
            if (rt.Length > 0)
            {
                Send($"{c.Name}>System _DataArrived {rt}");
                c.Waiting = false;
            }
        }
    }
}

using System.Globalization;
using System.Text.RegularExpressions;

namespace NctxClient;

// STARS からのコマンド処理 (Perl 版 handler / Ctl_handler / Counter_handler)。
internal sealed partial class NctxApp
{
    private static readonly Dictionary<string, Regex> RxCache = new();

    private static Match? Rx(string input, string pattern)
    {
        if (!RxCache.TryGetValue(pattern, out var rx))
            RxCache[pattern] = rx = new Regex(pattern, RegexOptions.Compiled);
        var m = rx.Match(input);
        return m.Success ? m : null;
    }

    private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

    /// <summary>ノード名 → (コントローラ番号, カウンタ番号, 通し番号)。見つからなければ -1。</summary>
    private (int nodeno, int cno, int cseqno) Name2Num(string nodename)
    {
        if (_ctlNumber.TryGetValue(nodename, out int n)) return (n, -1, -1);
        if (_counterNumber.TryGetValue(nodename, out var t)) return t;
        _error = "Bad node name.";
        return (-1, -1, -1);
    }

    // ------------------------------------------------------------------
    // 受信ハンドラ
    // ------------------------------------------------------------------
    private void Handler(string from, string to, string origMess)
    {
        // コマンド名は大文字小文字を区別しない。返答には受け取った文字列をそのまま使う
        string mess = CanonCommand(origMess);
        if (_debug) Console.WriteLine($"STARS RCV: {from}>{to} {origMess}");
        if (mess.Length > 0 && (mess[0] == '_' || mess[0] == '@' || mess[0] == '>')) return;

        if (mess.Equals("getversion", StringComparison.OrdinalIgnoreCase) && (to == _nodeName || _counterSeqName.ContainsKey(to)
            || _ctlNumber.ContainsKey(to) || _counterNumber.ContainsKey(to)))
        {
            Send($"{to}>{from} @{origMess} {Program.Version}");
            return;
        }

        bool destination = false, command = false;
        string rt = "";
        _error = "";
        Match? m;

        // ---- トップレベル (ノード名宛) ----
        if (to == _nodeName)
        {
            destination = command = true;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = GetHelpList(to, null);
            else if ((m = Rx(mess, @"^help\s(\S+)")) != null) rt = GetHelpList(to, m.Groups[1].Value);
            else if ((m = Rx(mess, @"^SetInternalMonitorEnable\s+([01])$")) != null)
            {
                _isIntervalEnable = m.Groups[1].Value == "1";
                rt = "Ok:";
            }
            else if (Rx(mess, @"^(Is|Get)InternalMonitorEnable$") != null) rt = _isIntervalEnable ? "1" : "0";
            else if (mess == "GetAllNodeNameList")
            {
                var list = new List<string>(_counterNumber.Keys);
                list.AddRange(_ctlNumber.Keys);
                foreach (var k in _counterSeqName.Keys)
                    if (!_ctlNumber.ContainsKey(k)) list.Add(k);
                if (!_ctlNumber.ContainsKey(_nodeName)) list.Add(_nodeName);
                list.Sort(StringComparer.Ordinal);
                rt = string.Join(",", list);
            }
            else if (mess == "GetAllControllerNodeNameList") rt = string.Join(",", _ctlNumber.Keys.OrderBy(k => k, StringComparer.Ordinal));
            else if (mess == "GetAllCounterTopNodeNameList") rt = string.Join(",", _counterSeqName.Keys.OrderBy(k => k, StringComparer.Ordinal));
            else if (mess == "GetAllCounterNodeNameList") rt = string.Join(",", _counterNumber.Keys.OrderBy(k => k, StringComparer.Ordinal));
            else if ((m = Rx(mess, @"^flushdata(tome)?$")) != null)
            {
                string dest = m.Groups[1].Value == "tome" ? from : "";
                foreach (int nodeno in _seq)
                {
                    rt = FlushData(_ctl[nodeno], dest);
                    if (rt.Length == 0) break;
                }
            }
            else command = false;
        }

        // ---- カウンタタグ宛 ----
        if (!command && _counterSeqName.TryGetValue(to, out var names))
        {
            destination = command = true;
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help") rt = GetHelpList(to, null);
            else if ((m = Rx(mess, @"^help\s(\S+)")) != null) rt = GetHelpList(to, m.Groups[1].Value);
            else if (mess == "GetCounterList")
                rt = string.Join(",", names).Replace(to + ".", "");
            else if ((m = Rx(mess, @"^GetCounterName\s(\d+)$")) != null)
            {
                if (TryIndex(m.Groups[1].Value, names.Count, out int sno)) rt = names[sno].Replace(to + ".", "");
                else _error = "Bad number.";
            }
            else if ((m = Rx(mess, @"^GetCounterNumber\s(\S+)$")) != null)
            {
                var (_, _, cseqno) = Name2Num($"{to}.{m.Groups[1].Value}");
                if (cseqno >= 0) rt = cseqno.ToString(CultureInfo.InvariantCulture);
                else _error = "Bad name.";
            }
            else if (mess == "GetValue") rt = ForEachController(names, nodeno => GetCurrent(_ctl[nodeno], "", false), join: true);
            else if ((m = Rx(mess, @"^GetValue\s(\d+)$")) != null)
            {
                if (TryIndex(m.Groups[1].Value, names.Count, out int sno))
                {
                    var (nodeno, cno, _) = Name2Num(names[sno]);
                    rt = GetCurrent(_ctl[nodeno], cno.ToString(CultureInfo.InvariantCulture), false);
                }
                else _error = "Bad number.";
            }
            else if (mess == "IsOverflow") rt = ForEachController(names, nodeno => IsOverflow(_ctl[nodeno], "", false), join: true);
            else if ((m = Rx(mess, @"^IsOverflow\s(\d+)$")) != null)
            {
                if (TryIndex(m.Groups[1].Value, names.Count, out int sno))
                {
                    var (nodeno, cno, _) = Name2Num(names[sno]);
                    rt = IsOverflow(_ctl[nodeno], cno.ToString(CultureInfo.InvariantCulture), false);
                }
                else _error = "Bad number.";
            }
            else if (mess == "CounterReset") rt = ForEachController(names, nodeno => CounterReset(_ctl[nodeno], "CLAL"), join: false);
            else if ((m = Rx(mess, @"^CounterReset\s(\d+)$")) != null)
            {
                if (TryIndex(m.Groups[1].Value, names.Count, out int sno))
                {
                    var (nodeno, cno, _) = Name2Num(names[sno]);
                    var c = _ctl[nodeno];
                    rt = cno == c.NumCounters ? CounterReset(c, "CLTM") : CounterReset(c, $"CLCT{cno:00}");
                }
                else _error = "Bad number.";
            }
            else command = false;
        }

        // ---- コントローラ / カウンタ宛 ----
        if (!command)
        {
            var (nodeno, cno, _) = Name2Num(to);
            if (nodeno >= 0)
            {
                destination = command = true;
                rt = cno >= 0 ? CounterHandler(to, mess, nodeno, cno) : CtlHandler(from, to, mess, nodeno);
            }
        }

        if (!destination)
        {
            Send($"{from} @{origMess} Er: {to} is down.");
            return;
        }
        if (!command) _error = "Bad command or parameter.";

        // ---- 応答 ----
        if (rt.Length == 0)
        {
            Send($"{to}>{from} @{origMess} Er: {_error}");
        }
        else
        {
            Send($"{to}>{from} @{origMess} {rt}");
        }
    }

    /// <summary>タグ配下のカウンタ名の並びから、連続する同じコントローラを 1 回だけ処理する。</summary>
    private string ForEachController(List<string> names, Func<int, string> action, bool join)
    {
        string rt = "";
        int prev = int.MinValue;
        foreach (string name in names)
        {
            var (nodeno, _, _) = Name2Num(name);
            if (nodeno == prev) continue;
            prev = nodeno;
            string r = action(nodeno);
            rt = join ? $"{rt},{r}" : r;
        }
        return rt.StartsWith(',') ? rt[1..] : rt;
    }

    private static bool TryIndex(string s, int count, out int idx)
    {
        idx = 0;
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out idx) && idx < count;
    }

    // ------------------------------------------------------------------
    // コントローラ宛 (Ctl_handler)
    // ------------------------------------------------------------------
    private string CtlHandler(string from, string to, string mess, int nodeno)
    {
        var c = _ctl[nodeno];
        int chmax = c.NumCounters;         // タイマのインデックスでもある
        int chnum = chmax - 1;             // プリセットカウンタのインデックス
        int type = DevTypeNo(c);
        string rt = "";
        Match? m;

        bool Is(string p) => Rx(mess, p) != null;
        Match? M(string p) => Rx(mess, p);
        int I(Match mm, int g) => int.Parse(mm.Groups[g].Value, CultureInfo.InvariantCulture);

        if (mess == "hello") rt = "nice to meet you.";
        else if (mess == "help") rt = GetHelpList(to, null);
        else if ((m = M(@"^help\s(\S+)")) != null) rt = GetHelpList(to, m.Groups[1].Value);

        else if (mess == "GetControllerNumber") rt = nodeno.ToString(CultureInfo.InvariantCulture);
        else if (mess == "GetDeviceType") rt = c.DevType;
        else if (mess == "GetReadValueFormat") rt = ReadFmtX(c) ? "1" : "0";
        else if (mess == "GetCounterNodeNameList") rt = string.Join(",", c.CounterName);
        else if ((m = M(@"^GetCounterNodeName\s(\d+)$")) != null && D(m.Groups[1].Value) < chmax)
            rt = c.CounterName[I(m, 1)];
        else if ((m = M(@"^GetCounterNumberByNodeName\s(\S+)$")) != null)
        {
            var (_, cno, _) = Name2Num(m.Groups[1].Value);
            if (cno >= 0) rt = cno.ToString(CultureInfo.InvariantCulture);
            else _error = "Bad name.";
        }
        else if ((m = M(@"^flushdata(tome)?$")) != null) rt = FlushData(c, m.Groups[1].Value == "tome" ? from : "");
        else if (mess == "GetRomVersion") rt = Act(c, "VER?");
        // 01F の説明書のコマンドは "?" の無い VERH
        else if (c.HardwareVersionFlag && mess == "GetHardwareVersion") rt = Act(c, Is01F(c) ? "VERH" : "VERH?");
        else if (mess == "IsBusy") rt = IsBusy(c, false);
        else if (mess == "CountStart") rt = CountStart(c);
        else if (mess == "Stop") rt = CountStop(c);

        // ---- 設定の読み出し ----
        else if (mess == "GetStopMode") rt = GetCountMode(c);
        else if (mess == "GetCountPresetK") rt = NumIfAny(Act(c, "CPR?"));
        else if (mess == "GetTimerPresetK") rt = NumIfAny(Act(c, "TPR?"));
        else if (mess == "GetCountPreset") rt = NumIfAny(Act(c, "CPRF?"));
        else if (mess == "GetTimerPreset") rt = NumIfAny(Act(c, "TPRF?"));

        // ---- 設定 ----
        else if ((m = M(@"^SetStopMode\s((?i:T|C|N))$")) != null)
        {
            string v = m.Groups[1].Value.ToUpperInvariant();
            rt = SendIfNotBusy(c, v == "N" ? "DSAS" : $"EN{v}S");
        }
        else if ((type == 1 || type == 3) && (m = M(@"^SetCountPresetK\s(\d+)$")) != null && D(m.Groups[1].Value) <= 4294967)
            rt = SendIfNotBusy(c, $"SCPR{m.Groups[1].Value}");
        else if (type == 1 && (m = M(@"^SetTimerPresetK\s(\d+)$")) != null && D(m.Groups[1].Value) <= 4294967)
            rt = SendIfNotBusy(c, $"STPR{m.Groups[1].Value}");
        else if ((type == 1 || type == 3) && (m = M(@"^SetCountPreset\s(\d+)$")) != null && D(m.Groups[1].Value) <= 4294967295)
            rt = SendIfNotBusy(c, $"SCPRF{m.Groups[1].Value}");
        else if (type == 1 && (m = M(@"^SetTimerPreset\s(\d+)$")) != null && D(m.Groups[1].Value) <= 4294967295)
            rt = SendIfNotBusy(c, $"STPRF{m.Groups[1].Value}");

        else if ((type == 2 || type == 4) && (m = M(@"^SetCountPresetK\s(\d+)$")) != null && D(m.Groups[1].Value) <= 281474976710)
            rt = SendIfNotBusy(c, $"SCPR{m.Groups[1].Value}");
        else if ((type >= 2 && type <= 4) && (m = M(@"^SetTimerPresetK\s(\d+)$")) != null && D(m.Groups[1].Value) <= 1099511627)
            rt = SendIfNotBusy(c, $"STPR{m.Groups[1].Value}");
        else if ((type == 2 || type == 4) && (m = M(@"^SetCountPreset\s(\d+)$")) != null && D(m.Groups[1].Value) <= 281474976710655)
            rt = SendIfNotBusy(c, $"SCPRF{m.Groups[1].Value}");
        else if ((type >= 2 && type <= 4) && (m = M(@"^SetTimerPreset\s(\d+)$")) != null && D(m.Groups[1].Value) <= 1099511627775)
            rt = SendIfNotBusy(c, $"STPRF{m.Groups[1].Value}");

        // ---- リセット ----
        else if (mess == "CounterReset") rt = CounterReset(c, "CLAL");
        else if ((m = M(@"^CounterReset\s(\d+)\-(\d+)$")) != null
                 && I(m, 1) < chnum && 1 <= I(m, 2) && I(m, 2) < chmax && I(m, 1) < I(m, 2))
            rt = CounterReset(c, $"CLCT{I(m, 1):00}{I(m, 2):00}");
        else if ((m = M(@"^CounterReset\s(\d+)\-(\d+)$")) != null
                 && I(m, 2) == chmax && I(m, 1) < chmax && I(m, 1) < I(m, 2))
        {
            rt = CounterReset(c, $"CLCT{I(m, 1):00}{chnum:00}");
            if (rt.Length > 0) rt = CounterReset(c, "CLTM");
        }
        else if ((m = M(@"^CounterReset\s(\d+)$")) != null && I(m, 1) < chmax)
            rt = CounterReset(c, $"CLCT{I(m, 1):00}");
        else if ((m = M(@"^CounterReset\s(\d+)$")) != null && I(m, 1) == chmax)
            rt = CounterReset(c, "CLTM");
        else if (mess == "PresetCounterReset") rt = CounterReset(c, "CLPC");
        else if (mess == "TimerReset") rt = CounterReset(c, "CLTM");

        // ---- GetValue ----
        else if (mess == "GetValue") rt = GetCurrent(c, "", false);
        else if ((m = M(@"^GetValue\s(\d+)\-(\d+)$")) != null
                 && I(m, 1) < chmax && 1 <= I(m, 2) && I(m, 2) <= chmax && I(m, 1) < I(m, 2))
            rt = GetCurrent(c, $"{I(m, 1)}-{I(m, 2)}", false);
        else if ((m = M(@"^GetValue\s(\d+)$")) != null && I(m, 1) <= chmax)
            rt = GetCurrent(c, I(m, 1).ToString(CultureInfo.InvariantCulture), false);
        else if (mess == "GetValuePresetCounter") rt = GetCurrent(c, chnum.ToString(CultureInfo.InvariantCulture), false);
        else if (mess == "GetValueTimer") rt = GetCurrent(c, chmax.ToString(CultureInfo.InvariantCulture), false);

        // ---- IsOverflow ----
        else if (mess == "IsOverflow") rt = IsOverflow(c, "", false);
        else if ((m = M(@"^IsOverflow\s(\d+)\-(\d+)$")) != null
                 && I(m, 1) < chmax && 1 <= I(m, 2) && I(m, 2) <= chmax && I(m, 1) < I(m, 2))
            rt = IsOverflow(c, $"{I(m, 1)}-{I(m, 2)}", false);
        else if ((m = M(@"^IsOverflow\s(\d+)$")) != null && I(m, 1) <= chmax)
            rt = IsOverflow(c, I(m, 1).ToString(CultureInfo.InvariantCulture), false);
        else if (mess == "IsOverflowPresetCounter") rt = IsOverflow(c, chnum.ToString(CultureInfo.InvariantCulture), false);
        else if (mess == "IsOverflowTimer") rt = IsOverflow(c, chmax.ToString(CultureInfo.InvariantCulture), false);

        // ---- ゲート / データ収集 ----
        else if ((m = M(@"^SetGateEnable\s([01])$")) != null)
            rt = SendIfNotBusy(c, m.Groups[1].Value == "0" ? "GATEIN_DS" : "GATEIN_EN");
        else if (mess == "GetGateEnable")
        {
            rt = Act(c, "GATEIN?");
            rt = new Regex("EN").Replace(rt, "1", 1);
            rt = new Regex("DS").Replace(rt, "0", 1);
        }
        else if (mess == "GateSyncDataReset") rt = GateSyncCmd(c, "CLGSAL");
        else if (mess == "GateSyncStartAddressReset") rt = GateSyncCmd(c, "CLGSDN");
        else if ((m = M(@"^SetGateSyncStartAddress\s(\d+)$")) != null) rt = GateSyncCmd(c, "GSDN", m.Groups[1].Value);
        else if (mess == "GetGateSyncStartAddress") rt = GateSyncCmd(c, "GSDN?");
        else if ((m = M(@"^SetGateSyncEndAddress\s(\d+)$")) != null) rt = GateSyncCmd(c, "GSED", m.Groups[1].Value);
        else if (mess == "GetGateSyncEndAddress") rt = GateSyncCmd(c, "GSED?");
        else if (Is(@"^SetGateSyncDataMode\s([Dd][iI][Ff]|[Dd])$")) rt = GateSyncCmd(c, "GT_ACQ_DIF");
        else if (Is(@"^SetGateSyncDataMode\s([Ff][Uu][Ll]|[Ff])$")) rt = GateSyncCmd(c, "GT_ACQ_FUL");
        else if (mess == "GetGateSyncDataMode") rt = GateSyncCmd(c, "GT_ACQ?");
        else if (mess == "GateSyncGateModeStart") rt = GateSyncCmd(c, "GSTRT");
        else if (mess == "GateSyncEdgeModeStart") rt = GateSyncCmd(c, "GESTRT");
        else if (mess == "GateSyncGateTimerModeStart") rt = GateSyncCmd(c, "GTSTRT");
        else if ((m = M(@"^SetGateSyncGateTimerOnTime\s(\d+)$")) != null) rt = GateSyncCmd(c, "GTRUN", m.Groups[1].Value);
        else if ((m = M(@"^SetGateSyncGateTimerOffTime\s(\d+)$")) != null) rt = GateSyncCmd(c, "GTOFF", m.Groups[1].Value);
        else if (mess == "GetGateSyncGateTimerOnTime") rt = GateSyncCmd(c, "GTRUN?");
        else if (mess == "GetGateSyncGateTimerOffTime") rt = GateSyncCmd(c, "GTOFF?");
        else if (mess == "GetGateSyncStatusFlg")
        {
            rt = GateSyncCmd(c, "GSTS?");
            if (rt.Contains("OFF")) rt = "N";
            else if (rt.Contains("Edge")) rt = "E";
            else if (rt.Contains("Timer")) rt = "T";
            else if (rt.Contains("Gate mode")) rt = "G";
            else if (rt.Contains("Hex")) rt = "H";
        }
        else if (mess == "GetGateSyncStatus") rt = GateSyncCmd(c, "GSTS?");
        else if (mess == "GetGateSyncData") rt = GateSyncCmd(c, "GSDAL?");
        else if (mess == "GetGateSyncHexData") rt = GateSyncCmd(c, "GSDALH?");
        else if ((m = M(@"^GetGateSyncDataAddressFromTo\s(\d+)\s(\d+)$")) != null)
            rt = GateSyncCmd(c, "GSDRD?", m.Groups[1].Value, m.Groups[2].Value);
        else if ((m = M(@"^GetGateSyncHexDataAddressFromTo\s(\d+)\s(\d+)$")) != null)
            rt = GateSyncCmd(c, "GSDRDH?", m.Groups[1].Value, m.Groups[2].Value);
        else if ((m = M(@"^GetGateSyncDataChannelFromToAddressFromTo\s(\d+)\s(\d+)\s(\d)\s(\d+)\s(\d+)$")) != null)
            rt = GateSyncCmd(c, "GSCRD?", m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value);
        else if ((m = M(@"^GetGateSyncHexDataChannelFromToAddressFromTo\s(\d+)\s(\d+)\s(\d)\s(\d+)\s(\d+)$")) != null)
            rt = GateSyncCmd(c, "GSCRDH?", m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value);

        // ---- 装置コマンドの直接送信 ----
        else if (_rawEnable && (m = M(@"^SendRawCommand\s(\S+\?\S*)$")) != null) rt = Act(c, m.Groups[1].Value, TimeoutGetValue);
        else if (_rawEnable && (m = M(@"^SendRawCommand\s([^\?\s]+)$")) != null) rt = Out(c, m.Groups[1].Value);
        else if ((m = M(@"^devact\s(\S+\?\S*)$")) != null) rt = Act(c, m.Groups[1].Value, TimeoutGetValue);
        else if ((m = M(@"^devsend\s([^\?\s]+)$")) != null) rt = Out(c, m.Groups[1].Value);

        else _error = "Bad command or parameter";
        return rt;
    }

    /// <summary>応答があれば Perl の `+0` と同じ数値化、無ければ ""。</summary>
    private static string NumIfAny(string rt) => rt.Length == 0 ? "" : Num(rt);

    // ------------------------------------------------------------------
    // カウンタ宛 (Counter_handler)
    // ------------------------------------------------------------------
    private string CounterHandler(string to, string mess, int nodeno, int cno)
    {
        var c = _ctl[nodeno];
        Match? m;
        string cnoS = cno.ToString(CultureInfo.InvariantCulture);

        if (mess == "hello") return "nice to meet you.";
        if (mess == "help") return GetHelpList(to, null);
        if ((m = Rx(mess, @"^help\s(\S+)")) != null) return GetHelpList(to, m.Groups[1].Value);
        if (mess == "GetCounterNumber") return cnoS;
        if (mess == "CounterReset")
            return cno == c.NumCounters ? CounterReset(c, "CLTM") : CounterReset(c, $"CLCT{cno:00}");
        if (mess == "GetValue") return GetCurrent(c, cnoS, false);
        if (mess == "IsOverflow") return IsOverflow(c, cnoS, false);

        _error = "Bad command or parameter";
        return "";
    }
}

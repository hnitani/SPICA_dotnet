using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c16Client;

// 引数チェック (_check*) と応答の整形 (_post*)。
internal sealed partial class Pm16cDevice
{
    private const string ErrNoInit = "Er: Procedure 'device_init()' unprocessed.";

    private static string I(long v) => v.ToString(CultureInfo.InvariantCulture);

    // ==================================================================
    // 応答の整形 (_post*)
    // ==================================================================
    private static string PostBase(string rt) => ProcessDeviceReply(rt);

    private string PostSetCommand(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        if (rt == "NG")
        {
            if (devCommand is "REM" or "LOC") return "Er: Busy.";
        }
        else if (rt == "OK")
        {
            if (devCommand is "REM" or "LOC")
            {
                rt = ExecCommand(CmdLevel.Controller, "GetFunction", [], []);
                if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
                if (devCommand == "REM" && rt != "1") rt = "Er: Busy.";
                else if (devCommand == "LOC" && rt != "0") rt = "Er: Busy.";
                else rt = "Ok:";
            }
        }
        return PostBase(rt);
    }

    private static bool IsStsQuery(string devCommand)
        => devCommand.Length == 5 && devCommand.StartsWith("STS", StringComparison.Ordinal) && devCommand[4] == '?';

    private static string HexChar(int ch) => ch.ToString("X", CultureInfo.InvariantCulture);

    private string PostGetBusyStatus(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "STS_16?")
        {
            if (rt2.Contains('/'))
            {
                var rts = rt2.Split('/');
                if (rts[1].Length == 32)
                {
                    var list = new List<string>();
                    for (int i = 0; i < 16; i++)
                    {
                        if (!int.TryParse(rts[1].AsSpan(i * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v))
                            return rt;
                        list.Add((v & 1).ToString(CultureInfo.InvariantCulture));
                    }
                    rt = string.Join(",", list);
                    for (int i = 0; i < 16; i++) LastBusyStatus[I(i)] = list[i];
                }
            }
        }
        else if (IsStsQuery(devCommand))
        {
            var sptr = new ChannelStatus(rt2);
            if (sptr.StatusDetected)
            {
                LastBusyStatus[I(sptr.ChannelNo)] = sptr.BusyStatus;
                LastChannelStatus[I(sptr.ChannelNo)] = sptr;
                if (HexChar(sptr.ChannelNo) == devCommand[3].ToString()) rt = sptr.BusyStatus;
            }
        }
        else rt = $"Er: Unexpected caller {rt2} to '{devCommand}' in _postgetbusystatus().";
        return rt;
    }

    private string PostGetLimitStatus(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "LS_16?")
        {
            if (rt2.Length == 16)
            {
                var list = new List<string>();
                foreach (char c in rt2)
                {
                    if (!int.TryParse(c.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v)) return rt;
                    list.Add((v & 0b0111).ToString(CultureInfo.InvariantCulture));
                }
                rt = string.Join(",", list);
            }
        }
        else if (IsStsQuery(devCommand))
        {
            var sptr = new ChannelStatus(rt2);
            if (sptr.StatusDetected)
            {
                LastChannelStatus[I(sptr.ChannelNo)] = sptr;
                if (HexChar(sptr.ChannelNo) == devCommand[3].ToString()) rt = sptr.LimitStatus;
            }
        }
        else rt = $"Er: Unexpected caller {rt2} to '{devCommand}' in _postgetlimitstatus().";
        return rt;
    }

    private string PostGetValue(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "PS_16?")
        {
            var rts = rt2.Split('/');
            if (rts.Length == 16)
            {
                var list = new List<string>();
                foreach (var s in rts)
                {
                    var (v, _) = SubCheckIsInteger("", [s]);
                    if (v.Length == 0) return rt;
                    list.Add(I(long.Parse(v, CultureInfo.InvariantCulture)));
                }
                rt = string.Join(",", list);
            }
        }
        else if (IsStsQuery(devCommand))
        {
            var sptr = new ChannelStatus(rt2);
            if (sptr.StatusDetected)
            {
                LastChannelStatus[I(sptr.ChannelNo)] = sptr;
                if (HexChar(sptr.ChannelNo) == devCommand[3].ToString()) rt = I(sptr.Position);
            }
        }
        else if (devCommand.StartsWith("SHP?", StringComparison.Ordinal))
        {
            if (rt2.Contains("NO", StringComparison.Ordinal)) rt = "-";
            else
            {
                var (v, _) = SubCheckIsInteger("", [rt2]);
                if (v.Length != 0) rt = v;
            }
        }
        else
        {
            var (v, _) = SubCheckIsInteger("", [rt2]);
            if (v.Length != 0) rt = v;
        }
        return rt;
    }

    private string PostGetHoldOffStatus(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "LS_16?")
        {
            if (rt2.Length == 16)
            {
                var list = new List<string>();
                foreach (char c in rt2)
                {
                    if (!int.TryParse(c.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v)) return rt;
                    list.Add(((v & 0b1000) >> 3).ToString(CultureInfo.InvariantCulture));
                }
                rt = string.Join(",", list);
            }
        }
        else if (IsStsQuery(devCommand))
        {
            var sptr = new ChannelStatus(rt2);
            if (sptr.StatusDetected)
            {
                LastChannelStatus[I(sptr.ChannelNo)] = sptr;
                if (HexChar(sptr.ChannelNo) == devCommand[3].ToString()) rt = sptr.HoldOffStatus;
            }
        }
        else rt = $"Er: Unexpected caller {rt2} to '{devCommand}' in _postgetholdoffstatus().";
        return rt;
    }

    private string PostGetHoldStatus(string rt, string devCommand)
    {
        rt = PostGetHoldOffStatus(rt, devCommand);
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "LS_16?")
        {
            var rts = rt2.Split(',');
            if (rts.Length == 16) rt = string.Join(",", rts.Select(s => (int.Parse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) ^ 0x1).ToString(CultureInfo.InvariantCulture)));
        }
        else if (IsStsQuery(devCommand))
        {
            if (rt2 == "0") rt = "1";
            else if (rt2 == "1") rt = "0";
            else rt = $"Er: Unexpected reply '{rt2}' to '{devCommand}' by _postgetholdoffstatus().";
        }
        else rt = $"Er: Unexpected caller {rt2} to '{devCommand}' in _postgetholdstatus().";
        return rt;
    }

    private string PostGetSpeedSelection(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (rt2.Length == 4 && rt2.EndsWith("SPD", StringComparison.Ordinal)) rt = rt2[0].ToString();
        else
        {
            var (v, _) = SubCheckIsInteger("", [rt2]);
            if (v.Length != 0) rt = v;
        }
        return rt;
    }

    private string PostGetAccRateCode(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        var (v, _) = SubCheckIsInteger("", [rt2]);
        if (v.Length != 0) rt = I(long.Parse(v, CultureInfo.InvariantCulture));
        return rt;
    }

    private string PostGetAccRateValue(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        rt = PostGetAccRateCode(rt, devCommand);
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        int cd = int.Parse(rt2, CultureInfo.InvariantCulture);
        if (Fw != null && cd >= 0 && cd < Fw.AccRateCount) rt = Fw.AccRateCodeText[cd];
        return rt;
    }

    private string PostSetAcsControl(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (rt2.Length <= 5) { }
        else if (devCommand.StartsWith("ACS?", StringComparison.Ordinal))
        {
            if (rt2[..4] == devCommand[4..])
            {
                rt2 = rt2[5..];
                if (rt2.Length > 0 && rt2[^1] == '/') rt2 = rt2[..^1];
                rt = string.Join(" ", rt2.Split('/'));
            }
        }
        return rt;
    }

    private string PostGetLanSrq(string rt, string devCommand)
    {
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string rt2 = rt;
        rt = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (devCommand == "LN_SRQ?G")
        {
            if (rt2.Length == 4 && int.TryParse(rt2, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int v))
            {
                string bits = Convert.ToString(v, 2).PadLeft(NumberOfChannel, '0');
                char[] arr = bits.ToCharArray();
                Array.Reverse(arr);
                rt = string.Join(",", arr.Select(c => c.ToString()));
                return rt;
            }
        }
        return rt;
    }

    private string PostGetTimingOutFixChannel(string rt, string devCommand)
    {
        if (rt == "Ok:" && !string.IsNullOrEmpty(devCommand)) rt = devCommand;
        return PostGetOnOff(rt, devCommand);
    }

    private string PostGetRemote(string rt, string devCommand)
    {
        string rt2 = $"Er: Unexpected reply {rt} to '{devCommand}'";
        if (rt.StartsWith('R')) rt2 = "1";
        else if (rt.StartsWith('L')) rt2 = "0";
        return rt2;
    }

    private string PostGetOnOff(string rt, string devCommand)
    {
        rt = rt.ToUpperInvariant();
        switch (rt)
        {
            case "": return "Er: No Reply.";
            case "EN": case "ON": case "YES": case "READY": return "1";
            case "DS": case "OFF": case "NO": case "NOT READY": return "0";
            default: return $"Er: Unexpected reply '{rt}'.";
        }
    }

    // ==================================================================
    // 引数チェック (_check*)
    // ==================================================================
    private (string, string) CheckChSetCommand(string cmd, string[] args, int id, bool checkOnly)
        => (PyFmt(cmd, Hex(id)), "");

    private (string, string) CheckRescanHome(string cmd, string[] args, int id, bool checkOnly)
    {
        string rt2 = ExecCommand(CmdLevel.Channel, "GetHomePosition", [], [id]);
        if (rt2.Contains("Er:", StringComparison.Ordinal)) return ("", rt2);
        if (rt2 == "-") return ("", "Er: NO H.P");
        return (PyFmt(cmd, Hex(id)), "");
    }

    private (string, string) CheckSetAcsControl(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        string errormsg = "Er: Bad parameters.";
        if (args.Length == 0) return (rt, errormsg);
        string buf = string.Join("/", args);
        if (buf.EndsWith('/'))
        {
            buf = buf[..^1];
            if (buf.Length <= 0) return (rt, errormsg);
        }
        var prm = buf.Split('/');
        int lnum = prm.Length;
        if (cmd.StartsWith("ACS?", StringComparison.Ordinal))
        {
            if (lnum != 1) return (rt, errormsg);
        }
        else if (cmd.StartsWith("ACS%", StringComparison.Ordinal))
        {
            if (lnum is not (2 or 4 or 5)) return (rt, errormsg);
        }
        else return (rt, errormsg);

        var rts = new List<string>();
        var (v0, _) = SubCheckIsInteger("", [prm[0]]);
        if (v0.Length == 0) return (rt, "Er: Bad parameters. data no. range is from 0 to 127.");
        long num = long.Parse(v0, CultureInfo.InvariantCulture);
        if (num < 0 || num > 127) return (rt, "Er: Bad parameters. data no. range is from 0 to 127.");
        rts.Add(num.ToString("000", CultureInfo.InvariantCulture));
        if (lnum == 1) return (PyFmt(cmd, ch, string.Join("/", rts)), errormsg);

        string acmd = prm[1].ToUpperInvariant();
        if (lnum == 2)
        {
            if (acmd != "END") return (rt, errormsg);
            rts.Add(acmd);
            return (PyFmt(cmd, ch, string.Join("/", rts)), "");
        }
        var (v2, err2) = SubCheckIsInteger("", [prm[2]]);
        if (v2.Length == 0) return (rt, err2);
        num = long.Parse(v2, CultureInfo.InvariantCulture);
        long min = Fw.PositionMin, max = Fw.PositionMax;
        if (acmd == "TIM") { min = 0; max = 65535; }
        else if (acmd == "ADD") { }
        else if (acmd is "ACC" or "DEC") { min = Fw.SpeedMin; max = Fw.SpeedMax; }
        else return (rt, errormsg);
        if (min > num || num > max)
            return (rt, $"Er: Bad parameters. {acmd} data range is from {min} to {max}.");
        rts.Add(acmd);
        rts.Add(I(num));

        string amotion = prm[3].ToUpperInvariant();
        if (lnum == 4)
        {
            if (amotion is not ("NOP" or "FST" or "SLW")) return (rt, errormsg);
            rts.Add(amotion);
            return (PyFmt(cmd, ch, string.Join("/", rts)), "");
        }
        else // lnum == 5
        {
            if (amotion == "RTE")
            {
                min = 0; max = 115;
                if (Fw.AccRateCount != max + 1)
                    return (rt, $"Er: Unexpected RTE setup length '{Fw.AccRateCount}' in _checksetacscontroll().");
            }
            else if (amotion == "SPD") { min = Fw.SpeedMin; max = Fw.SpeedMax; }
            else return (rt, errormsg);
            var (v4, err4) = SubCheckIsInteger("", [prm[4]]);
            if (v4.Length == 0) return (rt, err4);
            num = long.Parse(v4, CultureInfo.InvariantCulture);
            if (min > num || num > max)
                return (rt, $"Er: Bad parameters. {amotion} data range is from {min} to {max}.");
            rts.Add(amotion);
            rts.Add(I(num));
            return (PyFmt(cmd, ch, string.Join("/", rts)), errormsg);
        }
    }

    /// <summary>SETCH / TMGCH の照会・設定。'-' の位置は現在の割り当てから自動で埋める。</summary>
    private (string, string) CheckSetChannel(string cmd, string[] args, int id, bool checkOnly)
    {
        string rt = "";
        string errormsg = "Er: Bad parameters.";
        var cmds = cmd.Split('\t');
        bool issetch = false;
        var rts = new List<string>();
        Dictionary<string, string>? busylist = null;
        string? setchlist = null;
        string remchlist = "";

        foreach (string c2 in cmds)
        {
            string cmd2 = c2;
            errormsg = "Er: Bad parameters.";
            if (cmd2 == "SETCH?")
            {
                rts.Add(cmd2);
                continue;
            }
            else if (cmd2 == "TMGCH?")
            {
                string rt2 = ExecCommand(CmdLevel.Controller, "GetTimingOutChannelFixEnable", [], []);
                if (rt2.Contains("Er:", StringComparison.Ordinal)) return (rt, rt2);
                if (rt2 == "0") cmd2 = cmd2.Replace("TMG", "SET");
                rts.Add(cmd2);
            }
            else if (cmd2.Length >= 6 && (cmd2[..6] == "SETCH%" || cmd2[..6] == "TMGCH%"))
            {
                string val = args[0].ToUpperInvariant();
                if (setchlist == null)
                {
                    if (val.Length != 4) return (rt, errormsg);
                    if (val.Length != val.Distinct().Count())
                    {
                        string valc = val.Replace("-", "");
                        if (valc.Length != valc.Distinct().Count()) return (rt, errormsg);
                    }
                    foreach (char v in val)
                    {
                        if (v == '-') continue;
                        var (hid, _) = SubCheckIsHex("", [v.ToString()]);
                        if (hid.Length == 0) return (rt, errormsg);
                        int id2 = int.Parse(hid, CultureInfo.InvariantCulture);
                        if (!(0 <= id2 && id2 < NumberOfChannel)) return (rt, errormsg);
                    }
                }
                if (busylist == null)
                {
                    string rt2 = ExecCommand(CmdLevel.Controller, "IsBusy", [], []);
                    if (rt2.Contains("Er:", StringComparison.Ordinal)) return (rt, rt2);
                    busylist = LastBusyStatus;
                }
                string selchcmd = cmd2[..5] + "?";
                if (selchcmd == "TMGCH?")
                {
                    string rt2 = ExecCommand(CmdLevel.Controller, "GetTimingOutChannelFixEnable", [], []);
                    if (rt2.Contains("Er:", StringComparison.Ordinal)) return (rt, rt2);
                    if (rt2 == "0")
                    {
                        if (issetch) continue;
                        selchcmd = selchcmd.Replace("TMG", "SET");
                        cmd2 = cmd2.Replace("TMG", "SET");
                    }
                }
                if (selchcmd.StartsWith("SETCH", StringComparison.Ordinal)) issetch = true;
                string r = DeviceQuery(selchcmd);
                if (r.Contains("Er:", StringComparison.Ordinal)) return (rt, r);
                if (r.Length != 4) return (rt, $"Er: Unexpected reply '{r}' to '{selchcmd}' in _checksetchannel().");
                string selchlist = r;
                if (setchlist == null)
                {
                    setchlist = val;
                    remchlist = selchlist;
                    foreach (char sc in setchlist)
                    {
                        if (sc == '-') continue;
                        string setid = I(Convert.ToInt32(sc.ToString(), 16));
                        string hexSetid = sc.ToString();
                        if (busylist.TryGetValue(setid, out var bsy))
                        {
                            if (!issetch && bsy == "1") return (rt, "Er: Busy");
                        }
                        if (remchlist.Contains(hexSetid, StringComparison.Ordinal)) remchlist = remchlist.Replace(hexSetid, "");
                    }
                }
                for (int i = 0; i < selchlist.Length; i++)
                {
                    if (setchlist[i] == '-')
                    {
                        if (remchlist.Length <= 0) return (rt, $"Er: Unexpected error no remlist at loop({i}) in _checksetchannel().");
                        int p = setchlist.IndexOf('-');
                        setchlist = setchlist[..p] + remchlist[0] + setchlist[(p + 1)..];
                        remchlist = remchlist[1..];
                    }
                    string selid = I(Convert.ToInt32(selchlist[i].ToString(), 16));
                    if (busylist.TryGetValue(selid, out var b2))
                    {
                        if (b2 == "1") return (rt, "Er: Busy");
                    }
                    else errormsg = $"Er: Unexpected id parameter '{selid}' in _checksetchannel().";
                }
                val = setchlist;
                rts.Add(PyFmt(cmd2, val));
            }
            else return (rt, errormsg);
        }
        rt = string.Join("\t", rts);
        return (rt, errormsg);
    }

    private (string, string) CheckSetTimingOut(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string cmd2 = cmd.Length >= 4 ? cmd[..4] : cmd;
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        string errormsg = $"Er: Unexpected cmd parameter '{cmd}' in _checksettimingout().";

        if (cmd == "TMGFX?")
        {
            rt = Fw.IsCommandSupported("TMGFX") ? cmd : "-";
        }
        else if (cmd.Length >= 6 && cmd[..6] == "TMGFX ")
        {
            var (rt2, err2) = CheckSetOnOff(cmd, args, id, checkOnly);
            if (rt2.Length == 0) return (rt2, err2);
            if (Fw.IsCommandSupported("TMGFX")) rt = rt2;
            else
            {
                if (rt2.Contains("DS", StringComparison.Ordinal)) rt = "-";
                else return (rt, "Er: Only value 0(=OFF) is supported at this device.");
            }
        }
        else if (cmd2 is "TMGI" or "TMGS" or "TMGE")
        {
            var (rt2, err2) = CheckSetRange(cmd, args, id, checkOnly);
            if (rt2.Length == 0) return (rt2, err2);
            rt = rt2;
            errormsg = SubCheckIsInteger("", args).err;
        }
        else if (cmd2 == "TMGM")
        {
            string val = args[0];
            errormsg = "Er: Bad parameters. Value is 0 to 5.";
            if (val is "0" or "1" or "2" or "3" or "4" or "5") rt = PyFmt(cmd, ch, val);
        }
        else if (cmd2 == "TMG%")
        {
            var (rt2, err2) = CheckSetOnOff("", args, id, checkOnly);
            if (rt2.Length == 0) return (rt2, err2);
            rt = rt2 == "1" ? PyFmt(cmd, "R", ch) : PyFmt(cmd, "C", ch);
        }
        else return (rt, errormsg);
        return (rt, errormsg);
    }

    private (string, string) CheckMovePosition(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        var (rt2, errormsg) = SubCheckIsInteger("", [args[0]]);
        if (rt2.Length == 0) return (rt, errormsg);
        long val = long.Parse(rt2, CultureInfo.InvariantCulture);
        long min = Fw.PositionMin, max = Fw.PositionMax;
        string cbk = "";
        long cpos;
        if (args.Length >= 4)
        {
            var (p, _) = SubCheckIsInteger("", [args[3]]);
            if (p.Length == 0) return (rt, errormsg);
            cpos = long.Parse(p, CultureInfo.InvariantCulture);
        }
        else
        {
            string pos = DeviceGetPosition(id);
            if (pos.Contains("Er:", StringComparison.Ordinal)) return (rt, pos);
            cpos = long.Parse(pos, CultureInfo.InvariantCulture);
        }
        long rval = val;
        if (cmd.StartsWith("REL", StringComparison.Ordinal))
        {
            rval = cpos + val;
            if (!(min <= rval && rval <= max)) return (rt, "Er: Out of range.");
        }
        if (!(min <= rval && rval <= max)) return (rt, "Er: Out of range.");

        if (args.Length >= 2)
        {
            string a1 = args[1];
            if (a1.Length == 0) cbk = "";
            else if (a1 is "B" or "S") cbk = a1;
            else return ("", $"Er: Invalid backlash mode in cmd '{cmd}'.");
        }
        else
        {
            string bk = DeviceGetCancelBacklash(id);
            if (bk.Contains("Er:", StringComparison.Ordinal)) return (rt, bk);
            long cb = long.Parse(bk, CultureInfo.InvariantCulture);
            if (cb > 0 && (rval - cpos) > 0) cbk = "B";
            else if (cb < 0 && (rval - cpos) < 0) cbk = "B";
        }
        rt = PyFmt(cmd, ch, cbk, I(val));
        rt = $"LN_SRQ{ch}1\t" + rt;
        return (rt, errormsg);
    }

    private (string, string) CheckSetHpValue(string cmd, string[] args, int id, bool checkOnly)
    {
        if (Fw == null) return ("", ErrNoInit);
        if (args[0] == "-") return ("-", "");
        return CheckSetRange(cmd, args, id, checkOnly);
    }

    private (string, string) CheckSetSpeedCurrent(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        var (rt2, errormsg) = SubCheckIsInteger("", args);
        if (rt2.Length == 0) return (rt2, errormsg);
        long val = long.Parse(rt2, CultureInfo.InvariantCulture);
        long min = Fw.SpeedMin, max = Fw.SpeedMax;
        if (min <= val && val <= max) rt = PyFmt(cmd, ch, rt2);
        else errormsg = $"Er: Speed range is from {min} to {max}.";
        // 停止中のチャネルには何も送らない (Python 版と同じ。範囲外でも停止中なら "-" になる)
        if (DeviceGetFlgBusy(id) == "0") rt = "-";
        return (rt, errormsg);
    }

    private (string, string) CheckSetSpeedValue(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        var (rt2, errormsg) = SubCheckIsInteger("", args);
        if (rt2.Length == 0) return (rt2, errormsg);
        long val = long.Parse(rt2, CultureInfo.InvariantCulture);
        long min = Fw.SpeedMin, max = Fw.SpeedMax;
        if (min <= val && val <= max) rt = PyFmt(cmd, ch, rt2);
        else errormsg = $"Er: Speed range is from {min} to {max}.";
        return (rt, errormsg);
    }

    private (string, string) CheckSetAccRateCode(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        var (rt2, errormsg) = SubCheckIsInteger("", args);
        if (rt2.Length == 0) return (rt2, errormsg);
        long val = long.Parse(rt2, CultureInfo.InvariantCulture);
        long min = 0, max = Fw.AccRateCount - 1;
        if (min <= val && val <= max) rt = PyFmt(cmd, ch, rt2);
        else errormsg = $"Er: Acc code is from {min} to {max}.";
        return (rt, errormsg);
    }

    private (string, string) CheckSetAccRateValue(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        if (Fw == null) return ("", ErrNoInit);
        var (rt2, errormsg) = SubCheckIsFloat("", args);
        if (rt2.Length == 0) return (rt2, errormsg);
        double val = double.Parse(rt2, CultureInfo.InvariantCulture);
        int code = Fw.AccRateCount - 1;
        for (int i = 1; i < Fw.AccRateCount; i++)
        {
            if (Fw.AccRateValue(i) < val) { code = i - 1; break; }
        }
        string rt = PyFmt(cmd, ch, code.ToString("000", CultureInfo.InvariantCulture));
        return (rt, errormsg);
    }

    private (string, string) CheckChSetup(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string val = args[0].ToUpperInvariant();
        string rt = "";
        string errormsg = "";
        if (cmd.StartsWith("SETMT", StringComparison.Ordinal))
        {
            errormsg = "Er: Bad parameters.";
            if (val.Length == 4 && val[0] is '0' or '1' && val[1] is '0' or '1' && val[2] is '0' or '1' or '2' && val[3] is '0' or '1' or '2')
                rt = val;
        }
        else if (cmd.StartsWith("SETLS", StringComparison.Ordinal))
        {
            errormsg = "Er: Bad parameters.";
            if (val.Length == 8 && val[4] == '0') rt = val.All(c => c is '0' or '1') ? val : "";
        }
        else if (cmd.StartsWith("SETHP", StringComparison.Ordinal))
        {
            errormsg = "Er: Bad parameters.";
            if (val.Length == 4 && val[0] == '0') rt = val.All(c => c is '0' or '1') ? val : "";
        }
        else if (cmd.StartsWith("STOPMD", StringComparison.Ordinal))
        {
            errormsg = "Er: Bad parameters.";
            if (val.Length == 2) rt = val.All(c => c is '0' or '1') ? val : "";
        }
        if (rt.Length == 0) return (rt, errormsg);
        return (PyFmt(cmd, ch, rt), errormsg);
    }

    private (string, string) CheckSetRange(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        string rt = "";
        if (Fw == null) return (rt, ErrNoInit);
        var (rt2, errormsg) = SubCheckIsInteger("", args);
        if (rt2.Length == 0) return (rt, errormsg);
        long val = long.Parse(rt2, CultureInfo.InvariantCulture);
        long min = Fw.PositionMin, max = Fw.PositionMax;
        string valname = "Pulse";
        if (cmd.StartsWith("B%", StringComparison.Ordinal)) { min = -9999; max = 9999; valname = "Backlash"; }
        else if (cmd.StartsWith("SETJG", StringComparison.Ordinal)) { min = 1; max = 9999; valname = "Jog pulse"; }
        else if (cmd.StartsWith("TMGI", StringComparison.Ordinal)) { min = 1; valname = "Timing out interval"; }
        if (min <= val && val <= max)
        {
            if (cmd.StartsWith("B%", StringComparison.Ordinal))
                rt2 = (val >= 0 ? "+" : "-") + Math.Abs(val).ToString("0000", CultureInfo.InvariantCulture);
            rt = PyFmt(cmd, ch, rt2);
        }
        else errormsg = $"Er: Bad parameters. {valname} range is from {min} to {max}.";
        return (rt, errormsg);
    }

    private (string, string) CheckSetOnOff(string cmd, string[] args, int id, bool checkOnly)
    {
        string ch = Hex(id);
        var (val, errormsg) = SubCheckSetOnOff("", args);
        if (val.Length == 0) return (val, errormsg);
        string rt = val;
        errormsg = $"Er: Unexpected cmd parameter '{cmd}' in _checkchsetonoff().";
        if (cmd.StartsWith("HOLD", StringComparison.Ordinal)) rt = PyFmt(cmd, ch, val == "1" ? "ON" : "OFF");
        else if (cmd.StartsWith("ALL_REP", StringComparison.Ordinal)) rt = PyFmt(cmd, val == "1" ? "EN" : "DS");
        else if (cmd.StartsWith("TMGFX", StringComparison.Ordinal)) rt = PyFmt(cmd, val == "1" ? "EN" : "DS");
        else if (cmd.StartsWith("ACS", StringComparison.Ordinal)) rt = PyFmt(cmd, val == "1" ? "P" : "C", ch);
        return (rt, errormsg);
    }

    private (string, string) CheckSetRemLocByArg(string cmd, string[] args, int id, bool checkOnly)
    {
        string val = args[0].ToUpperInvariant();
        string rt = "";
        if (val == "1") rt = "REM";
        else if (val == "0") rt = "LOC";
        else if (val is "REM" or "LOC") rt = val;
        return (rt, "Er: Bad parameters.");
    }
}

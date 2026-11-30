using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c16Client;

// STARS からのコマンド処理 (旧 handler / sub_channelhandler など)。
internal sealed partial class Pm16cApp
{
    private static bool HasEr(string s) => s.Contains("Er:", StringComparison.Ordinal);

    private static bool IsEventOrReply(string message) => message.Length > 0 && (message[0] == '@' || message[0] == '_');

    /// <summary>チャネル指定 (名前またはアドレス) を名前に直す。</summary>
    private bool TryResolveChannel(string val, out string name, out string address)
    {
        if (_chAddr.TryGetValue(val, out var a)) { name = val; address = a; return true; }
        foreach (var kv in _chAddr)
            if (kv.Value == val) { name = kv.Key; address = val; return true; }
        name = ""; address = "";
        return false;
    }

    // ------------------------------------------------------------------
    // 受信ハンドラ
    // ------------------------------------------------------------------
    private void Handler(string from, string to, string mess)
    {
        string command = mess, parameter = "";
        int sp = mess.IndexOf(' ');
        if (sp >= 0) { command = mess[..sp]; parameter = mess[(sp + 1)..]; }
        var parameters = parameter.Length == 0 ? new List<string>() : parameter.Split(' ').ToList();
        // 応答には受け取った綴りをそのまま返し、解釈には正規の綴りを使う
        string echo = parameter.Length == 0 ? command : command + " " + parameter;
        command = CanonCommand(command);
        // help の引数はコマンド名なので、同じようにそろえる
        if (command == "help" && parameters.Count == 1) parameter = parameters[0] = CanonCommand(parameters[0]);
        string message = parameter.Length == 0 ? command : command + " " + parameter;
        DebugOut($"STARS RCV: {from}>{to} {mess}");

        string dest = "";
        string rt = "";

        // getversion はノード本体とチャネルで共通
        if (message == "getversion" && (to == _nodeName
            || (to.StartsWith(_nodeName + ".", StringComparison.Ordinal) && _chAddr.ContainsKey(to[(_nodeName.Length + 1)..]))))
        {
            dest = $"{to}>{from} @{echo} {Program.Version}";
        }
        else if (to.StartsWith(_nodeName + ".", StringComparison.Ordinal))
        {
            string channelName = to[(_nodeName.Length + 1)..];
            if (channelName.Length > 0 && _chAddr.TryGetValue(channelName, out var address))
            {
                rt = SubChannelHandler(command, parameters, channelName, address);
                if (rt.Length != 0) dest = $"{to}>{from} @{echo} {rt}";
            }
            else
            {
                if (IsEventOrReply(message)) return;
                rt = $"Er: Bad node. '{channelName}'";
                dest = $"{_nodeName}>{from} @{echo} {rt}";
            }
        }
        else if (to == _nodeName)
        {
            string? d = NodeHandler(from, to, command, parameter, parameters, message, echo);
            if (d == null) return;
            dest = d;
        }
        else
        {
            if (IsEventOrReply(message)) return;
            rt = $"Er: Bad node. '{to}'";
            dest = $"{_nodeName}>{from} @{echo} {rt}";
        }

        if (_pm16c04Compatible && command == "GetHomePosition")
        {
            if (!HasEr(dest) && dest.EndsWith(" -", StringComparison.Ordinal))
                dest = dest.Replace(" -", " Er: NO H.P");
        }
        if (dest.Length != 0)
        {
            _lastSendTime = Now();
            if (!StarsSend(dest)) _term = true;
        }
    }

    /// <summary>ノード (コントローラ) 宛のコマンド。送る応答文字列を返す。何も返さないときは null。</summary>
    private string? NodeHandler(string from, string to, string command, string parameter, List<string> parameters, string message, string echo)
    {
        string rt;
        string Reply(string r) => $"{to}>{from} @{echo} {r}";

        var dobjmt = DevCmdObject("CH", command);
        var dobjgb = DevCmdObject("CTL", command);

        if (IsEventOrReply(message)) return null;
        else if (command == "GetCtlIsBusy") return Reply("0");
        else if (command == "GetAllReplyEnable" || command == "SetAllReplyEnable") return Reply(AllReplyEnable(command, parameters));
        else if (command == "SendRawCommand")
        {
            rt = _rawEnable ? SendRawCommand(parameter.Trim()) : "Er: Set RawEnable to true in the config file.";
            return Reply(rt);
        }
        else if (message == "getversionno") return Reply(Version);
        else if (message == "hello") return Reply("Nice to meet you.");
        else if (message == "help") return Reply(GetHelpString("ALL", ""));
        else if (command == "help" && parameters.Count == 1) return Reply(GetHelpString("ALL", parameters[0]));
        else if (message == "terminate")
        {
            _term = true;
            return Reply("Ok:");
        }
        else if (message is "GetMotorList" or "listnodes") return Reply(string.Join(" ", _chNames));
        else if (message == "GetChannelList") return Reply(string.Join(",", _chNames));
        else if (command == "GetMotorNumber" && parameters.Count == 1)
        {
            int idx = _chNames.IndexOf(parameters[0]);
            return Reply(idx >= 0 ? idx.ToString(CultureInfo.InvariantCulture) : "Er: Bad parameters.");
        }
        else if (command == "GetMotorName" && parameters.Count == 1)
        {
            rt = "Er: Bad parameters.";
            var (v, _) = _dc.SubCheckIsInteger("", parameters.ToArray());
            if (v.Length != 0)
            {
                long id = long.Parse(v, CultureInfo.InvariantCulture);
                if (id >= 0 && id < _chNames.Count) rt = _chNames[(int)id];
            }
            return Reply(rt);
        }
        else if (message == "GetAccRateList") return Reply(string.Join(" ", _dc.DeviceGetAccCodeList()));
        else if (message == "flushdata")
        {
            FlushData();
            return Reply("Ok:");
        }
        else if (message == "flushdatatome")
        {
            FlushData("", from);
            return Reply("Ok:");
        }
        else if (command is "Remote" or "Local" or "SetFunction")
        {
            rt = _dc.ExecCommand(CmdLevel.Controller, command, parameters, []);
            if (!HasEr(rt))
            {
                string r2 = GetDeviceControllerValue(false, "GetFunction");
                if (!HasEr(r2))
                {
                    _isRemote = r2;
                    SendEvent("", "_ChangedFunction " + _isRemote);
                }
            }
            return Reply(rt);
        }
        else if (command == "Select" && parameters.Count == 2)
        {
            rt = "Er: Bad parameters.";
            string posch = parameters[0].ToUpperInvariant();
            if (posch is "A" or "B" or "C" or "D")
            {
                int idx = posch[0] - 'A';
                var (v, _) = _dc.SubCheckIsInteger("", [parameters[1]]);
                if (v.Length != 0)
                {
                    long id = long.Parse(v, CultureInfo.InvariantCulture);
                    if (id >= 0 && id < _chNames.Count)
                    {
                        string ch = id.ToString("x", CultureInfo.InvariantCulture);
                        var chlist = new[] { '-', '-', '-', '-' };
                        chlist[idx] = ch[0];
                        rt = _dc.ExecCommand(CmdLevel.Controller, command, [new string(chlist)], []);
                    }
                }
            }
            return Reply(rt);
        }
        else if (command == "Select" && parameters.Count == 1 && parameter.Length == 4)
        {
            rt = _dc.ExecCommandList(CmdLevel.Controller, command, [parameters.ToArray()], []);
            return Reply(rt);
        }
        else if (command is "GetValue" or "GetLimitStatus" or "IsBusy")
            return Reply(GetValuesCommand(command, parameters));
        else if (dobjmt != null && message is not ("Stop" or "StopEmergency"))
            return Reply(ChannelCommandsAtNode(command, parameters, dobjmt));
        else if (dobjgb != null)
        {
            rt = "Er: Bad parameters.";
            if (parameters.Count == dobjgb.ArgNum)
            {
                rt = "Ok:";
                if (!dobjgb.IsAllowLocal && _isRemote == "0") rt = "Er: Local.";
                else if (!dobjgb.IsAllowBusy)
                {
                    foreach (string cn in _chNames)
                        if (GetFlgBusy(cn, true) == "1") { rt = "Er: Busy."; break; }
                }
                if (!HasEr(rt)) rt = _dc.ExecCommand(CmdLevel.Controller, command, parameters, []);
                if (!HasEr(rt) && dobjgb.IsMotionCommand)
                    foreach (string cn in _chNames) SetLocalFlgBusy(cn, "1");
            }
            return Reply(rt);
        }
        else
        {
            rt = "Er: Bad command or parameters.";
            if (parameters.Count >= 1)
            {
                var channelNameList = parameters[0].Split(',');
                var parameters2 = parameters.Skip(1).ToList();
                if (channelNameList.Length == 1 && TryResolveChannel(channelNameList[0], out string cn, out string addr))
                {
                    string r2 = SubChannelHandler(command, parameters2, cn, addr);
                    if (r2.Length != 0) rt = r2;
                }
            }
            return Reply(rt);
        }
    }

    // ------------------------------------------------------------------
    // GetValue / GetLimitStatus / IsBusy (ノード宛。全チャネルまたはチャネル指定)
    // ------------------------------------------------------------------
    private string GetValuesCommand(string command, List<string> parameters)
    {
        string rt = "Er: Bad parameters.";
        if (parameters.Count == 0)
        {
            rt = GetDeviceChannelValue("", false, command) ?? "";
        }
        else if (_useMultiValues && parameters.Count == _chNames.Count)
        {
            // 1 / 0 / - の並びで取得するチャネルを選ぶ
            rt = "Ok:";
            foreach (string v in parameters)
                if (v is not ("0" or "1" or "-")) { rt = "Er: Bad parameters."; break; }
            if (!HasEr(rt)) rt = GetDeviceChannelValue("", false, command) ?? "";
            if (!HasEr(rt))
            {
                var values = rt.Split(',');
                var rets = new List<string>();
                for (int i = 0; i < parameters.Count; i++) rets.Add(parameters[i] == "1" ? values[i] : "-");
                rt = string.Join(",", rets);
            }
        }
        else if (parameters.Count == 1)
        {
            var p2 = parameters[0].Split(',');
            var idxs = new List<int>();
            if (_useMultiValues || p2.Length == 1)
            {
                rt = "Ok:";
                foreach (string val in p2)
                {
                    if (val.Length > 0 && val.All(c => c < 128) && val.All(char.IsAsciiDigit))
                    {
                        if (_chAddr.ContainsValue(val)) idxs.Add(int.Parse(val, CultureInfo.InvariantCulture));
                        else { rt = "Er: Bad parameters."; break; }
                    }
                    else if (_chAddr.TryGetValue(val, out var a)) idxs.Add(int.Parse(a, CultureInfo.InvariantCulture));
                    else { rt = "Er: Bad parameters."; break; }
                }
            }
            else rt = "Er: Bad parameters.";
            if (!HasEr(rt)) rt = GetDeviceChannelValue("", false, command) ?? "";
            if (!HasEr(rt))
            {
                var values = rt.Split(',');
                rt = string.Join(",", idxs.Select(i => values[i]));
            }
        }
        return rt;
    }

    // ------------------------------------------------------------------
    // チャネル向けコマンドをノードに送った場合 (全チャネル / フィルタ / チャネル指定)
    // ------------------------------------------------------------------
    private string ChannelCommandsAtNode(string command, List<string> parameters, DeviceCommand dobjmt)
    {
        string rt = "Er: Bad parameters.";
        int argnum = dobjmt.ArgNum;
        bool isAllowBusy = dobjmt.IsAllowBusy;
        bool isMotion = dobjmt.IsMotionCommand;
        bool isReference = dobjmt.IsReferenceCommand;
        bool isAllowLocal = dobjmt.IsAllowLocal;
        bool isLocal = false;
        List<string> parameters2 = parameters;
        if (parameters.Count == 1) parameters2 = parameters[0].Split(',').ToList();

        // 全チャネル
        if (_useMultiValues && argnum == 0 && parameters.Count == 0)
        {
            // 全軸を一度に動かす指定はできない。チャネルの指定が必要
            if (isMotion) return "Er: Bad parameters. Channel is not specified.";

            rt = "Ok:";
            if (!isAllowLocal && _isRemote == "0") rt = "Er: Local.";
            else
            {
                foreach (string cn in _chNames)
                {
                    if (!isAllowBusy && GetFlgBusy(cn, true) == "1") { rt = "Er: Busy."; break; }
                }
            }
            if (!HasEr(rt))
            {
                rt = GetDeviceChannelValue("", isLocal, command) ?? "";
                if (!HasEr(rt))
                {
                    var rts = rt.Split(' ');
                    rt = isReference ? string.Join(",", rts) : rts[0];
                }
            }
        }
        // フィルタ (1/0/- の並び、または値の並び)
        else if (_useMultiValues && (argnum is 0 or 1) && parameters2.Count == _chNames.Count)
        {
            var replyList = new List<string>();
            rt = "Ok:";
            foreach (bool isCheckOnly in new[] { true, false })
            {
                if (HasEr(rt)) break;
                foreach (string cn in _chNames)
                {
                    int i = ChannelIndex(cn);
                    bool skip = false;
                    string p3 = "";
                    string rt3 = "-";
                    if (argnum == 0)
                    {
                        if (parameters2[i] is "-" or "0") skip = true;
                        else if (parameters2[i] == "1") { }
                        else { rt = "Er: Bad parameters."; break; }
                    }
                    else
                    {
                        if (parameters2[i] == "-") skip = true;
                        p3 = parameters2[i];
                    }
                    if (!isAllowLocal && _isRemote == "0") { rt = "Er: Local."; break; }
                    if (!skip)
                    {
                        if (!isAllowBusy && GetFlgBusy(cn, true) == "1") { rt = "Er: Busy."; break; }
                        if (isCheckOnly)
                        {
                            // 1 チャネルでも値が不正なら、どのチャネルも実行しない
                            string[] checkArgs = argnum == 0 ? [] : [p3];
                            string r2 = _dc.ExecCommand(CmdLevel.Channel, command, checkArgs, [i], checkOnly: true);
                            if (HasEr(r2)) { rt = r2; break; }
                            continue;
                        }
                        rt3 = GetDeviceChannelValue(cn, isLocal, command, p3) ?? "";
                        if (HasEr(rt3)) { rt = rt3; break; }
                    }
                    if (isCheckOnly) continue;
                    if (isReference)
                    {
                        replyList.Add(rt3);
                        rt = string.Join(" ", replyList);
                    }
                    if (!skip && isMotion) SetLocalFlgBusy(cn, "1");
                }
            }
        }
        // チャネル名(アドレス)を先頭に付けた指定
        else if (parameters.Count >= 1)
        {
            var channelNameList = parameters[0].Split(',').ToArray();
            parameters2 = parameters.Skip(1).ToList();
            if (channelNameList.Length == 1)
            {
                if (TryResolveChannel(channelNameList[0], out string cn, out string addr))
                    rt = SubChannelHandler(command, parameters2, cn, addr);
                else rt = "Er: Bad parameters.";
            }
            else if (_useMultiValues && (argnum is 0 or 1) && parameters2.Count == argnum)
            {
                var valueList = new List<string>();
                rt = "Ok:";
                if (argnum == 1)
                {
                    valueList = parameters2[0].Split(',').ToList();
                    if (valueList.Count != channelNameList.Length) rt = "Er: Bad parameters.";
                }
                if (!HasEr(rt))
                {
                    for (int i = 0; i < channelNameList.Length; i++)
                    {
                        if (TryResolveChannel(channelNameList[i], out string cn, out _)) channelNameList[i] = cn;
                        else { rt = "Er: Bad parameters."; break; }
                    }
                }
                if (channelNameList.Length != channelNameList.Distinct().Count()) rt = "Er: Duplicate channels assigned.";
                if (!HasEr(rt))
                {
                    var replyList = new List<string>();
                    foreach (bool isCheckOnly in new[] { true, false })
                    {
                        if (HasEr(rt)) break;
                        for (int i = 0; i < channelNameList.Length; i++)
                        {
                            rt = "Ok:";
                            string cn = channelNameList[i];
                            int id = ChannelIndex(cn);
                            var valueList2 = new List<string>();
                            if (argnum == 1) valueList2.Add(valueList[i]);
                            if (!isAllowLocal && _isRemote == "0") { rt = "Er: Local."; break; }
                            if (!isAllowBusy && GetFlgBusy(cn, true) == "1") { rt = "Er: Busy."; break; }
                            string r2 = _dc.ExecCommand(CmdLevel.Channel, command, valueList2, [id], checkOnly: isCheckOnly);
                            if (HasEr(r2)) { rt = r2; break; }
                            if (isCheckOnly) continue;
                            if (isReference)
                            {
                                replyList.Add(r2);
                                rt = string.Join(",", replyList);
                            }
                            if (isMotion) SetLocalFlgBusy(cn, "1");
                        }
                    }
                }
            }
        }
        return rt;
    }

    // ------------------------------------------------------------------
    // チャネル宛 (pm16c16.<チャネル名>)
    // ------------------------------------------------------------------
    private string SubChannelHandler(string command, List<string> parameters, string channelName, string address)
    {
        string rt = "";
        var dobjmt = DevCmdObject("CH", command);
        int id = int.Parse(address, CultureInfo.InvariantCulture);

        if (command.StartsWith('@') || command.StartsWith('_')) return rt;
        else if (command == "hello" && parameters.Count == 0) rt = "Nice to meet you.";
        else if (command == "help" && parameters.Count == 0) rt = GetHelpString("CH", "");
        else if (command == "help" && parameters.Count == 1) rt = GetHelpString("CH", parameters[0]);
        else if (command == "GetMotorNumber" && parameters.Count == 0) rt = address;
        else if (command == "Select" && parameters.Count == 1)
        {
            rt = "Er: Bad parameters.";
            string posch = parameters[0].ToUpperInvariant();
            if (posch is "A" or "B" or "C" or "D")
            {
                string ch = id.ToString("X", CultureInfo.InvariantCulture);
                int idx = posch[0] - 'A';
                var chlist = new[] { '-', '-', '-', '-' };
                chlist[idx] = ch[0];
                rt = _dc.ExecCommand(CmdLevel.Controller, command, [new string(chlist)], []);
            }
        }
        else if (command == "GetSelected" && parameters.Count == 0)
        {
            rt = _dc.ExecCommand(CmdLevel.Controller, "GetTimingOutChannel", [], []);
            if (!HasEr(rt))
            {
                string ch = id.ToString("X", CultureInfo.InvariantCulture);
                int pos = rt.IndexOf(ch, StringComparison.Ordinal);
                rt = pos < 0 ? "N" : ((char)(pos + 65)).ToString();
            }
        }
        else if (command == "GetAccRateList") rt = string.Join(" ", _dc.DeviceGetAccCodeList());
        else if (dobjmt == null) rt = "Er: Bad command or parameters.";
        else
        {
            if (dobjmt.IsCheckArgNum && parameters.Count != dobjmt.ArgNum) return "Er: Bad parameters.";
            bool isAllowBusy = dobjmt.IsAllowBusy;
            bool isMotion = dobjmt.IsMotionCommand;
            bool isAllowLocal = dobjmt.IsAllowLocal;

            if (!isAllowLocal && _isRemote == "0") rt = "Er: Local.";
            else if (!isAllowBusy)
            {
                if (GetFlgBusy(channelName, true) == "1") return "Er: Busy.";
            }
            if (!HasEr(rt))
            {
                if (command is "GetValue" or "GetLimitStatus" or "IsBusy")
                    rt = GetDeviceChannelValue(channelName, false, command) ?? "";
                else
                    rt = _dc.ExecCommand(CmdLevel.Channel, command, parameters, [id]);
            }
            if (HasEr(rt)) return rt;

            if (command is "GetValue" or "GetLimitStatus" or "IsBusy")
            {
                string? rt2 = GetDeviceChannelValue(channelName, true, command);
                if (rt2 != rt)
                {
                    if (command == "GetValue")
                    {
                        string? b = GetDeviceChannelValue(channelName, true, "IsBusy");
                        if (b == "0") SetLocalCurrent([channelName], ["1"], "IsBusy", true);
                    }
                    SetLocalCurrent([channelName], [rt], command, false);
                }
            }
            else if (command == "Preset")
            {
                string rt2 = GetDeviceChannelValue(channelName, false, "GetValue") ?? "";
                if (!HasEr(rt2))
                {
                    SetLocalCurrent([channelName], ["1"], "IsBusy", true);
                    SetLocalCurrent([channelName], [rt2], "GetValue", true);
                    SetLocalCurrent([channelName], ["0"], "IsBusy", true);
                }
            }
            if (isMotion) SetLocalFlgBusy(channelName, "1");
        }
        return rt;
    }

    // ------------------------------------------------------------------
    // SendRawCommand / AllReplyEnable
    // ------------------------------------------------------------------
    private string SendRawCommand(string command)
    {
        // 装置へは入力されたままの文字列を送り、種類の判定だけ大文字にそろえて行う
        string raw = command.Trim();
        string cmd = raw.ToUpperInvariant();
        bool isrep = _dc.Fw!.IsCommandSupported("ALL_REP");
        bool isskip = false;
        if (cmd.Contains('?')) isrep = true;
        else if (Regex.IsMatch(cmd, "^S(14|[246])")) isrep = true;
        else if (cmd == "ALL_REP EN") { }
        else if (!_isAllRepEnable) isrep = false;

        if (cmd == "ALL_REP DS")
        {
            _isAllRepEnable = false;
            isskip = true;
        }

        string rt = "Ok:";
        if (cmd.Length == 0) return rt;
        if (isskip) return rt;
        // REST は装置が再起動するので、応答が無くても確かめない
        string rt2 = cmd == "REST" ? _dc.DeviceAct(raw) : _dc.DeviceCommandAct(raw);
        if (HasEr(rt2)) return rt2;
        else if (cmd == "ALL_REP EN")
        {
            if (rt2 == "OK") _isAllRepEnable = true;
        }
        if (rt2.Length != 0 && isrep) rt = rt + " " + rt2;
        if (cmd == "REST") _term = true;
        return rt;
    }

    private string AllReplyEnable(string command, List<string> parameters)
    {
        if (!_dc.Fw!.IsCommandSupported("ALL_REP")) return "Er: Bad command or parameters.";
        if (command == "SetAllReplyEnable")
        {
            string cmd = _dc.ExecCommand(CmdLevel.Controller, command, parameters, [], checkOnly: true);
            if (HasEr(cmd)) return cmd;
            if (_isRemote != "1") return "Er: local";
            _isAllRepEnable = !cmd.Contains("DS", StringComparison.Ordinal);
            return "Ok:";
        }
        return "1";   // GetAllReplyEnable
    }

    // ------------------------------------------------------------------
    // help (旧 stars_getdevicecommandhelpstring)
    // ------------------------------------------------------------------
    private string GetHelpString(string level, string starsCommand)
    {
        if (starsCommand.Length != 0)
        {
            string rt = $"Er: Command '{starsCommand}' not found.";
            DeviceCommand? dobj = null, dobjch = null;
            if (level == "ALL")
            {
                dobj = _dc.CommandObject(starsCommand, CmdLevel.Controller);
                if (dobj == null)
                {
                    dobjch = _dc.CommandObject(starsCommand, CmdLevel.Channel);
                    if (dobjch != null) return dobjch.HelpString[..^1] + " of the specified channal.";
                }
            }
            else if (level == "CTL") dobj = _dc.CommandObject(starsCommand, CmdLevel.Controller);
            else if (level == "CH") dobjch = _dc.CommandObject(starsCommand, CmdLevel.Channel);
            if (dobj != null && dobjch != null) return dobj.HelpString + "|" + dobjch.HelpString;
            if (dobj != null) return dobj.HelpString;
            if (dobjch != null) return dobjch.HelpString;
            // 見つからなければ、前方一致の一覧へ
            _ = rt;
        }

        var clist = new List<string>();
        if (level == "ALL") { clist.AddRange(_dc.CmdCtl.Keys); clist.AddRange(_dc.CmdCha.Keys); }
        else if (level == "CTL") clist.AddRange(_dc.CmdCtl.Keys);
        else if (level == "CH") clist.AddRange(_dc.CmdCha.Keys);
        clist = clist.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        clist.Remove("GetChannelStatus");

        string result = $"Er: Command '{starsCommand}' not found.";
        if (starsCommand.Length == 0) result = string.Join(" ", clist);
        else if (starsCommand.StartsWith('-'))
        {
            var l = clist.Where(s => !s.StartsWith(starsCommand[1..], StringComparison.OrdinalIgnoreCase)).ToList();
            if (l.Count > 0) result = string.Join(" ", l);
        }
        else
        {
            var l = clist.Where(s => s.StartsWith(starsCommand, StringComparison.OrdinalIgnoreCase)).ToList();
            if (l.Count > 0) result = string.Join(" ", l);
        }
        return result;
    }
}

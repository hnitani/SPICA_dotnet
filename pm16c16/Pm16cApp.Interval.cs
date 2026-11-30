using System.Globalization;

namespace Pm16c16Client;

// 定期処理 (旧 interval())。装置の状態を読み、変化があれば STARS イベントを送る。
internal sealed partial class Pm16cApp
{
    private static List<int> DiffIndex(string[] a, string[] b)
    {
        var l = new List<int>();
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++) if (a[i] != b[i]) l.Add(i);
        return l;
    }

    private bool Interval()
    {
        double now = Now();

        // 装置との接続
        if (!_dc.IsConnected)
        {
            string s = _dc.Unresponsive ? "Device not responding." : "Device disconnected.";
            ErrorOut(s);
            _term = true;
            SendMsg(s);
            return false;
        }

        // 無通信が続いたら keepalive
        const double keepAlive = 1800;
        double llap = now - _lastSendTime;
        if (llap < 0) llap = keepAlive;
        if (llap >= keepAlive)
        {
            if (!SendEvent(eventmessage: "_alive"))
            {
                ErrorOut("Could not send keepalive to STARS.");
                _term = true;
                return false;
            }
            _lastSendTime = now;
        }

        if (_dc.DeviceGetIsBusy() == 1) return true;

        // キャッシュを読む
        string[][] pre = new string[3][];
        string[] cmds3 = ["IsBusy", "GetValue", "GetLimitStatus"];
        for (int k = 0; k < 3; k++)
        {
            string buf = GetDeviceChannelValue("", true, cmds3[k]) ?? "";
            if (buf.Contains("Er", StringComparison.Ordinal))
            {
                SendMsg($"{buf} in interval(). [{cmds3[k]}]");
                return false;
            }
            pre[k] = buf.Split(',');
        }

        string destFmt(string buf, string cmd) => $"{buf} in interval(). [{cmd}]";

        // リモート / ローカル
        string isRemote = _isRemote;
        const double rInterval = 2.0;
        string cmd = "GetFunction";
        double rlap = now - (_lastGetTime.TryGetValue(cmd, out var t0) ? t0 : 0);
        if (rlap < 0) rlap = rInterval;
        bool allStop = pre[0].All(v => v == "0");
        bool changedToRemote = false;
        if (isRemote != "1" || allStop)
        {
            if (rlap >= rInterval)
            {
                string buf = GetDeviceControllerValue(false, cmd);
                if (buf.Contains("Er", StringComparison.Ordinal))
                {
                    SendMsg(destFmt(buf, cmd));
                    return false;
                }
                else if (buf is "0" or "1")
                {
                    _lastGetTime[cmd] = now;
                    if (isRemote != buf)
                    {
                        _isRemote = buf;
                        isRemote = buf;
                        if (_isRemote == "1") changedToRemote = true;
                        SendEvent("", "_ChangedFunction " + _isRemote);
                    }
                }
                else
                {
                    SendMsg(destFmt($"Unexpected reply '{buf}'", cmd));
                    return false;
                }
            }
        }

        if (changedToRemote)
        {
            // Python 版は引数 ['1'] を渡していて (このコマンドは引数なし)、実際には実行されずエラーになる。そのまま再現する。
            _dc.ExecCommand(CmdLevel.Controller, "ResetLANSRQFlag", ["1"], []);
            _lastGetTime["ResetLANSRQFlag"] = now;
        }

        // ALL_REP を常に有効にしておく
        if (isRemote == "1" && _dc.Fw!.IsCommandSupported("ALL_REP"))
        {
            const double aInterval = 2.0;
            cmd = "GetAllReplyEnable";
            double alap = now - (_lastGetTime.TryGetValue(cmd, out var t1) ? t1 : 0);
            if (alap < 0) alap = aInterval;
            if (_autoRepEnable != "1" || alap >= aInterval)
            {
                string buf = GetDeviceControllerValue(false, cmd);
                if (buf.Contains("Er", StringComparison.Ordinal))
                {
                    SendMsg(destFmt(buf, cmd));
                    return false;
                }
                else if (buf is "0" or "1")
                {
                    _lastGetTime[cmd] = now;
                    _autoRepEnable = buf;
                    if (buf != "1")
                    {
                        _dc.ExecCommand(CmdLevel.Controller, "SetAllReplyEnable", ["1"], []);
                        _lastGetTime["SetAllReplyEnable"] = now;
                    }
                }
                else
                {
                    SendMsg(destFmt($"Unexpected reply '{buf}'", cmd));
                    return false;
                }
            }
        }

        // 値の更新
        double fInterval = 0.1, vInterval = 0.5;
        if (isRemote == "0") { fInterval = 0.2; vInterval = 1.0; }
        double flap = now - (_lastGetTime.TryGetValue("IsBusy", out var t2) ? t2 : 0);
        double vlap = now - (_lastGetTime.TryGetValue("GetValue", out var t3) ? t3 : 0);
        if (flap < 0) flap = fInterval;
        if (vlap < 0) vlap = vInterval;
        string[] cmdList = [];
        if (vlap >= vInterval || changedToRemote) cmdList = cmds3;
        else if (flap >= fInterval) cmdList = ["IsBusy"];

        if (cmdList.Length == 0) return true;

        var cur = new List<string[]>();
        foreach (string c in cmdList)
        {
            string buf = GetDeviceChannelValue("", false, c) ?? "";
            if (buf.Contains("Er", StringComparison.Ordinal))
            {
                SendMsg(destFmt(buf, c));
                return false;
            }
            _lastGetTime[c] = now;
            cur.Add(buf.Split(','));
        }

        var flist = DiffIndex(pre[0], cur[0]);
        var vlist = new List<int>();
        var llist = new List<int>();
        var clist = new List<int>(flist);
        if (cur.Count > 1)
        {
            vlist = DiffIndex(pre[1], cur[1]);
            llist = DiffIndex(pre[2], cur[2]);
            clist.AddRange(vlist);
            clist.AddRange(llist);
        }
        clist = clist.Distinct().OrderBy(i => i).ToList();

        foreach (int i in clist)
        {
            string name = _chNames[i];
            if (flist.Contains(i))
            {
                if (cur[0][i] == "1")
                {
                    SetLocalCurrent([name], [cur[0][i]], "IsBusy");
                    pre[0][i] = GetDeviceChannelValue(name, true, "IsBusy") ?? "";
                }
                else if (cur[0][i] == "0")
                {
                    // 停止を検出: 値がまだ読まれていなければここで読む
                    if (cur.Count <= 1)
                    {
                        foreach (string c in new[] { "GetValue", "GetLimitStatus" })
                        {
                            string buf = GetDeviceChannelValue("", false, c) ?? "";
                            if (buf.Contains("Er", StringComparison.Ordinal))
                            {
                                SendMsg(destFmt(buf, c));
                                return false;
                            }
                            cur.Add(buf.Split(','));
                            _lastGetTime[c] = now;
                        }
                    }
                    SetLocalCurrent([name], [cur[1][i]], "GetValue", true);
                    pre[1][i] = GetDeviceChannelValue(name, true, "GetValue") ?? "";
                    pre[2][i] = GetDeviceChannelValue(name, true, "GetLimitStatus") ?? "";
                    SetLocalCurrent([name], [cur[0][i]], "IsBusy");
                    pre[0][i] = GetDeviceChannelValue(name, true, "IsBusy") ?? "";
                }
                continue;
            }
            else if (vlist.Contains(i))
            {
                if (cur[0][i] == "0")
                {
                    cur[0][i] = "1";
                    SetLocalCurrent([name], [cur[0][i]], "IsBusy");
                    pre[0][i] = GetDeviceChannelValue(name, true, "IsBusy") ?? "";
                }
                SetLocalCurrent([name], [cur[1][i]], "GetValue");
                pre[1][i] = GetDeviceChannelValue(name, true, "GetValue") ?? "";
                SetLocalCurrent([name], [cur[2][i]], "GetLimitStatus");
                pre[2][i] = GetDeviceChannelValue(name, true, "GetLimitStatus") ?? "";
            }
            else if (llist.Contains(i))
            {
                SetLocalCurrent([name], [cur[2][i]], "GetLimitStatus");
                pre[2][i] = GetDeviceChannelValue(name, true, "GetLimitStatus") ?? "";
            }
        }
        return true;
    }
}

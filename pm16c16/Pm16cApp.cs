using System.Globalization;
using Lib_STARS;

namespace Pm16c16Client;

/// <summary>起動オプション (ノード名と --debug はコマンドライン、他は設定ファイル)。</summary>
internal sealed class Options
{
    public string NodeName = "pm16c16";
    public string StarsServerHost = "localhost";
    public int StarsServerPort = 6057;
    /// <summary>null なら &lt;ノード名&gt;.key。</summary>
    public string? StarsKey;
    public string DeviceHost = "192.168.1.55";
    public int DevicePort = 7777;
    public bool RawEnable;
    public bool Pm16c04Compatible;
    public bool AllReplyEnable;
    public bool Debug;
    public string[] ChannelNames = [];
    /// <summary>"*" 以外の指定。名前または番号。</summary>
    public HashSet<string> LimitStatusChannels = new(StringComparer.Ordinal);
    public bool LimitStatusAll;
}

/// <summary>
/// 旧 pypmc.py (Python) の C# 移植。ツジ電子 PM16C-16 パルスモータコントローラ (16 軸) を
/// STARS ノード <c>pm16c16</c> (+ <c>pm16c16.&lt;チャネル名&gt;</c>) として公開する常駐クライアント。
/// このファイルは状態・起動・メインループ・イベント送出・チャネル値のキャッシュ。
/// コマンド処理は Pm16cApp.Handler.cs、定期処理は Pm16cApp.Interval.cs、装置側は Pm16cDevice*.cs。
/// </summary>
internal sealed partial class Pm16cApp : IDisposable
{
    public const string ScriptName = "pm16c16";
    public const string Version = "1.0";
    public const string VersionDate = "2026-11-25";
    public const string Author = "Yasuko Nagatani";

    private readonly Options _opt;
    private readonly string _nodeName;

    private Pm16cDevice _dc = null!;
    private StarsClient? _st;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _term;

    // チャネル (名前 → アドレス "0".."15")。順序は番号順
    private readonly List<string> _chNames = new();
    private readonly Dictionary<string, string> _chAddr = new(StringComparer.Ordinal);
    private bool[] _limitEvent = [];
    private string?[] _localBusy = [];
    private string?[] _localStatus = [];
    private string?[] _localCurrent = [];
    private bool _useMultiValues = true;

    // STARS 側の状態 (旧 st._xxx)
    private double _lastSendTime;
    private readonly Dictionary<string, double> _lastGetTime = new(StringComparer.Ordinal);
    private bool _rawEnable;
    private string _isRemote = "0";
    private string _autoRepEnable = "0";
    private bool _pm16c04Compatible;
    private bool _isAllRepEnable;

    public Pm16cApp(Options opt)
    {
        _opt = opt;
        _nodeName = opt.NodeName;
    }

    public void RequestStop() { _term = true; _signal.Set(); }

    private static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    /// <summary>--debug のときだけ標準出力に表示する。</summary>
    private void DebugOut(string msg)
    {
        if (_opt.Debug) Console.WriteLine(msg);
    }

    private static void ErrorOut(string msg) => Console.Error.WriteLine(msg);

    private static void Out(string s) => Console.WriteLine(s);

    // ------------------------------------------------------------------
    // 起動
    // ------------------------------------------------------------------
    public int Run()
    {
        // 装置に接続
        _dc = new Pm16cDevice(_opt.DeviceHost, _opt.DevicePort, DebugOut);
        if (!_dc.Connect()) { Out(_dc.LinkError); return 1; }
        while (true)
        {
            string rx = _dc.DeviceReceive(1);
            // 切断されると "Er:" が返り続けるので、ここでやめる
            if (rx.Contains("Er:", StringComparison.Ordinal))
            {
                Out(_dc.LinkError);
                _dc.Disconnect();
                return 1;
            }
            if (rx.Length == 0) break;
        }
        if (!_dc.DeviceInit())
        {
            _dc.Disconnect();
            Out(_dc.Error);
            return 1;
        }

        // チャネル名
        int n = _dc.NumberOfChannel;
        var names = _opt.ChannelNames.ToList();
        if (names.Count > n) names.RemoveRange(n, names.Count - n);
        for (int i = names.Count; i < n; i++)
        {
            string name = "ch" + i.ToString(CultureInfo.InvariantCulture);
            if (names.Contains(name))
            {
                Out($"Channel name generating error '{name}' duplicate");
                _dc.Disconnect();
                return 1;
            }
            names.Add(name);
        }
        if (n <= 2) _useMultiValues = false;
        if (names.Contains("_Alert"))
        {
            Out("Sorry. Channel name '_Alert' is reserved by this program.");
            _dc.Disconnect();
            return 1;
        }

        _limitEvent = new bool[n];
        _localBusy = new string?[n];
        _localStatus = new string?[n];
        _localCurrent = new string?[n];
        var limitList = new HashSet<string>(_opt.LimitStatusChannels, StringComparer.Ordinal);
        for (int i = 0; i < n; i++)
        {
            string name = names[i];
            _chNames.Add(name);
            _chAddr[name] = i.ToString(CultureInfo.InvariantCulture);
            _limitEvent[i] = _opt.LimitStatusAll;
            if (limitList.Remove(name)) _limitEvent[i] = true;
            else if (limitList.Remove(i.ToString(CultureInfo.InvariantCulture))) _limitEvent[i] = true;
        }
        foreach (string ch in limitList)
            Console.Error.WriteLine($"Warning!! LimitStatusChannelList parameter '{ch}' not found in the channel list. Ignored.");

        if (_opt.Debug)
        {
            Out($"starsNodeName#{_nodeName}#");
            Out($"starsServerHost#{_opt.StarsServerHost}#");
            Out($"starsServerPort#{_opt.StarsServerPort}#");
            Out($"deviceHost#{_opt.DeviceHost}#");
            Out($"devicePort#{_opt.DevicePort}#");
            Out($"numberOfChannels#{_chNames.Count}#");
            Out($"ChannelNameList#[{string.Join(", ", _chNames.Select(c => "'" + c + "'"))}]#");
            for (int i = 0; i < n; i++) Out($"{_chNames[i]}.limitstatuseventenable#{(_limitEvent[i] ? "True" : "False")}#");
            Out($"RawEnable#{(_opt.RawEnable ? "True" : "False")}#");
        }

        // STARS 側の状態
        _lastSendTime = Now();
        _rawEnable = _opt.RawEnable;
        _isRemote = "0";
        _autoRepEnable = "0";
        _pm16c04Compatible = _opt.Pm16c04Compatible;
        _isAllRepEnable = _opt.AllReplyEnable;

        // 装置の通知バッファを空にして ALL_REP を有効にする
        while (true)
        {
            string rx = _dc.DeviceReceive(0.05);
            if (rx.Contains("Er:", StringComparison.Ordinal)) { Out(rx); _dc.Disconnect(); return 1; }
            if (rx.Length == 0) break;
        }
        double now = Now();
        if (_dc.Fw!.IsCommandSupported("ALL_REP"))
        {
            string rx = _dc.DeviceAct("ALL_REP EN", 1.0);
            if (rx.Contains("Er:", StringComparison.Ordinal)) { Out(rx); _dc.Disconnect(); return 1; }
            else if (rx == "OK") _isRemote = "1";
            else if (rx == "NG" || rx.Length == 0) { }
            else
            {
                Out($"Er: Unexpected reply '{rx}' to command 'ALL_REP EN'.");
                _dc.Disconnect();
                return 1;
            }
        }
        _lastGetTime["GetAllReplyEnable"] = now;

        // STARS に接続
        _st = StarsClient.Connect(_nodeName, _opt.StarsServerHost, _opt.StarsServerPort, _opt.StarsKey, _signal);
        if (_st == null)
        {
            Out($"Connect error to {_opt.StarsServerHost}:{_opt.StarsServerPort}. (Could not connect Stars server)");
            _dc.Disconnect();
            return 1;
        }

        string cmd = "GetFunction";
        string rt = GetDeviceControllerValue(false, cmd);
        if (rt.Contains("Er:", StringComparison.Ordinal))
        {
            Out(rt);
            _dc.Disconnect();
            return 1;
        }
        _isRemote = rt;
        SendEvent("", "_ChangedFunction " + _isRemote);
        _lastGetTime[cmd] = now;

        foreach (string c in new[] { "IsBusy", "GetValue", "GetLimitStatus" })
        {
            rt = GetDeviceChannelValue("", false, c) ?? "";
            if (rt.Contains("Er", StringComparison.Ordinal))
            {
                Out(rt);
                _dc.Disconnect();
                return 1;
            }
            SetLocalCurrent(_chNames, rt.Split(',').Select(v => (string?)v).ToList(), c);
            _lastGetTime[c] = now;
        }
        if (_pm16c04Compatible) SendEvent("", "_ChangedCtlIsBusy 0");

        StarsSend($"System flgon {_nodeName}._Alert");

        int code = MainLoop();

        Thread.Sleep(1000);
        _dc.Disconnect();
        _st.Dispose();
        _st = null;
        Thread.Sleep(100);
        return code;
    }

    private int MainLoop()
    {
        double lastInterval = 0;
        while (!_term)
        {
            _signal.WaitOne(10);

            bool alive = _st!.Pump((from, to, mess) =>
            {
                try { Handler(from, to, mess); }
                catch (Exception ex) { ErrorOut($"handler error: {ex}"); }
            });
            if (!alive)
            {
                ErrorOut("STARS connection closed.");
                return 1;
            }

            if (!_term && _dc.IsConnected && _dc.Readable())
            {
                try { DeviceSockHandler(); }
                catch (Exception ex) { ErrorOut($"device handler error: {ex}"); }
            }

            if (!_term && Now() - lastInterval >= 0.01)
            {
                try { Interval(); }
                catch (Exception ex) { ErrorOut($"interval error: {ex}"); }
                lastInterval = Now();
            }
        }
        return _dc.IsConnected ? 0 : 1;   // 装置との接続が失われて終了するときは 1
    }

    // ------------------------------------------------------------------
    // STARS への送出
    // ------------------------------------------------------------------
    /// <summary>childnode が "" ならノード自身、それ以外は "ノード名.childnode" から to へイベントを送る。</summary>
    private bool SendEvent(string childnode = "_Alert", string eventmessage = "_Msg", string to = "System")
    {
        string dest = childnode.Length == 0
            ? $"{_nodeName}>{to} {eventmessage}"
            : $"{_nodeName}.{childnode}>{to} {eventmessage}";
        return StarsSend(dest);
    }

    /// <summary>調査用の _Msg (&lt;ノード名&gt;._Alert から)。--debug のときだけ送る。</summary>
    private void SendMsg(string text)
    {
        if (_opt.Debug) StarsSend($"{_nodeName}._Alert>System _Msg {text}");
    }

    /// <summary>装置の通知と切断を知らせる _Msg (ノード自身から)。--debug のときだけ送る。</summary>
    private void SendDeviceMsg(string text)
    {
        if (_opt.Debug) StarsSend($"System _Msg {text}");
    }

    private bool StarsSend(string line)
    {
        DebugOut($"STARS SND: {line}");
        return _st!.SendLine(line);
    }

    // ------------------------------------------------------------------
    // チャネル値のキャッシュ / 装置への問い合わせ (旧 stars_getdevicechannelvalue など)
    // ------------------------------------------------------------------
    private DeviceCommand? DevCmdObject(string level, string starsCommand, bool includeHelpOnly = false)
    {
        var lv = level == "CTL" ? CmdLevel.Controller : CmdLevel.Channel;
        var dobj = _dc.CommandObject(starsCommand, lv);
        if (dobj != null)
        {
            if (!includeHelpOnly && dobj.IsHelpOnly) return null;
            return dobj;
        }
        return null;
    }

    private int ChannelIndex(string channelName) => int.Parse(_chAddr[channelName], CultureInfo.InvariantCulture);

    private string?[] LocalArray(string starsCommand) => starsCommand switch
    {
        "GetValue" => _localCurrent,
        "GetLimitStatus" => _localStatus,
        "IsBusy" => _localBusy,
        _ => [],
    };

    /// <summary>
    /// チャネルの値を得る。local=true ならキャッシュ、false なら装置に問い合わせる。
    /// channelName="" は全チャネル。複数は "," 区切り (名前かアドレスのどちらかで統一)。
    /// 戻り値は "Er:" を含めばエラー。キャッシュ未設定のチャネルは null。
    /// </summary>
    private string? GetDeviceChannelValue(string channelName = "", bool local = false, string starsCommand = "GetValue", string parameters = "")
    {
        var channelList = channelName.Split(',');
        var values = parameters.Split(',');
        var addrlist = new List<int>();
        var dobj = DevCmdObject("CTL", starsCommand);
        string rt = $"Er: Unexpected channelname parameter '{channelName}' in stars_getdevicechannelvalue";

        if (!local)
        {
            if (dobj != null && channelName.Length == 0 && parameters.Length == 0)
            {
                rt = _dc.ExecCommand(CmdLevel.Controller, starsCommand, [], []);
            }
            else
            {
                if (channelName.Length == 0)
                {
                    addrlist = _chNames.Select(ChannelIndex).ToList();
                }
                else
                {
                    bool iskey = false, isval = false;
                    int id = 0;
                    foreach (string cn in channelList)
                    {
                        if (_chAddr.TryGetValue(cn, out var a))
                        {
                            if (isval) break;
                            id = int.Parse(a, CultureInfo.InvariantCulture);
                            iskey = true;
                        }
                        else if (_chAddr.ContainsValue(cn))
                        {
                            if (iskey) break;
                            id = int.Parse(cn, CultureInfo.InvariantCulture);
                            isval = true;
                        }
                        else break;
                        addrlist.Add(id);
                    }
                    if (addrlist.Count != channelList.Length) addrlist.Clear();
                }
                if (addrlist.Count > 0)
                {
                    if (parameters.Length == 0)
                        rt = _dc.ExecCommand(CmdLevel.Channel, starsCommand, [], addrlist);
                    else if (values.Length == addrlist.Count)
                    {
                        var rts = new List<string>();
                        for (int i = 0; i < addrlist.Count; i++)
                        {
                            rt = _dc.ExecCommand(CmdLevel.Channel, starsCommand, [values[i]], [addrlist[i]]);
                            if (rt.Contains("Er:", StringComparison.Ordinal)) break;
                            rts.Add(rt);
                            rt = string.Join(",", rts);
                        }
                    }
                }
            }
        }
        else if (_chAddr.ContainsKey(channelName))
        {
            var arr = LocalArray(starsCommand);
            if (arr.Length == 0) return $"Er: Unexpected starscommand parameter '{starsCommand}' in stars_getdevicechannelvalue";
            return arr[ChannelIndex(channelName)];
        }
        else if (channelName.Length == 0)
        {
            var arr = LocalArray(starsCommand);
            if (arr.Length == 0) return $"Er: Unexpected starscommand parameter '{starsCommand}' in stars_getdevicechannelvalue";
            return string.Join(",", arr.Select(v => v ?? ""));
        }
        return rt;
    }

    private string GetDeviceControllerValue(bool local = false, string starsCommand = "GetFunction")
    {
        string rt = $"Er: Unexpected starscommand parameter '{starsCommand}' in stars_getdevicecontrollervalue";
        if (!local) rt = _dc.ExecCommand(CmdLevel.Controller, starsCommand, [], []);
        return rt;
    }

    private string? GetFlgBusy(string channelName = "", bool local = true)
        => GetDeviceChannelValue(channelName, local, "IsBusy");

    private void SetLocalFlgBusy(string channelName, string f, bool force = false)
        => SetLocalCurrent([channelName], [f], "IsBusy", force);

    /// <summary>
    /// キャッシュを更新し、変化があれば (force なら必ず) _ChangedValue / _ChangedLimitStatus / _ChangedIsBusy を送る。
    /// </summary>
    private bool SetLocalCurrent(IReadOnlyList<string> channelList, IReadOnlyList<string?> valueList, string starsCommand = "GetValue", bool force = false)
    {
        bool sent = false;
        if (channelList.Count != valueList.Count) return sent;
        if (starsCommand is not ("GetValue" or "GetLimitStatus" or "IsBusy")) return sent;
        for (int i = 0; i < channelList.Count; i++)
        {
            if (valueList[i] == null) continue;
            string channelName = channelList[i];
            int id = ChannelIndex(channelName);
            string? prev = GetDeviceChannelValue(channelName, true, starsCommand);
            string eventMessage = "";
            bool skip = false;
            if (starsCommand == "GetValue")
            {
                _localCurrent[id] = valueList[i];
                eventMessage = "_ChangedValue";
            }
            else if (starsCommand == "GetLimitStatus")
            {
                _localStatus[id] = valueList[i];
                if (!_limitEvent[id]) skip = true;
                eventMessage = "_ChangedLimitStatus";
            }
            else
            {
                _localBusy[id] = valueList[i];
                eventMessage = "_ChangedIsBusy";
            }
            string? current = GetDeviceChannelValue(channelName, true, starsCommand);
            if (!skip)
            {
                if (force || prev == null || prev != current)
                {
                    SendEvent(channelName, eventMessage + " " + current);
                    sent = true;
                }
            }
        }
        return sent;
    }

    /// <summary>flushdata: 現在の状態をイベントとして送る。</summary>
    private void FlushData(string channelName = "", string to = "System")
    {
        IEnumerable<string> list = _chNames;
        if (channelName.Length == 0)
        {
            SendEvent("", "_ChangedFunction " + _isRemote, to);
            if (_pm16c04Compatible) SendEvent("", "_ChangedCtlIsBusy 0", to);
        }
        else if (_chAddr.ContainsKey(channelName)) list = [channelName];
        foreach (string ch in list)
        {
            int id = ChannelIndex(ch);
            string b = GetDeviceChannelValue(ch, true, "IsBusy") ?? "";
            string v = GetDeviceChannelValue(ch, true, "GetValue") ?? "";
            SendEvent(ch, "_ChangedIsBusy " + b, to);
            SendEvent(ch, "_ChangedValue " + v, to);
            if (_limitEvent[id])
            {
                string l = GetDeviceChannelValue(ch, true, "GetLimitStatus") ?? "";
                SendEvent(ch, "_ChangedLimitStatus " + l, to);
            }
        }
    }

    // ------------------------------------------------------------------
    // 装置からの自発的な通知 (旧 device_sockhandler / device_replyanalyzer)
    // ------------------------------------------------------------------
    private void DeviceSockHandler()
    {
        SendDeviceMsg($"Device_detected {_nodeName}.");
        bool connected = _dc.IsConnected;
        double tm = -1;
        while (connected)
        {
            string? rx = _dc.ReceiveRaw(tm);
            if (rx == null)
            {
                ErrorOut("Device connection closed.");
                SendDeviceMsg($"Device_disconnected {_nodeName}.");
                _dc.Disconnect();
                _term = true;
                break;
            }
            else if (rx.Length != 0)
            {
                DebugOut($"RD: {rx}");
                DeviceReplyAnalyzer(rx);
            }
            else break;
            tm = 0.005;
            connected = _dc.IsConnected;
        }
        if (!_dc.IsConnected)
        {
            SendDeviceMsg($"Terminate STARS {_nodeName}. [Device disconnection]");
            _term = true;
            return;
        }
        SendDeviceMsg($"Device_detected done {_nodeName}.");
    }

    private void DeviceReplyAnalyzer(string recv)
    {
        if (recv.StartsWith("STOP", StringComparison.Ordinal) && recv.Length == 5)
        {
            if (!int.TryParse(recv[4].ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int id) || id >= _chNames.Count) return;
            string cmd = "IsBusy";
            string rt = GetDeviceChannelValue(_chNames[id], false, cmd) ?? "";
            if (rt.Contains("Er", StringComparison.Ordinal))
                ErrorOut($"Unexpected reply '{rt}' in [{cmd}].");
            else if (_dc.LastChannelStatus.TryGetValue(id.ToString(CultureInfo.InvariantCulture), out var cs))
            {
                SetLocalCurrent([_chNames[id]], [cs.Position.ToString(CultureInfo.InvariantCulture)], "GetValue");
                SetLocalCurrent([_chNames[id]], [cs.LimitStatus], "GetLimitStatus");
                SetLocalCurrent([_chNames[id]], [rt], cmd);
            }
        }
    }

    public void Dispose()
    {
        _st?.Dispose();
        _dc?.Dispose();
        _signal.Dispose();
    }
}

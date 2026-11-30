using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Lib_STARS;

namespace Pm16c16Client;

internal enum CmdLevel { Controller = 1, Channel = 2 }

/// <summary>コマンドの引数チェック。(装置コマンド文字列, エラーメッセージ) を返す。装置コマンドが "" ならエラー。</summary>
internal delegate (string cmd, string err) CheckFunc(string cmd, string[] args, int id, bool checkOnly);

/// <summary>装置の応答を STARS の応答へ整形する。</summary>
internal delegate string PostFunc(string rt, string devCommand);

/// <summary>STARS コマンドと装置コマンドの対応 (旧 DeviceCommand)。</summary>
internal sealed class DeviceCommand
{
    public string CommandTag = "";
    public bool IsHelpOnly;
    public bool IsChannelCommand = true;
    public bool IsGlobalCommand;
    public bool IsReferenceCommand = true;
    public bool IsMotionCommand;
    public bool IsAllowBusy = true;
    public bool IsAllowLocal;
    public string? ReplyTag;
    public int ArgNum;
    public bool IsCheckArgNum = true;
    public CheckFunc? Check;
    public PostFunc? Post;
    public double PostWaitTime = 0;
    public string HelpString = "-";
}

/// <summary>
/// ツジ電子 PM16C-16 との通信とコマンド表 (旧 pypmc.py の PyStarsDeviceTSUJISTEPPINGMOTORCONTROLLER)。
/// 戻り値の文字列は "Er:" を含めばエラー。
/// </summary>
internal sealed partial class Pm16cDevice : IDisposable
{
    private const int ConnectTimeoutMs = 3000;
    private const double RecvTimeout = 2;            // 装置の応答待ち (秒)

    private readonly string _host;
    private readonly int _port;
    private TcpSerialClient? _link;                  // null は未接続
    private readonly Action<string>? _cmdHandler;

    public FirmwareInfo? Fw { get; private set; }
    public HardwareInfo? Hw { get; private set; }
    public string Error { get; private set; } = "";

    // 直近の問い合わせ結果 (キーは "0".."15")
    public Dictionary<string, string> LastBusyStatus { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ChannelStatus> LastChannelStatus { get; } = new(StringComparer.Ordinal);

    private double _lastExecutedTime;
    private double _lastWaitTime;
    private readonly Dictionary<string, double> _busyFlg = new();

    public Dictionary<string, DeviceCommand> CmdCtl { get; private set; } = new(StringComparer.Ordinal);
    public Dictionary<string, DeviceCommand> CmdCha { get; private set; } = new(StringComparer.Ordinal);

    public Pm16cDevice(string host, int port, Action<string>? cmdHandler = null)
    {
        _host = host;
        _port = port;
        _cmdHandler = cmdHandler;
    }

    public bool IsConnected => _link is { IsClosed: false };

    /// <summary>応答が無くなったので切断した。</summary>
    public bool Unresponsive { get; private set; }

    /// <summary>直近の通信エラー。</summary>
    public string LinkError { get; private set; } = "";

    public bool Connect()
    {
        if (_link != null) { LinkError = "Already connected."; return false; }
        LinkError = "";
        _link = TcpSerialClient.Open(_host, _port, ConnectTimeoutMs, out string error);
        if (_link == null)
        {
            LinkError = error == "Timeout"
                ? $"Connect error to {_host}:{_port}. [Timeout]"
                : $"Connect error2 to {_host}:{_port}. [{error}]";
            return false;
        }
        _link.RcvTimeout = RecvTimeout;
        _link.TextEncoding = Encoding.UTF8;
        return true;
    }

    public bool Readable() => _link?.Readable() ?? false;

    /// <summary>STOPx の読み飛ばしなどをせずに 1 行受信する (装置の自発的な通知の取り込み用)。切断なら null。</summary>
    public string? ReceiveRaw(double timeout = -1)
    {
        if (_link == null) { LinkError = "No connection"; return null; }
        string? rt = _link.ReadNextLine(timeout);
        if (_link.LastError.Length > 0) LinkError = _link.LastError;
        return rt;
    }

    public void Disconnect()
    {
        _link?.Dispose();
        _link = null;
    }

    public void Dispose() => Disconnect();

    private static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    // ------------------------------------------------------------------
    // 装置との送受信
    // ------------------------------------------------------------------
    public string DeviceSend(string cmd)
    {
        if (_link == null) return "Er: Disconnected";
        if (!_link.Out(cmd + "\r\n"))
        {
            LinkError = $"Send error.[sendstr={cmd}, message={_link.LastError}]";
            return "Er: " + LinkError;
        }
        _lastExecutedTime = Now();
        _cmdHandler?.Invoke("WT: " + cmd);
        return "Ok:";
    }

    /// <summary>送って 1 行受け取る。</summary>
    public string DeviceAct(string cmd, double timeout = -1)
    {
        string rt = DeviceSend(cmd);
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        return DeviceReceive(timeout);
    }

    /// <summary>1 行受信 (STOPx の通知行は読み飛ばす)。タイムアウトは ""。</summary>
    public string DeviceReceive(double timeout = -1)
    {
        if (!IsConnected) return "Er: Disconnected";
        while (true)
        {
            string? rt = ReceiveRaw(timeout);
            if (rt == null)
            {
                _cmdHandler?.Invoke("RD: <None>");
                return "Er: " + LinkError;
            }
            _cmdHandler?.Invoke("RD: " + rt);
            if (rt.StartsWith("STOP", StringComparison.Ordinal) && rt.Length == 5) continue;
            return rt;
        }
    }

    // ------------------------------------------------------------------
    // 応答が無いとき
    // ------------------------------------------------------------------
    private const int ProbeLines = 8;                // 確認の応答の前に読み飛ばす行数の上限

    /// <summary>問い合わせを送って応答を受け取る。応答が無ければ "Er:"。</summary>
    public string DeviceQuery(string cmd)
    {
        string rt = DeviceAct(cmd);
        return rt.Length == 0 ? NoReplyToQuery() : rt;
    }

    /// <summary>
    /// 問い合わせ以外も含むコマンドを送って応答を受け取る。全応答モードでなく応答が無くて当然のときは ""。
    /// </summary>
    public string DeviceCommandAct(string cmd, double timeout = -1)
    {
        string rt = DeviceSend(cmd);
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        rt = DeviceReceive(timeout);
        return rt.Length == 0 ? NoReplyToCommand() : rt;
    }

    /// <summary>
    /// 問い合わせに応答が無い。VER? で装置の生死を確かめ、遅れて届いた応答はここで読み捨てる。
    /// </summary>
    private string NoReplyToQuery()
    {
        string rt = DeviceSend("VER?");
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        for (int i = 0; i < ProbeLines; i++)
        {
            rt = DeviceReceive();
            if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
            if (rt.Length == 0) break;
            if (rt == Fw?.Version) return "Er: No reply.";
        }
        return GiveUp();
    }

    /// <summary>
    /// 設定や動作のコマンドに応答が無い。ALL_REP? で装置の生死と、応答があるはずかを確かめる。
    /// 先に届いた行は、遅れて届いたそのコマンドの応答。全応答モードでなければ ""。
    /// </summary>
    private string NoReplyToCommand()
    {
        string rt = DeviceSend("ALL_REP?");
        if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
        string late = "";
        for (int i = 0; i < ProbeLines; i++)
        {
            rt = DeviceReceive();
            if (rt.Contains("Er:", StringComparison.Ordinal)) return rt;
            if (rt.Length == 0) break;
            if (rt == "DS") return late;
            if (rt == "EN") return late.Length > 0 ? late : "Er: No reply.";
            late = rt;
        }
        return GiveUp();
    }

    /// <summary>装置が応答しないので切断する (プログラムは終了コード 1 で終わる)。</summary>
    private string GiveUp()
    {
        Unresponsive = true;
        LinkError = "Device not responding.";
        Disconnect();
        return "Er: " + LinkError;
    }

    /// <summary>VER? / VERH? を読んでコマンド表を作る。失敗なら false (Error に理由)。</summary>
    public bool DeviceInit()
    {
        if (Fw == null)
        {
            string r = DeviceAct("VER?");
            if (r.Contains("Er:", StringComparison.Ordinal)) { Error = r; return false; }
            var fw = new FirmwareInfo(r);
            if (fw.HasError) { Error = $"Er: {fw.Error}"; return false; }
            Fw = fw;
        }
        if (!Fw.VersionDetected) { Error = $"Er: {Fw.Error}"; return false; }

        if (Hw == null)
        {
            Hw = new HardwareInfo("");
            if (Fw.IsCommandSupported("VERH"))
            {
                string r = DeviceAct("VERH?");
                if (r.Contains("Er:", StringComparison.Ordinal)) { Error = r; return false; }
                if (r.Length == 0) Fw.SetCommandSupported("VERH", false);
                else
                {
                    var hw = new HardwareInfo(r);
                    if (hw.HasError) { Error = $"Er: {hw.Error}"; return false; }
                    Hw = hw;
                }
            }
        }
        return ConfigCommands();
    }

    /// <summary>装置の応答を STARS 用に整える (OK→Ok: など)。</summary>
    public static string ProcessDeviceReply(string r)
    {
        string rt = r;
        if (rt.Length == 0) rt = "Er: No reply.";
        else if (rt.Contains("Er:", StringComparison.Ordinal)) { }
        else if (rt == "OK") rt = "Ok:";
        else if (rt == "NG") rt = "Er: Command execution error.";
        else if (rt.Contains("ERROR", StringComparison.Ordinal))
        {
            if (rt.Contains("COMMAND", StringComparison.Ordinal)) rt = "Er: Invalid command.";
            else if (rt.Contains("PARAMETER", StringComparison.Ordinal)) rt = "Er: Invalid parameter.";
            else rt = "Er: " + rt;
        }
        return rt;
    }

    public DeviceCommand? CommandObject(string starsCommand, CmdLevel level)
    {
        var table = level == CmdLevel.Controller ? CmdCtl : CmdCha;
        return table.TryGetValue(starsCommand, out var d) ? d : null;
    }

    public int NumberOfChannel => Fw?.NumberOfChannel ?? 16;

    // ------------------------------------------------------------------
    // exec_command
    // ------------------------------------------------------------------
    public string ExecCommand(CmdLevel level, string starsCommand, IReadOnlyList<string> parameters, IReadOnlyList<int> addrlist,
                              bool busyCheck = true, bool checkOnly = false)
        => ExecCore(level, starsCommand, parameters.ToArray(), null, addrlist.ToArray(), busyCheck, checkOnly);

    /// <summary>アドレスごとに別のパラメータを渡す形 (parameters[0] がリストのとき)。</summary>
    public string ExecCommandList(CmdLevel level, string starsCommand, IReadOnlyList<string[]> parameters, IReadOnlyList<int> addrlist,
                                  bool busyCheck = true, bool checkOnly = false)
        => ExecCore(level, starsCommand, [], parameters.ToArray(), addrlist.ToArray(), busyCheck, checkOnly);

    private static string Hex(int id) => id >= 0 ? id.ToString("X", CultureInfo.InvariantCulture) : "";

    private string ExecCore(CmdLevel level, string starsCommand, string[] flat, string[][]? lists, int[] addrlist, bool busyCheck, bool checkOnly)
    {
        var dobj = CommandObject(starsCommand, level);
        if (dobj == null) return $"Er: Command undefined. (func='exec_command', starscommand={starsCommand})";
        if (level == CmdLevel.Controller)
        {
            if (!dobj.IsGlobalCommand)
                return $"Er: Command not found. (func='exec_command', level={(int)level}, starscommand={starsCommand})";
            if (addrlist.Length <= 0) addrlist = [-1];
        }
        else if (level == CmdLevel.Channel)
        {
            if (!dobj.IsChannelCommand)
                return $"Er: Command not found. (func='exec_command', level={(int)level}, starscommand={starsCommand})";
            if (addrlist.Length <= 0) return $"Er: No address. (func='exec_command', starscommand={starsCommand})";
        }
        else return $"Er: Bad level assigned. (func='exec_command', level={(int)level}, starscommand={starsCommand})";

        var paramarg = new List<string[]>();
        var devcommandtag = new List<string>();
        var replytagI = new List<string?>();

        int cargnum = dobj.ArgNum;
        bool ischeckcargnum = dobj.IsCheckArgNum;
        string ccommandtag = dobj.CommandTag;
        string? creplytag = dobj.ReplyTag;
        double ctw = dobj.PostWaitTime;
        bool cisallowbusy = dobj.IsAllowBusy;

        bool listflg = lists != null && lists.Length > 0;
        if (listflg)
        {
            if (ischeckcargnum && addrlist.Length != lists!.Length)
                return $"Er: Program error. [func='exec_command', len(addrlist):{addrlist.Length} != len(parameters):{lists.Length})].";
            for (int i = 0; i < addrlist.Length; i++)
            {
                if (ischeckcargnum && cargnum != lists![i].Length)
                    return $"Er: Bad parameters(address={addrlist[i]},parameters=[{string.Join(", ", lists[i].Select(s => "'" + s + "'"))}]).";
                paramarg.Add(lists![i]);
                devcommandtag.Add(ccommandtag);
                if (dobj.Check != null)
                {
                    var (tag, err) = dobj.Check(devcommandtag[i], paramarg[i], addrlist[i], checkOnly);
                    devcommandtag[i] = tag;
                    if (tag.Length == 0) return err;
                }
                replytagI.Add(creplytag);
            }
        }
        else
        {
            if (ischeckcargnum && cargnum != flat.Length) return "Er: Bad parameters.";
            for (int i = 0; i < addrlist.Length; i++)
            {
                paramarg.Add(flat);
                devcommandtag.Add(ccommandtag);
                if (dobj.Check != null)
                {
                    var (tag, err) = dobj.Check(devcommandtag[i], paramarg[i], addrlist[i], checkOnly);
                    devcommandtag[i] = tag;
                    if (tag.Length == 0) return err;
                }
                replytagI.Add(creplytag);
            }
        }

        if (checkOnly)
            return listflg ? string.Join("", devcommandtag) : devcommandtag[0];

        if (Fw == null)
        {
            if (!DeviceInit()) return Error;
        }

        if (busyCheck)
        {
            if (DeviceGetIsBusy() == 1) return "Er: Busy.";
            DeviceSetIsBusy(0);
            for (int i = 0; i < addrlist.Length; i++)
            {
                int id = addrlist[i];
                if (id >= 0)
                {
                    if (!cisallowbusy)
                    {
                        // チャネルの問い合わせは行うが、Python 版と同じく結果(文字列)では Busy 判定にならない
                        DeviceGetFlgBusy(id);
                    }
                }
                else if (!cisallowbusy)
                {
                    if (DeviceGetFlgBusyAll() == 1) return "Er: Busy.";
                }
            }
        }

        string rt = "Er: No execution";
        string rt2 = "";
        for (int idx = 0; idx < addrlist.Length; idx++)
        {
            int id = addrlist[idx];
            if (id < 0 && level != CmdLevel.Controller) continue;

            // 前のコマンドからの待ち
            TimeWait(_lastExecutedTime, _lastWaitTime);
            _lastWaitTime = ctw;

            string devcommand = devcommandtag[idx];
            string? replytag = replytagI[idx];

            if (devcommand.Length == 0 || devcommand == "-")
            {
                rt = "Ok:";
                rt = dobj.Post != null ? dobj.Post(rt, replytag ?? "") : PostBase(rt);
                rt2 = rt;
            }
            else if (dobj.IsReferenceCommand)
            {
                rt = DeviceSend(devcommand);
                if (rt.Contains("Er:", StringComparison.Ordinal)) { rt2 = rt; break; }
                while (true)
                {
                    string rt3 = DeviceReceive();
                    if (rt3.Length == 0) rt3 = NoReplyToQuery();
                    if (rt3.Contains("Er:", StringComparison.Ordinal)) { rt2 = rt3; break; }
                    if (rt3 == "OK" || rt3 == "NG") continue;
                    if (replytag != null) rt3 = PostBase(rt3);
                    rt3 = dobj.Post != null ? dobj.Post(rt3, devcommand) : PostBase(rt3);
                    if (rt3.Contains("Er:", StringComparison.Ordinal)) { rt2 = rt3; break; }
                    rt = rt3;
                    break;
                }
                if (rt2.Contains("Er:", StringComparison.Ordinal)) break;
                rt2 = rt2.Length == 0 ? rt : rt2 + " " + rt;
            }
            else
            {
                string[] sendcmd = devcommand.Split('\t');
                for (int k = 0; k < sendcmd.Length; k++)
                {
                    const double timeout = 1.0;
                    devcommand = sendcmd[k];
                    string rt3 = DeviceCommandAct(devcommand, timeout);
                    if (rt3.Length == 0) rt3 = "Ok:";          // 全応答モードでなく、応答の無いコマンド
                    if (rt3.Contains("Er:", StringComparison.Ordinal)) { rt2 = rt3; break; }
                    if (replytag != null) rt3 = PostBase(rt3);
                    if (dobj.Post != null)
                    {
                        rt3 = dobj.Post(rt3, devcommand);
                        if (!rt3.Contains("Er:", StringComparison.Ordinal)) rt3 = "Ok:";
                    }
                    else
                    {
                        rt3 = PostBase(rt3);
                        if (!rt3.Contains("Er:", StringComparison.Ordinal)) rt3 = "Ok:";
                    }
                    if (rt3.Contains("Er:", StringComparison.Ordinal)) { rt2 = rt3; break; }
                    rt = rt3;
                }
                if (rt2.Contains("Er:", StringComparison.Ordinal)) break;
                rt2 = rt2.Length == 0 ? rt : rt2 + " " + rt;
            }
        }
        return rt2;
    }

    private void TimeWait(double timebase, double lap)
    {
        if (lap <= 0) return;
        while (true)
        {
            double left = lap - (Now() - timebase);
            if (left <= 0) return;
            Thread.Sleep((int)Math.Min(100, Math.Max(1, left * 1000)));
        }
    }

    // ------------------------------------------------------------------
    // ビジー管理
    // ------------------------------------------------------------------
    public void DeviceSetIsBusy(double f, string tag = "TIMEWAIT") => _busyFlg[tag] = f;

    public int DeviceGetIsBusy(string tag = "TIMEWAIT")
    {
        if (_busyFlg.TryGetValue(tag, out double v))
        {
            if (tag == "TIMEWAIT")
            {
                if (v > 0)
                {
                    double ct = Now();
                    if (ct < _lastExecutedTime)
                    {
                        _busyFlg[tag] = 0;
                        return 0;
                    }
                    if (ct - _lastExecutedTime < v) return 1;
                }
            }
            else if (v >= 1) return 1;
        }
        return 0;
    }

    /// <summary>全チャネルのビジー (1/0)。問い合わせに失敗したら null。</summary>
    public int? DeviceGetFlgBusyAll()
    {
        if (DeviceGetIsBusy() > 0) return 1;
        string rt = ExecCommand(CmdLevel.Controller, "IsBusy", [], []);
        if (rt.Contains("Er:", StringComparison.Ordinal)) return null;
        return LastBusyStatus.Values.Contains("1") ? 1 : 0;
    }

    /// <summary>チャネルのビジーを装置に問い合わせる。結果は "1"/"0" (問い合わせ失敗時は null)。</summary>
    public string? DeviceGetFlgBusy(int ch)
    {
        if (DeviceGetIsBusy() > 0) return "1";
        ExecCommand(CmdLevel.Channel, "IsBusy", [], [ch]);
        return LastBusyStatus.TryGetValue(ch.ToString(CultureInfo.InvariantCulture), out var b) ? b : null;
    }

    public IReadOnlyList<string> DeviceGetAccCodeList() => Fw == null ? [] : Fw.AccRateCodeText;

    public string DeviceGetPosition(int ch) => ExecCommand(CmdLevel.Channel, "GetValue", [], [ch]);
    public string DeviceGetCancelBacklash(int ch) => ExecCommand(CmdLevel.Channel, "GetCancelBacklash", [], [ch]);

    // ------------------------------------------------------------------
    // 数値・文字列チェック (_sub_check*)
    // ------------------------------------------------------------------
    private static string PyFmt(string fmt, params string[] a)
    {
        var sb = new StringBuilder();
        int n = 0, pos = 0;
        while (true)
        {
            int i = fmt.IndexOf("%s", pos, StringComparison.Ordinal);
            if (i < 0) { sb.Append(fmt, pos, fmt.Length - pos); break; }
            sb.Append(fmt, pos, i - pos);
            sb.Append(n < a.Length ? a[n] : "");
            n++;
            pos = i + 2;
        }
        return sb.ToString();
    }

    /// <summary>"1" "0" "EN" "DS" "ON" "OFF" → "1"/"0"。それ以外は ""。</summary>
    public (string val, string err) SubCheckSetOnOff(string cmd, string[] args)
    {
        string val = args[0].ToUpperInvariant();
        string rt = "";
        const string err = "Er: Bad parameters.";
        if (val == "1" || val == "0") { }
        else if (val == "EN") val = "1";
        else if (val == "DS") val = "0";
        else if (val == "ON") val = "1";
        else if (val == "OFF") val = "0";
        if (val == "1" || val == "0") rt = val;
        if (cmd.Length == 0) return (rt, err);
        return (cmd + " " + rt, err);
    }

    public (string val, string err) SubCheckIsHex(string cmd, string[] args)
    {
        string val = args[0].ToUpperInvariant();
        string err = $"Er: Bad parameters. Not hex.({val})";
        if (val.Length == 0) return ("", err);
        string rt;
        try
        {
            string v = val.StartsWith("0X", StringComparison.Ordinal) ? val[2..] : val;
            rt = Convert.ToInt64(v, 16).ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException) { return ("", err); }
        if (cmd.Length == 0) return (rt, err);
        return (cmd + " " + rt, err);
    }

    private static bool TryPyFloat(string val, out double n)
    {
        val = val.Trim().Replace("_", "");
        return double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out n);
    }

    public (string val, string err) SubCheckIsFloat(string cmd, string[] args)
    {
        string val = args[0].ToUpperInvariant();
        string err = $"Er: Bad parameters. Not float.({val})";
        if (val.Length == 0) return ("", err);
        if (!TryPyFloat(val, out double n)) return ("", err);
        string rt = n.ToString("R", CultureInfo.InvariantCulture);
        if (cmd.Length == 0) return (rt, err);
        return (cmd + " " + rt, err);
    }

    public (string val, string err) SubCheckIsInteger(string cmd, string[] args)
    {
        string val = args[0].ToUpperInvariant();
        string err = $"Er: Bad parameters. Not integer.({val})";
        string rt = "";
        if (val.Length == 0) return (rt, err);
        if (!TryPyFloat(val, out double n)) return ("", err);
        // 呼び出し側が long にするので、入らない大きさは不正とする
        if (double.IsFinite(n) && Math.Floor(n) == n && Math.Abs(n) < long.MaxValue) rt = n.ToString("F0", CultureInfo.InvariantCulture);
        if (cmd.Length == 0) return (rt, err);
        return (cmd + " " + rt, err);
    }
}

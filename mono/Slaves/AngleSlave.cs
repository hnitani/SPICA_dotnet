using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>
/// slave_GrAngle.pl / slave_M2Angle.pl の移植。2 つのファイルは軸(G か M2)の違いを除いて同一なので、
/// 軸を引数に取る 1 つのクラスにまとめた。
///   G  : Gr.Angle
///   M2 : M2.Angle
/// </summary>
internal sealed class AngleSlave
{
    private readonly Ctx _c;
    private readonly bool _isG;
    private readonly string _target;   // ノード名
    private int _prevBusy;

    public AngleSlave(Ctx c, bool isG)
    {
        _c = c;
        _isG = isG;
        _target = isG ? "Gr.Angle" : "M2.Angle";
    }

    private Common Cm => _c.Cm;
    private string Motor => _isG ? Cm.MotorG : Cm.MotorM;
    private string Encoder => _isG ? Cm.EncoderG : Cm.EncoderM;
    private string Ctl => _isG ? Cm.CtlG : Cm.CtlM;
    private int FlgConnected => _isG ? _c.FlgConnectedG : _c.FlgConnectedM;
    private int FlgRemote => _isG ? _c.FlgRemoteG : _c.FlgRemoteM;
    private int FlgMoveX => _isG ? _c.FlgMoveG : _c.FlgMoveM;
    private int FlgBusyX => _isG ? _c.FlgBusyG : _c.FlgBusyM;
    private MoveSlot Slot => _isG ? MoveSlot.G : MoveSlot.M;
    private string PrevEncValue => _isG ? _c.PrevEncValueG : _c.PrevEncValueM;
    private double AngleToPulse(double a) => _isG ? Cm.AngleG2PulseG(a) : Cm.AngleM2PulseM(a);
    private string AxisName => _isG ? "G" : "M";
    private string PulseTag => _isG ? "PlsG" : "PlsM";

    public void Register()
    {
        _c.Command[_target] = (f, to, m) => Handle(_target, f, to, m);
        _c.Reply[_target] = (f, to, m) => Replyhandler(_target, f, to, m);
        _c.BlkReply[_target] = (f, to, m) => BlkReplyhandler(_target, f, to, m);
        _c.ChangedValue[_target] = ChangedValue;
        _c.ChangedIsBusy[_target] = ChangedIsBusy;
    }

    // ======================================================================
    // Command
    // ======================================================================
    private string? Handle(string target, string from, string to, string mess)
    {
        Match m;
        if (mess == "GetValue") return GetValue(target, from);
        if (mess == "GetMotorValue") return GetMotorValue(target, from);
        if ((m = Perl.Match(mess, @"^CalcMotor\s+([0-9.+\-]+)$")).Success)
            return CalcMotor(m.Groups[1].Value);
        // SetValueF はフィードバックなし
        if ((m = Perl.Match(mess, @"^(SetValue|SetValueF) ([0-9.+\-]+)$")).Success)
            return SetValue(target, m.Groups[2].Value, from, m.Groups[1].Value);
        if (mess == "Stop") return Stop(target, from);
        if (mess == "IsBusy") return _prevBusy.ToString();
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string? GetValue(string target, string from)
    {
        if (_prevBusy != 0 || _c.IsValueStableEnc(Encoder))
        {
            string th = _c.DecodeLastRecvInfo(Encoder).Val;
            return th;   // "" ならエラー扱い (まだ一度も読めていない)
        }
        _c.BlkWt($"{_c.BlockNode}.{target}.{from}>{Encoder} GetValue");
        return null;
    }

    private string? GetMotorValue(string target, string from)
    {
        _c.Send($"{_c.NodeName}.{target}.{from}>{Motor} GetValue");
        return null;
    }

    /// <summary>角度に対応するモータのパルス値 (駆動はしない)。</summary>
    private string CalcMotor(string a)
    {
        if (_c.Debug) Console.WriteLine($"{AxisName}={Perl.F(Perl.Num(a), 6)}");
        return Perl.Str(AngleToPulse(Perl.Num(a)));
    }

    private string? Stop(string target, string from)
    {
        _c.CancelPendingMoveCommands();
        _c.CancelMove(Slot);
        _c.Send($"{_c.NodeName}.{target}.{from}>{Motor} Stop");
        return null;
    }

    private string? SetValue(string target, string valStr, string from, string fromcmd)
    {
        int b = _prevBusy;
        if (fromcmd == "") { _c.Error = $"Internal parameter fromcmd null by {target}."; return ""; }
        if (FlgConnected == 0) { _c.Error = $"{Ctl} is down."; return ""; }
        if (FlgRemote == 0) { _c.Error = "Offline."; return ""; }
        // 見るのは自分の軸の busy だけ。G と M2 は同時に動かせる (衝突と 0 次光の確認はしない)
        if (b != 0) { _c.Error = "Busy."; return ""; }

        double val = Perl.Num(valStr);
        // Perl版は M2 でも G の範囲で判定していたが、ここでは軸ごとの範囲(M2 は M_Angle_Min..Max)で判定する。
        if (!Cm.CheckAngle(_isG ? val : null, _isG ? null : val)) return "";

        if (_c.Debug) Console.WriteLine($"{PulseTag}={Perl.Str(AngleToPulse(val))}");
        string rt = _c.StartAngleMove(Slot, _isG ? MoveAxes.G : MoveAxes.M, fromcmd != "SetValueF",
            _isG ? val : 0, _isG ? 0 : val, new ClientReply(target, from, fromcmd, valStr));
        return rt == "" ? "" : null;
    }

    // ======================================================================
    // Reply (GetMotorValue / Stop に対するモータ/System からの "@..." 応答)
    // ======================================================================
    private string Replyhandler(string target, string from, string to, string mess)
    {
        string fromnode = $"{_c.NodeName}.{target}";
        if (!Replies.StripPrefix(to, fromnode, out to)) return "";

        if (from == "System")
        {
            if (Replies.IsGetValue(mess, out _))
            {
                mess = "@GetMotorValue" + mess["@GetValue".Length..];
            }
            return $"{fromnode}>{to} {mess}";
        }
        if (from == Motor)
        {
            if (Replies.IsGetValue(mess, out string rest))
            {
                string head = "@GetMotorValue" + mess["@GetValue".Length..];
                if (rest.Contains("Er:")) return $"{fromnode}>{to} {head}";
                if (Perl.IsMatch(rest, @"^\s*$"))
                {
                    _c.Error = "No reply.";
                    return $"{fromnode}>{to} {head} Er: {_c.Error}";
                }
                return $"{fromnode}>{to} @GetMotorValue {rest}";
            }
            if (Perl.IsMatch(mess, @"^@Stop(\s|$)")) return $"{fromnode}>{to} {mess}";
        }
        return "";
    }

    // ======================================================================
    // BlkReply (ブロッキング用接続に届いたエンコーダ応答)
    // ======================================================================
    private string BlkReplyhandler(string target, string from, string to, string mess)
    {
        string fromnode = $"{_c.NodeName}.{target}";
        if (!Replies.StripPrefix(to, $"{_c.BlockNode}.{target}", out to)) return "";

        if (from == "System") return $"{fromnode}>{to} {mess}";
        if (from == Encoder && Replies.IsGetValue(mess, out string rest))
        {
            if (rest.Contains("Er:")) return $"{fromnode}>{to} {mess}";
            if (Perl.IsMatch(rest, @"^\s*$"))
            {
                _c.Error = $"{from} No reply.";
                return $"{fromnode}>{to} {mess} Er: {_c.Error}";
            }
            string val = _isG ? Cm.EncG2AngleG(rest) : Cm.EncM2AngleM(rest);
            return $"{fromnode}>{to} @GetValue {val}";
        }
        return "";
    }

    // ======================================================================
    // Event
    // ======================================================================
    private void ChangedValue(string from, string valG, string valM)
    {
        if (from == Motor || from == "")
        {
            string val = _isG ? valG : valM;
            _c.Send($"{_c.NodeName}.{_target}>System _ChangedValue {val}");
        }
    }

    private void ChangedIsBusy(bool flush)
    {
        int b = _c.FlgBusyMoveOrGrX | FlgMoveX | FlgBusyX;
        if (b != _prevBusy || flush)
        {
            _c.Send($"{_c.NodeName}.{_target}>System _ChangedIsBusy {b}");
            _prevBusy = b;
        }
    }
}

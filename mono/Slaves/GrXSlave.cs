using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>
/// slave_GrX.pl の移植: GrX (回折格子の並進ステージ) と GrX.Selection (位置名での選択)。
/// 移動は <see cref="GrXMove"/> が行う。
/// </summary>
internal sealed class GrXSlave
{
    private readonly Ctx _c;
    private Common Cm => _c.Cm;
    private int _prevBusy;

    public GrXSlave(Ctx c) { _c = c; }

    public void Register()
    {
        _c.Command["GrX"] = HandleGrX;
        _c.Command["GrX.Selection"] = HandleSelection;
        _c.ChangedMotorValue[Cm.MotorGrX] = ChangedMotorValue;
        _c.ChangedIsBusy["GrX"] = ChangedIsBusy;
        _c.Reply["GrX"] = (f, to, m) => Replyhandler("GrX", f, to, m);
        _c.Reply["GrX.Selection"] = (f, to, m) => Replyhandler("GrX.Selection", f, to, m);
    }

    // ======================================================================
    // Command
    // ======================================================================
    private string? HandleGrX(string from, string to, string mess)
    {
        const string target = "GrX";
        if (mess == "GetValue") return GetValue(target, from);
        if (mess == "Stop") return Stop(target, from);
        if (mess == "IsBusy") return (_prevBusy | _c.FlgMoveGrX).ToString();
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string? HandleSelection(string from, string to, string mess)
    {
        const string target = "GrX.Selection";
        Match m;
        if (mess == "listvalues") return string.Join(",", Cm.GxPositionValue.Keys.OrderBy(k => k, StringComparer.Ordinal));
        if ((m = Perl.Match(mess, @"^GetParameter (\S+)")).Success)
        {
            if (Cm.GxPositionValue.TryGetValue(m.Groups[1].Value, out double v)) return Perl.Str(v);
            _c.Error = "Bad name.";
            return "";
        }
        if (mess == "GetValue") return GetValue(target, from);
        if ((m = Perl.Match(mess, @"^SetValue (\S+)$")).Success)
        {
            if (Cm.GxPositionValue.ContainsKey(m.Groups[1].Value))
                return SetValue(target, m.Groups[1].Value, from);
            _c.Error = "Bad name.";
            return "";
        }
        if (mess == "Stop") return Stop(target, from);
        if (mess == "IsBusy") return (_prevBusy | _c.FlgMoveGrX).ToString();
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string? GetValue(string target, string from)
    {
        _c.Send($"{_c.NodeName}.{target}.{from}>{Cm.MotorGrX} GetValue");
        return null;
    }

    private string? Stop(string target, string from)
    {
        _c.CancelMove(MoveSlot.GrX);
        _c.Send($"{_c.NodeName}.{target}.{from}>{Cm.MotorGrX} Stop");
        return null;
    }

    private string? SetValue(string target, string val, string from)
    {
        int b = _prevBusy | _c.FlgMoveGrX;
        if (_c.FlgConnectedGrX == 0) { _c.Error = $"{Cm.CtlGrX} is down."; return ""; }
        if (_c.FlgRemoteGrX == 0) { _c.Error = "Offline."; return ""; }
        if (b != 0) { _c.Error = "Busy."; return ""; }
        string rt = _c.StartGrXMove(val, new ClientReply(target, from, "SetValue", val));
        return rt == "" ? "" : null;
    }

    // ======================================================================
    // Reply
    // ======================================================================
    private string Replyhandler(string target, string from, string to, string mess)
    {
        string fromnode = $"{_c.NodeName}.{target}";
        if (!Replies.StripPrefix(to, fromnode, out to)) return "";

        if (from == "System")
        {
            if (Perl.IsMatch(mess, @"^@SetValue\s(\S+)"))
            {
                if (!SplitArgFrom(ref to, out string val)) return "";
                mess = Replies.RewriteSetValue(mess, "SetValue", val);
            }
            return $"{fromnode}>{to} {mess}";
        }
        if (from == Cm.MotorGrX)
        {
            if (Perl.IsMatch(mess, @"^@SetValue\s(\S+)"))
            {
                if (!SplitArgFrom(ref to, out string val)) return "";
                mess = Replies.RewriteSetValue(mess, "SetValue", val);
                if (mess.Contains("Ok:"))
                {
                    _c.FlgBusyGrX = 1;
                    _c.MainChangedIsBusy(true);
                    foreach (var h in _c.ChangedIsBusy.Values.ToList()) h(false);
                }
                return $"{fromnode}>{to} {mess}";
            }
            if (Replies.IsGetValue(mess, out string rest))
            {
                if (rest.Contains("Er:")) return $"{fromnode}>{to} {mess}";
                if (Perl.IsMatch(rest, @"^\s*$"))
                {
                    _c.Error = "No reply.";
                    return $"{fromnode}>{to} {mess} Er: {_c.Error}";
                }
                string val = rest;
                if (target == "GrX.Selection") val = PositionName(rest);
                return $"{fromnode}>{to} @GetValue {val}";
            }
            if (Perl.IsMatch(mess, @"^@Stop(\s|$)")) return $"{fromnode}>{to} {mess}";
        }
        return "";
    }

    /// <summary>"arg.from" を (arg, from) に分け、DOT を '.' へ戻す。</summary>
    private static bool SplitArgFrom(ref string to, out string val)
    {
        val = "";
        var m = Perl.Match(to, @"^([^.\s]+)\.([^.\s]+)$");
        if (!m.Success) return false;
        val = Perl.UnDot(m.Groups[1].Value);
        to = Perl.UnDot(m.Groups[2].Value);
        return true;
    }

    /// <summary>パルス値に対応する位置名 (登録が無ければ Unknown)。</summary>
    private string PositionName(string pulse)
    {
        foreach (var kv in Cm.GxPositionValue)
            if (pulse == Perl.Str(kv.Value)) return kv.Key;
        return "Unknown";
    }

    // ======================================================================
    // Event
    // ======================================================================
    private void ChangedMotorValue(string from, string val)
    {
        if (val == "") return;
        if (from == Cm.MotorGrX || from == "")
        {
            _c.Send($"{_c.NodeName}.GrX>System _ChangedValue {val}");
            _c.Send($"{_c.NodeName}.GrX.Selection>System _ChangedValue {PositionName(val)}");
        }
    }

    private void ChangedIsBusy(bool flush)
    {
        int b = _c.FlgBusyGrX | _c.FlgMoveGrX | _c.FlgBusyG | _c.FlgBusyM | _c.FlgBusyMoveOrGrX | _c.FlgMoveM | _c.FlgMoveG;
        if (b != _prevBusy || flush)
        {
            _c.Send($"{_c.NodeName}.GrX>System _ChangedIsBusy {b}");
            _c.Send($"{_c.NodeName}.GrX.Selection>System _ChangedIsBusy {b}");
            _prevBusy = b;
        }
    }
}

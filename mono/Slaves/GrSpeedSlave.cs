using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>
/// slave_GrSpeed.pl の移植: Gr.Speed (G モータの中速度)。
/// SetValue は HighSpeed / LowSpeed を読んで範囲を確かめてから SetMiddleSpeed する 3 段階。
/// </summary>
internal sealed class GrSpeedSlave
{
    private const string Target = "Gr.Speed";
    private readonly Ctx _c;
    private Common Cm => _c.Cm;

    public GrSpeedSlave(Ctx c) { _c = c; }

    public void Register()
    {
        _c.Command[Target] = Handle;
        _c.Reply[Target] = Replyhandler;
    }

    private string? Handle(string from, string to, string mess)
    {
        Match m;
        if (mess == "GetValue") return GetValue(from);
        if ((m = Perl.Match(mess, @"^SetValue ([0-9]+)$")).Success) return SetValue(m.Groups[1].Value, from);
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string? GetValue(string from)
    {
        if (_c.FlgConnectedG == 0) { _c.Error = $"{Cm.MotorG} is down."; return ""; }
        _c.Send($"{_c.NodeName}.{Target}.{from}>{Cm.MotorG} GetMiddleSpeed");
        return null;
    }

    private string? SetValue(string val, string from)
    {
        int b = _c.FlgBusyMoveOrGrX | _c.FlgMoveG | _c.FlgBusyG;
        if (_c.FlgConnectedG == 0) { _c.Error = $"{Cm.MotorG} is down."; return ""; }
        if (b != 0) { _c.Error = "Busy."; return ""; }
        if (!Cm.CheckSpeed(val)) return "";
        string arg = Perl.Dot(val);
        _c.Send($"{_c.NodeName}.{Target}.SetValue.{arg}.{from}>{Cm.MotorG} GetHighSpeed");
        return null;
    }

    private string Replyhandler(string from, string to, string mess)
    {
        string fromnode = $"{_c.NodeName}.{Target}";
        if (!Replies.StripPrefix(to, fromnode, out to)) return "";

        if (from == "System")
        {
            var m = Perl.Match(mess, @"^@SetMiddleSpeed\s(\S+)");
            if (m.Success)
            {
                var t = Perl.Match(to, @"^([^.\s]+)\.(\S+)$");
                if (!t.Success) return "";
                string val = Perl.UnDot(t.Groups[1].Value);
                to = t.Groups[2].Value;
                mess = Regex.Replace(mess, @"^@SetMiddleSpeed\s\S+(.*)", x => $"@SetValue {val}{x.Groups[1].Value}", RegexOptions.ECMAScript);
                return $"{fromnode}>{to} {mess}";
            }
            if (Perl.IsMatch(mess, @"^@GetMiddleSpeed(\s|$)"))
                mess = "@GetValue" + mess["@GetMiddleSpeed".Length..];
            return $"{fromnode}>{to} {mess}";
        }

        if (from != Cm.MotorG) return "";

        if (Perl.IsMatch(mess, @"^@SetMiddleSpeed\s(\S+)"))
        {
            var t = Perl.Match(to, @"^([^.\s]+)\.(\S+)$");
            if (!t.Success) return "";
            string val = Perl.UnDot(t.Groups[1].Value);
            to = t.Groups[2].Value;
            mess = Regex.Replace(mess, @"^@SetMiddleSpeed\s\S+(.*)", x => $"@SetValue {val}{x.Groups[1].Value}", RegexOptions.ECMAScript);
            return $"{fromnode}>{to} {mess}";
        }

        // --- SetValue の途中経過: HighSpeed → LowSpeed → SetMiddleSpeed ---
        bool isHigh = Perl.IsMatch(mess, @"^@GetHighSpeed(\s|$)");
        bool isLow = Perl.IsMatch(mess, @"^@GetLowSpeed(\s|$)");
        if (isHigh || isLow)
        {
            var sm = Perl.Match(to, @"^SetValue\.([^.\s]+)\.(\S+)$");
            if (!sm.Success) return "";     // SetValue の途中経過ではない (Perl版は応答文をそのままサーバへ送り返していた)
            string val = Perl.UnDot(sm.Groups[1].Value);
            string errto = sm.Groups[2].Value;
            string head = isHigh ? "@GetHighSpeed" : "@GetLowSpeed";
            string errmess = $"@SetValue {val}{mess[head.Length..]}";
            string body = Regex.Replace(mess, "^" + head + @"(\s|$)", "", RegexOptions.ECMAScript);

            if (body.Contains("Er:")) return $"{fromnode}>{errto} {errmess}";
            if (Perl.IsMatch(body, @"^\s*$"))
            {
                _c.Error = "No reply.";
                return $"{fromnode}>{errto} {errmess} Er: {_c.Error}";
            }
            if (isHigh)
            {
                if (Perl.Num(val) > Perl.Num(body))
                {
                    _c.Error = $"Too big. (HighSpeed={body})";
                    return $"{fromnode}>{errto} @SetValue {val} Er: {_c.Error}";
                }
                return $"{fromnode}.{to}>{Cm.MotorG} GetLowSpeed";
            }
            if (Perl.Num(val) < Perl.Num(body))
            {
                _c.Error = $"Too low. (LowSpeed={body})";
                return $"{fromnode}>{errto} @SetValue {val} Er: {_c.Error}";
            }
            string rest = Regex.Replace(to, @"^SetValue\.", "", RegexOptions.ECMAScript);
            return $"{fromnode}.{rest}>{Cm.MotorG} SetMiddleSpeed {val}";
        }

        if (Perl.IsMatch(mess, @"^@GetMiddleSpeed(\s|$)"))
        {
            string head = "@GetValue" + mess["@GetMiddleSpeed".Length..];
            string body = Regex.Replace(mess, @"^@GetMiddleSpeed(\s|$)", "", RegexOptions.ECMAScript);
            if (body.Contains("Er:")) return $"{fromnode}>{to} {head}";
            if (Perl.IsMatch(body, @"^\s*$"))
            {
                _c.Error = "No reply.";
                return $"{fromnode}>{to} {head} Er: {_c.Error}";
            }
            return $"{fromnode}>{to} @GetValue {body}";
        }
        return "";
    }
}

using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>
/// slave_Energy.pl の移植。Energy / Wavelength / EnergyRaw / Gr.Energy / EnergyOffset の各ノード。
/// M2 と G を連動させて動かす (EncoderSyncMono) ほか、M2 固定でGだけ動かす Gr.Energy 系も扱う。
/// </summary>
internal sealed class EnergySlave
{
    private const string EnergyFormat = "F3";
    private const string WavelengthFormat = "F4";
    private const string NumRe = @"([0-9.+\-]+)";

    private readonly Ctx _c;
    private Common Cm => _c.Cm;

    private int _energyPrevBusy;
    private int _grEnergyPrevBusy;

    public EnergySlave(Ctx c) { _c = c; }

    public void Register()
    {
        foreach (var t in new[] { "Energy", "Wavelength", "EnergyRaw" })
            _c.Command[t] = (f, to, m) => HandleEnergy(t, f, to, m);
        _c.Command["Gr.Energy"] = (f, to, m) => HandleGrEnergy("Gr.Energy", f, to, m);
        _c.Command["EnergyOffset"] = HandleEnergyOffset;

        _c.ChangedValue["Energy"] = ChangedValue;
        _c.ChangedIsBusy["Energy"] = ChangedIsBusyEnergy;
        _c.ChangedIsBusy["Gr.Energy"] = ChangedIsBusyGrEnergy;

        foreach (var t in new[] { "Energy", "Wavelength", "Gr.Energy", "EnergyRaw" })
        {
            _c.BlkReply[t] = (f, to, m) => BlkReplyhandler(t, f, to, m);
        }
    }

    private static bool IsRaw(string target) => target.Contains("EnergyRaw");
    private static bool IsEnergy(string target) => target.Contains("Energy");
    private static bool IsWavelength(string target) => target.Contains("Wavelength");

    /// <summary>エンコーダ角度 → target に応じた値(文字列)。</summary>
    private string AngleToValue(string target, double thG, double thM)
    {
        if (IsRaw(target)) return Perl.F(Cm.Angle2Energy(thG, thM, true), 3);
        if (IsEnergy(target)) return Perl.F(Cm.Angle2Energy(thG, thM, false), 3);
        return Perl.F(Cm.Angle2NodeWavelength(thG, thM), 4);
    }

    // ======================================================================
    // Command
    // ======================================================================
    private string? HandleEnergyOffset(string from, string to, string mess)
    {
        string? rt;
        Match m;
        if (mess == "GetValue") rt = Perl.Str(Cm.EnergyOffset);
        else if ((m = Perl.Match(mess, @"^SetValue\s+" + NumRe + "$")).Success)
        {
            rt = "";
            if (_c.FlgMainBusy != 0) _c.Error = "Busy.";
            else if (Cm.SetEnergyOffset(m.Groups[1].Value))
            {
                // 次回の起動でも使えるように parameters.txt に残す
                _c.Prm[Ctx.EnergyOffsetKey(_c.Prm[Ctx.GratingKey])] = m.Groups[1].Value;
                _c.SaveParam();
                rt = "Ok:";
            }
        }
        else if (mess.StartsWith('_') || mess.StartsWith('@')) rt = null;
        else { _c.Error = "Bad command or parameter."; rt = ""; }
        return rt;
    }

    private string? HandleEnergy(string target, string from, string to, string mess)
    {
        Match m;
        if (mess == "GetValue") return GetValue(target, from);
        if ((m = Perl.Match(mess, @"^CalcAngle\s+" + NumRe + "$")).Success)
            return CalcAngle(target, m.Groups[1].Value);
        // M2 角を省略すると現在角を使う
        if ((m = Perl.Match(mess, @"^CalcAngleM2fix\s+" + NumRe + "$")).Success)
            return CalcAngleM2fix(target, m.Groups[1].Value, "");
        if ((m = Perl.Match(mess, @"^CalcAngleM2fix\s+" + NumRe + @"\s+" + NumRe + "$")).Success)
            return CalcAngleM2fix(target, m.Groups[1].Value, m.Groups[2].Value);
        // SetValueF はフィードバックなし (1 回だけ駆動)
        if ((m = Perl.Match(mess, @"^(SetValue|SetValueF)\s+" + NumRe + "$")).Success)
            return SetValue(target, m.Groups[2].Value, from, m.Groups[1].Value);
        if ((m = Perl.Match(mess, @"^(SetValueM2fix)\s+" + NumRe + "$")).Success)
            return SetValueM2fix(target, m.Groups[2].Value, from, m.Groups[1].Value);
        if (mess == "Stop") return _c.MonoStop(false);
        if (mess == "IsBusy") return _energyPrevBusy.ToString();
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string? HandleGrEnergy(string target, string from, string to, string mess)
    {
        Match m;
        if (mess == "hello") return "nice to meet you.";
        if (mess == "help") return "help hello getversion GetValue SetValue SetValueF CalcAngleM2fix Stop IsBusy";
        if (mess == "getversion") return Program.Version;
        if (mess == "GetValue") return GetValue(target, from);
        if ((m = Perl.Match(mess, @"^CalcAngleM2fix\s+" + NumRe + "$")).Success)
            return CalcAngleM2fix(target, m.Groups[1].Value, "");
        if ((m = Perl.Match(mess, @"^CalcAngleM2fix\s+" + NumRe + @"\s+" + NumRe + "$")).Success)
            return CalcAngleM2fix(target, m.Groups[1].Value, m.Groups[2].Value);
        if ((m = Perl.Match(mess, @"^(SetValue)\s+" + NumRe + "$")).Success)
            return SetValueM2fix(target, m.Groups[2].Value, from, m.Groups[1].Value);
        if ((m = Perl.Match(mess, @"^(SetValueF)\s+" + NumRe + "$")).Success)
            return SetValueM2fix(target, m.Groups[2].Value, from, m.Groups[1].Value);
        if (mess == "Stop") return _c.MonoStop(false);
        if (mess == "IsBusy") return (_c.FlgBusyMoveOrGrX | _c.FlgMoveG | _c.FlgBusyG).ToString();
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    // ======================================================================
    // sub procedures
    // ======================================================================
    private string? GetValue(string target, string from)
    {
        bool thMflg = true, thGflg = true;
        string thM = _c.PrevEncValueM, thG = _c.PrevEncValueG;

        int b = _energyPrevBusy;
        if (b != 0 || _c.IsValueStableEnc(Cm.EncoderM))
        {
            thM = _c.DecodeLastRecvInfo(Cm.EncoderM).Val;
            if (thM == "") return "";
            thMflg = false;
        }
        if (b != 0 || _c.IsValueStableEnc(Cm.EncoderG))
        {
            thG = _c.DecodeLastRecvInfo(Cm.EncoderG).Val;
            if (thG == "") return "";
            thGflg = false;
        }

        if (thMflg && thGflg)
        {
            _c.BlkWt($"{_c.BlockNode}.{target}Sync.{from}>{Cm.EncoderM} GetValue");
            return null;
        }
        if (thMflg)
        {
            _c.BlkWt($"{_c.BlockNode}.{target}.{from}>{Cm.EncoderM} GetValue");
            return null;
        }
        if (thGflg)
        {
            _c.BlkWt($"{_c.BlockNode}.{target}.{from}>{Cm.EncoderG} GetValue");
            return null;
        }
        return AngleToValue(target, Perl.Num(thG), Perl.Num(thM));
    }

    private (double, double)? ToSyncAngle(string target, double x)
    {
        if (IsRaw(target)) return Cm.Energy2SyncAngle(x, true);
        if (IsEnergy(target)) return Cm.Energy2SyncAngle(x, false);
        return Cm.Energy2SyncAngle(Cm.NodeWavelength2Energy(x), false);
    }

    private double ToFixedAngleG(string target, double x, double thM)
    {
        if (IsRaw(target)) return Cm.Energy2AngleG(x, thM, true);
        if (IsEnergy(target)) return Cm.Energy2AngleG(x, thM, false);
        return Cm.Energy2AngleG(Cm.NodeWavelength2Energy(x), thM, false);
    }

    private string CalcAngle(string target, string x)
    {
        var r = ToSyncAngle(target, Perl.Num(x));
        if (r == null) return "";
        return $"G={Perl.F(r.Value.Item1, 6)} M2={Perl.F(r.Value.Item2, 6)}";
    }

    private string CalcAngleM2fix(string target, string x, string m)
    {
        double thM = Perl.Num(m == "" ? _c.PrevEncValueM : m);
        double g = ToFixedAngleG(target, Perl.Num(x), thM);
        if (double.IsNaN(g)) { _c.Error = "Out of range."; return ""; }
        return $"G={Perl.F(g, 6)}";
    }

    private string? SetValue(string target, string valStr, string from, string fromcmd)
    {
        if (fromcmd == "") { _c.Error = $"Internal parameter fromcmd null by {target}."; return ""; }
        if (_c.FlgConnectedG == 0) { _c.Error = $"{Cm.CtlG} is down."; return ""; }
        if (_c.FlgRemoteG == 0) { _c.Error = "Offline."; return ""; }
        if (_c.FlgConnectedM == 0) { _c.Error = $"{Cm.CtlM} is down."; return ""; }
        // M 側の Remote(Offline) は Perl版でもチェックしていない
        if (_c.FlgMainBusy != 0) { _c.Error = "Busy."; return ""; }

        double val = Perl.Num(valStr);
        var r = ToSyncAngle(target, val);
        if (r == null) return "";
        double thG = r.Value.Item1, thM = r.Value.Item2;
        if (_c.Debug) Console.WriteLine($"{target}_SetValue {valStr}: thG={Perl.Str(thG)}, thM={Perl.Str(thM)}");

        // M2 の角度が下限を下回るときは下限に固定して G だけ計算し直す
        if (thM < Cm.Energy_M_Angle_Min)
        {
            thM = Cm.Energy_M_Angle_Min;
            thG = ToFixedAngleG(target, val, thM);
            if (_c.Debug) Console.WriteLine($"{target}_SetValue(revised) {valStr}: thG={Perl.Str(thG)}, thM={Perl.Str(thM)}");
        }

        if (!Cm.CheckHazard(thG, thM)) return "";
        if (!Cm.CheckAngle(thG, thM)) return "";

        string rt = _c.StartAngleMove(MoveSlot.Mono, MoveAxes.Both, fromcmd != "SetValueF", thG, thM,
            new ClientReply(target, from, fromcmd, valStr));
        return rt == "" ? "" : null;
    }

    private string? SetValueM2fix(string target, string valStr, string from, string fromcmd)
    {
        if (fromcmd == "") { _c.Error = $"Internal parameter fromcmd null by {target}."; return ""; }
        if (_c.FlgConnectedG == 0) { _c.Error = $"{Cm.CtlG} is down."; return ""; }
        // M2 が動いていると衝突と 0 次光を判定できないので、M2 の停止も条件にする
        if ((_c.FlgBusyMoveOrGrX | _c.FlgMoveG | _c.FlgBusyG | _c.FlgMoveM | _c.FlgBusyM) != 0) { _c.Error = "Busy."; return ""; }

        string thMs = _c.PrevEncValueM;
        if (_c.IsValueStableEnc(Cm.EncoderM))
        {
            thMs = _c.DecodeLastRecvInfo(Cm.EncoderM).Val;
            if (thMs == "") return "";
        }
        else
        {
            // M2 の最新値を読んでから続きを行う (BlkReply 側で処理)
            string arg0 = Perl.Dot(valStr);
            string from0 = Perl.Dot(from);
            if (_c.Debug) Console.WriteLine($"TARGET :{target}:");
            _c.BlkWt($"{_c.BlockNode}.{target}SetFxd{arg0}.{from0}.{fromcmd}>{Cm.EncoderM} GetValue");
            return null;
        }

        double thM = Perl.Num(thMs);
        double thG = ToFixedAngleG(target, Perl.Num(valStr), thM);
        if (_c.Debug) Console.WriteLine($"{target}_{fromcmd}: thG={Perl.Str(thG)}, thM={Perl.Str(thM)}");
        if (!Cm.CheckAngle(thG, null) || !Cm.CheckHazard(thG, thM)) return "";

        string rt = _c.StartAngleMove(MoveSlot.Mono, MoveAxes.G, fromcmd != "SetValueF", thG, 0,
            new ClientReply(target, from, fromcmd, valStr));
        return rt == "" ? "" : null;
    }

    // ======================================================================
    // BlkReply (ブロッキング用接続に届いたエンコーダ応答)
    // ======================================================================
    private string BlkReplyhandler(string target, string from, string to, string mess)
    {
        string fromnode = $"{_c.NodeName}.{target}";
        string blk = _c.BlockNode;

        // --- 通常の GetValue ---
        if (Replies.StripPrefix(to, $"{blk}.{target}", out string dest))
        {
            if (from == "System") return $"{fromnode}>{dest} {mess}";
            if ((from == Cm.EncoderM || from == Cm.EncoderG) && Replies.IsGetValue(mess, out string body))
            {
                if (body.Contains("Er:")) return $"{fromnode}>{dest} {mess}";
                if (Perl.IsMatch(body, @"^\s*$"))
                {
                    _c.Error = $"{from} No reply.";
                    return $"{fromnode}>{dest} {mess} Er: {_c.Error}";
                }
                double thM = Perl.Num(_c.PrevEncValueM), thG = Perl.Num(_c.PrevEncValueG);
                if (from == Cm.EncoderM) thM = Perl.Num(Cm.EncM2AngleM(body));
                else thG = Perl.Num(Cm.EncG2AngleG(body));
                return $"{fromnode}>{dest} @GetValue {AngleToValue(target, thG, thM)}";
            }
            return "";
        }

        // --- G/M 両方が必要なとき: まず M を読み、続けて G を読む ---
        if (Replies.StripPrefix(to, $"{blk}.{target}Sync", out dest))
        {
            if (from == "System") return $"{fromnode}>{dest} {mess}";
            if (from == Cm.EncoderM && Replies.IsGetValue(mess, out string body))
            {
                if (body.Contains("Er:")) return $"{fromnode}>{dest} {mess}";
                if (Perl.IsMatch(body, @"^\s*$"))
                {
                    _c.Error = $"{from} No reply.";
                    return $"{fromnode}>{dest} {mess} Er: {_c.Error}";
                }
                _c.BlkWt($"{blk}.{target}.{dest}>{Cm.EncoderG} GetValue");
            }
            return "";
        }

        // --- SetValueM2fix / Gr.Energy の SetValue: M2 を読んだ後に G の目標を計算 ---
        var fm = Perl.Match(to, "^" + Regex.Escape(blk) + @"\." + Regex.Escape(target) + @"SetFxd([^\s.]+)\.(\S+)$");
        if (!fm.Success) return "";
        string arg = fm.Groups[1].Value;
        dest = fm.Groups[2].Value;
        var tm = Perl.Match(dest, @"\.([^.\s]+)$");
        if (!tm.Success) return "";
        string fromcmd = tm.Groups[1].Value;
        dest = Perl.UnDot(dest[..tm.Index]);
        arg = Perl.UnDot(arg);

        if (from == "System")
        {
            if (Replies.IsGetValue(mess, out _))
                return $"{fromnode}>{dest} @{fromcmd} {arg}{mess["@GetValue".Length..]}";
            return "";
        }
        if (from == Cm.EncoderM && Replies.IsGetValue(mess, out string rest))
        {
            string reply = $"@{fromcmd} {arg}{mess["@GetValue".Length..]}";   // "@SetValue <arg> <結果>"
            if (rest.Contains("Er:")) return $"{fromnode}>{dest} {reply}";
            if (Perl.IsMatch(rest, @"^\s*$"))
            {
                _c.Error = "No reply.";
                return $"{fromnode}>{dest} {reply} Er: {_c.Error}";
            }
            double thM = Perl.Num(Cm.EncM2AngleM(rest));
            double thG = ToFixedAngleG(target, Perl.Num(arg), thM);
            if (_c.Debug) Console.WriteLine($"{target}_{fromcmd}: thG={Perl.Str(thG)}, thM={Perl.Str(thM)}");

            if (!Cm.CheckAngle(thG, null) || !Cm.CheckHazard(thG, thM))
                return $"{fromnode}>{dest} @{fromcmd} {arg} Er: {_c.Error}";

            string rt = _c.StartAngleMove(MoveSlot.Mono, MoveAxes.G, fromcmd != "SetValueF", thG, 0,
                new ClientReply(target, dest, fromcmd, arg));
            if (rt == "") return $"{fromnode}>{dest} @{fromcmd} {arg} Er: {_c.Error}";
            return "";
        }
        return "";
    }

    // ======================================================================
    // Event
    // ======================================================================
    private void ChangedValue(string from, string valG, string valM)
    {
        double thG = Perl.Num(valG), thM = Perl.Num(valM);
        string e = Perl.F(Cm.Angle2Energy(thG, thM, false), 3);
        string n = _c.NodeName;
        _c.Send($"{n}.Energy>System _ChangedValue {e}");
        _c.Send($"{n}.Gr.Energy>System _ChangedValue {e}");
        _c.Send($"{n}.EnergyRaw>System _ChangedValue {Perl.F(Cm.Angle2Energy(thG, thM, true), 3)}");
        _c.Send($"{n}.Wavelength>System _ChangedValue {Perl.F(Cm.Angle2NodeWavelength(thG, thM), 4)}");
    }

    private void ChangedIsBusyEnergy(bool flush)
    {
        _c.FlgMainBusy = _c.FlgBusyMoveOrGrX | _c.FlgMoveM | _c.FlgMoveG | _c.FlgBusyG | _c.FlgBusyM;
        if (_c.FlgMainBusy != _energyPrevBusy || flush)
        {
            string n = _c.NodeName;
            _c.Send($"{n}.Energy>System _ChangedIsBusy {_c.FlgMainBusy}");
            _c.Send($"{n}.Wavelength>System _ChangedIsBusy {_c.FlgMainBusy}");
            _c.Send($"{n}.EnergyRaw>System _ChangedIsBusy {_c.FlgMainBusy}");
            _energyPrevBusy = _c.FlgMainBusy;
        }
    }

    private void ChangedIsBusyGrEnergy(bool flush)
    {
        int b = _c.FlgBusyMoveOrGrX | _c.FlgMoveG | _c.FlgBusyG;
        if (b != _grEnergyPrevBusy || flush)
        {
            _c.Send($"{_c.NodeName}.Gr.Energy>System _ChangedIsBusy {b}");
            _grEnergyPrevBusy = b;
        }
    }
}

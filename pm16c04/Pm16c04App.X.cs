using System.Globalization;
using System.Text.RegularExpressions;

namespace Pm16c04Client;

// PM16C-04X 拡張 (旧 pm16c04X.pl)。VER? の応答に "PM16C-04X" を含むとき有効になる。
internal sealed partial class Pm16c04App
{
    private const long X32Max = 2147483647;

    // ------------------------------------------------------------------
    // 位置・ソフトリミット
    // ------------------------------------------------------------------
    private string PmXGetSTS()
    {
        return DevQuery("STS?");
    }

    private string PmXGetCwCcwLs(int mn, string start)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (start == "3") start = "F";
        else if (start == "6") start = "B";
        else if (start != "F" && start != "B") { _error = $"Bad Internal {start}"; return ""; }
        return CleanNumSigned(DevQuery($"{start}L?{mn:X}"));
    }

    private string PmXSetCwCcwLs(int mn, string start, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long xx = PInt(xxStr);
        if (xx < -X32Max || xx > X32Max) { _error = "Data out of range."; return ""; }
        if (start == "3") start = "F";
        else if (start == "6") start = "B";
        else if (start != "F" && start != "B") { _error = $"Bad Internal {start}"; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"{start}L{mn:X}{PlusSigned(xx)}");
        return "Ok:";
    }

    private string PmXGetValue(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return CleanNumSigned(DevQuery($"PS?{mn:X}"));
    }

    private string PmXPreset(int mn, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long xx = PInt(xxStr);
        if (xx < -X32Max || xx > X32Max) { _error = "Data out of range."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"PS{mn:X}{PlusSigned(xx)}");
        return "Ok:";
    }

    private string CtlXGetValue(string chIn)
    {
        string ch = chIn.ToUpperInvariant();
        if (ChIdx(ch) < 0) { _error = "Bad channel."; return ""; }
        string mn = CtlGetSelectedStr(ch);
        if (mn.Length == 0) { _error = "Bad motor number."; return ""; }
        return PmXGetValue(ParseInt(mn));
    }

    private string PmXSetValue(string ch, string pulseStr, int mn, string mode)
    {
        int idx = ChIdx(ch);
        if (idx < 0) { _error = "Bad channel."; return ""; }
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long pulse = PInt(pulseStr);
        if (pulse < -X32Max || pulse > X32Max) { _error = "Data out of range."; return ""; }

        // 選択されているモータの確認
        if (CtlGetSelectedStr(ch) != Str(mn))
        {
            _error = $"Bad Internal {ch} {mn}";
            return "";
        }
        string position = PmXGetValue(mn);
        if (position.Length == 0) return "";
        long current = PInt(position);

        long abs;
        if (mode == "REL")
        {
            long relpos = current + pulse;
            if (relpos < -X32Max || relpos > X32Max) { _error = "Data out of range."; return ""; }
            abs = relpos;
        }
        else abs = pulse;

        string addCbk = "";
        if (_cancelBacklash[mn] > 0 && abs > current) addCbk = "B";
        else if (_cancelBacklash[mn] < 0 && abs < current) addCbk = "B";

        string cm = $"{(mode == "REL" ? "REL" : "ABS")}{mn:X}{addCbk}{PlusSigned(pulse)}";
        _busy[idx] = mn;

        SendMotorEvent(mn, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
        DevWrite(cm);
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // リミットスイッチ / モータ設定 / 停止モード
    // ------------------------------------------------------------------
    private string MotorXSetLimits(int mn, string st)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        if (Rx(st, @"^([0|1]){8}$") == null) { _error = "Data invalid."; return ""; }
        DevWrite($"SETLS{mn:X}{st}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string MotorXGetLimits(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return DevQuery($"SETLS?{mn:X}");
    }

    private string MotorXSetMotorSettings(int mn, string st)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        if (Rx(st, @"^[0|1][0|1][0|1|2][0|1]$") == null) { _error = "Data invalid."; return ""; }
        DevWrite($"SETMT{mn:X}{st}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string MotorXGetMotorSettings(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return DevQuery($"SETMT?{mn:X}");
    }

    private string MotorXSetMotorStop(int mn, string st)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        if (Rx(st, @"^[0|1][0|1]$") == null) { _error = "Data invalid."; return ""; }
        DevWrite($"STOPMD{mn:X}{st}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string MotorXGetMotorStop(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return DevQuery($"STOPMD?{mn:X}");
    }

    // ------------------------------------------------------------------
    // 速度 / 加速レート
    // ------------------------------------------------------------------
    private static string SpeedSelectLetter(string select, out bool ok)
    {
        ok = true;
        switch (select)
        {
            case "9": return "H";
            case "A": return "M";
            case "B": return "L";
            case "H": case "M": case "L": return select;
            default: ok = false; return select;
        }
    }

    private string PmXGetSpeedCommon(int mn, string select)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        select = SpeedSelectLetter(select, out bool ok);
        if (!ok) { _error = $"Bad Internal {select}"; return ""; }
        string xx = DevQuery($"SPD{select}?{mn:X}");
        xx = Regex.Replace(xx, @"^0+([^0].*)$", "$1");
        if (xx.Length == 0) _error = "Read error.";
        return xx;
    }

    private string PmXSetSpeedCommon(int mn, string speed, string select)
    {
        if (select.Length == 0) { _error = "System error."; return ""; }
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long sp = PInt(speed);
        if (sp < 1 || sp > 5000000) { _error = "Data out of range."; return ""; }
        select = SpeedSelectLetter(select, out bool ok);
        if (!ok) { _error = $"Bad Internal {select}"; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"SPD{select}{mn:X}{speed}");
        return "Ok:";
    }

    private string MotorXGetAccRate(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string reply = DevQuery($"RTE?{mn:X}");
        if (reply.Length == 0) return "";
        long code = PInt(reply);
        if (code < 0 || code >= RateX.Length) { _error = "Read error."; return ""; }
        return Fmt(RateX[code]);
    }

    private string MotorXGetAccRateCode(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string reply = DevQuery($"RTE?{mn:X}");
        return reply.Length == 0 ? "" : Str(PInt(reply));
    }

    private string MotorXSetAccRate(int mn, string speedStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        double spd = PNum(speedStr);
        if (spd < 0) spd = 0;
        string code = "115";
        for (int c = 1; c <= 115; c++)
            if (RateX[c] < spd) { code = (c - 1).ToString("000", CultureInfo.InvariantCulture); break; }
        DevWrite($"RTE{mn:X}{code}");
        return "Ok:";
    }

    /// <summary>ch が "" なら全モータ、A-D ならそのチャネルのモータ。speed は L/M/H または 0/1/2。</summary>
    private string CtlXSetSpeed(string chIn, string speed)
    {
        string ch = chIn.ToUpperInvariant();
        if (!CheckRemote()) return "";
        if (ch.Length == 0)
        {
            if (CtlIsBusy("A") != 0 || CtlIsBusy("B") != 0 || CtlIsBusy("C") != 0 || CtlIsBusy("D") != 0)
            {
                _error = "Busy.";
                return "";
            }
            for (int mn = 0; mn < 16; mn++)
            {
                if (MotorXSetSpeed(mn, speed).Length == 0) return "";
                Sleep(WaitMemwrite);
            }
            return "Ok:";
        }
        if (ChIdx(ch) < 0) { _error = "Bad channel."; return ""; }
        if (CtlIsBusy(ch) != 0) { _error = "Busy."; return ""; }
        string sel = CtlGetSelectedStr(ch);
        if (sel.Length == 0) { _error = "Bad motor number."; return ""; }
        return MotorXSetSpeed((int)PInt(sel), speed);
    }

    private string MotorXSetSpeed(int mn, string speedIn)
    {
        string speed = speedIn.ToUpperInvariant();
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        if (Rx(speed, @"^([H|M|L])$") is { } m && m.Groups[1].Value != "|") DevWrite($"SPD{m.Groups[1].Value}{mn:X}");
        else
        {
            double v = PNum(speed);
            if (v < 1) DevWrite($"SPDL{mn:X}");
            else if (v == 1) DevWrite($"SPDM{mn:X}");
            else DevWrite($"SPDH{mn:X}");
        }
        return "Ok:";
    }

    private string MotorXGetSpeedSelect(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string xx = DevQuery($"SPD?{mn:X}");
        var m = Rx(xx, @"^([H|M|L])SPD$");
        return m != null ? m.Groups[1].Value : xx;
    }

    private string MotorXChangeSpeed(int mn, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long xx = PInt(xxStr);
        if (xx < 1 || xx > 5000000) { _error = "Data out of range."; return ""; }
        if (!CheckRemote()) return "";
        DevWrite($"SPC{mn:X}{xxStr}");
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // タイミング出力
    // ------------------------------------------------------------------
    /// <summary>flag: M=mode S=start E=end I=interval</summary>
    private string MotorXSetTimingOutSettings(int mn, string flagIn, string xx)
    {
        string flag = flagIn.ToUpperInvariant();
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (flag == "M")
        {
            if (Rx(xx, @"^[0|1|2|3|4|5]$") == null) { _error = "Data invalid."; return ""; }
        }
        else if (flag == "S" || flag == "E")
        {
            long v = PInt(xx);
            if (v < -X32Max || v > X32Max) { _error = "Data out of range."; return ""; }
        }
        else if (flag == "I")
        {
            long v = PInt(xx);
            if (v < 0 || v > X32Max) { _error = "Data out of range."; return ""; }
        }
        else { _error = $"Bad Internal {flag}"; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }

        string prev = MotorXGetTimingOutSettings(mn, flag);
        if (prev.Length == 0) return "";
        if (prev != xx)
        {
            MotorXSetTimingOutReady(mn, 0);   // TMO Ready をクリア
            Sleep(WaitMemwrite);
        }
        DevWrite($"TMG{flag}{mn:X}{xx}");
        return "Ok:";
    }

    private string MotorXGetTimingOutSettings(int mn, string flag)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (Rx(flag, @"^[M|S|E|I]$") == null) { _error = $"Bad Internal {flag}"; return ""; }
        string xx = DevQuery($"TMG{flag}?{mn:X}");
        if (Rx(flag, @"^[S|E|I]$") != null) xx = CleanNum(xx);
        return xx;
    }

    private string MotorXSetTimingOutReady(int mn, int flag)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        string rt = MotorGetSelected(mn);
        if (rt.Length == 0) return "";
        if (rt == "N") { _error = "Channel unselected."; return ""; }
        DevWrite(flag == 0 ? $"TMGC{mn:X}" : $"TMGR{mn:X}");
        return "Ok:";
    }

    private string MotorXGetTimingOutReady(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string rt = MotorGetSelected(mn);
        if (rt.Length == 0) return "";
        if (rt == "N") { _error = "Channel unselected."; return ""; }
        string xx = DevQuery($"TMGR?{mn:X}").ToUpperInvariant();
        xx = Regex.Replace(xx, @"^(YES)$", "1");
        xx = Regex.Replace(xx, @"^(NO)$", "0");
        return xx;
    }

    // ------------------------------------------------------------------
    // 原点 (HP)
    // ------------------------------------------------------------------
    private string MotorXSetHPSettings(int mn, string xx)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (Rx(xx, @"^[0|1]{4}$") == null) { _error = "Data invalid."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"SETHP{mn:X}{xx}");
        return "Ok:";
    }

    private string MotorXGetHPSettings(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return DevQuery($"SETHP?{mn:X}");
    }

    private string MotorXHPPreset(int mn, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long xx = PInt(xxStr);
        if (xx < -X32Max || xx > X32Max) { _error = "Data out of range."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"SHP{mn:X}{PlusSigned(xx)}");
        return "Ok:";
    }

    private string MotorXGetHPValue(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string xx = DevQuery($"SHP?{mn:X}");
        if (xx.ToUpperInvariant().StartsWith("NO", StringComparison.Ordinal))
        {
            _error = $"Ng: {xx}";
            return "";
        }
        return CleanNumSigned(xx);
    }

    private string MotorXSetHPOffset(int mn, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long xx = PInt(xxStr);
        if (xx < 0 || xx > 9999) { _error = "Data out of range."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"SHPF{mn:X}{xxStr}");
        return "Ok:";
    }

    private string MotorXGetHPOffset(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return CleanNum(DevQuery($"SHPF?{mn:X}"));
    }

    /// <summary>mode: FD=原点探索 GT=原点再探索</summary>
    private string MotorXScanHome(int mn, string mode)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0 || CtlIsBusy(null) != 0) { _error = "Busy."; return ""; }
        string? ch = PickChannel(mn);
        return ch == null ? "" : PmXScan(ch, mn, mode);
    }

    private string PmXScan(string chIn, int mn, string mode)
    {
        int idx = ChIdx(chIn);
        if (idx < 0) { _error = "Bad channel."; return ""; }
        _busy[idx] = mn;
        if (mode != "FD" && mode != "GT") { _error = $"Bad Internal {mode}"; return ""; }

        SendMotorEvent(mn, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
        DevWrite($"{mode}HP{mn:X}");
        return "1";
    }

    // ------------------------------------------------------------------
    // 選択 / 停止
    // ------------------------------------------------------------------
    /// <summary>他チャネルで選択済みでも強制的に選択する (Select コマンド用)。</summary>
    private string CtlXSelectForce(string ch, int mnNum)
    {
        string sel;
        switch (ch.ToUpperInvariant())
        {
            case "A": sel = "S11"; break;
            case "B": sel = "S12"; break;
            case "C": sel = "S15"; break;
            case "D": sel = "S16"; break;
            default: _error = "Bad channel."; return "";
        }
        if (BadMotor(mnNum)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (CtlIsBusy(ch) != 0) { _error = "Busy."; return ""; }
        if (MotorIsBusy(mnNum) != 0) { _error = "Busy."; return ""; }

        string mn = mnNum.ToString("X", CultureInfo.InvariantCulture);
        int idx = ChIdx(ch);
        string status = DevQuery("S10");
        var m = Rx(status, @"^R(\S)(\S)(\S)(\S)");
        if (m != null) status = m.Groups[idx + 1].Value;

        if (status == mn) return "Ok:";
        DevWrite(sel + mn);
        for (int wloop = 0; wloop < 5; wloop++)
        {
            status = DevQuery("S10");
            var s = Rx(status, @"^R(\S)(\S)(\S)(\S)");
            if (s != null) status = s.Groups[idx + 1].Value;
            if (status == mn) return "Ok:";
            Sleep(WaitSelect);
        }
        _error = "Could not select.";
        return "";
    }

    private string CtlXStop(string? ch, bool emergency)
    {
        string cmd = emergency ? "80" : "40";
        switch ((ch ?? "").ToUpperInvariant())
        {
            case "A": DevWrite("S30" + cmd); break;
            case "B": DevWrite("S31" + cmd); break;
            case "C": DevWrite("S38" + cmd); break;
            case "D": DevWrite("S39" + cmd); break;
            default: DevWrite(emergency ? "AESTP" : "ASSTP"); break;
        }
        IntervalX();   // 停止状態をすぐに反映する
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // 2 軸補間 (直線・円弧・円)
    // ------------------------------------------------------------------
    /// <param name="no">"" (自動), "0"/"AB", "1"/"CD"</param>
    /// <param name="mode">ALN RLN ACP ACN RCP RCN AAC RAC ACC RCC</param>
    private string CtlX2DriveAxis(string no, string mode, string mn1S, string mn2S, string xx1S, string xx2S, string xx3S = "", string xx4S = "")
    {
        int mn1 = ParseInt(mn1S), mn2 = ParseInt(mn2S);
        if (mn1 < 0 || mn1 > 15) { _error = "Bad motor number."; return ""; }
        if (mn2 < 0 || mn2 > 15) { _error = "Bad motor number."; return ""; }
        // 2 軸は別のモータ。同じだと動作中の記録が装置と合わなくなる
        if (mn1 == mn2) { _error = "Bad motor number. Two different motors are required."; return ""; }

        if (no.Length == 0) no = CtlIsBusy("A") != 0 || CtlIsBusy("B") != 0 ? "1" : "0";
        else if (no.Equals("AB", StringComparison.OrdinalIgnoreCase)) no = "0";
        else if (no.Equals("CD", StringComparison.OrdinalIgnoreCase)) no = "1";

        const long Lim = 999999999;
        bool circ = Regex.IsMatch(mode, @"^(ACP|ACN|RCP|RCN|AAC|RAC|ACC|RCC)$");
        if (circ)
        {
            if (xx3S.Length == 0 || xx4S.Length == 0) { _error = "Data out of range."; return ""; }
            long x3 = PInt(xx3S), x4 = PInt(xx4S);
            if (x3 < -Lim || x3 > Lim) { _error = "Data out of range."; return ""; }
            if (x4 < -Lim || x4 > Lim) { _error = "Data out of range."; return ""; }
        }
        else if (mode != "ALN" && mode != "RLN") { _error = $"Bad Internal {mode}"; return ""; }
        if (xx1S.Length == 0 || xx2S.Length == 0) { _error = "Data out of range."; return ""; }
        long x1 = PInt(xx1S), x2 = PInt(xx2S);
        if (x1 < -Lim || x1 > Lim) { _error = "Data out of range."; return ""; }
        if (x2 < -Lim || x2 > Lim) { _error = "Data out of range."; return ""; }

        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn1) != 0) { _error = "Busy."; return ""; }
        if (MotorIsBusy(mn2) != 0) { _error = "Busy."; return ""; }
        if (no == "1")
        {
            if (CtlIsBusy("C") != 0) { _error = "Busy."; return ""; }
            if (CtlIsBusy("D") != 0) { _error = "Busy."; return ""; }
            if (CtlXSelectForce("C", mn1) != "Ok:") return "";
            if (CtlXSelectForce("D", mn2) != "Ok:") return "";
            _busy[2] = mn1;
            _busy[3] = mn2;
        }
        else if (no == "0")
        {
            if (CtlIsBusy("A") != 0) { _error = "Busy."; return ""; }
            if (CtlIsBusy("B") != 0) { _error = "Busy."; return ""; }
            if (CtlXSelectForce("A", mn1) != "Ok:") return "";
            if (CtlXSelectForce("B", mn2) != "Ok:") return "";
            _busy[0] = mn1;
            _busy[1] = mn2;
        }
        else { _error = $"Bad Internal {no}"; return ""; }

        SendMotorEvent(mn1, "_ChangedIsBusy 1");
        SendMotorEvent(mn2, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");

        string a = $"{mn1:X}{mn2:X}{PlusSigned(x1)}/{PlusSigned(x2)}";
        if (circ) a += $"/{PlusSigned(PInt(xx3S))}/{PlusSigned(PInt(xx4S))}";
        DevWrite($"C{no}{mode}{a}");
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // Auto Change Speed (ACS)
    // ------------------------------------------------------------------
    private static bool IsIntStr(string? s) => s != null && Regex.IsMatch(s, @"^-?\d+$");

    private string MotorXSetAutoChangeSpeed(int mn, string noS, string pointIn, string xx = "", string funcIn = "", string yy = "")
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }

        if (!IsIntStr(noS) || PInt(noS) < 0 || PInt(noS) > 127) { _error = "Bad data number."; return ""; }
        string no = PInt(noS).ToString("000", CultureInfo.InvariantCulture);

        string point = pointIn.ToUpperInvariant();
        if (point == "END")
        {
            DevWrite($"ACS{mn:X}{no}/END/");
            return "Ok:";
        }
        else if (point == "ADD")
        {
            if (!IsIntStr(xx) || PInt(xx) < -X32Max || PInt(xx) > X32Max) { _error = "Data out of range."; return ""; }
        }
        else if (point == "TIM")
        {
            if (!IsIntStr(xx) || PInt(xx) < 0 || PInt(xx) > 65535) { _error = "Data out of range."; return ""; }
        }
        else if (point == "ACC" || point == "DEC")
        {
            if (!IsIntStr(xx) || PInt(xx) < 1 || PInt(xx) > 5000000) { _error = "Data out of range."; return ""; }
        }
        else { _error = "Bad point."; return ""; }

        string func = funcIn.ToUpperInvariant();
        if (func == "NOP" || func == "FST" || func == "SLW")
        {
            DevWrite($"ACS{mn:X}{no}/{point}/{xx}/{func}/");
            return "Ok:";
        }
        else if (func == "RTE")
        {
            if (!IsIntStr(yy) || PInt(yy) < 0 || PInt(yy) > 115) { _error = "Data out of range."; return ""; }
            DevWrite($"ACS{mn:X}{no}/{point}/{xx}/{func}/{yy}");
            return "Ok:";
        }
        else if (func == "SPD")
        {
            if (!IsIntStr(yy) || PInt(yy) < 1 || PInt(yy) > 5000000) { _error = "Data out of range."; return ""; }
            DevWrite($"ACS{mn:X}{no}/{point}/{xx}/{func}/{yy}");
            return "Ok:";
        }
        _error = "Bad func.";
        return "";
    }

    private string MotorXGetAutoChangeSpeed(int mn, string noS)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        long n = PInt(noS);
        if (noS.Length == 0 || n < 0 || n > 127) { _error = "Bad data number."; return ""; }
        string no = n.ToString("000", CultureInfo.InvariantCulture);
        string head = $"{mn:X}{no}/";

        string xx = DevQuery($"ACS?{mn:X}{no}");
        int pos = xx.IndexOf(head, StringComparison.Ordinal);
        if (pos >= 0)
        {
            xx = xx.Remove(pos, head.Length);
            var tmp = xx.Split('/').ToList();
            while (tmp.Count > 0 && tmp[^1].Length == 0) tmp.RemoveAt(tmp.Count - 1);   // Perl の split は末尾の空要素を捨てる
            if (tmp.Count >= 4 && IsIntStr(tmp[3])) tmp[3] = Str(PInt(tmp[3]));
            if (tmp.Count >= 2 && IsIntStr(tmp[1])) tmp[1] = Str(PInt(tmp[1]));
            xx = string.Join(" ", tmp);
        }
        return xx;
    }

    private string MotorXSetAutoChangeSpeedReady(int mn, string flagS)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string flag;
        if (flagS == "0") flag = "C";
        else if (flagS == "1") flag = "P";
        else { _error = $"Bad Internal {flagS}"; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"ACS{flag}{mn:X}");
        return "Ok:";
    }

    private string MotorXGetAutoChangeSpeedReady(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string xx = DevQuery($"ACSP?{mn:X}");
        if (xx.Length == 0) return "";
        return xx.ToUpperInvariant().Contains("NOT", StringComparison.Ordinal) ? "0" : "1";
    }

    // ------------------------------------------------------------------
    // 定期処理 (PM16C-04X): STS? 1 回で 4 チャネル分を取る
    // ------------------------------------------------------------------
    private void IntervalX()
    {
        _elapsed = Environment.TickCount64;
        if (_intervalTime == IntervalStop)
        {
            CtlGetFunction();
            _bufInterval = RefreshRun / IntervalRun;
            return;
        }

        _bufInterval--;

        string xx = DevQuery("STS?");
        if (xx.Length == 0) return;                      // 読めないときは何も変えない

        var m = Rx(xx, @"^[L|R](\S)(\S)(\S)(\S)\/\S+\/\S+\/\S(\S)\S(\S)\S(\S)\S(\S)\/(\S+)\/(\S+)\/(\S+)\/(\S+)$");
        if (m == null)
        {
            Console.Error.WriteLine($"Bad Internal {xx}");
            return;
        }
        var mns = new int[4];
        var sts = new int[4];
        var xxs = new string[4];
        for (int i = 0; i < 4; i++)
        {
            mns[i] = (int)Hex(m.Groups[1 + i].Value);
            sts[i] = (int)Hex(m.Groups[5 + i].Value) & 1;
            xxs[i] = m.Groups[9 + i].Value;
        }

        if (_bufInterval <= 0)
        {
            for (int i = 0; i < 4; i++)
            {
                if (_busy[i] == mns[i])
                    StarsSend($"{_nodeName}.{Num2Name(mns[i])}>System _ChangedValue {CleanNum(xxs[i])}");
                else if (_busy[i] >= 0)
                    Console.Error.WriteLine($"Bad Internal {i} {_busy[i]} {mns[i]}");
            }
            _bufInterval = RefreshRun / IntervalRun;
        }

        for (int i = 0; i < 4; i++)
        {
            if (_busy[i] == mns[i])
            {
                if (sts[i] == 0)
                {
                    if (_busy[0] == mns[0] && _busy[1] == mns[1] && _busy[2] == mns[2] && _busy[3] == mns[3])
                        StarsSend("System _ChangedCtlIsBusy 0");
                    StarsSend($"{_nodeName}.{Num2Name(mns[i])}>System _ChangedValue {CleanNum(xxs[i])}");
                    StarsSend($"{_nodeName}.{Num2Name(mns[i])}>System _ChangedIsBusy 0");
                    _busy[i] = -1;
                    if (_busy[0] < 0 && _busy[1] < 0 && _busy[2] < 0 && _busy[3] < 0)
                        _intervalTime = IntervalStop;
                }
            }
            else if (_busy[i] >= 0)
            {
                Console.Error.WriteLine($"Bad Internal {i} {_busy[i]} {mns[i]}");
            }
        }
    }
}

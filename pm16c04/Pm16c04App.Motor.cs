using System.Globalization;

namespace Pm16c04Client;

// PM16C-04 本体のコマンド処理 (Perl 版 pm16c04 の mo/ctl 系サブルーチン)。
// PM16C-04X のときは Pm16c04App.X.cs の対応する関数へ分岐する。
// 戻り値は文字列。"" が失敗 (理由は _error)。
internal sealed partial class Pm16c04App
{
    private static string Str(long v) => v.ToString(CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------
    // 内部ヘルパ
    // ------------------------------------------------------------------
    /// <summary>整数の指定。int に入らない大きさは -1 (別の番号に丸めない)。</summary>
    private static int ParseInt(string s)
    {
        double v = PNum(s);
        return v >= int.MinValue && v <= int.MaxValue ? (int)v : -1;
    }

    /// <summary>モータの値のイベントを送る。読めなかった ("") ときは送らない。</summary>
    private void SendValue(int mn, string value, string to = "System")
    {
        if (value.Length != 0) SendMotorEvent(mn, $"_ChangedValue {value}", to);
    }

    /// <summary>リモートなら true。ローカルや読み出しの失敗は false (理由は _error)。</summary>
    private bool CheckRemote()
    {
        int function = CtlGetFunction();
        if (function == 0) _error = "Offline.";
        return function == 1;
    }

    private string GetRomVersion()
    {
        return DevQuery("VER?");
    }

    /// <summary>S21/S23/S25/S27: チャネルのステータスレジスタ。読めなければ null。</summary>
    private int? PmGetStatus(string ch)
    {
        int idx = ChIdx(ch);
        if (idx < 0) { _error = "Bad channel."; return null; }
        string[] cmds = ["S21", "S23", "S25", "S27"];
        string rt = DevQuery(cmds[idx]);
        if (rt.Length == 0 || rt == "0") return null;   // unless($rt=mydevread())
        var m = Rx(rt, @"R(\S{2})");
        if (m == null) { _error = "Data error."; return null; }
        return (int)Hex(m.Groups[1].Value);
    }

    /// <summary>6桁 16進 (24bit 2の補数)。範囲外なら "" 。</summary>
    private string Dec2Hex(long xx)
    {
        if (xx < -8388608 || xx > 8388607)
        {
            _error = "Data out of range.";
            return "";
        }
        return (xx & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
    }

    /// <summary>S4(mn)(start) の 1 バイト。読めなければ -1。</summary>
    private long PmGetM1Byte(int mn, string start)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return -1; }   // Perl 版は '' を返す
        string xx = DevQuery($"S4{mn:X}{start}");
        var m = Rx(xx, @"R(\S\S)\S+");
        return m != null ? Hex(m.Groups[1].Value) : -1;
    }

    private string PmGetM3Bytes(int mn, string start)
    {
        if (_px && (start == "3" || start == "6")) return PmXGetCwCcwLs(mn, start);
        if (_px && start == "0") return PmXGetValue(mn);

        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }

        // 位置読み出しの不具合対策 (2005-06-29): 読み損ねたら最大 5 回やり直す。
        // Perl 版はカウンタを進めておらず、読めない間ずっと繰り返していた。
        string xx = "";
        for (int lp = 0; lp < 5; lp++)
        {
            string r = DevQuery($"S4{mn:X}{start}");
            var m = Rx(r, @"^R([0-9A-F]{6})$");
            if (m != null) { xx = m.Groups[1].Value; break; }
            _error = $"Bad read value {r}";
            Sleep(WaitBug);
        }
        if (xx.Length == 0) return "";
        return Str(Signed24(xx));
    }

    private static long Signed24(string hex6)
    {
        long v = Hex(hex6);
        if ((v & 0x800000) != 0) v = -(v ^ 0xffffff) - 1;
        return v;
    }

    private string PmSetM3Bytes(int mn, string addr, string xx)
    {
        if (_px && (addr == "3" || addr == "6")) return PmXSetCwCcwLs(mn, addr, xx);
        if (_px && addr == "0") return PmXPreset(mn, xx);

        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }

        int a = int.Parse(addr, CultureInfo.InvariantCulture);
        string hex = Dec2Hex(PInt(xx));
        if (hex.Length == 0) return "";
        DevWrite($"S5{mn:X}{a:X}{hex[0..2]}");
        Sleep(WaitMemwrite);
        DevWrite($"S5{mn:X}{a + 1:X}{hex[2..4]}");
        Sleep(WaitMemwrite);
        DevWrite($"S5{mn:X}{a + 2:X}{hex[4..6]}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string Code2Speed(long code)
    {
        if (code < 0 || code >= Speed.Length) { _error = "Read error."; return ""; }
        return Str(Speed[code]);
    }

    private string Code2Rate(long code)
    {
        if (code < 0 || code >= Rate.Length) { _error = "Read error."; return ""; }
        return Fmt(Rate[code]);
    }

    private static string Speed2HexCode(long spd)
    {
        for (int code = 1; code <= 0xbb; code++)
            if (Speed[code] > spd) return (code - 1).ToString("X2", CultureInfo.InvariantCulture);
        return "BB";
    }

    private static string Rate2HexCode(double spd)
    {
        for (int code = 1; code <= 0x12; code++)
            if (Rate[code] < spd) return (code - 1).ToString("X2", CultureInfo.InvariantCulture);
        return "12";
    }

    private string PmSetSpeedCommon(int mn, string speed, string select)
    {
        if (_px && (select == "9" || select == "A" || select == "B")) return PmXSetSpeedCommon(mn, speed, select);

        if (select.Length == 0) { _error = "System error."; return ""; }
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }

        long sp = PInt(speed);
        if (sp < 0) sp = 0;
        DevWrite($"S5{mn:X}{select}{Speed2HexCode(sp)}");
        Sleep(WaitMemwrite);
        return Code2Speed(PmGetM1Byte(mn, select));
    }

    // ------------------------------------------------------------------
    // ステータス
    // ------------------------------------------------------------------
    private string CtlGetStatus(string ch)
    {
        int? rt = PmGetStatus(ch);
        if (rt == null) return "";
        int i = ChIdx(ch);
        if (i < 0) { _error = "Bad channel."; return ""; }
        // Perl 版は `$rt | $::Flg_Busy_X` (動作中のモータ番号を OR する) をそのまま返している
        return Str(rt.Value | (_busy[i] >= 0 ? _busy[i] : 0));
    }

    private string CtlGetFunctionStatus()
    {
        string rt = DevQuery("S6");
        var m = Rx(rt, @"^R(\S\S\S\S)");
        if (m == null) { _error = $"Could not get function. {rt}"; return ""; }
        return Str(Hex(m.Groups[1].Value));
    }

    /// <summary>Remote=1 / Local=0 / 読めなければ -1。変化したら _ChangedFunction 等を送る。from を渡すと必ず送る。</summary>
    private int CtlGetFunction(string? from = null)
    {
        string status = CtlGetFunctionStatus();
        // 読めないときは、ローカルになったとは扱わない
        if (status.Length == 0) return -1;
        bool flgFrom = !string.IsNullOrEmpty(from);
        if (!flgFrom) from = "System";
        int rt = (PInt(status) & 0x800) != 0 ? 1 : 0;
        if (flgFrom || _remote != rt)
        {
            StarsSend($"_ChangedFunction {rt}", from);
            _remote = rt;
            if (flgFrom || _remote != 0)
            {
                for (int lp = 0; lp <= 15; lp++)
                {
                    MotorGetCancelBacklash(lp);
                    string v = MotorGetValue(lp);
                    SendValue(lp, v.Length == 0 ? "" : Str(PInt(v)), from!);
                    StarsSend($"{_nodeName}.{Num2Name(lp)}>{from} _ChangedIsBusy {MotorIsBusy(lp)}");
                }
            }
        }
        return _remote;
    }

    private string CtlSetFunction(int fc)
    {
        if (fc == 1) DevWrite("S1R");
        else if (fc == 0) DevWrite("S1L");
        else { _error = "Bad function switch."; return ""; }
        for (int lp = 0; lp < 10; lp++)
        {
            Sleep(WaitSelect);
            if (CtlGetFunction() == fc) return "Ok:";
        }
        _error = "Could not changed function.";
        return "";
    }

    // ------------------------------------------------------------------
    // flushdata
    // ------------------------------------------------------------------
    private string FlushData(string? from)
    {
        if (string.IsNullOrEmpty(from)) from = "System";
        int[]? sel = GetSelected4();
        for (int i = 0; i < 4; i++)
        {
            int? st = PmGetStatus(ChLetter[i]);
            if (st == null || sel == null) continue;   // 読めないときは、前の状態のまま
            _busy[i] = (st.Value & 1) != 0 ? sel[i] : -1;
        }
        int rt = CtlIsBusy(null);
        StarsSend($"System _ChangedCtlIsBusy {rt}");
        CtlGetFunction(from);
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // バックラッシュ / ジョグパルス / リミット / 加速レート / 速度
    // ------------------------------------------------------------------
    private string MotorSetCancelBacklash(int mn, string bkStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number"; return ""; }
        long bk = PInt(bkStr);
        if (bk < -9999 || bk > 9999) { _error = "Bad parameter"; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        string sbk = bk >= 0 ? "+" + bk.ToString("0000", CultureInfo.InvariantCulture)
                             : "-" + (-bk).ToString("0000", CultureInfo.InvariantCulture);
        DevWrite($"B{mn:X}{sbk}");
        Sleep(WaitMemwrite);
        _cancelBacklash[mn] = (int)bk;
        return "Ok:";
    }

    private string MotorGetCancelBacklash(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number"; return ""; }
        string rt = DevQuery($"B{mn:X}?");
        if (rt.Length == 0) return "";
        long v = PInt(rt);
        _cancelBacklash[mn] = (int)v;
        return Str(v);
    }

    private string MotorSetJogPulse(int mn, string xxStr)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        long xx = PInt(xxStr);
        if (xx < 1 || xx > 9999) { _error = "Jog pulse out of range.(1 to 9999)"; return ""; }
        string c = xx.ToString("X4", CultureInfo.InvariantCulture);
        DevWrite($"S5{mn:X}E{c[0..2]}");
        Sleep(WaitMemwrite);
        DevWrite($"S5{mn:X}F{c[2..4]}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string MotorGetJogPulse(int mn)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        string xx = DevQuery($"S4{mn:X}E");
        var m = Rx(xx, @"^R(\S\S\S\S)");
        if (m == null) { _error = "System error."; return ""; }
        return Str(Hex(m.Groups[1].Value));
    }

    private string MotorSetLimits(int mn, string st)
    {
        if (_px) return MotorXSetLimits(mn, st);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        DevWrite($"S5{mn:X}D{(ulong)PInt(st):X2}");
        Sleep(WaitMemwrite);
        return "Ok:";
    }

    private string MotorGetLimits(int mn)
    {
        if (_px) return MotorXGetLimits(mn);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return Str(PmGetM1Byte(mn, "D"));
    }

    private string MotorSetAccRate(int mn, string speedStr)
    {
        if (_px) return MotorXSetAccRate(mn, speedStr);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        double speed = PNum(speedStr);
        if (speed < 0) speed = 0;
        DevWrite($"S5{mn:X}C{Rate2HexCode(speed)}");
        Sleep(WaitMemwrite);
        return Code2Rate(PmGetM1Byte(mn, "C"));
    }

    private string MotorGetAccRate(int mn)
    {
        if (_px) return MotorXGetAccRate(mn);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return Code2Rate(PmGetM1Byte(mn, "C"));
    }

    private string MotorGetAccRateCode(int mn)
    {
        if (_px) return MotorXGetAccRateCode(mn);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return Str(PmGetM1Byte(mn, "C"));
    }

    /// <summary>select: 9=High, A=Middle, B=Low</summary>
    private string MotorGetSpeed(int mn, string select)
    {
        if (_px) return PmXGetSpeedCommon(mn, select);
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        return Code2Speed(PmGetM1Byte(mn, select));
    }

    // ------------------------------------------------------------------
    // 停止 / 状態
    // ------------------------------------------------------------------
    private string MotorStop(int mn, bool emergency)
    {
        string rt = MotorGetSelected(mn);
        if (rt.Length == 0) return "";
        if (rt == "N") return "Ok:";
        return CtlStop(rt, emergency);
    }

    /// <summary>モータが動作中か (1/0)。</summary>
    private int MotorIsBusy(int mn)
    {
        for (int i = 0; i < 4; i++)
            if (_busy[i] >= 0 && _busy[i] == mn) return 1;
        return 0;
    }

    /// <summary>モータが選択されているチャネル (A-D) / 未選択 N / 失敗 ""。</summary>
    private string MotorGetSelected(int mn)
    {
        var sel = GetSelected4();
        if (sel == null) return "";
        for (int i = 0; i < 4; i++)
            if (sel[i] == mn) return ChLetter[i];
        return "N";
    }

    private string MotorGetValue(int mn) => PmGetM3Bytes(mn, "0");

    /// <summary>S10: 各チャネルに選択されているモータ番号。読めなければ null。</summary>
    private int[]? GetSelected4()
    {
        string rt = DevQuery("S10");
        var m = Rx(rt, @"^R(\S)(\S)(\S)(\S)$");
        if (m == null) { _error = "Could not get status."; return null; }
        return [(int)Hex(m.Groups[1].Value), (int)Hex(m.Groups[2].Value), (int)Hex(m.Groups[3].Value), (int)Hex(m.Groups[4].Value)];
    }

    /// <summary>チャネルに選択されているモータ番号 (10進文字列)。失敗なら ""。</summary>
    private string CtlGetSelectedStr(string ch)
    {
        var sel = GetSelected4();
        if (sel == null) return "";
        int i = ChIdx(ch);
        if (i < 0) { _error = "Bad channel."; return ""; }
        return Str(sel[i]);
    }

    /// <summary>チャネル(省略時はコントローラ全体=4チャネルとも動作中)が動作中か (1/0)。</summary>
    private int CtlIsBusy(string? ch)
    {
        if (string.IsNullOrEmpty(ch))
            return _busy[0] >= 0 && _busy[1] >= 0 && _busy[2] >= 0 && _busy[3] >= 0 ? 1 : 0;
        int i = ChIdx(ch);
        return i >= 0 && _busy[i] >= 0 ? 1 : 0;
    }

    private string CtlGetValue(string ch)
    {
        if (_px) return CtlXGetValue(ch);
        int idx = ChIdx(ch);
        if (idx < 0) { _error = "Bad channel."; return ""; }
        string[] cmds = ["S20", "S22", "S24", "S26"];
        string cm = cmds[idx];

        // 位置読み出しの不具合対策 (2005-06-29)。Perl 版は無限ループになり得たので最大 5 回に
        string xx = "";
        for (int lp = 0; lp < 5; lp++)
        {
            string r = DevQuery(cm);
            var m = Rx(r, @"^R([0-9A-F]{6})$");
            if (m != null) { xx = m.Groups[1].Value; break; }
            _error = $"Bad read value {r}";
            Sleep(WaitBug);
        }
        if (xx.Length == 0) return "";
        return Str(Signed24(xx));
    }

    // ------------------------------------------------------------------
    // チャネル選択
    // ------------------------------------------------------------------
    private string CtlSelect(string ch, int mnNum)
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
        string mn2 = "";
        var m = Rx(status, @"^R(\S)(\S)(\S)(\S)");
        if (m != null)
        {
            string[] c = [m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value];
            status = c[idx];
            mn2 = string.Concat(c.Where((_, i) => i != idx));
        }
        if (mn2.Contains(mn, StringComparison.Ordinal))
        {
            _error = "Already selected on other channle.";
            return "";
        }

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

    /// <summary>0=Low 1=Middle 2=High。</summary>
    private string CtlSpeed(int speed)
    {
        if (_px) return CtlXSetSpeed("", speed.ToString(CultureInfo.InvariantCulture));
        if (!CheckRemote()) return "";
        if (CtlIsBusy("A") != 0 || CtlIsBusy("B") != 0 || CtlIsBusy("C") != 0 || CtlIsBusy("D") != 0)
        {
            _error = "Busy.";
            return "";
        }
        if (speed < 1) DevWrite("S34");
        else if (speed == 1) DevWrite("S35");
        else DevWrite("S36");
        return "Ok:";
    }

    // ------------------------------------------------------------------
    // 移動 (SetValue / Scan)
    // ------------------------------------------------------------------
    /// <summary>モータ mn を動かすチャネルを決める (選択済みならそのチャネル、無ければ空きチャネルに選択)。失敗は null。</summary>
    private string? PickChannel(int mn)
    {
        var sel = GetSelected4();
        if (sel == null) return null;
        for (int i = 0; i < 4; i++)
            if (sel[i] == mn) return ChLetter[i];
        for (int i = 0; i < 4; i++)
        {
            if (CtlIsBusy(ChLetter[i]) == 0)
            {
                if (CtlSelect(ChLetter[i], mn).Length == 0) return null;
                return ChLetter[i];
            }
        }
        _error = "Busy.";
        return null;
    }

    private string MotorSetValue(int mn, string p, string mode)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0 || CtlIsBusy(null) != 0) { _error = "Busy."; return ""; }
        string? ch = PickChannel(mn);
        return ch == null ? "" : PmSetValue(ch, p, mn, mode);
    }

    private string CtlSetValue(string ch, string pulse, string mode)
    {
        if (!CheckRemote()) return "";
        if (CtlIsBusy(ch) != 0) { _error = "Busy."; return ""; }
        string mn = CtlGetSelectedStr(ch);
        if (mn.Length == 0) return "";
        return PmSetValue(ch, pulse, ParseInt(mn), mode);
    }

    private string PmSetValue(string chIn, string pulseStr, int mn, string mode)
    {
        string ch = chIn.ToUpperInvariant();
        if (_px) return PmXSetValue(ch, pulseStr, mn, mode);

        int idx = ChIdx(ch);
        if (idx < 0) { _error = "Bad channel."; return ""; }

        long pulse = PInt(pulseStr);
        string position = CtlGetValue(ch);
        if (position.Length == 0) return "";
        long current = PInt(position);

        long abs;
        if (mode == "REL")
        {
            long relpos = current + pulse;
            if (relpos < -8388608 || relpos > 8388607) { _error = "Data out of range."; return ""; }
            abs = relpos;
        }
        else abs = pulse;

        string addCbk = "";
        if (_cancelBacklash[mn] > 0 && abs > current) addCbk = "B";
        else if (_cancelBacklash[mn] < 0 && abs < current) addCbk = "B";

        string hex = Dec2Hex(pulse);
        if (hex.Length == 0) return "";

        string[] cms = ["S32", "S33", "S3A", "S3B"];
        string scm = (mode == "ABS" ? "13" : "12") + addCbk;
        _busy[idx] = mn;

        SendMotorEvent(mn, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
        DevWrite(cms[idx] + hex + scm);
        return "Ok:";
    }

    private string MotorScan(int mn, int mode)
    {
        if (BadMotor(mn)) { _error = "Bad motor number."; return ""; }
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0 || CtlIsBusy(null) != 0) { _error = "Busy."; return ""; }
        string? ch = PickChannel(mn);
        return ch == null ? "" : PmScan(ch, mn, mode);
    }

    private string CtlScan(string ch, int mode)
    {
        if (!CheckRemote()) return "";
        if (CtlIsBusy(ch) != 0) { _error = "Busy."; return ""; }
        string mn = CtlGetSelectedStr(ch);
        if (mn.Length == 0) return "";
        return PmScan(ch, (int)PInt(mn), mode);
    }

    /// <summary>mode (CW,CCW) => Jog:8,9 scan:0E,0F scan-const:0C,0D scan-home:1E,1F</summary>
    private string PmScan(string chIn, int mn, int mode)
    {
        string ch = chIn.ToUpperInvariant();
        int idx = ChIdx(ch);
        if (idx < 0) { _error = "Bad channel."; return ""; }
        string[] cms = ["S30", "S31", "S38", "S39"];
        _busy[idx] = mn;
        string cmd = cms[idx] + mode.ToString("X2", CultureInfo.InvariantCulture);

        SendMotorEvent(mn, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
        DevWrite(cmd);
        return "1";   // Perl 版は mydevwrite の戻り値 (1) をそのまま返す
    }

    // ------------------------------------------------------------------
    // 停止 / Standby / Hold
    // ------------------------------------------------------------------
    private string CtlStop(string? ch, bool emergency)
    {
        if (_px) return CtlXStop(ch, emergency);
        string cmd = emergency ? "80" : "40";
        switch ((ch ?? "").ToUpperInvariant())
        {
            case "A": DevWrite("S30" + cmd); break;
            case "B": DevWrite("S31" + cmd); break;
            case "C": DevWrite("S38" + cmd); break;
            case "D": DevWrite("S39" + cmd); break;
            default:
                DevWrite("S30" + cmd);
                DevWrite("S31" + cmd);
                DevWrite("S38" + cmd);
                DevWrite("S39" + cmd);
                break;
        }
        return "Ok:";
    }

    private string CtlStandby()
    {
        if (!CheckRemote()) return "";
        DevWrite("S3016");
        return "Ok:";
    }

    private string CtlSyncRun()
    {
        if (!CheckRemote()) return "";
        DevWrite("S3017");
        return "Ok:";
    }

    private string CtlSetHold(string ch, int hld)
    {
        string cm;
        switch (ch.ToUpperInvariant())
        {
            case "A": cm = "S30"; break;
            case "B": cm = "S31"; break;
            case "C": cm = "S38"; break;
            case "D": cm = "S39"; break;
            default: _error = "Bad channel."; return "";
        }
        if (!CheckRemote()) return "";
        if (CtlIsBusy(ch) != 0) { _error = "Busy."; return ""; }
        if (hld != 0)
        {
            DevWrite(cm + "19");
            Sleep(WaitHoldOn);
        }
        else
        {
            Sleep(WaitHoldOff);
            DevWrite(cm + "18");
        }
        return "Ok:";
    }

    private string MotorPreset(int mn, string data)
    {
        if (!CheckRemote()) return "";
        if (MotorIsBusy(mn) != 0) { _error = "Busy."; return ""; }
        string rt = PmSetM3Bytes(mn, "0", data);
        if (rt.Length != 0) SendMotorEvent(mn, $"_ChangedValue {data}");
        return rt;
    }

    // ------------------------------------------------------------------
    // 定期処理 (PM16C-04 / 04S)
    // ------------------------------------------------------------------
    private void Interval()
    {
        _elapsed = Environment.TickCount64;
        if (_intervalTime == IntervalStop)
        {
            CtlGetFunction();
            _bufInterval = RefreshRun / IntervalRun;
            return;
        }

        _bufInterval--;
        if (_bufInterval <= 0)
        {
            for (int i = 0; i < 4; i++)
                if (_busy[i] >= 0)
                    SendValue(_busy[i], CtlGetValue(ChLetter[i]));
            _bufInterval = RefreshRun / IntervalRun;
        }

        for (int i = 0; i < 4; i++)
        {
            if (_busy[i] < 0) continue;
            int? st = PmGetStatus(ChLetter[i]);
            if (st == null || (st.Value & 1) != 0) continue;   // 読めないときは停止とみなさない

            bool othersAllBusy = true, othersAllIdle = true;
            for (int j = 0; j < 4; j++)
            {
                if (j == i) continue;
                if (_busy[j] >= 0) othersAllIdle = false; else othersAllBusy = false;
            }
            if (othersAllBusy) StarsSend("System _ChangedCtlIsBusy 0");
            else if (othersAllIdle) _intervalTime = IntervalStop;

            int mn = _busy[i];
            SendValue(mn, CtlGetValue(ChLetter[i]));
            StarsSend($"{_nodeName}.{Num2Name(mn)}>System _ChangedIsBusy 0");
            _busy[i] = -1;
        }
    }
}

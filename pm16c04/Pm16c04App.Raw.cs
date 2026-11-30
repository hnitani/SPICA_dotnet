using System.Text.RegularExpressions;

namespace Pm16c04Client;

// SendRawCommand (旧 pm16c_rawcontrol.pl)。設定の RawEnable が true のときだけ有効。
// 装置へは入力されたままの文字列を送り、コマンドの種類の判定だけ大文字にそろえて行う。
// 装置のネイティブコマンドを直接送り、動作開始・Preset などは内部状態とイベントにも反映する。
internal sealed partial class Pm16c04App
{
    /// <summary>
    /// 移動開始系のコマンドを送る。そのチャネルが停止中のときだけ送って 1 を返す (動作中なら 0)。
    /// </summary>
    private int RawChangeValueCmd(string send, string ch)
    {
        int idx = ChIdx(ch);
        if (idx < 0) return 0;
        string mnStr = CtlGetSelectedStr(ch);
        int mn = mnStr.Length == 0 ? 0 : (int)PInt(mnStr);
        if (_busy[idx] >= 0) return 0;

        _busy[idx] = mn;
        DevWrite(send);
        Sleep(WaitMemwrite);
        SendMotorEvent(mn, "_ChangedIsBusy 1");
        _intervalTime = IntervalRun;
        if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
        return 1;
    }

    private static bool IsHexChar(string s) => Regex.IsMatch(s, "^[0-9A-F]$");

    private string SendRawCommand(string raw)
    {
        string send = raw.Trim();                    // 装置へ送る文字列
        string cmd = send.ToUpperInvariant();        // 判定用
        int execflg = 0;
        string rt = "";
        Match? m;

        if (cmd.Length == 0) return "Ok:";

        // ---- Remote / Local
        if (Rx(cmd, @"^S1[RL]") != null || Rx(cmd, @"^(LOC|REM)") != null)
        {
            DevWrite(send); Sleep(WaitSelect); execflg++;
            CtlGetFunction();
        }
        // ---- CHANNEL SELECT
        else if (Rx(cmd, @"^S1[1256]") != null || Rx(cmd, @"^SETCH") != null)
        {
            DevWrite(send); Sleep(WaitSelect); execflg++;
        }
        // ---- READ BUSY STATUS CHECK
        else if (Rx(cmd, @"^S2[1357]") != null || Rx(cmd, @"^STS\?") != null)
        {
            rt = DevQuery(send); execflg++;
            if (cmd.Contains("STS?", StringComparison.Ordinal))
            {
                // Perl 版は 16進の 2 文字を 10進数として & 1 している (そのまま)
                var s = Rx(rt, @"^\S\S\S\S\S\/\S\S\S\S\/\S\S\S\S\/(\S\S)(\S\S)(\S\S)(\S\S)");
                if (s != null && (PInt(s.Groups[1].Value) & 1) == 0 && (PInt(s.Groups[2].Value) & 1) == 0
                    && (PInt(s.Groups[3].Value) & 1) == 0 && (PInt(s.Groups[4].Value) & 1) == 0)
                    RunInterval();
            }
            else
            {
                var s = Rx(rt, @"^R(\S\S)");
                if (s != null && (PInt(s.Groups[1].Value) & 1) == 0) RunInterval();   // Busy が落ちていれば状態を同期
            }
        }
        // ---- PAUSE / HOLD / STOP
        else if ((m = Rx(cmd, @"^S3[0189](16|17|18|19|40|80)")) != null)
        {
            string arg = m.Groups[1].Value;
            if (arg == "18") Sleep(WaitHoldOff);
            DevWrite(send);
            Sleep(arg == "19" ? WaitHoldOn : WaitMemwrite);
            execflg++;
        }
        // ---- MOVE
        else if ((m = Rx(cmd, @"^S3([0189])(08|09|0C|0D|0E|0F|1E|1F)")) != null)
        {
            string ch = m.Groups[1].Value switch { "0" => "A", "1" => "B", "8" => "C", _ => "D" };
            execflg += RawChangeValueCmd(send, ch);
        }
        else if ((m = Rx(cmd, @"^S3([23AB])")) != null)
        {
            string ch = m.Groups[1].Value switch { "2" => "A", "3" => "B", "A" => "C", _ => "D" };
            execflg += RawChangeValueCmd(send, ch);
        }
        else if ((m = Rx(cmd, @"^(RT|F)HP([ABCD])")) != null)
        {
            execflg += RawChangeValueCmd(send, m.Groups[2].Value);
        }
        // ---- PRESET
        else if ((m = Rx(cmd, @"^S5(\S)[012]")) != null || (m = Rx(cmd, @"^PS(\S)")) != null)
        {
            string mn = m.Groups[1].Value;
            if (IsHexChar(mn))
            {
                DevWrite(send); Sleep(WaitMemwrite); execflg++;
                string buf = DevQuery($"S4{mn}0");
                var b = Rx(buf, @"^R(\S+)");
                if (b != null) SendValue((int)Hex(mn), Str(Hex(b.Groups[1].Value)));
            }
        }
        // ---- WRITE BACKLASH
        else if ((m = Rx(cmd, @"^B(\S)(.*)")) != null)
        {
            string mn = m.Groups[1].Value;
            string arg = m.Groups[2].Value;
            if (!arg.Contains('?') && IsHexChar(mn))
            {
                DevWrite(send); Sleep(WaitMemwrite); execflg++;
                MotorGetCancelBacklash((int)Hex(mn));
            }
        }
        // ---- PM16CX MOVE
        else if ((m = Rx(cmd, @"^(ABS|REL)(\S)")) != null || (m = Rx(cmd, @"^(CSCAN[PN])(\S)")) != null
                 || (m = Rx(cmd, @"^(SCAN[PN])(\S)")) != null || (m = Rx(cmd, @"^(SCANH[PN])(\S)")) != null
                 || (m = Rx(cmd, @"^(FDHP)(\S)")) != null || (m = Rx(cmd, @"^(GTHP)(\S)")) != null
                 || (m = Rx(cmd, @"^(JOG[PN])(\S)")) != null)
        {
            string mnS = m.Groups[2].Value;
            if (IsHexChar(mnS))
            {
                int mn = (int)Hex(mnS);
                string ch = "";
                var sel = GetSelected4();
                int hit = sel == null ? -1 : Array.IndexOf(sel, mn);
                if (hit >= 0) ch = ChLetter[hit];
                else
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (CtlIsBusy(ChLetter[i]) == 0)
                        {
                            if (CtlSelect(ChLetter[i], mn).Length != 0) ch = ChLetter[i];
                            break;
                        }
                    }
                }
                execflg += RawChangeValueCmd(send, ch);
            }
        }
        // ---- PM16CX MOVE-INTERPOLATION
        else if ((m = Rx(cmd, @"^C([01])[AR][LCA][PNC](\S)(\S)")) != null)
        {
            string ch = m.Groups[1].Value;
            string arg = ch;
            string mn1S = m.Groups[2].Value, mn2S = m.Groups[3].Value;
            // 同じモータの指定は、状態を変えずにそのまま装置へ送る
            if (IsHexChar(mn1S) && IsHexChar(mn2S) && mn1S != mn2S)
            {
                int mn1 = (int)Hex(mn1S), mn2 = (int)Hex(mn2S);
                if (arg == "0")
                {
                    if (CtlXSelectForce("A", mn1).Length == 0) ch = "";
                    if (CtlXSelectForce("B", mn2).Length == 0) ch = "";
                    if (ch.Length != 0) { _busy[0] = mn1; _busy[1] = mn2; }
                }
                else if (arg == "1")
                {
                    if (CtlXSelectForce("C", mn1).Length == 0) ch = "";
                    if (CtlXSelectForce("D", mn2).Length == 0) ch = "";
                    if (ch.Length != 0) { _busy[2] = mn1; _busy[3] = mn2; }
                }
                DevWrite(send); Sleep(WaitMemwrite); execflg++;
                if (ch.Length != 0)
                {
                    SendMotorEvent(mn1, "_ChangedIsBusy 1");
                    SendMotorEvent(mn2, "_ChangedIsBusy 1");
                    _intervalTime = IntervalRun;
                    if (CtlIsBusy(null) != 0) StarsSend("System _ChangedCtlIsBusy 1");
                }
            }
        }

        // どれにも当てはまらない (または実行されなかった) ものはそのまま送る
        if (execflg == 0)
        {
            DevWrite(send); Sleep(WaitMemwrite);
            string buf = DevRead(0.1);
            if (buf.Length != 0 && !buf.Contains("Timeout", StringComparison.Ordinal)) rt = buf;
        }
        return rt.Length == 0 ? "Ok:" : $"Ok: {rt}";
    }
}

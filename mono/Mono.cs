using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>mono 本体 (Perl版の mono の handler / eventhandler など)。</summary>
internal sealed partial class Ctx
{
    public ParamStore Params = null!;

    // ======================================================================
    // 受信ハンドラ ($::tak に届いたメッセージ)
    // ======================================================================
    public void Handler(string from, string to, string mess)
    {
        if (Debug) Console.WriteLine($"STARS RCV: {from}>{to} {mess}");
        mess = CommandNames.Normalize(mess);   // コマンド名は大文字小文字を区別しない
        mess = FromEncoder(from, mess);        // エンコーダのカウント値は角度に換算して扱う

        string? rt;
        if (to == NodeName)
        {
            // ===== 自分宛て =====
            if (mess == "hello") rt = "nice to meet you.";
            else if (mess == "help")
                rt = "help hello getversion listnodes Stop GetLinesValue SetLinesValue ListLinesValue IsBusy flushdata";
            else if (mess == "getversion") rt = Program.Version;
            else if (mess == "listnodes") rt = string.Join(" ", Command.Keys.OrderBy(k => k, StringComparer.Ordinal));
            else if (mess == "GetLinesValue") rt = Prm.GetValueOrDefault(GratingKey) ?? "";
            else if (Perl.Match(mess, @"^SetLinesValue\s(.+)") is { Success: true } sl)
            {
                string g = sl.Groups[1].Value;
                // G, M2, GrX のどれかが動いている間は切り替えない (不正な名前は先にそのエラーを返す)
                if (Cm.LinesValue.Contains(g) && (FlgMainBusy | FlgBusyGrX | FlgMoveGrX) != 0)
                {
                    Error = "Busy.";
                    rt = "";
                }
                else rt = Cm.SyncGrX ? SetLinesValueWithGrX(g, from) : SetLinesValue(g);
                if (rt == null) return;     // GrX の移動タスクが応答する
            }
            else if (mess == "ListLinesValue") rt = string.Join(" ", Cm.LinesValue);
            else if (mess == "flushdata") rt = FlushData(false);
            else if (mess == "Stop") rt = MonoStop(true);
            else if (mess == "IsBusy") rt = (FlgBusyG | FlgBusyM | FlgBusyMoveOrGrX | FlgMoveM | FlgMoveG).ToString();
            else if (mess.StartsWith('_'))
            {
                EventHandler(from, to, mess);
                return;
            }
            else if (mess.StartsWith('@'))
            {
                RunReplyHandlers(from, to, mess);
                return;
            }
            else
            {
                Error = "Bad command or parameter.";
                rt = "";
            }
        }
        else
        {
            // ===== 子ノード宛て (mono.Energy など) =====
            string child = to;
            string prefix = NodeName + ".";
            int pi = child.IndexOf(prefix, StringComparison.Ordinal);
            if (pi >= 0) child = child.Remove(pi, prefix.Length);

            if (mess.StartsWith('@'))
            {
                if (to.StartsWith(NodeName + ".task.", StringComparison.Ordinal)) CompleteRequest(from, to, mess);
                else if (to.StartsWith(BlockNode + ".", StringComparison.Ordinal)) BlkHandler(from, to, mess);
                else RunReplyHandlers(from, to, mess);
                return;
            }
            if (mess.StartsWith('_')) return;     // 子ノード宛てのイベントは使わない
            if (Command.TryGetValue(child, out var cmd))
            {
                var need = EncodersFor(child, mess);
                if (need.g || need.m)
                {
                    _ = RunAfterEncoderRefreshAsync(cmd, from, to, mess, need);
                    return;
                }
                rt = cmd(from, to, mess);
                if (rt == null) return;
            }
            else
            {
                Error = $"{child} is down.";
                to = NodeName;
                rt = "";
            }
        }

        Respond(from, to, mess, rt);
    }

    /// <summary>指令への応答を返す。rt が "" ならエラー (Error の内容を返す)。</summary>
    private void Respond(string from, string to, string mess, string? rt)
    {
        string res = rt == "" ? $"{to}>{from} @{mess} Er: {Error}" : $"{to}>{from} @{mess} {rt}";
        Send(res);
        if (Debug) Console.WriteLine("STARS SND: " + res);
    }

    /// <summary>"@..." (応答) を全スレーブの Reply ハンドラへ渡し、エンコーダ応答も処理する。</summary>
    private void RunReplyHandlers(string from, string to, string mess)
    {
        foreach (var h in Reply.Values.ToList())
        {
            string r = h(from, to, mess);
            if (r != "") Send(r);
        }
        ReplyHandlerEnc(from, to, mess);
    }

    private void ReplyHandlerEnc(string from, string to, string mess)
    {
        if (from == Cm.EncoderG || from == Cm.EncoderM) ReplyEncValue(from, to, mess);
    }

    // ======================================================================
    // エンコーダ値の問い合わせ(BlkWt)への応答。to が BlockNode で始まるもの。
    // ======================================================================
    public void BlkHandler(string from, string to, string mess)
    {
        if (Debug) Console.WriteLine($"STARS RCVBLK: {from}>{to} {mess}");
        foreach (var h in BlkReply.Values.ToList())
        {
            string r = h(from, to, mess);
            if (r != "") Send(r);
        }
    }

    // ======================================================================
    // 両エンコーダの読み直し (定期的には読まない。モータが動いたときや設定を変えたときに読む)
    // ======================================================================
    public void RefreshEncValues()
    {
        MonitorEncValue(Cm.EncoderG);
        MonitorEncValue(Cm.EncoderM);
    }

    // ======================================================================
    // イベント ("_..." メッセージ。to = mono)
    // ======================================================================
    private void EventHandler(string from, string to, string mess)
    {
        string valG = PrevEncValueG;
        string valM = PrevEncValueM;
        double direcG = 0, direcM = 0;

        Match m;
        if (from == Cm.EncoderG || from == Cm.EncoderM)
        {
            if (mess.Contains("Connected")) InitEnc(from, 1);
            else if (mess.Contains("Disconnected")) InitEnc(from, 0);
        }
        else if ((m = Perl.Match(mess, @"_ChangedValue (\S+)")).Success)
        {
            string val = m.Groups[1].Value;
            if (from == Cm.MotorG)
            {
                direcG = Perl.Num(val) - Perl.Num(PrevMotorValueG);
                PrevMotorValueG = val;
            }
            else if (from == Cm.MotorM)
            {
                direcM = Perl.Num(val) - Perl.Num(PrevMotorValueM);
                PrevMotorValueM = val;
            }
            else if (from == Cm.MotorGrX)
            {
                PrevMotorValueGrX = val;
                if (ChangedMotorValue.TryGetValue(Cm.MotorGrX, out var cmv)) cmv(from, val);
            }
            MonitorMotionSafety(valG, direcG, valM, direcM);
            if (from == Cm.MotorG) MonitorEncValue(Cm.EncoderG);
            else if (from == Cm.MotorM) MonitorEncValue(Cm.EncoderM);
        }
        else if ((m = Perl.Match(mess, @"_ChangedIsBusy (\S+)")).Success)
        {
            // ----- モータの IsBusy の変化 -----
            string busyVal = m.Groups[1].Value;
            if (from == Cm.MotorM) FlgBusyM = (int)Perl.Num(busyVal);
            else if (from == Cm.MotorG) FlgBusyG = (int)Perl.Num(busyVal);
            else if (from == Cm.MotorGrX) FlgBusyGrX = (int)Perl.Num(busyVal);
            // モータが止まったら、止まった位置のエンコーダ値を読む
            if (from == Cm.MotorG && FlgBusyG == 0) MonitorEncValue(Cm.EncoderG, true);
            if (from == Cm.MotorM && FlgBusyM == 0) MonitorEncValue(Cm.EncoderM, true);
            UpdateBusy();
            NotifyIdleWaiters(from, mess);   // 停止を待っている移動タスクへ
        }
        else if ((m = Perl.Match(mess, @"^(_Connected|_Disconnected)$")).Success)
        {
            int v = m.Groups[1].Value == "_Connected" ? 1 : 0;
            if (from == Cm.CtlG) FlgConnectedG = v;
            if (from == Cm.CtlM) FlgConnectedM = v;
            if (from == Cm.CtlGrX) FlgConnectedGrX = v;
            if (from == Cm.CtlEncG) InitEnc(Cm.EncoderG, v);
            if (from == Cm.CtlEncM) InitEnc(Cm.EncoderM, v);
        }
        else if ((m = Perl.Match(mess, @"^_ChangedFunction (\d)$")).Success)
        {
            int v = (int)Perl.Num(m.Groups[1].Value);
            if (from == Cm.CtlG) FlgRemoteG = v;
            if (from == Cm.CtlM) FlgRemoteM = v;
            if (from == Cm.CtlGrX) FlgRemoteGrX = v;
        }
    }

    /// <summary>Main_ChangedIsBusy: mono 全体の IsBusy が変わったら System へ通知する。</summary>
    public void MainChangedIsBusy(bool flush)
    {
        FlgMainBusy = FlgBusyMoveOrGrX | FlgBusyG | FlgBusyM | FlgMoveM | FlgMoveG;
        if (FlgMainBusy != Master_PrevBusy || flush)
        {
            Send($"System _ChangedIsBusy {FlgMainBusy}");
            Master_PrevBusy = FlgMainBusy;
        }
    }

    /// <summary>モータが動き出したことを(応答から)知ったとき、BusyG/M を立てて各所へ通知する。</summary>
    public void NotifyMotorStarted(bool isG)
    {
        if (isG) FlgBusyG = 1; else FlgBusyM = 1;
        MainChangedIsBusy(true);
        foreach (var h in ChangedIsBusy.Values.ToList()) h(false);
    }

    // ======================================================================
    // コマンド実体
    // ======================================================================
    /// <summary>
    /// SyncGrX が true のときの SetLinesValue: GrX をそのグレーティングの位置へ動かし、定数も切り替える。
    /// GrX を動かせないときは定数も切り替えない。定数の切り替えと "Ok:" の応答は、移動タスクが
    /// 環境確認を終えた時点 (GrX が動き出す前) に行う。動き終わりは IsBusy で分かる。
    /// </summary>
    private string? SetLinesValueWithGrX(string g, string from)
    {
        if (!Cm.LinesValue.Contains(g)) return SetLinesValue(g);   // 不正な名前のエラーを返す
        if (FlgConnectedGrX == 0) { Error = $"{Cm.CtlGrX} is down."; return ""; }
        if (FlgRemoteGrX == 0) { Error = "Offline."; return ""; }
        string rt = StartGrXMove(g, new ClientReply("", from, "SetLinesValue", g), () => SetLinesValue(g), Cm.SyncMonitor);
        return rt == "" ? "" : null;
    }

    /// <summary>SetLinesValue: グレーティング(ライン数)を切り替える。</summary>
    public string SetLinesValue(string g)
    {
        if (Cm.SelectG(g) == "") return "";
        Prm[GratingKey] = g;
        ApplyEnergyOffset();
        SaveParam();
        Send($"System _ChangedLinesValue {Prm[GratingKey]}");
        PrevEncValueG = "0";
        PrevEncValueM = "0";
        RefreshEncValues();
        return $"Ok: {Prm[GratingKey]}";
    }

    /// <summary>mono_Stop: 移動タスクとモータを止める。miscflg が真なら GrX 系も止める。</summary>
    public string MonoStop(bool miscflg)
    {
        CancelPendingMoveCommands();
        CancelMove(MoveSlot.Mono);
        CancelMove(MoveSlot.M);
        CancelMove(MoveSlot.G);
        if (miscflg) CancelMove(MoveSlot.GrX);
        Send($"{Cm.MotorG} Stop");
        Send($"{Cm.MotorM} Stop");
        if (miscflg) Send($"{Cm.MotorGrX} Stop");
        return "Ok:";
    }

    /// <summary>flushdata: 現在値と Busy 状態を全て再通知する。</summary>
    public string FlushData(bool skipValue)
    {
        string valG = PrevEncValueG;
        string valM = PrevEncValueM;
        string valGrX = PrevMotorValueGrX;
        if (valG == "") valG = "0";
        if (valM == "") valM = "0";
        if (!skipValue)
            foreach (var h in ChangedValue.Values.ToList()) h("", valG, valM);
        if (ChangedMotorValue.TryGetValue(Cm.MotorGrX, out var cmv)) cmv(Cm.MotorGrX, valGrX);

        MainChangedIsBusy(true);                                          // for master
        Send($"System _ChangedLinesValue {Prm.GetValueOrDefault(GratingKey)}");
        foreach (var h in ChangedIsBusy.Values.ToList()) h(true);        // for slaves
        return "Ok:";
    }
}

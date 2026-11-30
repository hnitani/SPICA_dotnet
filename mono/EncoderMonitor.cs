namespace MonoClient;

/// <summary>ctl_EncoderMonitor.pl の移植: エンコーダ(er4c)の値取得と、衝突/0次光の安全監視。</summary>
internal sealed partial class Ctx
{
    /// <summary>
    /// 送った要求の情報。ReqType = INIT / MOTION / STABLE、ReqTime = 送信時刻(秒)、P = 送信時のモータ位置。
    /// 返信先の名前には入れず、応答が届くまで mono 内で保持する。Done は応答を待つ側への通知 ("ok" / "" = 失敗)。
    /// </summary>
    internal sealed record SendInfo(string ReqType, long ReqTime, string P, TaskCompletionSource<string?>? Done = null);

    /// <summary>最後に受け取った応答 ("reqtype#sec#p#val")。未受信は全て空。</summary>
    internal sealed record RecvInfo(string ReqType, long ReqTime, string P, string Val)
    {
        public static readonly RecvInfo Empty = new("", 0, "", "");
    }

    private readonly Dictionary<string, int> _connectedEnc = new();
    private readonly Dictionary<string, SendInfo?> _lastSendInfoEnc = new();
    // 応答待ちの要求 (エンコーダ毎)。応答は送った順に届くので、先頭から対応させる
    private readonly Dictionary<string, Queue<SendInfo>> _pendingEnc = new();
    private const int PendingExpireSec = 10;   // これより古い要求は、後の要求があれば応答なしとみなして捨てる
    // 応答待ちの間に次の読み取りが必要になったエンコーダ (応答が来たら読み直す)
    private readonly HashSet<string> _rereadEnc = new();
    private readonly Dictionary<string, RecvInfo> _lastRecvInfoEnc = new();
    private readonly Dictionary<string, int> _flgReadBusyEnc = new();


    public RecvInfo DecodeLastRecvInfo(string node) =>
        _lastRecvInfoEnc.GetValueOrDefault(node) ?? RecvInfo.Empty;

    /// <summary>InitEnc: エンコーダの接続状態を設定し、接続中なら初期値を要求する。</summary>
    public void InitEnc(string node, int con)
    {
        if (node == "") return;
        _connectedEnc[node] = con;
        _flgReadBusyEnc[node] = 0;
        _lastSendInfoEnc[node] = null;
        if (_pendingEnc.Remove(node, out var dropped))
            foreach (var r in dropped) r.Done?.TrySetResult("");
        _rereadEnc.Remove(node);
        _lastRecvInfoEnc[node] = RecvInfo.Empty;
        if (node == Cm.EncoderG) PrevEncValueG = "";
        else if (node == Cm.EncoderM) PrevEncValueM = "";
        if (con != 0) ReqValueEnc(node, "INIT");
    }

    /// <summary>ReqValueEnc: エンコーダへ GetValue を要求する。</summary>
    public void ReqValueEnc(string node, string reqtype, TaskCompletionSource<string?>? done = null)
    {
        string p = "";
        if (node == Cm.EncoderG)
        {
            p = PrevMotorValueG;
            if (reqtype == "") reqtype = FlgBusyG != 0 ? "MOTION" : "STABLE";
        }
        else if (node == Cm.EncoderM)
        {
            p = PrevMotorValueM;
            if (reqtype == "") reqtype = FlgBusyM != 0 ? "MOTION" : "STABLE";
        }
        _flgReadBusyEnc[node] = 1;
        SubReqSendEnc(node, reqtype, Perl.Time(), p, done);
    }

    private void SubReqSendEnc(string node, string reqtype, long reqtime, string p, TaskCompletionSource<string?>? done)
    {
        var info = new SendInfo(reqtype, reqtime, p, done);
        _lastSendInfoEnc[node] = info;
        if (!_pendingEnc.TryGetValue(node, out var queue)) _pendingEnc[node] = queue = new Queue<SendInfo>();
        queue.Enqueue(info);
        if (Debug) Console.WriteLine($"STARS SND: {node} GetValue ({reqtype} {p})");
        Send($"{node} GetValue");
    }

    /// <summary>届いた応答に対応する要求を取り出す。待っている要求が無ければ null。</summary>
    private SendInfo? TakePending(string node)
    {
        if (!_pendingEnc.TryGetValue(node, out var queue)) return null;
        while (queue.Count > 1 && Perl.Time() - queue.Peek().ReqTime > PendingExpireSec) queue.Dequeue().Done?.TrySetResult("");
        return queue.Count > 0 ? queue.Dequeue() : null;
    }

    /// <summary>
    /// MonitorEncValue: 値を要求する。前回の要求の応答待ちなら、応答が来てから読み直す
    /// (定期的な読み取りは無いので、読み飛ばすと最後の位置が反映されないため)。
    /// </summary>
    public void MonitorEncValue(string node, bool force = false)
    {
        if (_connectedEnc.GetValueOrDefault(node) != 0)
        {
            var si = _lastSendInfoEnc.GetValueOrDefault(node);
            long lap = si == null ? 0 : Perl.Time() - si.ReqTime;
            // 応答が失われていたら (時間切れ) 待たずに読み直す
            if (!force && _flgReadBusyEnc.GetValueOrDefault(node) != 0 && lap <= PendingExpireSec)
            {
                _rereadEnc.Add(node);
                if (Debug)
                {
                    Console.WriteLine($"[Info] Lock access {node}");
                    Send($"System _Info [Info] Lock access {node}");
                }
            }
            else
            {
                ReqValueEnc(node, "");
            }
        }
        else if (Debug)
        {
            Console.WriteLine($"[Alert] Encoder '{node}' disconnected. Skip read.");
        }
    }

    /// <summary>IsValueStableEnc: 最後に読んだ時点とモータ位置が同じなら、エンコーダ値は安定とみなす。</summary>
    public bool IsValueStableEnc(string node)
    {
        string prev;
        if (node == Cm.EncoderG) prev = PrevMotorValueG;
        else if (node == Cm.EncoderM) prev = PrevMotorValueM;
        else return false;

        var ri = DecodeLastRecvInfo(node);
        if (Debug) Console.Write($"IsValueStableEnc:{node}->({ri.ReqType},{ri.ReqTime},{ri.P},{ri.Val})");
        if (ri.P == prev)
        {
            if (Debug) Console.WriteLine("->1");
            return true;
        }
        if (Debug) Console.WriteLine("->0");
        return false;
    }

    /// <summary>
    /// ReplyEncValue: エンコーダからの "@GetValue ..." 応答を処理する。
    /// 値が変わった(または動作中/初回)ならスレーブへ ChangedValue を流し、安全監視も行う。
    /// </summary>
    public void ReplyEncValue(string from, string to, string mess)
    {
        if (from != Cm.EncoderG && from != Cm.EncoderM) return;

        long lap;
        string reqtype = "";
        double direcG = 0, direcM = 0;
        double pG = Perl.Num(PrevMotorValueG);
        double pM = Perl.Num(PrevMotorValueM);
        string valG = PrevEncValueG;
        string valM = PrevEncValueM;
        string val;

        string node = from;
        _connectedEnc[node] = 1;
        _flgReadBusyEnc[node] = 0;

        var gv = Perl.Match(mess, @"^@GetValue(\s+|\s*$)");
        if (!gv.Success) return;
        mess = mess[gv.Length..];
        var req = to == NodeName ? TakePending(node) : null;   // 読み取りエラーの応答でも 1 件消費する

        if (Perl.IsMatch(mess, @"^\s*$") || mess.Contains("Er:"))
        {
            if (Debug) Console.WriteLine($"[Warning] Encoder '{node}' read error. [{mess}]");
            Error = $"Encoder '{node}' response error. [{mess}]";
            FinishEncRead(node, req, false);
            return;
        }
        if (from == Cm.EncoderG) { valG = Cm.EncG2AngleG(mess); val = valG; }
        else { valM = Cm.EncM2AngleM(mess); val = valM; }

        if (req != null)
        {
            reqtype = req.ReqType;
            string p = req.P;
            lap = Perl.Time() - req.ReqTime;
            if (lap > 8 && Debug)
                Console.WriteLine($"[Warning] Encoder '{node}' response time no good. [lap {lap} seconds]");
            _lastRecvInfoEnc[node] = new RecvInfo(reqtype, Perl.Time(), p, val);
            if (reqtype == "INIT")
            {
                if (from == Cm.EncoderG) PrevEncValueG = val;
                else PrevEncValueM = val;
            }
            if (p != "")
            {
                if (from == Cm.EncoderG) direcG = pG - Perl.Num(p);
                else direcM = pM - Perl.Num(p);
            }
            if (Debug) Send($"System _Debug ENCPRESENT: {Perl.Str(direcG)} {Perl.Str(direcM)} {p} {from}");
        }

        if (_connectedEnc.GetValueOrDefault(Cm.EncoderG) != 0 && _connectedEnc.GetValueOrDefault(Cm.EncoderM) != 0)
        {
            if (PrevEncValueG != "" && PrevEncValueM != "")
            {
                if (reqtype == "INIT" || FlgBusyG != 0 || FlgBusyM != 0
                    || Differs(valG, PrevEncValueG, EncDiffMaxG)
                    || Differs(valM, PrevEncValueM, EncDiffMaxM))
                {
                    FlushEnc(valG, valM, reqtype == "INIT");
                }
                MonitorMotionSafety(valG, direcG, valM, direcM);
            }
        }
        if (valG != "") PrevEncValueG = valG;
        if (valM != "") PrevEncValueM = valM;
        FinishEncRead(node, req, true);
    }

    /// <summary>1 件の読み取りの後始末: 待っている側へ通知し、読み直しが必要なら要求する。</summary>
    private void FinishEncRead(string node, SendInfo? req, bool ok)
    {
        req?.Done?.TrySetResult(ok ? "ok" : "");
        if (_pendingEnc.TryGetValue(node, out var queue) && queue.Count > 0) return;
        if (_rereadEnc.Remove(node)) ReqValueEnc(node, "");
    }

    /// <summary>val が prev から diff 以上離れているか (Perl: val >= prev+diff or val <= prev-diff)。</summary>
    private static bool Differs(string val, string prev, double diff)
    {
        double v = Perl.Num(val), p = Perl.Num(prev);
        return v >= p + diff || v <= p - diff;
    }

    /// <summary>flushEnc: 変化のあった軸に応じて ChangedValue ハンドラを呼ぶ。</summary>
    public void FlushEnc(string valG, string valM, bool flush)
    {
        bool flushG = flush, flushM = flush;
        if (valG == "") valG = PrevEncValueG;
        if (valM == "") valM = PrevEncValueM;
        foreach (var kv in ChangedValue.ToList())
        {
            if (FlgBusyG != 0 || Differs(valG, PrevEncValueG, EncDiffMaxG)) flushG = true;
            if (FlgBusyM != 0 || Differs(valM, PrevEncValueM, EncDiffMaxM)) flushM = true;
            if (flushG && flushM) kv.Value("", valG, valM);
            else if (flushG) kv.Value(Cm.MotorG, valG, valM);
            else if (flushM) kv.Value(Cm.MotorM, valG, valM);
        }
    }

    /// <summary>MonitorMotionSafety: G と M2 の衝突危険位置/0次光位置を監視し、危険ならモータを止める。</summary>
    public void MonitorMotionSafety(string sValG, double dirG, string sValM, double dirM)
    {
        if (sValG == "" || sValM == "") return;
        double valG = Perl.Num(sValG), valM = Perl.Num(sValM);

        if (Debug)
        {
            if (dirG > 0) Send($"System _Debug: AngleG:{sValG} descending.");
            if (dirM < 0) Send($"System _Debug: AngleM2:{sValM} ascending.");
        }

        // Collision hazard: ThG > ThM + CollisionHazard
        if (valG > valM + Cm.CollisionHazard)
        {
            if (Debug) Send($"System _Test CollisionHazard deteced: G={sValG} M={sValM} Gdir={Perl.Str(dirG)} Mdir={Perl.Str(dirM)}");
            // dirG, dirM はパルス値の増分。パルスが増えると角度は下がる。
            // 角度差が広がる向き (G が上がる / M2 が下がる) だけを止め、戻す向きは通す。
            if (dirG < 0)
            {
                CancelMove(MoveSlot.Mono);
                CancelMove(MoveSlot.G);
                if (FlgBusyG != 0)
                {
                    Send($"{Cm.MotorG} StopEmergency");
                    Send($"System _Warning: Collision hazard detected. stop {Cm.MotorG}.");
                }
            }
            if (dirM > 0)
            {
                CancelMove(MoveSlot.Mono);
                CancelMove(MoveSlot.M);
                if (FlgBusyM != 0)
                {
                    Send($"{Cm.MotorM} StopEmergency");
                    Send($"System _Warning: Collision hazard detected. stop {Cm.MotorM}.");
                }
            }
        }

        // 0th hazard: ThG < ThM + ZerothHazard
        if (valG < valM + Cm.ZerothHazard)
        {
            if (!FlgZerothHazard)
            {
                if (Debug) Send($"System _Test 0thHazard detected: G={sValG} M={sValM} {Perl.Str(Cm.ZerothHazard)}");
                Send("System _Warning: 0th hazard detected.");
                FlgZerothHazard = true;
            }
        }
        else
        {
            if (FlgZerothHazard && Debug)
                Send($"System _Test 0thHazard cancelled: G={sValG} M={sValM} {Perl.Str(Cm.ZerothHazard)}");
            FlgZerothHazard = false;
        }
    }
}

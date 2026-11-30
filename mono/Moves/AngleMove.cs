namespace MonoClient;

/// <summary>角度移動で目標を持つ軸。</summary>
internal enum MoveAxes { Both, G, M }

/// <summary>
/// G と M2 の角度をエンコーダを見ながら動かす移動タスク (Perl版の script-SetAngleSync)。
///   feedback あり (Perl版の EncoderSync*) : 目標へ寄せるフィードバック付き (エンコーダ角で追い込む)
///   feedback なし (Perl版の EncoderMove*) : フィードバックなし (1 回だけ駆動)
/// 駆動中は G と M2 の角度差を DiffMin..DiffMax に保つよう、段階的に動かす。
/// </summary>
internal sealed class AngleMove : MoveTask
{
    private readonly string _grating;
    private readonly MoveAxes _axes;
    private readonly bool _feedback;
    private readonly double _argG, _argM;

    private readonly string _mtrG, _mtrM, _encG, _encM;
    private readonly double _diffMin, _diffMax;
    private const double AllowDifference = 0.00005;   // 目標との許容差
    private const double FeedAngle = 0.01;            // フィードバック用に余分に動かす角度
    private const double NearAngle = 0.01;            // 寄せ判定 (これ以上離れていれば 0.9 倍で寄せる)
    private const bool SingleAngleStrictCheck = false;
    private readonly double _maxG, _minG, _maxM, _minM;

    private double _pG, _pM;   // 現在のエンコーダ角

    public AngleMove(Ctx c, MoveSlot slot, ClientReply reply, string grating, MoveAxes axes, bool feedback,
                     double thG, double thM)
        : base(c, "AngleMove", slot, reply)
    {
        _grating = grating;
        _axes = axes;
        _feedback = feedback;
        _argG = thG;
        _argM = thM;
        _mtrG = Cm.MotorG; _mtrM = Cm.MotorM;
        _encG = Cm.EncoderG; _encM = Cm.EncoderM;
        _diffMin = Cm.ZerothHazard;
        _diffMax = Cm.CollisionHazard - 0.1;
        _maxG = Cm.G_Angle_Max; _minG = Cm.G_Angle_Min;
        _maxM = Cm.M_Angle_Max; _minM = Cm.M_Angle_Min;
    }

    private static string S(double d) => Perl.Str(d);

    // ======================================================================
    protected override async Task ExecuteAsync()
    {
        string mode = (_feedback ? "EncoderSync" : "EncoderMove") + (_axes == MoveAxes.Both ? "Mono" : _axes.ToString());
        Log($"[{Name}] Start: Parameters = ({_grating},{mode},{S(_argG)},{S(_argM)})\n");
        if (_axes == MoveAxes.Both)
            Log($"[{Name}] Target energy: {S(Cm.Angle2Energy(_argG, _argM, false))}\n");

        // 環境確認の結果を指示元へ返してから動かす
        if (!await EnvCheckAsync())
        {
            SendStatus($"Er: {Error}");
            Log($"[{Name}] Abend: {Error}\n");
            Abort(Error);
        }
        SendStatus("Ok:");

        bool ok = _feedback ? await EncoderSyncAsync() : await EncoderMoveAsync();
        if (!ok)
        {
            Log($"[{Name}] Abend: {Error}\n");
            Abort(Error);
        }
        Log($"[{Name}] Normal end.\n");
    }

    // ======================================================================
    // 値の取得
    // ======================================================================
    private async Task<string> GetValueAsync(string target)
    {
        target = target.ToUpperInvariant();
        string mtr;
        if (target == "PULSEG") mtr = _mtrG;
        else if (target == "PULSEM") mtr = _mtrM;
        else if (target == "ANGLEG") mtr = _encG;
        else if (target == "ANGLEM") mtr = _encM;
        else
        {
            Error = $"Program error: Invalid target '{target}' at proc_getvalue()";
            Log($"[proc_getvalue] Abend: {Error}\n");
            return "";
        }
        string val = await SendCommandAsync($"{mtr} GetValue");
        if (val == "")
        {
            Log($"[proc_getvalue] Abend: {Error}\n");
            return "";
        }
        string rt = target == "ANGLEG" ? Cm.EncG2AngleG(val)
                  : target == "ANGLEM" ? Cm.EncM2AngleM(val)
                  : val;
        Log($"[proc_getvalue] Normal End: ({target}) = ({rt})\n");
        return rt;
    }

    private async Task<string> IsBusyAsync(string target)
    {
        target = target.ToUpperInvariant();
        string mtr;
        if (target == "PULSEG") mtr = _mtrG;
        else if (target == "PULSEM") mtr = _mtrM;
        else
        {
            Error = $"Program error: Invalid target '{target}' at proc_getvalue()";
            Log($"[proc_isbusy] Abend: {Error}\n");
            return "";
        }
        string val = await SendCommandAsync($"{mtr} IsBusy");
        if (val == "")
        {
            Log($"[proc_isbusy] Abend: {Error}\n");
            return "";
        }
        Log($"[proc_isbusy] Normal End: ({target}) = ({val})\n");
        return val;
    }

    /// <summary>モータが止まっているか確認する。動作中/取得失敗なら false。</summary>
    private async Task<bool> EnsureStoppedAsync(string proc, string target)
    {
        string rt = await IsBusyAsync(target);
        if (rt == "")
        {
            Log($"[{proc}] Abend: {Error}\n");
            return false;
        }
        if (rt != "0")
        {
            Error = "Busy.";
            Log($"[{proc}] Abend: Busy.({rt})\n");
            return false;
        }
        return true;
    }

    /// <summary>エンコーダの現在角を読み直して _pG, _pM に入れる。</summary>
    private async Task<bool> ReadAnglesAsync(string proc)
    {
        string rt = await GetValueAsync("AngleG");
        if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
        _pG = Perl.Num(rt);
        rt = await GetValueAsync("AngleM");
        if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
        _pM = Perl.Num(rt);
        return true;
    }

    // ======================================================================
    // 環境確認: G, M 両方のコントローラがリモート(外部操作可)であること
    // ======================================================================
    private async Task<bool> EnvCheckAsync()
    {
        Log($"[proc_envcheck] Start: (thG,thM) = ({S(_argG)},{S(_argM)})\n");
        foreach (string ctl in new[] { Cm.CtlG, Cm.CtlM })
        {
            string rt = await SendCommandAsync($"{ctl} GetFunction");
            if (rt == "") return false;
            if (rt == "0") { Error = "Local."; return false; }
        }
        return true;
    }

    // ======================================================================
    // 移動の開始 (停止確認 → 現在角の読み取り → 駆動)
    // 目標の無い軸は現在角のまま。両軸のときは G と M2 の関係を厳しくチェックする (軸数 2)。
    // ======================================================================
    private async Task<bool> EncoderSyncAsync()
    {
        const string proc = "proc_EncoderSync";
        // 単軸の移動は、その軸が止まっていることだけを確認する
        if (_axes != MoveAxes.M && !await EnsureStoppedAsync(proc, "PulseG")) return false;
        if (_axes != MoveAxes.G && !await EnsureStoppedAsync(proc, "PulseM")) return false;
        if (!await ReadAnglesAsync(proc)) return false;
        return await SyncMotionFeedAsync(TargetG, TargetM, AxisCount);
    }

    private async Task<bool> EncoderMoveAsync()
    {
        const string proc = "proc_EncoderMove";
        // 単軸の移動は、もう一方の軸が動いていてもよい
        if (_axes != MoveAxes.M && !await EnsureStoppedAsync(proc, "PulseG")) return false;
        if (_axes != MoveAxes.G && !await EnsureStoppedAsync(proc, "PulseM")) return false;
        if (!await ReadAnglesAsync(proc)) return false;
        return await SyncMotionNoFeedAsync(TargetG, TargetM, AxisCount);
    }

    private double TargetG => _axes == MoveAxes.M ? _pG : _argG;
    private double TargetM => _axes == MoveAxes.G ? _pM : _argM;
    private int AxisCount => _axes == MoveAxes.Both ? 2 : 1;

    // ======================================================================
    // 共通の事前チェック。問題があれば false (Error 設定済み)。
    // alreadyThere = 既に目標位置 (許容差内) なら true。
    // ======================================================================
    private bool PreCheck(string proc, double thG, double thM, int num,
                          out double diffG, out double diffM, out int yetG, out int yetM, out bool alreadyThere)
    {
        diffG = thG - _pG;
        diffM = thM - _pM;
        yetG = 1; yetM = 1;
        alreadyThere = false;

        if (num <= 0)
        {
            Error = $"Program error: No num {num} assigned.";
            Log($"[{proc}] Abend: {Error}\n");
            return false;
        }
        // 単軸の駆動範囲
        if (_minG > thG || thG > _maxG)
        {
            Error = $"Bad calculated angle. G={S(thG)}(overrange), M={S(thM)}";
            Log($"[{proc}] Abend: {Error}\n");
            return false;
        }
        if (_minM > thM || thM > _maxM)
        {
            Error = $"Bad calculated angle. G={S(thG)}, M={S(thM)}(overrange)";
            Log($"[{proc}] Abend: {Error}\n");
            return false;
        }
        if (Math.Abs(diffG) <= AllowDifference) yetG = 0;
        if (Math.Abs(diffM) <= AllowDifference) yetM = 0;
        if (yetG == 0 && yetM == 0)
        {
            Log($"[{proc}] Normal end: Already positioned to Target({S(thG)},{S(thM)}). Current({S(_pG)},{S(_pM)}).\n");
            Log($"[{Name}] Current energy: {S(Cm.Angle2Energy(_pG, _pM, false))}\n");
            alreadyThere = true;
            return true;
        }
        if (num >= 2)
        {
            // M > G で動かすと 0 次光が出てしまう
            if (_pM > _pG)
            {
                Error = "Bad current angle. (Angles must be G > M)";
                Log($"[{proc}] Abend: {Error}\n");
                return false;
            }
            if (thM > thG)
            {
                Error = $"Bad calculated angle. G={S(thG)}, M={S(thM)} (Angles must be G > M)";
                Log($"[{proc}] Abend: {Error}\n");
                return false;
            }
        }
        if (num >= 2 || SingleAngleStrictCheck)
        {
            if (thG - thM > _diffMax || Math.Abs(thG - thM) < _diffMin)
            {
                Error = $"Bad calculated angle. G={S(thG)}, M={S(thM)} (Angles confliction)";
                Log($"[{proc}] Abend: {Error}\n");
                return false;
            }
        }
        return true;
    }

    // ======================================================================
    // フィードバック付き駆動
    // ======================================================================
    private async Task<bool> SyncMotionFeedAsync(double thG, double thM, int num)
    {
        const string proc = "proc_syncmotionFeed";
        Log($"[{proc}] Start: (thG, thM) = ({S(thG)}, {S(thM)})\n");

        if (!PreCheck(proc, thG, thM, num, out double diffG, out double diffM, out int yetG, out int yetM, out bool already))
            return false;
        if (already) return true;

        double nG = thG, nM = thM;

        // ---- フィードバック調整: 低角から高角へ寄せるため、目標より少し行き過ぎて止める ----
        if (FeedAngle > 0)
        {
            if (yetG == 0) { diffG = 0; nG = _pG; }
            if (yetM == 0) { diffM = 0; nM = _pM; }

            if (diffG > 0 && diffM > 0)
            {
                // G, M 両方
                nG = thG + FeedAngle; diffG = FeedAngle;
                if (nG > _maxG)
                {
                    nG = _maxG; diffG = nG - thG;
                    if (diffG < 0) { nG = thG; diffG = 0; }
                }
                nM = thM + FeedAngle; diffM = FeedAngle;
                if (nM > _maxM)
                {
                    nM = _maxM; diffM = nM - thM;
                    if (diffM < 0) { nM = thM; diffM = 0; }
                }
                // G: 離れすぎるなら抑える
                if (diffG > 0 && nG - nM > _diffMax)
                {
                    if (diffG > diffM) { diffG = diffM; nG = thG + diffG; }
                    else { nG = thG; diffG = 0; }
                }
                // M: 近づきすぎるなら抑える
                if (diffM > 0 && nG - nM < _diffMin)
                {
                    if (diffG < diffM) { diffM = diffG; nM = thM + diffM; }
                    else { nM = thM; diffM = 0; }
                }
            }
            else if (diffG > 0)
            {
                // G のみ
                nG = thG + FeedAngle; diffG = FeedAngle;
                nM = _pM;
                if (nG > _maxG)
                {
                    nG = _maxG; diffG = nG - thG;
                    if (diffG < 0) { nG = thG; diffG = 0; }
                }
                if (diffG > 0)
                {
                    if (nG < nM)
                    {
                    }
                    else if (nG - nM > _diffMax)
                    {
                        // G M が離れすぎた
                        if (thG < nM + _diffMax)
                        {
                            nG = nM + _diffMax;
                            diffG = nG - thG;
                        }
                        else if (num >= 2)
                        {
                            // M を G に寄せる
                            diffM = diffG;
                            nM = _pM + diffM;
                            if (nM > _maxM)
                            {
                                nM = _maxM;
                                diffM = nM - _pM;
                                if (diffM < 0) { nM = _pM; diffM = 0; }
                                if (diffM > 0) yetM = 1;
                                diffG = diffM;
                                nG = thG + diffG;
                            }
                        }
                        else
                        {
                            nG = thG;
                            diffG = 0;
                        }
                    }
                }
            }
            else if (diffM > 0)
            {
                // M のみ
                nM = thM + FeedAngle; diffM = FeedAngle;
                nG = _pG;
                if (nM > _maxM)
                {
                    nM = _maxM; diffM = nM - thM;
                    if (diffM < 0) { nM = thM; diffM = 0; }
                }
                if (diffM > 0)
                {
                    if (nG < nM)
                    {
                    }
                    else if (nG - nM < _diffMin)
                    {
                        // G M が接近しすぎた
                        if (nG > thM + _diffMin)
                        {
                            nM = nG - _diffMin;
                            diffM = nM - thM;
                        }
                        else if (num >= 2)
                        {
                            // G を M に合わせて遠ざける
                            diffG = diffM;
                            nG = _pG + diffG;
                            if (nG > _maxG)
                            {
                                nG = _maxG;
                                diffG = nG - _pG;
                                if (diffG < 0) { nG = _pG; diffG = 0; }
                                if (diffG > 0) yetG = 1;
                                diffM = diffG;
                                nM = thM + diffM;
                            }
                        }
                        else
                        {
                            nM = thM;
                            diffM = 0;
                        }
                    }
                }
            }

            // 調整結果の条件チェック: NG ならフィードバックをやめて続行
            Log($"[{proc}] Debug: Target({S(nG)}, {S(nM)})\n");
            string rel = $"Target({S(nG)}, {S(nM)}) Current({S(_pG)},{S(_pM)}) Max({S(_maxG)},{S(_maxM)})";
            if (num >= 2 || SingleAngleStrictCheck)
            {
                if (nM > nG)
                {
                    diffM = 0; diffG = 0;
                    Log($"[{proc}] Alert No feedback: M > G => {rel}\n");
                }
                else if (nG - nM > _diffMax || nG - nM < _diffMin)
                {
                    diffM = 0; diffG = 0;
                    Log($"[{proc}] Alert No feedback: Relation M an G => {rel}\n");
                }
                else
                {
                    Log($"[{proc}] Info Feedback generated: Relation M an G => {rel}\n");
                }
            }
            else
            {
                Log($"[{proc}] Info Feedback2 generated: Relation M an G => {rel}\n");
            }

            // 行き過ぎ位置へ駆動
            bool rt;
            string feedDesc = $"Feed({S(nG)}, {S(nM)}) Target({S(thG)},{S(thM)}) Current({S(_pG)},{S(_pM)}) Max({S(_maxG)},{S(_maxM)})";
            if (diffG > 0 && diffM > 0)
            {
                Log($"[{proc}] Goto Feedback G:Feed M:Feed => {feedDesc}\n");
                rt = await SyncMotionNoFeedAsync(nG, nM, num);
            }
            else if (diffG > 0)
            {
                Log($"[{proc}] Goto Feedback G:Feed M:Remain => {feedDesc}\n");
                if (nM != _pM)
                {
                    Error = $"Program error feedback G:Feed M:Remain => {feedDesc}";
                    Log($"[{proc}] Abend: {Error}\n");
                    return false;
                }
                rt = await SyncMotionNoFeedAsync(nG, nM, num);
            }
            else if (diffM > 0)
            {
                Log($"[{proc}] Goto Feedback G:Remain M:Feed => {feedDesc}\n");
                if (nG != _pG)
                {
                    Error = $"Program error feedback G:Remain M:Feed => {feedDesc}";
                    Log($"[{proc}] Abend: {Error}\n");
                    return false;
                }
                rt = await SyncMotionNoFeedAsync(_pG, nM, num);
            }
            else
            {
                rt = true;
            }
            if (!rt)
            {
                Log($"[{proc}] Abend: {Error}\n");
                return false;
            }
            if (!await ReadAnglesAsync(proc)) return false;
        }

        // ---- 目標角度へ移動 (許容差内に入るまで繰り返す) ----
        while (yetG != 0 || yetM != 0)
        {
            if (yetG != 0)
            {
                nG = thG;
                diffG = thG - _pG;
                if (diffG < 0 && Math.Abs(diffG) >= NearAngle) nG = _pG + diffG * 0.9;
            }
            else nG = _pG;
            if (yetM != 0)
            {
                nM = thM;
                diffM = thM - _pM;
                if (diffM < 0 && Math.Abs(diffM) >= NearAngle) nM = _pM + diffM * 0.9;
            }
            else nM = _pM;

            if (!await SyncMotionNoFeedAsync(nG, nM, num))
            {
                Log($"[{proc}] Abend: {Error}\n");
                return false;
            }

            if (yetG != 0)
            {
                string rt = await GetValueAsync("AngleG");
                if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
                _pG = Perl.Num(rt);
                diffG = thG - _pG;
                if (Math.Abs(diffG) <= AllowDifference) yetG = 0;
                Log($"[{proc}] ThG Target({S(thG)}). Current({S(_pG)}) => Refeedback({yetG}).\n");
            }
            if (yetM != 0)
            {
                string rt = await GetValueAsync("AngleM");
                if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
                _pM = Perl.Num(rt);
                diffM = thM - _pM;
                if (Math.Abs(diffM) <= AllowDifference) yetM = 0;
                Log($"[{proc}] ThM Target({S(thM)}). Current({S(_pM)}) => Refeedback({yetM}).\n");
            }
        }
        Log($"[{proc}] Normal end: Positioned to Target({S(thG)},{S(thM)}). Current({S(_pG)},{S(_pM)}).\n");
        Log($"[{Name}] Current energy: {S(Cm.Angle2Energy(_pG, _pM, false))}\n");
        return true;
    }

    // ======================================================================
    /// <summary>
    /// 途中目標の判定: a が b より許容差を超えて大きいか。厳密な大小で比べると、途中目標との差が丸め誤差や
    /// モータの 1 パルス未満になったとき、モータが動かないまま同じ途中目標を指定し続けて移動が終わらない。
    /// </summary>
    private static bool Beyond(double a, double b) => a - b > AllowDifference;

    // ======================================================================
    // フィードバックなし駆動 (パルスで相対移動)
    // ======================================================================
    private async Task<bool> SyncMotionNoFeedAsync(double thG, double thM, int num)
    {
        const string proc = "proc_syncmotionNoFeed";
        Log($"[{proc}] Start: (thG, thM) = ({S(thG)}, {S(thM)})\n");

        if (!PreCheck(proc, thG, thM, num, out _, out _, out int yetG, out int yetM, out bool already))
            return false;
        if (already) return true;

        double nG = thG, nM = thM;
        var wait = new List<string>();

        // G, M を同じ向きに動かすときは段に分ける。2 軸の速さや指令の順序によらず角度差が保たれるように、
        // 各段の途中目標は「相手の軸がまだ動いていない位置」を基準に決める。
        //   先に離れる側の軸: 相手の現在角から _diffMax まで / 追いかける側の軸: 相手の現在角から _diffMin まで
        if (thG > _pG && thM > _pM)
        {
            // G, M とも + 方向
            Log("G => +, M => +\n");
            while (yetG + yetM != 0)
            {
                wait.Clear();
                if (yetG != 0)
                {
                    nG = _pM + _diffMax;
                    if (nG > thG - AllowDifference) nG = thG;
                    if (nG > _pG)
                    {
                        wait.Add(_mtrG);
                        if (!await MoveRelativeAsync("PulseG", _mtrG, nG, _pG, isG: true)) return false;
                    }
                }
                if (yetM != 0)
                {
                    nM = thM;
                    if (Beyond(nM, _pG - _diffMin)) nM = _pG - _diffMin;
                    if (nM == thM || Beyond(nM, _pM))   // 途中目標に着いていれば G が進むのを待つ
                    {
                        wait.Add(_mtrM);
                        if (!await MoveRelativeAsync("PulseM", _mtrM, nM, _pM, isG: false)) return false;
                    }
                }
                if (wait.Count > 0) await WaitNotBusyAsync(wait);
                if (nG == thG) yetG = 0;
                if (nM == thM) yetM = 0;
                if (yetG + yetM != 0 && !await ReadAnglesAsync(proc)) return false;
            }
        }
        else if (thG < _pG && thM < _pM)
        {
            // G, M とも - 方向
            Log("G => -, M => -\n");
            while (yetG + yetM != 0)
            {
                wait.Clear();
                if (yetM != 0)
                {
                    nM = _pG - _diffMax;
                    if (nM < thM + AllowDifference) nM = thM;
                    if (nM < _pM)
                    {
                        wait.Add(_mtrM);
                        if (!await MoveRelativeAsync("PulseM", _mtrM, nM, _pM, isG: false)) return false;
                    }
                }
                if (yetG != 0)
                {
                    nG = thG;
                    if (Beyond(_pM + _diffMin, nG)) nG = _pM + _diffMin;
                    if (nG == thG || Beyond(_pG, nG))   // 途中目標に着いていれば M2 が進むのを待つ
                    {
                        wait.Add(_mtrG);
                        if (!await MoveRelativeAsync("PulseG", _mtrG, nG, _pG, isG: true)) return false;
                    }
                }
                if (wait.Count > 0) await WaitNotBusyAsync(wait);
                if (nG == thG) yetG = 0;
                if (nM == thM) yetM = 0;
                if (yetG + yetM != 0 && !await ReadAnglesAsync(proc)) return false;
            }
        }
        else
        {
            // お互いに近づく/遠ざかる場合は衝突も 0 次光も出ないので一度に動かす
            if (yetG != 0)
            {
                wait.Add(_mtrG);
                if (!await MoveRelativeAsync("PulseG", _mtrG, thG, _pG, isG: true)) return false;
            }
            if (yetM != 0)
            {
                wait.Add(_mtrM);
                if (!await MoveRelativeAsync("PulseM", _mtrM, thM, _pM, isG: false)) return false;
            }
            if (wait.Count > 0) await WaitNotBusyAsync(wait);
        }
        Log($"[{proc}] Normal end: Just positioned to Target({S(thG)},{S(thM)}). Current({S(_pG)},{S(_pM)}).\n");
        return true;
    }

    /// <summary>現在パルスを読み、角度 from→to の差分だけパルスを足して SetValue する。</summary>
    private async Task<bool> MoveRelativeAsync(string pulseTarget, string motor, double to, double from, bool isG)
    {
        const string proc = "proc_syncmotionNoFeed";
        string rt = await GetValueAsync(pulseTarget);
        if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
        double current = Perl.Num(rt);
        double pOut = isG
            ? current + Cm.AngleG2PulseG(to) - Cm.AngleG2PulseG(from)
            : current + Cm.AngleM2PulseM(to) - Cm.AngleM2PulseM(from);
        Log($"{(isG ? "G" : "M")}.Target => {S(to)} ({S(pOut)})\n");
        rt = await SendCommandAsync($"{motor} SetValue {S(pOut)}");
        if (rt == "") { Log($"[{proc}] Abend: {Error}\n"); return false; }
        return true;
    }
}

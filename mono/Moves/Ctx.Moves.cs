using System.Text.RegularExpressions;

namespace MonoClient;

/// <summary>移動タスクの枠。同じ枠では同時に 1 つだけ動き、それぞれが busy 状態として扱われる。</summary>
internal enum MoveSlot
{
    Mono,   // エネルギー/波長の指定による移動 (M2 と G の連動、または G のみ)
    G,      // G 角度の指定による移動
    M,      // M2 角度の指定による移動
    GrX,    // GrX (回折格子の並進ステージ) の移動
}

/// <summary>移動を指示したクライアントへの応答先。Target が "" なら mono 本体。</summary>
internal sealed record ClientReply(string Target, string Client, string Command, string Value);

/// <summary>移動タスクの開始・停止・busy 管理と、タスクが使うデバイスへの問い合わせ。</summary>
internal sealed partial class Ctx
{
    private const int DeviceTimeoutMs = 10000;

    private readonly Dictionary<MoveSlot, MoveTask> _moves = new();
    private readonly Dictionary<string, (string target, string command, TaskCompletionSource<string?> reply)> _requests = new();
    private readonly List<(string node, TaskCompletionSource<string?> done)> _idleWaiters = new();
    private long _requestSeq;

    public int FlgMoveMono => _moves.ContainsKey(MoveSlot.Mono) ? 1 : 0;
    public int FlgMoveG => _moves.ContainsKey(MoveSlot.G) ? 1 : 0;
    public int FlgMoveM => _moves.ContainsKey(MoveSlot.M) ? 1 : 0;
    public int FlgMoveGrX => _moves.ContainsKey(MoveSlot.GrX) ? 1 : 0;

    // ---- 開始と停止 -----------------------------------------------------
    /// <summary>G / M2 の角度移動を始める。同じ枠が動作中なら Error を設定して ""。</summary>
    public string StartAngleMove(MoveSlot slot, MoveAxes axes, bool feedback, double thG, double thM, ClientReply reply)
    {
        string grating = Prm.GetValueOrDefault(GratingKey) ?? "";
        if (Debug) Console.WriteLine($"Start move: Angle {slot} {grating} {axes} feedback={feedback} {Perl.Str(thG)} {Perl.Str(thM)}");
        return StartMove(new AngleMove(this, slot, reply, grating, axes, feedback, thG, thM));
    }

    /// <summary>GrX を位置名の場所へ移動し始める。accept と useMonitor は GrXMove の説明を参照。</summary>
    public string StartGrXMove(string positionName, ClientReply reply, Func<string>? accept = null,
                               bool useMonitor = true)
    {
        if (Debug) Console.WriteLine($"Start move: GrX {positionName}");
        return StartMove(new GrXMove(this, reply, positionName, accept, useMonitor));
    }

    private string StartMove(MoveTask move)
    {
        if (!_moves.TryAdd(move.Slot, move))
        {
            Error = "Busy.";
            return "";
        }
        UpdateBusy();
        _ = RunMoveAsync(move);
        return "Ok:";
    }

    private async Task RunMoveAsync(MoveTask move)
    {
        await Task.Yield();     // 指示元への処理を終えてから動き始める
        await move.RunAsync();
        _moves.Remove(move.Slot);
        UpdateBusy();
    }

    /// <summary>指定の枠の移動を中断する (動いていなければ何もしない)。モータの停止は呼び出し側が行う。</summary>
    public void CancelMove(MoveSlot slot)
    {
        if (_moves.TryGetValue(slot, out var move)) move.Cancel();
    }

    /// <summary>応答先のクライアントへ "@コマンド 値 結果" を返す。</summary>
    public void ReplyMoveStatus(ClientReply r, string status)
    {
        string node = r.Target == "" ? NodeName : $"{NodeName}.{r.Target}";
        if (Debug) Console.WriteLine($"{node} {r.Client} {status}");
        Send($"{node}>{r.Client} @{r.Command} {r.Value} {status}");
    }

    // ---- busy 状態 ------------------------------------------------------
    /// <summary>
    /// モータの busy や移動タスクの開始/終了を、全体の IsBusy と各ノードの _ChangedIsBusy に反映する。
    /// </summary>
    public void UpdateBusy()
    {
        FlgBusyMoveOrGrX = (FlgMoveMono + FlgMoveGrX + FlgBusyGrX) > 0 ? 1 : 0;
        FlgMainBusy = FlgBusyMoveOrGrX | FlgMoveM | FlgMoveG | FlgBusyG | FlgBusyM;
        MainChangedIsBusy(false);                                    // for master
        foreach (var h in ChangedIsBusy.Values.ToList()) h(false);   // for slaves
    }

    // ---- 移動タスクからのデバイス問い合わせ -----------------------------
    /// <summary>
    /// target へ command を送り、応答を待つ。戻り値は "@コマンド " を除いた本文。10 秒来なければ ""。
    /// 返信先は問い合わせごとに別の子ノード名 (mono.task.N) にして、他の通信と混ざらないようにする。
    /// </summary>
    public async Task<string> RequestAsync(string target, string command, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string address = $"{NodeName}.task.{++_requestSeq}";
        var reply = NewWaiter();
        _requests[address] = (target, command.Split(' ')[0], reply);
        try
        {
            Send($"{address}>{target} {command}");
            string? mess = await WaitAsync(reply, DeviceTimeoutMs, cancel);
            return mess == null ? "" : Regex.Replace(mess, @"^\S+\s+", "", RegexOptions.ECMAScript);
        }
        finally { _requests.Remove(address); }
    }

    /// <summary>node の "_ChangedIsBusy 0" を待つ。来たら true、10 秒来なければ false。</summary>
    public async Task<bool> WaitIdleEventAsync(string node, CancellationToken cancel)
    {
        var waiter = (node, done: NewWaiter());
        _idleWaiters.Add(waiter);
        try { return await WaitAsync(waiter.done, DeviceTimeoutMs, cancel) != null; }
        finally { _idleWaiters.Remove(waiter); }
    }

    /// <summary>指定時間待つ (中断されると例外)。</summary>
    public static async Task DelayAsync(int milliseconds, CancellationToken cancel) =>
        await WaitAsync(NewWaiter(), milliseconds, cancel);

    private static TaskCompletionSource<string?> NewWaiter() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>waiter の完了か時間切れ (null) を待つ。中断されていれば、応答が届いていても例外にする。</summary>
    private static async Task<string?> WaitAsync(TaskCompletionSource<string?> waiter, int timeoutMs, CancellationToken cancel)
    {
        using var timer = new Timer(_ => waiter.TrySetResult(null), null, timeoutMs, Timeout.Infinite);
        using var registration = cancel.Register(() => waiter.TrySetCanceled(cancel));
        string? result = await waiter.Task;
        cancel.ThrowIfCancellationRequested();
        return result;
    }

    /// <summary>mono.task.N 宛ての応答を、待っている問い合わせへ渡す。</summary>
    private void CompleteRequest(string from, string to, string mess)
    {
        if (!_requests.TryGetValue(to, out var r)) return;      // 時間切れ/中断の後に届いた応答
        bool answered = from == r.target && mess.StartsWith("@" + r.command, StringComparison.Ordinal);
        bool down = from == "System" && mess.Contains(" is down");
        if (answered || down) r.reply.TrySetResult(mess);
    }

    private void NotifyIdleWaiters(string from, string mess)
    {
        if (!mess.StartsWith("_ChangedIsBusy 0", StringComparison.Ordinal)) return;
        foreach (var w in _idleWaiters)
            if (w.node == from) w.done.TrySetResult(mess);
    }
}

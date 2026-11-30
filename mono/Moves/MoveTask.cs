namespace MonoClient;

/// <summary>移動を打ち切って終わるときに投げる (Perl版スクリプトの stDie)。</summary>
internal sealed class MoveAbortException : Exception
{
    public MoveAbortException(string message) : base(message) { }
}

/// <summary>
/// 移動タスクの共通部分 (Perl版の scriptlib.pl に相当)。
/// mono のメインスレッド上の async タスクとして動き、mono 本体の STARS 接続でデバイスを操作する。
/// 中断 (Stop や衝突監視) されると、次の待ち合わせで <see cref="OperationCanceledException"/> になり、
/// それ以降の指令は送らない。
/// </summary>
internal abstract class MoveTask
{
    protected readonly Ctx C;
    protected Common Cm => C.Cm;
    protected readonly ClientReply Reply;      // 移動を指示したクライアント
    protected readonly string Name;            // ログの名前

    private readonly CancellationTokenSource _cancel = new();

    protected string Error = "";

    /// <summary>この移動が使う枠。</summary>
    public MoveSlot Slot { get; }

    protected MoveTask(Ctx c, string name, MoveSlot slot, ClientReply reply)
    {
        C = c;
        Name = name;
        Slot = slot;
        Reply = reply;
    }

    /// <summary>移動の本体。</summary>
    protected abstract Task ExecuteAsync();

    public void Cancel() => _cancel.Cancel();

    /// <summary>移動を実行する。失敗や中断はここで受け止め、例外を外へ出さない。</summary>
    public async Task RunAsync()
    {
        try
        {
            _cancel.Token.ThrowIfCancellationRequested();
            await ExecuteAsync();
        }
        catch (OperationCanceledException)
        {
            Log($"[{Name}] Abend: Break\n");
            Console.Error.WriteLine($"[{Name}] stopped ({Slot}).");
        }
        catch (MoveAbortException ex)
        {
            Console.Error.WriteLine($"[{Name}] aborted ({Slot}): {ex.Message}");
        }
        catch (Exception ex)
        {
            Log($"[{Name}] Abend: {ex.GetType().Name}: {ex.Message}\n");
            Console.Error.WriteLine($"[{Name}] error ({Slot}): {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- ログ -----------------------------------------------------------
    /// <summary>移動の経過。デバッグモードのときだけ標準出力に出す。</summary>
    protected void Log(string msg)
    {
        if (C.Debug) Console.Write($"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", Perl.Inv)} {msg}");
    }

    // ---- デバイス操作 ---------------------------------------------------
    /// <summary>"ノード コマンド" を送って応答を待つ。失敗 (時間切れ/Er:) なら Error を設定して ""。</summary>
    protected async Task<string> SendCommandAsync(string msg)
    {
        Log($"[SendCommand] Send: {msg}\n");
        int sp = msg.IndexOf(' ');
        string rt = await C.RequestAsync(msg[..sp], msg[(sp + 1)..], _cancel.Token);
        Log($"[SendCommand] Recv: {rt}\n");
        if (rt == "") Error = "Timeout";
        else
        {
            var m = Perl.Match(rt, @"Er:\s*(.*)");
            if (m.Success) { Error = m.Groups[1].Value; rt = ""; }
        }
        return rt;
    }

    /// <summary>各ノードの IsBusy が 0 になるまで待つ。</summary>
    protected async Task WaitNotBusyAsync(IEnumerable<string> nodes)
    {
        foreach (string node in nodes)
        {
            while (true)
            {
                if (await C.RequestAsync(node, "IsBusy", _cancel.Token) == "0") break;
                if (await C.WaitIdleEventAsync(node, _cancel.Token)) break;
            }
        }
    }

    protected Task DelayAsync(int milliseconds) => Ctx.DelayAsync(milliseconds, _cancel.Token);

    /// <summary>指示元のクライアントへ結果を返す。</summary>
    protected void SendStatus(string status) => C.ReplyMoveStatus(Reply, status);

    /// <summary>移動を打ち切る。</summary>
    protected static void Abort(string message) => throw new MoveAbortException(message);
}

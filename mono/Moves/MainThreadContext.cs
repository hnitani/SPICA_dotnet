using System.Collections.Concurrent;

namespace MonoClient;

/// <summary>
/// 移動タスク (async) の続きを mono のメインスレッドで実行するための SynchronizationContext。
/// 受信ハンドラと移動タスクが同じスレッドで交互に動くので、状態の排他制御は要らない。
/// Post された処理は、メインループが <see cref="RunPending"/> で実行する。
/// </summary>
internal sealed class MainThreadContext : SynchronizationContext
{
    private readonly ConcurrentQueue<(SendOrPostCallback d, object? state)> _queue = new();
    private readonly AutoResetEvent _signal;

    public MainThreadContext(AutoResetEvent signal) { _signal = signal; }

    public override void Post(SendOrPostCallback d, object? state)
    {
        _queue.Enqueue((d, state));
        _signal.Set();
    }

    /// <summary>溜まっている処理をすべて実行する (メインスレッドから呼ぶ)。</summary>
    public void RunPending()
    {
        while (_queue.TryDequeue(out var item)) item.d(item.state);
    }
}

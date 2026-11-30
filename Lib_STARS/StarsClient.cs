using System.Collections.Concurrent;

namespace Lib_STARS;

/// <summary>
/// STARS 接続 (旧 stars.pm 移植) を Lib_STARS.StarsInterface3 で置き換えたもの。
/// 通信・認証・受信ループは StarsInterface3 に任せ、ここでは呼び出し側が使う形
/// (1 行ずつ取り出す Pump / "@" 応答を待つ Act / 1 メッセージ読む ReadMessage) に整える。
/// StarsInterface3 はコールバックが別スレッドで届くので、いったんキューに積み、
/// 呼び出し側(単一スレッド)は Pump / Act / ReadMessage でそこから取り出す。
/// </summary>
public sealed class StarsClient : IDisposable
{
    private readonly StarsInterface3 _if;
    private readonly BlockingCollection<(string from, string to, string mess)> _queue = new();
    private readonly AutoResetEvent? _signal;
    private volatile bool _closed;

    public string NodeName { get; }

    /// <summary>Act/Read の応答待ち時間(秒)。</summary>
    public int TimeoutSec { get; set; } = 10;

    /// <summary>切断済みで、未処理の受信メッセージも無い。</summary>
    public bool IsClosed => _closed && _queue.Count == 0;

    private StarsClient(string nodeName, StarsInterface3 si, AutoResetEvent? signal)
    {
        NodeName = nodeName;
        _if = si;
        _signal = signal;
        si.DataReceived += OnData;
        si.Disconnected += (_, _) => { _closed = true; _signal?.Set(); };
        si.ErrorReceived += (_, e) => Console.Error.WriteLine($"[stars] ({nodeName}) {e.ErrorMessage}");
    }

    /// <summary>
    /// 接続して認証する。失敗(接続不可・キーファイル無し・認証拒否)なら null。
    /// signal を渡すと、メッセージ到着/切断のたびに Set される(メインループの待機用)。
    /// </summary>
    public static StarsClient? Connect(string nodeName, string host, int port, string? keyFile = null,
                                       AutoResetEvent? signal = null)
    {
        if (string.IsNullOrEmpty(host)) host = "localhost";
        if (port <= 0) port = 6057;
        keyFile ??= nodeName + ".key";

        // キーファイルを探す (カレント → 実行ファイルのフォルダ)
        string? path = null;
        foreach (var cand in new[] { keyFile, Path.Combine(AppContext.BaseDirectory, keyFile) })
            if (File.Exists(cand)) { path = cand; break; }
        if (path == null)
        {
            Console.Error.WriteLine($"[stars] key file '{keyFile}' not found");
            return null;
        }

        var si = new StarsInterface3(new StarsConnectionInfo(host, port, nodeName, path), 10000);
        var cl = new StarsClient(nodeName, si, signal);
        si.Connect(callbackmode: true);   // 失敗時は ErrorReceived で理由が出る
        if (!si.IsConnected)
        {
            si.Dispose();
            return null;
        }
        return cl;
    }

    private void OnData(object? sender, StarsCbArgs e)
    {
        // "from>to ..." 形式でない行は捨てる (旧実装と同じ)
        if (e.From.Length == 0 || e.To.Length == 0) return;
        _queue.Add((e.From, e.To, e.Message));
        _signal?.Set();
    }

    /// <summary>メッセージを送る (末尾の改行は StarsInterface3 が付ける)。</summary>
    public bool SendLine(string cmd)
    {
        if (_closed) return false;
        try
        {
            _if.Send(cmd);
            return true;
        }
        catch (Exception ex) when (ex is System.Net.Sockets.SocketException or ObjectDisposedException or InvalidOperationException)
        {
            Console.Error.WriteLine($"[stars] send failed ({NodeName}): {ex.Message}");
            return false;
        }
    }

    public void Send(string cmd) => SendLine(cmd);

    /// <summary>
    /// 送信して、"@" で始まる応答が来るまで待つ。
    /// 途中で来た他のメッセージは onOther へ渡す。タイムアウト/切断なら null。
    /// </summary>
    public (string from, string to, string mess)? Act(string cmd, Action<string, string, string>? onOther)
    {
        SendLine(cmd);
        while (true)
        {
            var m = ReadMessage(TimeoutSec * 1000);
            if (m == null) return null;
            if (m.Value.mess.StartsWith('@')) return m;
            onOther?.Invoke(m.Value.from, m.Value.to, m.Value.mess);
        }
    }

    /// <summary>1 メッセージ読む。タイムアウト/切断なら null。</summary>
    public (string from, string to, string mess)? ReadMessage(int timeoutMs)
    {
        if (_queue.TryTake(out var m)) return m;
        if (_closed) return null;
        // 切断通知でも起きるよう、短い間隔で切断を確認しながら待つ
        var end = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            long left = end - Environment.TickCount64;
            if (left <= 0) return null;
            if (_queue.TryTake(out m, (int)Math.Min(left, 100))) return m;
            if (_closed) return _queue.TryTake(out m) ? m : null;
        }
    }

    /// <summary>
    /// Mainloop 用: 溜まっているメッセージを全部 handler(from,to,mess) へ渡す。
    /// 戻り値 false = 相手が切断した(未処理分は渡し終えている)。
    /// </summary>
    public bool Pump(Action<string, string, string> handler)
    {
        while (_queue.TryTake(out var m)) handler(m.from, m.to, m.mess);
        return !_closed;
    }

    /// <summary>"quit" を送って切断する。</summary>
    public void Dispose()
    {
        if (_if.IsConnected) SendLine("quit");
        _closed = true;
        _if.Dispose();
    }
}

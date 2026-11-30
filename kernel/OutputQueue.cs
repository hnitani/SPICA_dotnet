using System.Net.Sockets;

namespace StarsKernel;

/// <summary>
/// クライアントごとの送信待ちデータ。ノンブロッキングソケットに書き込める分だけ送り、
/// 残りは保持して次回の書き込み可能通知で送る(遅いクライアントでサーバー全体を止めない)。
/// </summary>
internal sealed class OutputQueue
{
    private readonly Queue<byte[]> _chunks = new();
    private int _offset;

    // 未送信データがある間、最後に何かを送れた(または送信待ちが始まった)時刻(ms)
    private long _lastProgress;

    public long PendingBytes { get; private set; }
    public bool HasPending => _chunks.Count > 0;

    public void Enqueue(byte[] data)
    {
        if (data.Length == 0) return;
        if (_chunks.Count == 0) _lastProgress = Environment.TickCount64;
        _chunks.Enqueue(data);
        PendingBytes += data.Length;
    }

    /// <summary>未送信データがあるのに、timeoutMs の間まったく送れていないか。</summary>
    public bool IsStalled(long nowMs, long timeoutMs) => HasPending && nowMs - _lastProgress > timeoutMs;

    /// <summary>送れるだけ送る。接続が壊れていれば false。</summary>
    public bool Flush(Socket s)
    {
        while (_chunks.Count > 0)
        {
            byte[] c = _chunks.Peek();
            int sent;
            try { sent = s.Send(c, _offset, c.Length - _offset, SocketFlags.None, out var err);
                  if (err == SocketError.WouldBlock) return true;
                  if (err != SocketError.Success) return false; }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock) { return true; }
            catch (SocketException) { return false; }
            catch (ObjectDisposedException) { return false; }

            _offset += sent;
            PendingBytes -= sent;
            if (sent > 0) _lastProgress = Environment.TickCount64;
            if (_offset >= c.Length)
            {
                _chunks.Dequeue();
                _offset = 0;
            }
        }
        return true;
    }
}

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace StarsKernel.Manager;

/// <summary>
/// manager からカーネル自身への接続。外部に公開されないループバックのソケット対を作り、
/// 片方をカーネルのノードとして直接登録する(認証・ホスト許可の判定は通らない)。
/// 外部のプロセスは、この接続の相手になれない。
/// 受信は専用スレッドが行に分けてキューに積み、manager のスレッドが Pump で取り出す。
/// </summary>
internal sealed class InternalLink : IDisposable
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false);

    private readonly Socket _sock;
    private readonly AutoResetEvent _signal;
    private readonly ConcurrentQueue<(string from, string to, string mess)> _queue = new();
    private readonly object _sendLock = new();
    private volatile bool _closed;

    private InternalLink(Socket sock, AutoResetEvent signal)
    {
        _sock = sock;
        _signal = signal;
    }

    /// <summary>
    /// カーネルにノード nodeName として接続する。ノード名が使用中・不正なら null。
    /// signal は、メッセージ到着または切断のたびに Set される。
    /// </summary>
    public static InternalLink? Connect(StarsServer server, string nodeName, AutoResetEvent signal)
    {
        if (!TryCreatePair(out var client, out var serverSide)) return null;

        bool attached;
        try
        {
            var task = server.AttachInternalNode(nodeName, serverSide!);
            attached = task.Wait(5000) && task.Result;
        }
        catch (Exception) { attached = false; }
        return attached ? Start(client!, signal) : Fail(client!);
    }

    private static InternalLink? Fail(Socket client)
    {
        try { client.Close(); } catch (Exception) { }
        return null;
    }

    private static InternalLink Start(Socket client, AutoResetEvent signal)
    {
        var link = new InternalLink(client, signal);
        new Thread(link.ReadLoop) { IsBackground = true, Name = "manager-link" }.Start();
        return link;
    }

    /// <summary>
    /// ループバックのソケット対を作る。待ち受けは一時的で、受け付けた接続が自分の接続
    /// (相手のポート番号が一致)であることを確認する。
    /// </summary>
    internal static bool TryCreatePair(out Socket? client, out Socket? serverSide)
    {
        client = null;
        serverSide = null;
        using var listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen(4);
            var c = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            c.Connect(listener.LocalEndPoint!);
            int myPort = ((IPEndPoint)c.LocalEndPoint!).Port;

            for (int i = 0; i < 8; i++)
            {
                var s = listener.Accept();
                if (((IPEndPoint)s.RemoteEndPoint!).Port == myPort)
                {
                    c.NoDelay = true;
                    client = c;
                    serverSide = s;
                    return true;
                }
                s.Close();   // 他のプロセスの接続は捨てる
            }
            c.Close();
            return false;
        }
        catch (SocketException) { return false; }
    }

    /// <summary>"from>to message" の行を、キューに積む。形式が違う行は捨てる。</summary>
    private void ReadLoop()
    {
        var buf = new byte[4096];
        var pending = new StringBuilder();
        var decoder = Utf8.GetDecoder();
        var chars = new char[4096];
        try
        {
            while (true)
            {
                int n = _sock.Receive(buf);
                if (n <= 0) break;
                int cn = decoder.GetChars(buf, 0, n, chars, 0);
                pending.Append(chars, 0, cn);

                string all = pending.ToString();
                int start = 0, nl;
                while ((nl = all.IndexOf('\n', start)) >= 0)
                {
                    Enqueue(all[start..nl].TrimEnd('\r'));
                    start = nl + 1;
                }
                pending.Clear().Append(all, start, all.Length - start);
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
        finally
        {
            _closed = true;
            _signal.Set();
        }
    }

    private void Enqueue(string line)
    {
        int gt = line.IndexOf('>');
        if (gt <= 0) return;
        string from = line[..gt].TrimEnd();
        string rest = line[(gt + 1)..].TrimStart();
        int sp = rest.IndexOf(' ');
        string to = sp < 0 ? rest : rest[..sp];
        string mess = sp < 0 ? "" : rest[(sp + 1)..].TrimStart();
        if (from.Length == 0 || to.Length == 0) return;
        _queue.Enqueue((from, to, mess));
        _signal.Set();
    }

    /// <summary>送信する(末尾の改行はここで付ける)。切断済みなら false。</summary>
    public bool Send(string line)
    {
        if (_closed) return false;
        try
        {
            lock (_sendLock) _sock.Send(Utf8.GetBytes(line + "\n"));
            return true;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return false;
        }
    }

    /// <summary>溜まっているメッセージを handler(from,to,mess) へ渡す。戻り値 false = 切断された。</summary>
    public bool Pump(Action<string, string, string> handler)
    {
        while (_queue.TryDequeue(out var m)) handler(m.from, m.to, m.mess);
        return !_closed;
    }

    public void Dispose()
    {
        _closed = true;
        try { _sock.Close(); } catch (Exception) { }
    }
}

using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Ctxx01fSim;

/// <summary>
/// 仮想装置の TCP サーバー。1 本のスレッドで、接続の受け付けとコマンドの処理を行う。
/// 実機と同じく同時に 8 接続まで。装置の状態は全接続で共通。
/// </summary>
internal sealed class SimServer
{
    private const int MaxClients = 8;
    private const int MaxLine = 4096;
    private const int DebugReplyLength = 200;

    private sealed class Client
    {
        public required Socket Socket;
        public required string Name;
        public readonly StringBuilder Buffer = new();
        public bool Closed;
    }

    private readonly VirtualCt _device;
    private readonly bool _debug;
    private readonly List<Client> _clients = new();
    private volatile bool _stop;

    public SimServer(VirtualCt device, bool debug)
    {
        _device = device;
        _debug = debug;
    }

    public void RequestStop() => _stop = true;

    /// <summary>RequestStop まで処理を続ける。待ち受けに失敗したら SocketException。</summary>
    public void Run(IPAddress address, int port)
    {
        using var listener = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        listener.Bind(new IPEndPoint(address, port));
        listener.Listen(MaxClients);
        Console.WriteLine($"Virtual CT listening on {listener.LocalEndPoint}.");
        var rx = new byte[1024];
        try
        {
            while (!_stop)
            {
                var ready = new List<Socket>(_clients.Count + 1) { listener };
                ready.AddRange(_clients.Select(c => c.Socket));
                Socket.Select(ready, null, null, 5000);      // 5ms

                if (ready.Contains(listener)) Accept(listener);
                foreach (var c in _clients.ToArray())
                    if (ready.Contains(c.Socket)) Receive(c, rx);
                _device.Update();
                foreach (var c in _clients) Process(c);      // 装置が忙しい間にたまった分

                foreach (var c in _clients.Where(c => c.Closed).ToArray())
                {
                    Console.WriteLine($"Disconnected: {c.Name}");
                    c.Socket.Dispose();
                    _clients.Remove(c);
                }
            }
        }
        finally
        {
            foreach (var c in _clients) c.Socket.Dispose();
            _clients.Clear();
        }
    }

    private void Accept(Socket listener)
    {
        var s = listener.Accept();
        string name = s.RemoteEndPoint?.ToString() ?? "?";
        if (_clients.Count >= MaxClients)
        {
            Console.Error.WriteLine($"Refused (already {MaxClients} connections): {name}");
            s.Dispose();
            return;
        }
        s.NoDelay = true;
        s.SendTimeout = 10000;                               // 読まない相手に止められないように
        _clients.Add(new Client { Socket = s, Name = name });
        Console.WriteLine($"Connected: {name}");
    }

    private void Receive(Client c, byte[] rx)
    {
        try
        {
            int n = c.Socket.Receive(rx);
            if (n == 0) { c.Closed = true; return; }
            c.Buffer.Append(Encoding.UTF8.GetString(rx, 0, n));
        }
        catch (SocketException) { c.Closed = true; }
    }

    private void Process(Client c)
    {
        string s;
        int idx;
        while (!c.Closed && !_device.Busy && (idx = (s = c.Buffer.ToString()).IndexOf('\n')) >= 0)
        {
            c.Buffer.Remove(0, idx + 1);
            string cmd = s[..idx].Trim();
            if (cmd.Length == 0) continue;
            _device.Update();                                // 先に経過時間を反映する
            if (_debug) Console.WriteLine($"RCV {c.Name}: {cmd}");
            string? reply = _device.Handle(cmd);
            if (reply != null) Send(c, reply);
        }
        if (c.Buffer.Length > MaxLine && !_device.Busy) c.Buffer.Clear();
    }

    private void Send(Client c, string reply)
    {
        try
        {
            var b = Encoding.UTF8.GetBytes(reply + "\r\n");
            for (int sent = 0; sent < b.Length;) sent += c.Socket.Send(b, sent, b.Length - sent, SocketFlags.None);
            if (_debug)
                Console.WriteLine($"SND {c.Name}: " + (reply.Length <= DebugReplyLength ? reply
                    : $"{reply[..DebugReplyLength]} ... ({reply.Length} characters)"));
        }
        catch (SocketException) { c.Closed = true; }
    }
}

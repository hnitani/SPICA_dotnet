using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nd261Sim;

/// <summary>
/// 仮想装置の TCP サーバー。1 本のスレッドで、接続の受け付けと制御文字の処理を行う。
/// 同時に 8 接続まで。装置の測定値は全接続で共通。中断 (DC3) の状態は接続ごと。
/// </summary>
internal sealed class SimServer
{
    private const int MaxClients = 8;

    private sealed class Client
    {
        public required Socket Socket;
        public required string Name;
        public readonly VirtualNd261.Session Session = new();
        public bool Closed;
    }

    private readonly VirtualNd261 _device;
    private readonly bool _debug;
    private readonly List<Client> _clients = new();
    private volatile bool _stop;

    public SimServer(VirtualNd261 device, bool debug)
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
        Console.WriteLine($"Virtual ND261 listening on {listener.LocalEndPoint}.");
        var rx = new byte[1024];
        try
        {
            while (!_stop)
            {
                var ready = new List<Socket>(_clients.Count + 1) { listener };
                ready.AddRange(_clients.Select(c => c.Socket));
                Socket.Select(ready, null, null, 100_000);   // 100ms

                if (ready.Contains(listener)) Accept(listener);
                foreach (var c in _clients.ToArray())
                    if (ready.Contains(c.Socket)) Receive(c, rx);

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
        s.SendTimeout = 1000;                                // 読まない相手に止められないように
        _clients.Add(new Client { Socket = s, Name = name });
        Console.WriteLine($"Connected: {name}");
    }

    private void Receive(Client c, byte[] rx)
    {
        int n;
        try
        {
            n = c.Socket.Receive(rx);
            if (n == 0) { c.Closed = true; return; }
        }
        catch (SocketException) { c.Closed = true; return; }

        // コマンドは 1 バイトの制御文字で、区切りは無い
        for (int i = 0; i < n && !c.Closed; i++)
        {
            if (_debug) Console.WriteLine($"RCV {c.Name}: 0x{rx[i]:X2}");
            string? reply = _device.Handle(rx[i], c.Session);
            if (reply != null) Send(c, reply);
        }
    }

    private void Send(Client c, string line)
    {
        try
        {
            var b = Encoding.UTF8.GetBytes(line + "\r\n");
            for (int sent = 0; sent < b.Length;) sent += c.Socket.Send(b, sent, b.Length - sent, SocketFlags.None);
            if (_debug) Console.WriteLine($"SND {c.Name}: {line}");
        }
        catch (SocketException) { c.Closed = true; }
    }
}

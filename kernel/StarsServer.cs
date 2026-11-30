using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using static StarsKernel.ErrorCodes;
using static StarsKernel.PerlCompat;

namespace StarsKernel;

/// <summary>
/// STARS Server (takaserv) の C# 移植。Perl 版 kernel_perl/takaserv と同じ
/// シングルスレッド select ループ構造・同じメッセージ書式を維持している。
/// 設定は <see cref="ServerConfig"/>、各種判定は <see cref="AccessControl"/>、
/// イベント通知先は <see cref="EventSubscriptions"/> が担当する。
/// </summary>
internal sealed class StarsServer
{
    private const int RndMax = 10000;

    /// <summary>改行が来ないまま溜め込める入力の上限(超えたクライアントは切断)。</summary>
    private const int MaxInputBuffer = 64 * 1024;
    /// <summary>未送信データの上限(超えたクライアントは切断)。</summary>
    private const long MaxPendingOutput = 1024 * 1024;
    /// <summary>登録行("ノード名 鍵")として受け付ける入力の上限(未登録のクライアント用)。</summary>
    private const int MaxRegistrationLine = 1024;
    /// <summary>接続してからノード登録を完了するまでの猶予(ミリ秒)。超えると切断する。</summary>
    private const long RegistrationTimeoutMs = 60_000;
    /// <summary>未送信データがあるのに、この時間まったく送れなかったクライアントは切断する(ミリ秒)。</summary>
    private const long StallTimeoutMs = 30_000;
    /// <summary>Debugger ノードの未送信データがこれを超えたら、コピーの送信を一時的に止める(切断はしない)。</summary>
    private const long DebuggerCopyLimit = 256 * 1024;
    /// <summary>TCP keepalive の開始までの無通信時間・再送間隔(秒)・再送回数。</summary>
    private const int KeepAliveTimeSec = 60;
    private const int KeepAliveIntervalSec = 10;
    private const int KeepAliveRetryCount = 3;

    private static readonly Regex LineRegex = new(@"([^\r\n]*)\r*\n", RegexOptions.Compiled);
    private static readonly Regex QuitRegex = new(@"^(exit|quit)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex FromPrefixRegex = new(@"^([a-zA-Z_0-9.\-]+)>", RegexOptions.Compiled);
    private static readonly Regex ToNodeRegex = new(@"^([a-zA-Z_0-9.\-]+)" + Ws + "*", RegexOptions.Compiled);
    private static readonly Regex ValidNodeRegex = new(@"^[a-zA-Z_0-9.\-]+$", RegexOptions.Compiled);
    private static readonly Regex NameRegex = new(@"^([a-zA-Z_0-9.\-]+)", RegexOptions.Compiled);

    private readonly int _port;
    private readonly ServerConfig _config;
    private readonly AccessControl _access;
    private readonly EventSubscriptions _subs = new();

    private readonly Dictionary<string, Socket> _node = new(StringComparer.OrdinalIgnoreCase);          // node name -> socket
    private readonly Dictionary<Socket, string> _nodeH = new();         // socket -> node name
    private readonly Dictionary<Socket, string> _nodeBuf = new();       // input buffer
    private readonly Dictionary<Socket, int> _nodeIdKey = new();        // key number sent to client
    private readonly Dictionary<string, string> _shareBase = new(StringComparer.OrdinalIgnoreCase);     // shared child name -> shared node name
    private readonly List<Socket> _readable = new();                    // connected client sockets
    private readonly Dictionary<Socket, OutputQueue> _out = new();      // pending output per client
    private readonly HashSet<Socket> _debuggers = new();                // sockets of debugger nodes (kernel.json DebuggerNodes)
    private readonly HashSet<Socket> _toDrop = new();                   // clients to disconnect (send failure / overflow)
    private readonly Dictionary<Socket, long> _acceptedAt = new();      // unregistered socket -> accept time (ticks, ms)
    private readonly Dictionary<Socket, string> _hostOf = new();        // socket -> resolved host name
    private readonly List<(Socket Sock, Task<string> Task)> _resolving = new(); // reverse lookup in progress
    private readonly Dictionary<Socket, int> _debuggerSkipped = new();  // debugger socket -> skipped copies while slow
    private long _lastHousekeeping;

    // 組み込みの manager など、同じプロセス内から登録するノードの要求(別スレッドから積まれる)
    private readonly ConcurrentQueue<(string Name, Socket Sock, bool ReceiveAll, TaskCompletionSource<bool> Done)> _attachRequests = new();

    // Stop() から select を即座に起こすためのソケット
    private readonly Socket _wake = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
    private volatile bool _stop;

    public StarsServer(int port, string libDir, string keyDir, KernelConfig config)
    {
        _port = port;
        _config = new ServerConfig(libDir, keyDir, config);
        _access = new AccessControl(_config);
        _wake.Bind(new IPEndPoint(IPAddress.Loopback, 0));
    }

    /// <summary>メインループを終了させる(別スレッド/シグナルハンドラから呼べる)。</summary>
    public void Stop()
    {
        _stop = true;
        Wake();
    }

    /// <summary>停止要求を受けたか(組み込みのノードが、停止による切断を区別するために使う)。</summary>
    public bool IsStopping => _stop;

    /// <summary>select を即座に起こす(別スレッドから呼べる)。</summary>
    private void Wake()
    {
        try { _wake.SendTo(new byte[1], _wake.LocalEndPoint!); }
        catch (Exception) { }
    }

    // ===== main loop =========================================================
    public int Run()
    {
        _config.LogSummary();

        Socket listener;
        try
        {
            listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            // Perl の Reuse => 1。Windows では SO_REUSEADDR が二重バインドを許すため使わない。
            if (!OperatingSystem.IsWindows())
                listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Bind(new IPEndPoint(IPAddress.Any, _port));
            listener.Listen(5);
        }
        catch (SocketException ex)
        {
            Logger.Error("listen_failed", ("port", _port), ("error", ex.Message));
            FailPendingAttachRequests();
            return 255;
        }
        Logger.Info("server_started", ("port", _port), ("lib", _config.LibDir), ("keys", _config.KeyDir));

        var buf = new byte[512];
        while (!_stop)
        {
            var ready = new List<Socket>(_readable.Count + 2) { listener, _wake };
            ready.AddRange(_readable.Where(s => !IsResolving(s)));
            var writable = _out.Where(kv => kv.Value.HasPending).Select(kv => kv.Key).ToList();
            try { Socket.Select(ready, writable.Count > 0 ? writable : null, null, 2_000_000); }
            catch (SocketException ex)
            {
                Logger.Error("select_failed", ("error", ex.Message));
                Thread.Sleep(100); // エラーが続いても CPU を使い切らない
                continue;
            }
            catch (ObjectDisposedException) { continue; }

            // 書き込み可能になったクライアントの未送信分を送る
            foreach (var w in writable)
                if (_out.TryGetValue(w, out var q) && !q.Flush(w)) _toDrop.Add(w);

            foreach (var s in ready)
            {
                if (ReferenceEquals(s, listener))
                {
                    AcceptClient(listener);
                    continue;
                }
                if (ReferenceEquals(s, _wake))
                {
                    try { _wake.Receive(buf); } catch (SocketException) { }
                    continue;
                }

                // 同じバッチ内で既に閉じられたソケットは読み込み失敗扱い(Perlのsysread失敗と同じ)
                int n = 0;
                if (_readable.Contains(s))
                {
                    try { n = s.Receive(buf); }
                    catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock) { continue; }
                    catch (SocketException) { n = 0; }
                    catch (ObjectDisposedException) { n = 0; }
                }

                if (n > 0)
                {
                    _nodeBuf[s] = (_nodeBuf.GetValueOrDefault(s) ?? "") + Bytes.GetString(buf, 0, n);
                    ProcessLines(s);
                }
                else
                {
                    DelNode(s);
                    CloseSocket(s);
                }
            }

            CompleteResolutions();
            ProcessAttachRequests();
            DropMarkedClients();
            Housekeeping();
        }

        Shutdown(listener);
        return 0;
    }

    private void Shutdown(Socket listener)
    {
        Logger.Info("server_stopping", ("clients", _readable.Count));
        listener.Close();
        FailPendingAttachRequests();
        foreach (var s in _readable.ToList()) CloseSocket(s); // 未送信分を可能な限り送ってから閉じる
        _wake.Close();
    }

    // ===== in-process nodes ==================================================
    /// <summary>
    /// 同じプロセス内のコンポーネント(manager, syslogger)を、ノード name として登録する(別スレッドから呼べる)。
    /// serverSide は、相手側とつながったソケットで、受け取ったサーバーが所有する。
    /// 外部からの接続ではないので、ホスト許可・鍵の確認は行わない。
    /// ノード名が不正または使用中なら false(ソケットは閉じる)。
    /// receiveAll なら、DebuggerNodes の指定が無くても全メッセージのコピーを受け取る。
    /// </summary>
    public Task<bool> AttachInternalNode(string name, Socket serverSide, bool receiveAll = false)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _attachRequests.Enqueue((name, serverSide, receiveAll, done));
        Wake();
        return done.Task;
    }

    private void ProcessAttachRequests()
    {
        while (_attachRequests.TryDequeue(out var r))
        {
            bool ok = AttachInternal(r.Name, r.Sock, r.ReceiveAll);
            if (!ok) { try { r.Sock.Close(); } catch (Exception) { } }
            r.Done.SetResult(ok);
        }
    }

    /// <summary>停止時・起動失敗時に、待っている要求を失敗で終わらせる。</summary>
    private void FailPendingAttachRequests()
    {
        while (_attachRequests.TryDequeue(out var r))
        {
            try { r.Sock.Close(); } catch (Exception) { }
            r.Done.SetResult(false);
        }
    }

    private bool AttachInternal(string node, Socket sock, bool receiveAll)
    {
        if (!ValidNodeRegex.IsMatch(node) || _node.ContainsKey(node))
        {
            Logger.Warn("internal_node_refused", ("node", node),
                ("reason", ValidNodeRegex.IsMatch(node) ? "already_exists" : "invalid_node_name"));
            return false;
        }

        _config.ReloadIfChanged();
        sock.NoDelay = true;
        sock.Blocking = false;
        _readable.Add(sock);
        _out[sock] = new OutputQueue();
        _nodeBuf[sock] = "";
        _hostOf[sock] = "localhost";

        _node[node] = sock;
        _nodeH[sock] = node;
        if (receiveAll || _config.IsDebuggerNode(node)) _debuggers.Add(sock);
        Logger.Info("node_connected", ("node", node), ("host", "localhost"), ("internal", true));

        // 接続通知(_Connected)だけ送る。登録完了の応答("Ok:")は、組み込み側が待たないので送らない
        string real = _config.AliasOf(node);
        foreach (var owner in WatchersOf(real))
            PrintH(NodeSocketOf(owner), $"{real}>{owner} _Connected\n");
        return true;
    }

    /// <summary>送信失敗・未送信データ超過のクライアントを切断する。</summary>
    private void DropMarkedClients()
    {
        if (_toDrop.Count == 0) return;
        foreach (var s in _toDrop.ToList())
        {
            if (!_readable.Contains(s)) continue;
            Logger.Warn("client_dropped", ("ip", GetHostAddr(s)), ("node", _nodeH.GetValueOrDefault(s) ?? ""), ("reason", "send_failure_or_backlog"));
            DelNode(s);
            CloseSocket(s);
        }
        _toDrop.Clear();
    }

    private void AcceptClient(Socket listener)
    {
        Socket newSock;
        try { newSock = listener.Accept(); }
        catch (SocketException ex)
        {
            Logger.Warn("accept_failed", ("error", ex.Message));
            return;
        }

        newSock.NoDelay = true;
        newSock.Blocking = false;
        EnableKeepAlive(newSock);
        _readable.Add(newSock);
        _out[newSock] = new OutputQueue();
        _acceptedAt[newSock] = Environment.TickCount64;

        // 逆引きは非同期で行い、完了するまでこのソケットだけを待たせる(メインループは止めない)
        string ip = GetHostAddr(newSock);
        var task = HostResolver.GetHostNameAsync(ip);
        if (task.IsCompleted)
        {
            FinishAccept(newSock, ip, task.Result);
            return;
        }
        _resolving.Add((newSock, task));
        task.ContinueWith(_ => Wake(), TaskScheduler.Default);
    }

    private bool IsResolving(Socket s)
    {
        foreach (var r in _resolving) if (ReferenceEquals(r.Sock, s)) return true;
        return false;
    }

    /// <summary>逆引きが終わった接続の受け付け処理を続ける。</summary>
    private void CompleteResolutions()
    {
        if (_resolving.Count == 0) return;
        foreach (var r in _resolving.Where(x => x.Task.IsCompleted).ToList())
        {
            _resolving.Remove(r);
            if (!_readable.Contains(r.Sock)) continue;
            FinishAccept(r.Sock, GetHostAddr(r.Sock), r.Task.Result);
        }
    }

    private void FinishAccept(Socket newSock, string ip, string host)
    {
        _hostOf[newSock] = host;
        _config.ReloadIfChanged();
        if (!_access.IsHostAllowed(host, ip))
        {
            Logger.Warn("connection_refused", ("host", host), ("ip", ip), ("reason", "host_not_allowed"));
            PrintH(newSock, $"System> {Er(BadHost, $"Bad host. {host}")}\n");
            CloseSocket(newSock);
            return;
        }

        int key = Random.Shared.Next(RndMax);
        _nodeBuf[newSock] = "";
        _nodeIdKey[newSock] = key;
        Logger.Debug("connection_accepted", ("host", host), ("ip", ip));
        PrintH(newSock, key + "\n");
    }

    /// <summary>死んだ接続(ケーブル抜け・電源断など)を検出するため、TCP keepalive を有効にする。</summary>
    private static void EnableKeepAlive(Socket s)
    {
        try
        {
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, KeepAliveTimeSec);
            s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, KeepAliveIntervalSec);
            s.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, KeepAliveRetryCount);
        }
        catch (Exception ex) when (ex is SocketException or PlatformNotSupportedException or ObjectDisposedException)
        {
            Logger.Warn("keepalive_failed", ("error", ex.Message));
        }
    }

    /// <summary>約1秒ごとの定期処理: 設定ファイルの自動再読み込み、登録タイムアウト、送信停止の検出。</summary>
    private void Housekeeping()
    {
        long now = Environment.TickCount64;
        if (now - _lastHousekeeping < 1000) return;
        _lastHousekeeping = now;

        _config.ReloadIfChanged();

        foreach (var (s, t) in _acceptedAt.ToList())
        {
            if (now - t <= RegistrationTimeoutMs) continue;
            if (!_readable.Contains(s)) { _acceptedAt.Remove(s); continue; }
            Logger.Warn("registration_timeout", ("ip", GetHostAddr(s)), ("seconds", RegistrationTimeoutMs / 1000));
            PrintH(s, $"System> {Er(RegistrationTimeout, "Registration timeout.")}\n");
            DelNode(s);
            CloseSocket(s);
        }

        foreach (var (s, q) in _out.ToList())
        {
            if (!q.IsStalled(now, StallTimeoutMs) || !_readable.Contains(s)) continue;
            Logger.Warn("client_dropped", ("ip", GetHostAddr(s)), ("node", _nodeH.GetValueOrDefault(s) ?? ""), ("reason", "send_stalled"), ("seconds", StallTimeoutMs / 1000));
            DelNode(s);
            CloseSocket(s);
        }
    }

    private void ProcessLines(Socket s)
    {
        while (_nodeBuf.TryGetValue(s, out var pending))
        {
            var m = LineRegex.Match(pending);
            if (!m.Success) break;
            _nodeBuf[s] = pending.Remove(m.Index, m.Length);
            string line = m.Groups[1].Value;

            if (QuitRegex.IsMatch(line))
            {
                DelNode(s);
                CloseSocket(s);
            }
            else if (_nodeH.ContainsKey(s))
            {
                SendMes(s, line);
            }
            else if (!AddNode(s, line))
            {
                _nodeBuf.Remove(s);
                _nodeIdKey.Remove(s);
                CloseSocket(s);
            }
        }

        // 改行の来ない巨大な入力を溜め込むクライアントは切断する
        int limit = _nodeH.ContainsKey(s) ? MaxInputBuffer : MaxRegistrationLine;
        if (_nodeBuf.TryGetValue(s, out var rest) && rest.Length > limit)
        {
            Logger.Warn("client_dropped", ("ip", GetHostAddr(s)), ("node", _nodeH.GetValueOrDefault(s) ?? ""), ("reason", "input_overflow"));
            DelNode(s);
            CloseSocket(s);
        }
    }

    private void CloseSocket(Socket s)
    {
        // 閉じる前に、送れる分(エラーメッセージ等)を最後に送る
        if (_out.Remove(s, out var q)) q.Flush(s);
        _readable.Remove(s);
        _toDrop.Remove(s);
        _acceptedAt.Remove(s);
        _hostOf.Remove(s);
        _debuggerSkipped.Remove(s);
        _resolving.RemoveAll(r => ReferenceEquals(r.Sock, s));
        try { s.Close(); } catch (Exception) { }
    }

    // ===== output ============================================================
    /// <summary>
    /// printh: 宛先へ送信し、Debugger ノード(kernel.json の DebuggerNodes)があれば同じ内容を複製送信する
    /// (宛先自身が Debugger のときは二重に送らない)。
    /// </summary>
    private void PrintH(Socket? handle, string text)
    {
        Send(handle, text);
        CopyToDebuggers(handle, text);
    }

    /// <summary>except 以外のすべての Debugger ノードへ、コピーを送る。</summary>
    private void CopyToDebuggers(Socket? except, string text)
    {
        foreach (var dbg in _debuggers.ToList())
            if (!ReferenceEquals(dbg, except)) SendCopy(dbg, text);
    }

    /// <summary>
    /// Debugger ノードへのコピー送信。Debugger が遅くて未送信データが溜まったときは、
    /// 切断せずにコピーだけを捨てる(本来の通信を止めない)。回復したら再開する。
    /// </summary>
    private void SendCopy(Socket dbg, string text)
    {
        if (!_out.TryGetValue(dbg, out var q)) return;
        string name = _nodeH.GetValueOrDefault(dbg) ?? "?";
        if (q.PendingBytes > DebuggerCopyLimit)
        {
            int n = _debuggerSkipped.GetValueOrDefault(dbg);
            if (n == 0) Logger.Warn("debugger_slow", ("node", name));
            _debuggerSkipped[dbg] = n + 1;
            return;
        }
        if (_debuggerSkipped.Remove(dbg, out int skipped))
            Logger.Warn("debugger_recovered", ("node", name), ("skipped", skipped));
        Send(dbg, text);
    }

    private void Send(Socket? handle, string text)
    {
        if (handle == null || !_out.TryGetValue(handle, out var q)) return; // 閉じ済みは無視
        q.Enqueue(Bytes.GetBytes(text));
        if (!q.Flush(handle) || q.PendingBytes > MaxPendingOutput) _toDrop.Add(handle);
    }

    private static string GetHostAddr(Socket s)
    {
        try { return ((IPEndPoint)s.RemoteEndPoint!).Address.MapToIPv4().ToString(); }
        catch (Exception) { return ""; }
    }

    // ===== message routing ===================================================
    private void SendMes(Socket handle, string buf)
    {
        string fromnodes = _nodeH[handle];
        string fromnode = fromnodes;

        var fm = FromPrefixRegex.Match(buf);
        if (fm.Success)
        {
            fromnode = fm.Groups[1].Value;
            buf = buf[fm.Length..];
        }

        var tm = ToNodeRegex.Match(buf);
        if (!tm.Success)
        {
            PrintH(handle, $"System>{Disp(fromnode)}> @\n");
            return;
        }
        string tonodes = _config.ResolveAlias(tm.Groups[1].Value);
        buf = buf[tm.Length..];

        if (buf.Length > 0 && buf[0] != '@' && _access.IsCommandDenied(fromnodes, tonodes, buf))
        {
            if (buf[0] != '_')
                PrintH(handle, $"System>{Disp(fromnode)} @{buf} {Er(CommandDenied, "Command denied.")}\n");
            return;
        }

        string tonode = NodeNameOf(tonodes);
        if (tonode.Equals("System", StringComparison.OrdinalIgnoreCase))
        {
            // System あての要求はどこへも中継しないので、記録に残るようにここでコピーする
            // (Perl版には無い。送信元が Debugger のときは、自分の要求を送り返さない)
            CopyToDebuggers(handle, $"{_config.AliasOf(fromnode)}>{tonodes} {buf}\n");
            SystemCommands(handle, fromnode, buf);
            return;
        }

        // 完全一致(共有ノードの子 "share1.20261117132000" など)を優先し、無ければドット前のノード名へ
        var tonodeh = _node.GetValueOrDefault(tonodes) ?? _node.GetValueOrDefault(tonode);
        if (tonodeh == null)
        {
            if (!(buf.Length > 0 && (buf[0] == '_' || buf[0] == '@')))
                PrintH(handle, $"System>{Disp(fromnode)} @{buf} {Er(NodeDown, $"{tonode} is down.")}\n");
            return;
        }

        PrintH(tonodeh, $"{_config.AliasOf(fromnode)}>{tonodes} {buf}\n");
    }

    /// <summary>"Dev1.pm1" のようなキーからドット以降を除いたノード名。</summary>
    private static string NodeNameOf(string key)
    {
        int dot = key.IndexOf('.');
        return dot >= 0 ? key[..dot] : key;
    }

    private Socket? NodeSocketOf(string key) =>
        _node.GetValueOrDefault(key) ?? _node.GetValueOrDefault(NodeNameOf(key));

    /// <summary>
    /// name を監視している通知先。共有ノードの子の場合は、共有ノード名(share1)を
    /// 監視している通知先にも届ける。
    /// </summary>
    private List<string> WatchersOf(string name)
    {
        var owners = _subs.OwnersWatching(name);
        if (_shareBase.TryGetValue(name, out var shared))
            foreach (var o in _subs.OwnersWatching(shared))
                if (!owners.Contains(o)) owners.Add(o);
        return owners;
    }

    /// <summary>System からの応答に出す名前。共有ノードの子は、自動付与部分を隠して共有ノード名にする。</summary>
    private string Disp(string name) => _shareBase.GetValueOrDefault(name, name);

    /// <summary>共有ノード名に対する、重複しない子ノード名(share1.yyyyMMddHHmmss)を作る。</summary>
    private string NewChildName(string shared)
    {
        string stamp = DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
        string name = $"{shared}.{stamp}";
        for (int n = 2; _node.ContainsKey(name); n++) name = $"{shared}.{stamp}-{n}";
        return name;
    }

    // ===== System commands ===================================================
    private static bool IsCommand(string cmd, string name) => cmd.Equals(name, StringComparison.OrdinalIgnoreCase);
    private static bool HasCommand(string cmd, string prefix) => cmd.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    private static readonly string[] AdminCommands =
        { "disconnect" };

    private static bool IsAdminCommand(string cmd) =>
        AdminCommands.Contains(cmd.Split(' ')[0], StringComparer.OrdinalIgnoreCase);

    /// <summary>送信元ノードが kernel.json の AdminNodes に載っているか(共有ノードの子は共有ノード名で判定)。</summary>
    private bool IsAdmin(Socket hd)
    {
        _config.ReloadIfChanged();
        string name = _nodeH[hd];
        return _config.IsAdminNode(_shareBase.GetValueOrDefault(name, name));
    }

    private void SystemCommands(Socket hd, string frn, string cmd)
    {
        if (!cmd.StartsWith('_') && IsAdminCommand(cmd) && IsAdmin(hd))
            Logger.Info("admin_command", ("node", _nodeH[hd]), ("command", cmd));

        if (cmd.StartsWith('_'))
        {
            SystemEvent(frn, cmd);
        }
        else if (IsAdminCommand(cmd) && !IsAdmin(hd))
        {
            string word = cmd.Split(' ')[0].ToLowerInvariant();
            Logger.Warn("admin_command_refused", ("node", _nodeH[hd]), ("command", word));
            PrintH(hd, $"System>{Disp(frn)} @{word} {Er(PermissionDenied, "Permission denied.")}\n");
        }
        else if (HasCommand(cmd, "disconnect "))
        {
            SystemDisconnect(hd, frn, cmd["disconnect ".Length..]);
        }
        else if (HasCommand(cmd, "flgon "))
        {
            SystemFlgOn(hd, frn, cmd["flgon ".Length..]);
        }
        else if (HasCommand(cmd, "flgoff "))
        {
            SystemFlgOff(hd, frn, cmd["flgoff ".Length..]);
        }
        else if (IsCommand(cmd, "listaliases"))
        {
            PrintH(hd, $"System>{Disp(frn)} @listaliases {_config.ListAliases()}\n");
        }
        else if (IsCommand(cmd, "listnodes"))
        {
            string nodes = string.Join(" ", _node.Keys.Order(StringComparer.OrdinalIgnoreCase).ThenBy(k => k, StringComparer.Ordinal));
            PrintH(hd, $"System>{Disp(frn)} @listnodes {nodes}\n");
        }
        else if (IsCommand(cmd, "gettime"))
        {
            string now = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            PrintH(hd, $"System>{Disp(frn)} @gettime {now}\n");
        }
        else if (IsCommand(cmd, "getmynode"))
        {
            // 接続時に登録された自分自身のノード名(共有ノードなら子ノード名)
            PrintH(hd, $"System>{Disp(frn)} @getmynode {_nodeH[hd]}\n");
        }
        else if (IsCommand(cmd, "hello"))
        {
            PrintH(hd, $"System>{Disp(frn)} @hello Nice to meet you.\n");
        }
        else if (IsCommand(cmd, "getversion"))
        {
            PrintH(hd, $"System>{Disp(frn)} @getversion {Program.Version}\n");
        }
        else if (IsCommand(cmd, "help"))
        {
            PrintH(hd, $"System>{Disp(frn)} @help flgon flgoff listaliases listnodes getmynode gettime hello getversion disconnect\n");
        }
        else if (!cmd.StartsWith('@'))
        {
            PrintH(hd, $"System>{Disp(frn)} @{cmd} {Er(CommandNotFound, "Command is not found or parameter is not enough.")}\n");
        }
    }

    private void SystemEvent(string frn, string cmd)
    {
        frn = _config.AliasOf(frn);
        foreach (var owner in WatchersOf(frn))
            PrintH(NodeSocketOf(owner), $"{frn}>{owner} {cmd}\n");
    }

    private void SystemDisconnect(Socket hd, string frn, string cmd)
    {
        var m = NameRegex.Match(cmd);
        if (!m.Success)
        {
            PrintH(hd, $"System>{Disp(frn)} @disconnect {Er(ParameterNotEnough, "Parameter is not enough.")}\n");
            return;
        }
        cmd = _config.ResolveAlias(m.Groups[1].Value);
        if (!_node.TryGetValue(cmd, out var dhandle))
        {
            PrintH(hd, $"System>{Disp(frn)} @disconnect {Er(NodeDown, $"Node {cmd} is down.")}\n");
            return;
        }

        PrintH(hd, $"System>{Disp(frn)} @disconnect {cmd}.\n");
        DelNode(dhandle);
        CloseSocket(dhandle);
    }

    private void SystemFlgOn(Socket hd, string frn, string cmd)
    {
        var m = NameRegex.Match(cmd);
        if (!m.Success)
        {
            PrintH(hd, $"System>{Disp(frn)} @flgon {Er(ParameterNotEnough, "Parameter is not enough.")}\n");
            return;
        }
        cmd = m.Groups[1].Value;
        if (!_subs.Add(frn, cmd))
        {
            PrintH(hd, $"System>{Disp(frn)} @flgon {Er(AlreadyInList, $"Node {cmd} is already in the list.")}\n");
            return;
        }
        PrintH(hd, $"System>{Disp(frn)} @flgon Node {cmd} has been registered.\n");
    }

    private void SystemFlgOff(Socket hd, string frn, string cmd)
    {
        var m = NameRegex.Match(cmd);
        if (!m.Success)
        {
            PrintH(hd, $"System>{Disp(frn)} @flgoff {Er(ParameterNotEnough, "Parameter is not enough.")}\n");
            return;
        }
        cmd = m.Groups[1].Value;
        switch (_subs.Remove(frn, cmd))
        {
            case EventSubscriptions.RemoveResult.ListVoid:
                PrintH(hd, $"System>{Disp(frn)} @flgoff {Er(ListVoid, "List is void.")}\n");
                break;
            case EventSubscriptions.RemoveResult.NotInList:
                PrintH(hd, $"System>{Disp(frn)} @flgoff {Er(NotInList, $"Node {cmd} is not in the list.")}\n");
                break;
            default:
                PrintH(hd, $"System>{Disp(frn)} @flgoff Node {cmd} has been removed.\n");
                break;
        }
    }

    // ===== node management ===================================================
    private bool AddNode(Socket handle, string buff)
    {
        var parts = SplitWs(buff);
        string node = parts.Count > 0 ? parts[0] : "";
        string idmess = parts.Count > 1 ? parts[1] : "";

        // ノード名はそのままファイル名(<node>.key / <node>.allow)になるため、安全な文字だけを許可する
        if (!ValidNodeRegex.IsMatch(node))
        {
            Logger.Warn("registration_refused", ("reason", "invalid_node_name"), ("ip", GetHostAddr(handle)));
            PrintH(handle, $"System> {Er(BadNodeOrKey, "Bad node name or key")}\n");
            return false;
        }

        string ip = GetHostAddr(handle);
        string host = _hostOf.GetValueOrDefault(handle) ?? ip;
        _config.ReloadIfChanged();

        // 共有ノード(kernel.json の ShareNodes): 同名で複数接続でき、接続ごとに子ノード名で登録される
        bool shared = _config.IsShareNode(node);

        bool reconnect = false;
        if (!shared && _node.ContainsKey(node))
        {
            if (!_access.CanReconnect(node, host))
            {
                Logger.Warn("registration_refused", ("reason", "already_exists"), ("node", node), ("host", host));
                PrintH(handle, $"System> {Er(AlreadyExists, $"{node} already exists.")}\n");
                return false;
            }
            reconnect = true;
        }
        if (!_access.IsNodeHostAllowed(node, host, ip))
        {
            Logger.Warn("registration_refused", ("reason", "bad_host"), ("node", node), ("host", host), ("ip", ip));
            PrintH(handle, $"System> {Er(BadHost, $"Bad host for {node}")}\n");
            return false;
        }
        if (!_access.IsNodeKeyValid(node, _nodeIdKey.GetValueOrDefault(handle), idmess))
        {
            Logger.Warn("registration_refused", ("reason", "bad_node_name_or_key"), ("node", node), ("host", host));
            PrintH(handle, $"System> {Er(BadNodeOrKey, "Bad node name or key")}\n");
            return false;
        }

        if (reconnect)
        {
            Logger.Debug("node_reconnected", ("node", node), ("host", host));
            var old = _node[node];
            DelNode(old);
            CloseSocket(old);
        }

        bool debugger = _config.IsDebuggerNode(node);
        if (shared)
        {
            string sharedName = node;
            node = NewChildName(sharedName);
            _shareBase[node] = sharedName;
        }

        _node[node] = handle;
        _nodeH[handle] = node;
        _acceptedAt.Remove(handle);
        if (debugger) _debuggers.Add(handle);
        Logger.Info("node_connected", ("node", node), ("host", host), ("ip", ip));
        PrintH(handle, $"System>{Disp(node)} Ok:\n");

        // Send connected message to listening nodes
        string real = _config.AliasOf(node);
        foreach (var owner in WatchersOf(real))
            PrintH(NodeSocketOf(owner), $"{real}>{owner} _Connected\n");
        return true;
    }

    private void DelNode(Socket handle)
    {
        _debuggers.Remove(handle);
        _nodeBuf.Remove(handle);
        _nodeIdKey.Remove(handle);

        // 未登録(認証前)のソケットは通知対象のノードを持たない
        if (!_nodeH.Remove(handle, out var node)) return;

        if (_node.TryGetValue(node, out var current) && ReferenceEquals(current, handle)) _node.Remove(node);
        _subs.RemoveOwnersOf(node);
        Logger.Info("node_disconnected", ("node", node));

        // Send disconnected message to listening nodes
        string real = _config.AliasOf(node);
        foreach (var owner in WatchersOf(real))
            PrintH(NodeSocketOf(owner), $"{real}>{owner} _Disconnected\n");
        _shareBase.Remove(node);
    }
}

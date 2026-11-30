using System.Globalization;
using System.Net.Sockets;
using System.Text;
using StarsKernel.Manager;
using static StarsKernel.PerlCompat;

namespace StarsKernel.Syslogger;

/// <summary>
/// kernel に組み込んだ syslogger。自身に鍵なしで接続し(<see cref="InternalLink"/> と同じソケット対)、
/// 全メッセージのコピーを受け取って、日付ごとの slogyyyy-MM-dd.txt に記録する(DebuggerNodes の指定は不要)。
/// 専用の 1 スレッドで受信と書き込みを行う。書き込みが遅いと受信も遅れ、
/// サーバーがコピーを一時的に捨てるので(debugger_slow)、メモリは増え続けない。
/// </summary>
internal sealed class SysloggerService
{
    private const long ReloadIntervalMs = 500;
    private const int PollMicroseconds = 500_000;

    private readonly StarsServer _server;
    private readonly string _configPath;
    private readonly string _node;                // ノード名の変更は再起動後に反映
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly Thread _thread;
    private SysloggerConfig _cfg;
    private List<string> _ignore = new();         // 受信行と同じ形(Bytes)にした無視ワード
    private (DateTime, long) _signature;
    private long _lastReloadCheck;
    private int _lostLines;                       // 書き込みに失敗して失った件数

    public SysloggerService(StarsServer server, string configPath, SysloggerConfig config)
    {
        _server = server;
        _configPath = configPath;
        _node = config.STARS_Node;
        _cfg = config;
        _signature = SignatureNow();
        Apply(config);
        _thread = new Thread(Run) { Name = "syslogger" };
    }

    /// <summary>
    /// 開始する。server.Run() より前に呼ぶ。接続要求をここで積むので、
    /// 後から接続するもの(manager など)のメッセージも最初から記録できる。
    /// </summary>
    public void Start()
    {
        _first = RequestConnect();
        _thread.Start();
    }

    private (Socket Sock, Task<bool> Attached)? _first;

    /// <summary>サーバーの停止後に呼ぶ。受信済みの分を書き終えるのを待つ。</summary>
    public void Stop()
    {
        _stop.Set();
        _thread.Join();
    }

    private void Run()
    {
        try
        {
            var pending = _first;
            while (true)
            {
                bool attached = pending != null && WaitAttached(pending.Value.Attached);
                if (attached)
                {
                    Logger.Info("syslogger_connected", ("node", _node), ("folder", _cfg.LogDirectory));
                    Receive(pending!.Value.Sock);
                }
                pending?.Sock.Dispose();
                if (_stop.IsSet || _server.IsStopping) return;   // 停止による切断

                if (attached) Logger.Warn("syslogger_disconnected", ("node", _node));
                else Logger.Warn("syslogger_not_connected", ("node", _node), ("retry_seconds", 15));
                if (_stop.Wait(attached ? 5_000 : 15_000)) return;
                ReloadIfChanged();
                pending = RequestConnect();
            }
        }
        catch (Exception ex)
        {
            Logger.Error("syslogger_crashed", ("error", ex.ToString()));
        }
    }

    private (Socket, Task<bool>)? RequestConnect()
    {
        if (!InternalLink.TryCreatePair(out var client, out var serverSide)) return null;
        return (client!, _server.AttachInternalNode(_node, serverSide!, receiveAll: true));
    }

    private bool WaitAttached(Task<bool> task)
    {
        // サーバーの停止後に積んだ要求は処理されないので、停止要求も確認しながら待つ
        while (!task.Wait(500))
            if (_stop.IsSet) return false;
        return task.Result;
    }

    /// <summary>切断されるか停止するまで、受信して記録する。</summary>
    private void Receive(Socket sock)
    {
        var buf = new byte[64 * 1024];
        string rest = "";
        var batch = new StringBuilder();
        try
        {
            while (true)
            {
                if (Environment.TickCount64 - _lastReloadCheck >= ReloadIntervalMs) ReloadIfChanged();
                if (!sock.Poll(PollMicroseconds, SelectMode.SelectRead))
                {
                    if (_stop.IsSet) return;
                    continue;
                }
                int n = sock.Receive(buf);
                if (n <= 0) return;

                var now = DateTime.Now;
                string text = rest + Bytes.GetString(buf, 0, n);
                batch.Clear();
                int start = 0, nl, count = 0;
                while ((nl = text.IndexOf('\n', start)) >= 0)
                {
                    string line = text[start..nl].TrimEnd('\r');
                    start = nl + 1;
                    if (Reply(sock, line) || _ignore.Any(w => line.Contains(w, StringComparison.Ordinal))) continue;

                    int limit = _cfg.MaxLogLengthLimit;
                    if (limit > 0 && line.Length > limit) line = line[..limit];
                    batch.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture))
                         .Append(' ').Append(line).Append(Environment.NewLine);
                    count++;
                }
                rest = text[start..];
                if (count > 0) Write(now, batch.ToString(), count);
            }
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { }
    }

    /// <summary>自分あての help / getversion に応答する。応答した要求は記録しない。</summary>
    private bool Reply(Socket sock, string line)
    {
        int gt = line.IndexOf('>');
        if (gt <= 0) return false;
        var tok = line[(gt + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length < 2 || !tok[0].Equals(_node, StringComparison.OrdinalIgnoreCase)) return false;

        string rt;
        if (tok[1].Equals("getversion", StringComparison.OrdinalIgnoreCase)) rt = Program.SysloggerVersion;
        else if (tok[1].Equals("help", StringComparison.OrdinalIgnoreCase)) rt = "getversion";
        else return false;

        sock.Send(Bytes.GetBytes($"{line[..gt]} @{tok[1]} {rt}\n"));
        return true;
    }

    /// <summary>
    /// まとめて追記する。ファイルは開いたままにしない。受信したバイト列をそのまま書く。
    /// 失敗は最初の 1 回だけ知らせ、書けるようになったら失った件数を知らせる。
    /// </summary>
    private void Write(DateTime time, string text, int count)
    {
        string path = Path.Combine(_cfg.LogDirectory, $"slog{time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.txt");
        try
        {
            Directory.CreateDirectory(_cfg.LogDirectory);
            using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                fs.Write(Bytes.GetBytes(text));
            if (_lostLines > 0)
            {
                Logger.Warn("syslogger_write_recovered", ("file", path), ("lost", _lostLines));
                _lostLines = 0;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            if (_lostLines == 0) Logger.Warn("syslogger_write_failed", ("file", path), ("error", ex.Message));
            _lostLines += count;
        }
    }

    // ---------------------------------------------------------------- 設定

    private void Apply(SysloggerConfig c)
    {
        _cfg = c;
        // 受信行は 1 バイト 1 文字で持つので、無視ワードも UTF-8 のバイト列にそろえる
        _ignore = c.IgnoreWords.Select(w => Bytes.GetString(Encoding.UTF8.GetBytes(w))).ToList();
    }

    /// <summary>syslogger.json が書き換えられていれば読み直す。失敗したときは直前の内容のまま。</summary>
    private void ReloadIfChanged()
    {
        _lastReloadCheck = Environment.TickCount64;
        var signature = SignatureNow();
        if (signature == _signature) return;
        // 失敗しても、ファイルがもう一度変わるまでは読み直さない(警告を繰り返さない)
        _signature = signature;

        var c = SysloggerConfig.Load(_configPath, out string error);
        if (c == null)
        {
            Logger.Warn("syslogger_config_reload_failed", ("error", error), ("effect", "keeping the previous settings"));
            return;
        }
        Apply(c);
        Logger.Info("syslogger_config_loaded", ("file", _configPath), ("folder", c.LogDirectory),
            ("max_length", c.MaxLogLengthLimit), ("ignore_words", c.IgnoreWords.Count));
        if (!c.STARS_Node.Equals(_node, StringComparison.OrdinalIgnoreCase))
            Logger.Warn("syslogger_node_change_ignored", ("node", _node), ("hint", "restart the kernel to apply STARS_Node"));
    }

    private (DateTime, long) SignatureNow()
    {
        var file = new FileInfo(_configPath);
        return file.Exists ? (file.LastWriteTimeUtc, file.Length) : (default, -1);
    }
}

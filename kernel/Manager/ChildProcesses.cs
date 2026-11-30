using System.Diagnostics;

namespace StarsKernel.Manager;

/// <summary>起動した子プロセスの記録。</summary>
internal sealed class Child
{
    public required Process Proc { get; init; }
    public bool Alive
    {
        get { try { return !Proc.HasExited; } catch { return false; } }
    }
}

/// <summary>
/// Perl版の %RHANDLE / %RPID / %RDATE 相当。Dev:xxx のコマンドを起動・停止する。
/// 子の標準入力はパイプ(Perl の open("|cmd") と同じ)で、停止時に閉じる。
/// </summary>
internal sealed class ChildProcesses
{
    private readonly Dictionary<string, Child> _running = new();
    private readonly Dictionary<string, DateTime> _dates = new();   // 開始 or 終了時刻
    private readonly object _lock = new();

    /// <summary>子が終了したとき (Perl の SIGCHLD → "System _ChildExited" 用)。別スレッドで呼ばれる。</summary>
    public event Action<string>? ChildExited;

    public string LastError { get; private set; } = "";

    public int GetPid(string drv)
    {
        lock (_lock) return _running.TryGetValue(drv, out var c) ? c.Proc.Id : 0;
    }

    public bool IsAlive(string drv)
    {
        lock (_lock) return _running.TryGetValue(drv, out var c) && c.Alive;
    }

    /// <summary>起動/終了からの経過秒。未起動は -1。</summary>
    public double IntervalSec(string drv)
    {
        lock (_lock) return _dates.TryGetValue(drv, out var d) ? (DateTime.Now - d).TotalSeconds : -1;
    }

    public string RunDateText(string drv)
    {
        lock (_lock)
        {
            if (!_dates.TryGetValue(drv, out var d)) return $"{drv} has not started yet.";
            string verb = _running.ContainsKey(drv) ? "started" : "ended";
            return $"{drv} {verb} at {Log.Stamp(d)}";
        }
    }

    public bool Execute(string drv, string? command, string? dir, IEnumerable<KeyValuePair<string, string>>? env = null)
    {
        if (string.IsNullOrEmpty(command)) return Fail("Bad drivername");
        lock (_lock)
        {
            if (_running.ContainsKey(drv)) return Fail($"{drv} is already running.");
            _dates[drv] = DateTime.Now;
        }

        try
        {
            var (file, args) = SplitCommand(command);
            var psi = new ProcessStartInfo(file, args)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
            };
            if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
            if (env != null) foreach (var (k, v) in env) psi.Environment[k] = v;
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.Exited += (_, _) => ChildExited?.Invoke(drv);
            p.Start();
            lock (_lock) _running[drv] = new Child { Proc = p };
            return true;
        }
        catch (Exception ex)
        {
            return Fail($"Could not open {command} ({ex.GetType().Name}: {ex.Message})");
        }
    }

    /// <summary>
    /// 停止。false なら実行中でない(LastError 参照)。wasAlive は停止時点で生きていたか。
    /// useKill=false のときは標準入力を閉じて graceMs だけ終了を待ち、終わらなければ強制終了する(forced=true)。
    /// </summary>
    public bool Terminate(string drv, bool useKill, int graceMs, out bool wasAlive, out bool forced)
    {
        wasAlive = false;
        forced = false;
        Child? c;
        lock (_lock)
        {
            if (!_running.Remove(drv, out c)) return Fail($"{drv} is not running.");
            _dates[drv] = DateTime.Now;   // 終了時刻
        }

        wasAlive = c.Alive;
        try { c.Proc.StandardInput.Close(); } catch { }
        if (wasAlive)
        {
            if (useKill) Kill(c);
            else if (!WaitExit(c, graceMs))
            {
                forced = true;
                Kill(c);
            }
        }
        c.Proc.Dispose();
        return true;
    }

    private static void Kill(Child c)
    {
        try { c.Proc.Kill(entireProcessTree: true); } catch { }
    }

    private static bool WaitExit(Child c, int ms)
    {
        try { return c.Proc.WaitForExit(Math.Max(ms, 0)); } catch { return true; }
    }

    public string[] RunningNames()
    {
        lock (_lock) return _running.Keys.ToArray();
    }

    private bool Fail(string msg) { LastError = msg; return false; }

    /// <summary>"prog arg1 arg2" → (prog, "arg1 arg2")。先頭が引用符なら閉じ引用符まで。</summary>
    internal static (string file, string args) SplitCommand(string cmd)
    {
        cmd = cmd.Trim();
        if (cmd.StartsWith('"'))
        {
            int end = cmd.IndexOf('"', 1);
            if (end > 0) return (cmd[1..end], cmd[(end + 1)..].TrimStart());
        }
        int sp = cmd.IndexOfAny(new[] { ' ', '\t' });
        return sp < 0 ? (cmd, "") : (cmd[..sp], cmd[(sp + 1)..].TrimStart());
    }
}

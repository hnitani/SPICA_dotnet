using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Lib_STARS;

namespace StarsManager;

/// <summary>
/// STARS manager 本体 (Perl版 manager スクリプトの Startup / handler / interval 相当)。
/// STARS 経由の execute / terminate などの要求に応じて子プロセスを起動・停止し、
/// AutoRun / AutoRestart で常駐コマンドを維持する。
/// </summary>
internal sealed class Manager
{

    private readonly string _configPath;
    private readonly Log _log = new();
    private readonly ChildProcesses _children = new();
    private readonly ConcurrentQueue<string> _exited = new();
    private readonly AutoResetEvent _signal = new(false);
    private readonly ManualResetEventSlim _stopEvent = new(false);   // 待ち(sleep)を中断するため
    private readonly List<PosixSignalRegistration> _signalRegs = new();
    private ManagerConfig? _cfg;
    private StarsClient? _sv;
    private string _error = "";
    private volatile bool _stop;

    public Manager(string configPath)
    {
        _configPath = configPath;
        _children.ChildExited += drv => { _exited.Enqueue(drv); _signal.Set(); };
    }

    public void RequestStop()
    {
        _stop = true;
        _stopEvent.Set();
        _signal.Set();
    }

    /// <summary>
    /// Ctrl+C / SIGTERM / SIGHUP / コンソールを閉じる、で停止要求を出す。
    /// プロセス終了時にも念のため子を片付ける(異常終了時に孤児を残さない)。
    /// </summary>
    public void InstallSignalHandlers()
    {
        foreach (var sig in new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP })
        {
            try { _signalRegs.Add(PosixSignalRegistration.Create(sig, ctx => { ctx.Cancel = true; RequestStop(); })); }
            catch (Exception) { /* そのプラットフォームで未対応のシグナル */ }
        }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => CloseAllChildren();
    }

    /// <summary>メインループ。戻り値は終了コード (0: 停止要求による正常終了, 1: 設定/接続の失敗・切断)。</summary>
    public int Run()
    {
        int code = 0;
        int wait = 0;   // 再接続までの待ち(秒)。Perl版 $tlap
        bool haveConfig = false;

        while (!_stop)
        {
            if (_sv != null)
            {
                RunConnected();
                if (_stop) break;

                // 切断された
                Report("Disconnected from Stars Server.");
                if (!Retry) { code = 1; break; }
                CloseAllChildren();
                _sv.Dispose();
                _sv = null;
                haveConfig = false;
                wait = 5;
                continue;
            }

            if (wait > 0) { wait--; _stopEvent.Wait(1000); continue; }

            if (!haveConfig)
            {
                if (!ReloadConfig())
                {
                    Report(_error);   // 設定が読めない
                    if (!Retry) { code = 1; break; }
                    wait = 15;
                    continue;
                }
                haveConfig = true;
            }

            Connect();
            if (_sv == null)
            {
                if (!Retry) { code = 1; break; }
                haveConfig = false;
            }
            wait = 15;
        }

        CloseAllChildren();
        _sv?.Dispose();
        return code;
    }

    /// <summary>設定の Retry。一度も設定を読めていなければ false (起動時の読み込み失敗は終了)。</summary>
    private bool Retry => _cfg?.Retry ?? false;

    /// <summary>エラーを表示する。ログが有効ならログ(コンソール+ファイル)、無効なら標準エラーへ。</summary>
    private void Report(string msg)
    {
        if (_log.Enabled) _log.Write(msg);
        else Console.Error.WriteLine($"{Log.Stamp(DateTime.Now)} {msg}");
    }

    // ---------------------------------------------------------------- 接続

    private void Connect()
    {
        var cfg = _cfg!;
        _log.Write("Connecting to Stars Server...");
        while (_exited.TryDequeue(out _)) { }   // 前の接続の終了通知は捨てる

        var c = StarsClient.Connect(cfg.NodeName, cfg.StarsServer, cfg.StarsPort, cfg.StarsKey, _signal);
        if (c == null)
        {
            _error = $"Could not connect to Stars Server [{cfg.NodeName},{cfg.StarsServer},{cfg.StarsPort},{cfg.StarsKey}]";
            Report(_error);
            return;
        }
        _sv = c;
        _log.Write("Connected.");

        foreach (var item in cfg.AutoRun)
        {
            if (_stop) break;
            if (!CmdExecute(item)) Report($"AutoRun '{item}' failed: {_error}");
        }
    }

    /// <summary>接続中のループ。切断または停止要求で戻る。</summary>
    private void RunConnected()
    {
        var sv = _sv!;
        while (!_stop)
        {
            _signal.WaitOne(_cfg!.StarsIntervalMs);
            bool open = sv.Pump(Handler);
            DrainExited();
            Interval();
            if (!open) return;
        }
    }

    private bool ReloadConfig()
    {
        var c = ManagerConfig.Load(_configPath, out var err);
        if (c == null) { _error = err; return false; }
        _cfg = c;
        _log.Dir = c.Logdir;
        _log.Enabled = !string.IsNullOrEmpty(c.Logdir) && c.Logging;
        return true;
    }

    /// <summary>停止要求で中断できる待ち。停止要求があれば true。</summary>
    private bool Sleep(int ms) => _stopEvent.Wait(ms);

    // ---------------------------------------------------------------- 定期処理

    /// <summary>子が終了したことを STARS に通知する (Perl版 childcleaner)。</summary>
    private void DrainExited()
    {
        while (_exited.TryDequeue(out var drv)) _sv?.Send($"System _ChildExited {drv}");
    }

    /// <summary>AutoRestart のチェック (Perl版 interval)。</summary>
    private void Interval()
    {
        var cfg = _cfg!;
        foreach (var drv in cfg.DeviceNames)
        {
            if (_stop) return;
            var dev = cfg.Device(drv)!;
            double chk = dev.CheckInterval / 1000.0;
            if (chk <= 0) chk = 15;

            double elapsed = _children.IntervalSec(drv);
            if (!(elapsed < 0 || elapsed >= chk)) continue;
            if (_children.GetPid(drv) == 0 || _children.IsAlive(drv)) continue;

            _log.Write($"Exited {drv}.");
            _sv?.Send($"System _NotRunning {drv}");
            CmdTerminate(drv);

            // 再起動はそのコマンドの AutoRestart だけで決める。terminate したものはここに来ない
            if (!dev.AutoRestart) continue;
            if (Sleep(200)) return;
            if (!CmdExecute(drv)) Report($"Restart of '{drv}' failed: {_error}");
        }
    }

    private void CloseAllChildren()
    {
        foreach (var drv in _children.RunningNames())
        {
            _log.Write($"Clearing child process {drv}.");
            CmdTerminate(drv);
        }
    }

    // ---------------------------------------------------------------- STARS からの要求

    private void Handler(string from, string to, string mess)
    {
        if (mess.Length == 0 || mess[0] == '_' || mess[0] == '@') return;

        var tok = mess.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tok.Length == 0) return;
        string cmd = tok[0];
        string[] par = tok[1..];
        string arg = par.FirstOrDefault() ?? "";
        string rt = "";
        var cfg = _cfg!;

        if (!cfg.IsMaster(from))
        {
            _error = "You do not have a permission.";
        }
        else switch (cmd.ToLowerInvariant())   // コマンドは大文字小文字を区別しない (応答には元の綴りを使う)
        {
            case "hello": rt = "Nice to meet you."; break;
            case "help": rt = "execute getpid getversion help hello listnodes reloadsetting restart terminate"; break;
            case "getversion": rt = Program.Version; break;
            case "reloadsetting":
                rt = ReloadConfig() ? "Ok:" : "";
                if (rt.Length > 0) _log.Write("Requested reloadsetting Ok:");
                break;
            case "listnodes": rt = string.Join(' ', cfg.DeviceNames); break;
            case "execute":
                rt = CmdExecute(arg) ? "Ok:" : "";
                if (rt.Length > 0) _log.Write($"Requested executing {string.Join(' ', par)} {rt}");
                break;
            case "terminate":
                rt = CmdTerminate(arg) ? "Ok:" : "";
                if (rt.Length > 0) _log.Write($"Requested terminating {string.Join(' ', par)} {rt}");
                break;
            case "restart":
                // terminate → execute。停止中だった場合は terminate の失敗を無視して起動する
                if (string.IsNullOrEmpty(arg)) { _error = "Bad drivername"; break; }
                CmdTerminate(arg);
                rt = CmdExecute(arg) ? "Ok:" : "";
                if (rt.Length > 0) _log.Write($"Requested restarting {arg} {rt}");
                break;
            case "getpid": rt = _children.GetPid(arg).ToString(); break;
            case "getrundate": rt = _children.RunDateText(arg); break;
            case "isalive": rt = _children.IsAlive(arg) ? "1" : "0"; break;
            case "stoplogging":
                _log.Write("Requested stop logging.");
                _log.Enabled = false;
                rt = "Ok:";
                break;
            case "startlogging":
                if (string.IsNullOrEmpty(cfg.Logdir)) _error = "Logging directory undefined in Def file.";
                else if (!Directory.Exists(cfg.Logdir)) _error = $"Logging directory '{cfg.Logdir}' not found.";
                else
                {
                    _log.Dir = cfg.Logdir;
                    _log.Enabled = true;
                    rt = "Ok:";
                    _log.Write($"Requested start logging to '{cfg.Logdir}' directory.");
                }
                break;
            default: _error = "Bad command"; break;
        }

        if (rt.Length == 0)
        {
            // 拒否・不正コマンド・失敗はすべて理由付きで記録する (ログ無効時は標準エラー)
            Report($"Request '{mess}' from {from} failed: {_error}");
            _sv!.Send($"{from} @{cmd} Er: {_error}");
        }
        else _sv!.Send($"{from} @{cmd} {rt}");
    }

    // ---------------------------------------------------------------- コマンド操作

    private bool CmdExecute(string? drv)
    {
        if (string.IsNullOrEmpty(drv)) { _error = "Bad drivername"; return false; }

        // 数字だけなら待ち秒数 (Perl版: sleep)
        if (ManagerConfig.TryParseWait(drv, out int sec))
        {
            if (sec < 0) { _error = $"Wait time is too long (max {ManagerConfig.MaxWaitSec} sec)."; return false; }
            Sleep(sec * 1000);
            return true;
        }

        var dev = _cfg!.Device(drv);
        if (dev == null || string.IsNullOrEmpty(dev.Command)) { _error = "Bad drivername"; return false; }

        if (!_children.Execute(drv, dev.Command, dev.Dir, _cfg.Env.Concat(dev.Env)))
        {
            _error = _children.LastError;
            return false;
        }
        if (_sv != null)
        {
            _log.Write($"Started {drv}.");
            _sv.Send($"System _Executed {drv}");
        }
        return true;
    }

    private bool CmdTerminate(string? drv)
    {
        if (string.IsNullOrEmpty(drv)) { _error = "Bad drivername"; return false; }

        // 終了処理(ProcessExit)では設定が無いこともあるので、その場合は強制終了にする
        bool useKill = _cfg?.UseKill ?? true;
        int grace = _cfg?.StopTimeout ?? 0;
        if (!_children.Terminate(drv, useKill, grace, out bool wasAlive, out bool forced))
        {
            _error = _children.LastError;
            return false;
        }
        if (forced) _log.Write($"{drv} did not exit within {grace} ms; killed.");
        if (wasAlive && _sv != null)
        {
            _log.Write($"Terminated {drv}.");
            _sv.Send($"System _Terminated {drv}");
        }
        return true;
    }
}

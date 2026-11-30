using System.CommandLine;
using System.Runtime.InteropServices;
using StarsKernel.Manager;
using StarsKernel.Syslogger;

namespace StarsKernel;

internal static class Program
{
    // $PerlSvc::Version と同じ (改行と $ を除去した文字列)
    public const string Version = "kernel .NET Version 1.0 2026-11-25";
    // 組み込みの manager の getversion の応答
    public const string ManagerVersion = "manager .NET Version 1.0 2026-11-25 (kernel)";
    // 組み込みの syslogger の getversion の応答
    public const string SysloggerVersion = "syslogger .NET Version 1.0 2026-11-25 (kernel)";

    private static int Main(string[] args)
    {
        // 省略した項目(null)は kernel.json の値を使う
        var portOption = new Option<int?>("--port", "-port")
        {
            Description = "Server port. (kernel.json: Port, 6057)",
        };
        portOption.Validators.Add(r =>
        {
            // 数値に変換できない場合は、変換エラーが既に報告されている
            if (r.Tokens.Count == 0 || !int.TryParse(r.Tokens[0].Value, out int v)) return;
            if (v < 1 || v > 65535) r.AddError($"Port must be between 1 and 65535 (got {v}).");
        });
        var libOption = new Option<string>("--lib", "-lib")
        {
            Description = "Folder of kernel.json, manager.json and syslogger.json (default: the folder of the executable).",
            // 既定値は実行ファイルのあるフォルダ(カレントディレクトリには依存しない)
            DefaultValueFactory = _ => AppContext.BaseDirectory,
        };
        var keyOption = new Option<string?>("--key", "-key")
        {
            Description = "Folder of node key files. (kernel.json: KeyDir, keys next to the executable)",
        };
        var logOption = new Option<string?>("--log", "-log")
        {
            Description = "Folder for log files (kernel_yyyyMMdd.log). (kernel.json: LogDir, console only)",
        };
        var logKeepOption = new Option<int?>("--logkeep", "-logkeep")
        {
            Description = "Days to keep log files; older kernel_yyyyMMdd.log are deleted. (kernel.json: LogKeep, keep all)",
        };
        logKeepOption.Validators.Add(r =>
        {
            if (r.Tokens.Count == 0 || !int.TryParse(r.Tokens[0].Value, out int v)) return;
            if (v < 1) r.AddError($"Days to keep must be 1 or more (got {v}).");
        });
        var logFormatOption = new Option<string?>("--logformat", "-logformat")
        {
            Description = "Log format: text (key=value) or json (one JSON object per line). (kernel.json: LogFormat, text)",
        };
        logFormatOption.Validators.Add(r =>
        {
            if (r.Tokens.Count == 0) return;
            string v = r.Tokens[0].Value;
            if (!KernelConfig.IsLogFormat(v))
                r.AddError($"Log format must be text or json (got {v}).");
        });
        var logLevelOption = new Option<int?>("--loglevel", "-loglevel")
        {
            Description = "Log level: 0=debug, 1=info, 2=warn, 3=error. (kernel.json: LogLevel, 1)",
        };
        logLevelOption.Validators.Add(r =>
        {
            if (r.Tokens.Count == 0 || !int.TryParse(r.Tokens[0].Value, out int v)) return;
            if (!Enum.IsDefined(typeof(LogLevel), v)) r.AddError($"Log level must be 0-3 (got {v}).");
        });

        var managerOption = new Option<int?>("--manager", "-manager")
        {
            Description = "1: run the built-in process manager (manager.json; connects to this kernel without a key). 0: off. (kernel.json: Manager, 0)",
        };
        managerOption.Validators.Add(r =>
        {
            if (r.Tokens.Count == 0 || !int.TryParse(r.Tokens[0].Value, out int v)) return;
            if (v != 0 && v != 1) r.AddError($"--manager must be 0 or 1 (got {v}).");
        });

        var root = new RootCommand(Version)
        {
            portOption, libOption, keyOption, managerOption, logOption, logKeepOption, logLevelOption, logFormatOption,
        };
        root.SetAction(parseResult =>
        {
            string libDir = parseResult.GetValue(libOption)!;
            var (config, created) = LoadConfig(libDir);
            if (config == null) return 1;

            // 引数の指定があれば引数、無ければ kernel.json の値
            var settings = new Settings(
                Port: parseResult.GetValue(portOption) ?? config.Port,
                LibDir: libDir,
                KeyDir: parseResult.GetValue(keyOption) ?? FromConfigPath(config.KeyDir) ?? FromConfigPath("keys")!,
                UseManager: (parseResult.GetValue(managerOption) ?? config.Manager) == 1,
                UseSyslogger: config.Syslogger == 1,
                LogDir: parseResult.GetValue(logOption) ?? FromConfigPath(config.LogDir),
                LogKeep: parseResult.GetValue(logKeepOption) ?? config.LogKeep,
                LogLevel: (LogLevel)(parseResult.GetValue(logLevelOption) ?? config.LogLevel),
                LogFormat: (parseResult.GetValue(logFormatOption) ?? config.LogFormat!)
                    .Equals("json", StringComparison.OrdinalIgnoreCase) ? LogFormat.Json : LogFormat.Text);

            return Run(settings, config, created);
        });

        return root.Parse(args).Invoke();
    }

    private sealed record Settings(
        int Port, string LibDir, string KeyDir, bool UseManager, bool UseSyslogger,
        string? LogDir, int? LogKeep, LogLevel LogLevel, LogFormat LogFormat);

    /// <summary>kernel.json 内の相対パスは、実行ファイルのフォルダを基準にする。空なら null。</summary>
    private static string? FromConfigPath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path, AppContext.BaseDirectory);

    /// <summary>
    /// libDir の kernel.json を読む。無ければ既定の内容で作る。
    /// 内容に誤りがあるときは、起動しない(null)。
    /// </summary>
    private static (KernelConfig? Config, bool Created) LoadConfig(string libDir)
    {
        string path = Path.Combine(libDir, KernelConfig.FileName);
        bool created = false;
        if (!File.Exists(path))
        {
            try
            {
                KernelConfig.WriteDefault(path);
                created = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"Could not create '{path}': {ex.Message}");
                return (null, false);
            }
        }

        var config = KernelConfig.Load(path, out string error);
        if (config == null) Console.Error.WriteLine(error);
        return (config, created);
    }

    private static int Run(Settings settings, KernelConfig config, bool created)
    {
        Logger.Level = settings.LogLevel;
        Logger.LogDir = settings.LogDir;
        Logger.KeepDays = settings.LogKeep;
        Logger.Format = settings.LogFormat;

        string libDir = settings.LibDir;
        bool useManager = settings.UseManager;

        if (created) Logger.Info("config_created", ("file", Path.Combine(libDir, KernelConfig.FileName)));
        WarnLegacyFiles(libDir, "*.cfg");
        WarnLegacyFiles(settings.KeyDir, "*.allow");
        WarnLegacyFolder(libDir);

        var server = new StarsServer(settings.Port, libDir, settings.KeyDir, config);

        // 組み込みの syslogger(kernel.json の Syslogger)。無ければ既定の設定ファイルを作る
        SysloggerService? syslogger = null;
        if (settings.UseSyslogger)
        {
            string path = Path.Combine(libDir, SysloggerConfig.FileName);
            if (!File.Exists(path))
            {
                try
                {
                    SysloggerConfig.WriteDefault(path);
                    Logger.Info("config_created", ("file", path));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Could not create '{path}': {ex.Message}");
                    Logger.CloseLogFile();
                    return 1;
                }
            }
            var sysConfig = SysloggerConfig.Load(path, out string error);
            if (sysConfig == null)
            {
                Console.Error.WriteLine(error);
                Logger.CloseLogFile();
                return 1;
            }
            syslogger = new SysloggerService(server, path, sysConfig);
        }

        // 組み込みの manager(--manager 1)。設定の誤りは、サーバーを起動する前に知らせる
        ManagerService? manager = null;
        Thread? managerThread = null;
        if (useManager)
        {
            string path = Path.Combine(libDir, "manager.json");
            if (ManagerConfig.Load(path, out string error) == null)
            {
                Console.Error.WriteLine(error);
                Logger.CloseLogFile();
                return 1;
            }
            manager = new ManagerService(server, path);
            managerThread = new Thread(() =>
            {
                try { manager.Run(); }
                catch (Exception ex) { Logger.Error("manager_crashed", ("error", ex.ToString())); }
            }) { Name = "manager" };
        }

        // 停止要求: 先に manager を止めて(子プロセスを片付ける)から、サーバーを止める
        void StopAll()
        {
            manager?.RequestStop();
            server.Stop();
        }

        // Ctrl+C / SIGTERM で、接続中のクライアントを閉じてから終了する
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            StopAll();
        };
        try
        {
            syslogger?.Start();   // manager より先に接続して、最初から記録する
            managerThread?.Start();
            if (useManager) Logger.Info("manager_enabled", ("config", Path.Combine(libDir, "manager.json")));
            using var term = RegisterSigterm(StopAll);
            return server.Run();
        }
        finally
        {
            manager?.RequestStop();
            managerThread?.Join();   // 子プロセスの停止を待つ
            syslogger?.Stop();       // 受信済みの分を書き終える
            Logger.CloseLogFile();
        }
    }

    /// <summary>以前の置き場所(conf フォルダ)に設定が残っていたら、読まれないことを知らせる。</summary>
    private static void WarnLegacyFolder(string libDir)
    {
        string old = Path.Combine(AppContext.BaseDirectory, "conf");
        // --lib で conf を指定している場合は、読んでいるので警告しない
        if (string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(libDir)), old, StringComparison.OrdinalIgnoreCase)) return;
        WarnLegacyFiles(old, "*.json");
        WarnLegacyFiles(old, "*.cfg");
    }

    /// <summary>以前の設定ファイル(*.cfg、&lt;node&gt;.allow)が残っていたら、読まれないことを知らせる。</summary>
    private static void WarnLegacyFiles(string dir, string pattern)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            var old = Directory.GetFiles(dir, pattern).Select(Path.GetFileName).ToList();
            if (old.Count > 0)
                Logger.Warn("legacy_config_ignored", ("files", string.Join(" ", old)),
                    ("folder", dir), ("hint", "move the settings into " + Path.Combine(AppContext.BaseDirectory, KernelConfig.FileName)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static PosixSignalRegistration? RegisterSigterm(Action stop)
    {
        try
        {
            return PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
            {
                ctx.Cancel = true;
                stop();
            });
        }
        catch (PlatformNotSupportedException) { return null; }
    }
}

using System.CommandLine;

namespace ErxcClient;

internal static class Program
{
    // GetVersion コマンドの応答
    public const string Version = "erxc .NET Version 1.0 2026-11-25";

    private const string SettingFileName = "erxc.json";

    private static int Main(string[] args)
    {
        var nodeArg = new Argument<string?>("MyNodeName")
        {
            Description = "STARS node name and config section.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        // 未知のオプション(-zzz など)を位置引数として受け取らない
        nodeArg.Validators.Add(r =>
        {
            if (r.Tokens.Count > 0 && r.Tokens[0].Value.StartsWith('-')) r.AddError($"Unknown option: {r.Tokens[0].Value}");
        });
        var debugOption = new Option<bool>("--debug") { Description = "Run with debug mode." };
        var configOption = new Option<string>("--config")
        {
            Description = "Set config file.",
            DefaultValueFactory = _ => SettingFileName,
        };

        var root = new RootCommand("erxc 1.0 (Tsuji ER4C / ER2C encoder counter STARS client)")
        {
            nodeArg, debugOption, configOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない。syslogger と同じ)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult =>
        {
            string? nodeName = parseResult.GetValue(nodeArg);
            if (nodeName == null) return root.Parse("--help").Invoke(); // ノード名なしはヘルプ表示
            return Run(nodeName, parseResult.GetValue(configOption)!, parseResult.GetValue(debugOption),
                // --config を指定していないときだけ、無い設定ファイルを新しく作る
                createIfMissing: parseResult.GetResult(configOption) is not { Implicit: false });
        });
        return root.Parse(args).Invoke();
    }

    private static int Run(string nodeName, string config, bool debug, bool createIfMissing)
    {
        // カレントに無ければ実行ファイルのフォルダも探す (ErxcConfig.Load と同じ順)
        if (!File.Exists(config) && !File.Exists(Path.Combine(AppContext.BaseDirectory, config)))
        {
            if (!createIfMissing)
            {
                Console.Error.WriteLine($"Could not open configuration file '{config}'.");
                return 1;
            }
            Console.WriteLine("The configuration file does not exist.");
            return CreateDefaultConfig(Path.Combine(AppContext.BaseDirectory, SettingFileName));
        }

        try
        {
            var cfg = ErxcConfig.Load(config, nodeName);
            using var app = new ErxcApp(nodeName, cfg, debug);
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; app.RequestStop(); };
            return app.Run();
        }
        catch (Exception ex) when (ex is ErxcException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>ビルド時に埋め込んだ erxc.json を書き出す。</summary>
    private static int CreateDefaultConfig(string path)
    {
        try
        {
            using var src = typeof(Program).Assembly.GetManifestResourceStream("erxc.default.json")!;
            using var dst = new FileStream(path, FileMode.CreateNew);
            src.CopyTo(dst);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{path}: could not create. {ex.Message}");
            return 1;
        }
        Console.WriteLine("New configuration file has been created.");
        Console.WriteLine("Modify it and restart program.");
        return 0;
    }
}

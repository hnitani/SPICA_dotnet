using System.CommandLine;

namespace Pm16c04Client;

internal static class Program
{
    // GetVersion コマンドの応答
    public const string Version = "pm16c04 .NET Version 1.0 2026-11-25";

    private const string SettingFileName = "pm16c04.json";

    // 引数の解析中だけ、実行ファイル名と同じ語の代わりに使う文字列
    private const string SelfName = "\u0001self";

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

        var root = new RootCommand("pm16c04 1.0 (Tsuji PM16C-04 / 04X pulse motor controller STARS client)")
        {
            nodeArg, debugOption, configOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない。erxc と同じ)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult =>
        {
            string? nodeName = Restore(parseResult.GetValue(nodeArg));
            if (nodeName == null) return root.Parse("--help").Invoke(); // ノード名なしはヘルプ表示
            return Run(nodeName, Restore(parseResult.GetValue(configOption))!, parseResult.GetValue(debugOption),
                // --config を指定していないときだけ、無い設定ファイルを新しく作る
                createIfMissing: parseResult.GetResult(configOption) is not { Implicit: false });
        });
        // 普段のノード名 "pm16c04" は実行ファイル名と同じで、そのままだと System.CommandLine が
        // コマンド名とみなして位置引数にしないので、解析の間だけ置き換える。
        return root.Parse(args.Select(a => a == RootCommand.ExecutableName ? SelfName : a).ToArray()).Invoke();
    }

    private static string? Restore(string? value) => value == SelfName ? RootCommand.ExecutableName : value;

    private static int Run(string nodeName, string config, bool debug, bool createIfMissing)
    {
        // カレントに無ければ実行ファイルのフォルダも探す (Pm16cConfig.Load と同じ順)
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
            var cfg = Pm16cConfig.Load(config, nodeName);
            using var app = new Pm16c04App(nodeName, cfg, debug);
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; app.RequestStop(); };
            return app.Run();
        }
        catch (Exception ex) when (ex is Pm16cException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>ビルド時に埋め込んだ pm16c04.json を書き出す。</summary>
    private static int CreateDefaultConfig(string path)
    {
        try
        {
            using var src = typeof(Program).Assembly.GetManifestResourceStream("pm16c04.default.json")!;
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

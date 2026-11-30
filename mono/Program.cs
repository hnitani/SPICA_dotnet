using System.CommandLine;

namespace MonoClient;

internal static class Program
{
    // GetVersion コマンドの応答
    public const string Version = "mono .NET Version 1.1 2026-11-30";

    private const string SettingFileName = "mono.json";

    private static int Main(string[] args)
    {
        var debugOption = new Option<bool>("--debug") { Description = "Run with debug mode." };
        var configOption = new Option<string>("--config")
        {
            Description = "Set config file.",
            DefaultValueFactory = _ => SettingFileName,
        };
        var root = new RootCommand("mono 1.1 (grating monochromator STARS client)")
        {
            debugOption, configOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない。erxc と同じ)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult =>
        {
            string config = parseResult.GetValue(configOption)!;
            // カレントに無ければ実行ファイルのフォルダも探す (MonoApp.ResolveConfigPath と同じ順)
            if (!File.Exists(config) && !File.Exists(Path.Combine(AppContext.BaseDirectory, config)))
            {
                // --config を指定していないときだけ、無い設定ファイルを新しく作る
                if (parseResult.GetResult(configOption) is not { Implicit: false })
                {
                    Console.WriteLine("The configuration file does not exist.");
                    return CreateDefaultConfig(Path.Combine(AppContext.BaseDirectory, SettingFileName));
                }
                Console.Error.WriteLine($"Could not open configuration file '{config}'.");
                return 1;
            }

            var c = new Ctx { Debug = parseResult.GetValue(debugOption), ConfigFile = config };
            return new MonoApp(c).Run();
        });
        return root.Parse(args).Invoke();
    }

    /// <summary>ビルド時に埋め込んだ mono.json を書き出す。</summary>
    private static int CreateDefaultConfig(string path)
    {
        try
        {
            using var src = typeof(Program).Assembly.GetManifestResourceStream("mono.default.json")!;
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

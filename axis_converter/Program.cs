using System.CommandLine;

namespace AxisConverterClient;

internal static class Program
{
    // getversion コマンドの応答
    public const string Version = "axis_converter .NET Version 1.0 2026-12-10";

    const string SettingFileName = "config.json";

    static int Main(string[] args)
    {
        // 移植元と同じく、設定名(拡張子なし)でも指定できる。
        var nameArg = new Argument<string?>("ConfigName")
        {
            Description = "Config name. <ConfigName>.json is used.",
            Arity = ArgumentArity.ZeroOrOne,
        };
        nameArg.Validators.Add(r =>
        {
            if (r.Tokens.Count > 0 && r.Tokens[0].Value.StartsWith('-')) r.AddError($"Unknown option: {r.Tokens[0].Value}");
        });
        var debugOption = new Option<bool>("--debug") { Description = "Run with debug mode." };
        var configOption = new Option<string?>("--config") { Description = "Set config file." };

        var root = new RootCommand("axis_converter 1.0 (pulse to engineering unit axis STARS client)")
        {
            nameArg, debugOption, configOption,
        };
        // ヘルプは --help のみ (他のクライアントと同じ)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult =>
        {
            string? file = parseResult.GetValue(configOption);
            string? name = parseResult.GetValue(nameArg);
            // 設定ファイルを指定していないときだけ、無い設定ファイルを新しく作る
            bool createIfMissing = file == null && name == null;
            file ??= name == null ? SettingFileName : name + ".json";

            return Run(file, createIfMissing, parseResult.GetValue(debugOption));
        });
        return root.Parse(args).Invoke();
    }

    static int Run(string file, bool createIfMissing, bool debug)
    {
        // カレントに無ければ実行ファイルのフォルダも探す
        string path = File.Exists(file) ? Path.GetFullPath(file) : Path.Combine(AppContext.BaseDirectory, file);

        ApplicationConfig config;
        try
        {
            if (!File.Exists(path))
            {
                if (!createIfMissing)
                {
                    Console.Error.WriteLine($"Could not open configuration file '{file}'.");
                    return 1;
                }

                ApplicationConfig.CreateDefault().Save(path);
                Console.WriteLine($"Could not find config file [{path}]. New config file created. Please restart application.");
                return 1;
            }

            config = ApplicationConfig.Load(path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Could not read config file [{path}].{Environment.NewLine}{ex.Message}");
            return 1;
        }

        var converter = new AxisConverter(config, path, debug);
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; converter.RequestStop(); };
        return converter.Run();
    }
}

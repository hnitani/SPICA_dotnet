using System.CommandLine;
using System.Net.Sockets;

namespace Pm16c04Sim;

internal static class Program
{
    private const string SettingFileName = "pm16c04_sim.json";

    private static int Main(string[] args)
    {
        var configOption = new Option<string>("--config")
        {
            Description = "Set config file.",
            DefaultValueFactory = _ => SettingFileName,
        };
        var portOption = new Option<int?>("--port") { Description = "Listen port (overrides the config file)." };
        portOption.Validators.Add(r =>
        {
            if (r.Tokens.Count > 0 && !(int.TryParse(r.Tokens[0].Value, out int p) && p is >= 0 and <= 65535))
                r.AddError($"Bad port: {r.Tokens[0].Value}");
        });
        var debugOption = new Option<bool>("--debug") { Description = "Show the commands and replies." };

        var root = new RootCommand("pm16c04_sim 1.0 (virtual Tsuji PM16C-04 series pulse motor controller)")
        {
            configOption, portOption, debugOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない。pm16c04 と同じ)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult => Run(
            parseResult.GetValue(configOption)!,
            parseResult.GetValue(portOption),
            parseResult.GetValue(debugOption),
            // --config を指定していないときだけ、無い設定ファイルを新しく作る
            createIfMissing: parseResult.GetResult(configOption) is not { Implicit: false }));
        return root.Parse(args).Invoke();
    }

    private static int Run(string config, int? port, bool debug, bool createIfMissing)
    {
        // カレントに無ければ実行ファイルのフォルダも探す (SimConfig.Load と同じ順)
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
            var cfg = SimConfig.Load(config);
            if (port != null) cfg.Port = port.Value;
            var server = new SimServer(new VirtualPm16c04(cfg), debug);
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; server.RequestStop(); };
            server.Run(cfg.ListenAddress, cfg.Port);
            return 0;
        }
        catch (Exception ex) when (ex is SimException or SocketException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    /// <summary>ビルド時に埋め込んだ pm16c04_sim.json を書き出す。</summary>
    private static int CreateDefaultConfig(string path)
    {
        try
        {
            using var src = typeof(Program).Assembly.GetManifestResourceStream("pm16c04_sim.default.json")!;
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

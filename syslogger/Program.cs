using System.CommandLine;
using System.Text.Json;

namespace StarsSyslogger;

internal static class Program
{
    // GetVersion コマンドの応答
    public const string Version = "syslogger .NET Version 1.0 2026-11-25";

    private const string SettingFileName = "syslogger.json";

    private static int Main(string[] args)
    {
        var configOption = new Option<string>("--config")
        {
            Description = "Set config file.",
            DefaultValueFactory = _ => SettingFileName,
        };
        var root = new RootCommand("syslogger 1.0")
        {
            configOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult => Run(
            parseResult.GetValue(configOption)!,
            // --config を指定していないときだけ、無い設定ファイルを新しく作る
            createIfMissing: parseResult.GetResult(configOption) is not { Implicit: false }));
        return root.Parse(args).Invoke();
    }

    private static int Run(string config, bool createIfMissing)
    {
        string configFile = Resolve(config);

        if (!File.Exists(configFile))
        {
            if (!createIfMissing)
            {
                Console.Error.WriteLine($"Could not open configuration file '{config}'.");
                return 1;
            }
            Console.WriteLine("The configuration file does not exist.");
            configFile = Path.Combine(AppContext.BaseDirectory, SettingFileName);
            new SysloggerConfig().Save(configFile);
            Console.WriteLine("New configuration file has been created.");
            Console.WriteLine("Modify it and restart program.");
            return 0;
        }

        // 読み込み中の書き換えも検出できるように、読む前の状態を覚えておく
        var signature = SysloggerConfig.SignatureOf(configFile);
        SysloggerConfig sysloggerConfig;
        try
        {
            sysloggerConfig = SysloggerConfig.Load(configFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"{configFile}: invalid configuration. {ex.Message}");
            return 1;
        }

        using var app = new SysloggerApp(sysloggerConfig, configFile, signature);

        // STARS サーバーから切断されるまで、設定ファイルの更新を監視しながら動き続ける
        while (app.IsConnected)
        {
            Thread.Sleep(500);
            app.ReloadIfChanged();
        }
        return 1;
    }

    /// <summary>
    /// 設定ファイルの場所を決める (manager と同じ)。絶対パス・カレントにあるものはそれを使い、
    /// 無ければ実行ファイルのフォルダも探す。監視の対象がずれないように絶対パスにする。
    /// </summary>
    private static string Resolve(string path)
    {
        if (!Path.IsPathRooted(path) && !File.Exists(path))
        {
            string alt = Path.Combine(AppContext.BaseDirectory, path);
            if (File.Exists(alt)) return alt;
        }
        return Path.GetFullPath(path);
    }
}

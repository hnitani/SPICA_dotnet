using System.CommandLine;

namespace StarsManager;

internal static class Program
{
    // GetVersion コマンドの応答
    public const string Version = "manager .NET Version 1.0 2026-11-25";

    private static int Main(string[] args)
    {
        var configOption = new Option<string>("--config")
        {
            Description = "Set config file.",
            DefaultValueFactory = _ => "manager.json",
        };
        var root = new RootCommand("client manager 1.0")
        {
            configOption,
        };
        // ヘルプは --help のみ (-h / -? は受け付けない)
        var help = root.Options.OfType<System.CommandLine.Help.HelpOption>().Single();
        help.Aliases.Remove("-h");
        help.Aliases.Remove("/h");
        help.Aliases.Remove("-?");
        help.Aliases.Remove("/?");
        root.SetAction(parseResult => Run(parseResult.GetValue(configOption)!));
        return root.Parse(args).Invoke();
    }

    private static int Run(string config)
    {
        var m = new Manager(config);
        m.InstallSignalHandlers();   // Ctrl+C / SIGTERM / コンソールを閉じる: 子を片付けて終了
        return m.Run();
    }
}

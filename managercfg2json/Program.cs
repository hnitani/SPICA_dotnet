using System.CommandLine;
using System.CommandLine.Help;
using System.Text;

namespace StarsManagerCfg2Json;

internal static class Program
{
    private static int Main(string[] args)
    {
        var inputArgument = new Argument<string>("input")
        {
            Description = "Perl manager configuration file.",
            DefaultValueFactory = _ => "manager.cfg",
        };
        var outputArgument = new Argument<string>("output")
        {
            Description = "JSON file to write.",
            DefaultValueFactory = _ => "manager.json",
        };

        var root = new RootCommand("Convert manager.cfg (Perl) to manager.json (.NET).")
        {
            inputArgument, outputArgument,
        };
        // manager と同じく、ヘルプは --help のみ
        var help = root.Options.OfType<HelpOption>().Single();
        foreach (var alias in new[] { "-h", "/h", "-?", "/?" }) help.Aliases.Remove(alias);

        root.SetAction(r => Run(r.GetValue(inputArgument)!, r.GetValue(outputArgument)!));
        return root.Parse(args).Invoke();
    }

    private static int Run(string input, string output)
    {
        try
        {
            if (!File.Exists(input)) return Error($"Input file '{input}' not found.");
            if (string.Equals(Path.GetFullPath(input), Path.GetFullPath(output),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                return Error("Input and output are the same file.");

            var warnings = new List<string>();
            var lines = File.ReadAllLines(input);
            if (lines.Any(l => !l.StartsWith('#') && l.Contains('�')))
                warnings.Add("The input is not UTF-8; check non-ASCII values.");
            string json = CfgConverter.Convert(lines, warnings);

            if (File.Exists(output) && !ConfirmOverwrite(output))
            {
                Console.WriteLine("Canceled. Nothing was written.");
                return 1;
            }
            File.WriteAllText(output, json, new UTF8Encoding(false));

            foreach (var w in warnings) Console.Error.WriteLine($"Warning: {w}");
            Console.WriteLine($"Converted '{input}' to '{output}'.");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Error(ex.Message);
        }
    }

    /// <summary>"y" か "yes" のときだけ上書きする。入力が無い(EOF)場合は上書きしない。</summary>
    private static bool ConfirmOverwrite(string path)
    {
        Console.Write($"'{path}' already exists. Overwrite? [y/N]: ");
        var answer = Console.ReadLine()?.Trim().ToLowerInvariant();
        return answer is "y" or "yes";
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
        return 1;
    }
}

namespace StarsKernel.Manager;

/// <summary>Perl版 Log() 相当。Logging 有効時、コンソールと Logdir\manager_yyyyMMdd.log に出す。</summary>
internal sealed class Log
{
    public bool Enabled { get; set; }
    public string? Dir { get; set; }

    public static string Stamp(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss.ffffff");

    public void Write(string msg)
    {
        if (!Enabled) return;
        var now = DateTime.Now;
        string stamp = Stamp(now);
        Console.WriteLine($"{stamp} {msg}");

        if (string.IsNullOrEmpty(Dir) || !Directory.Exists(Dir))
        {
            Enabled = false;
            Console.WriteLine($"{stamp} Logging directory '{Dir}' not found.");
            Console.WriteLine($"{stamp} Stopped logging.");
            return;
        }
        string file = Path.Combine(Dir, $"manager_{now:yyyyMMdd}.log");
        try { File.AppendAllText(file, $"{stamp} {msg}{Environment.NewLine}"); }
        catch (Exception ex)
        {
            Enabled = false;
            Console.WriteLine($"{stamp} {ex.Message}");
            Console.WriteLine($"{stamp} Stopped logging to {file}.");
        }
    }
}

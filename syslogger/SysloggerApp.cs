using Lib_STARS;

namespace StarsSyslogger;

/// <summary>受信した STARS メッセージを日付ごとのログファイルに記録する。</summary>
internal sealed class SysloggerApp : IDisposable
{
    private readonly StarsInterface3 _stars;
    private readonly string _myNode;
    private readonly string _configFile;
    private readonly SysloggerConfig _startConfig;
    // 監視側(メインスレッド)が丸ごと差し替え、受信側は 1 件ごとに読み出す
    private volatile LogSettings _settings;
    private (DateTime, long) _signature;
    private (DateTime, long) _failedSignature;

    /// <summary>実行中に差し替えられる、記録に関する設定。</summary>
    private sealed record LogSettings(string LogPath, int LimitLength, List<string> IgnoreWords)
    {
        public static LogSettings From(SysloggerConfig conf) => new(
            string.IsNullOrEmpty(conf.Logfile_Path) ? AppContext.BaseDirectory : conf.Logfile_Path,
            conf.MaxLogLengthLimit,
            conf.IgnoreWords);
    }

    public bool IsConnected => _stars.IsConnected;

    public SysloggerApp(SysloggerConfig conf, string configFile, (DateTime, long) signature)
    {
        _myNode = conf.STARS_Node;
        _configFile = configFile;
        _startConfig = conf;
        _settings = LogSettings.From(conf);
        _signature = signature;

        _stars = new StarsInterface3(CreateConnectionInfo(conf));
        _stars.DataReceived += OnDataReceived;
        // 接続失敗やログ書き込みの例外はここに通知される
        _stars.ErrorReceived += (_, e) => Console.Error.WriteLine($"[stars] {e.ErrorMessage}");
        _stars.Connect(callbackmode: true);
    }

    /// <summary>STARS_Keyword があれば優先し、無ければキーファイル (既定は &lt;ノード名&gt;.key) を使う。</summary>
    private static StarsConnectionInfo CreateConnectionInfo(SysloggerConfig conf)
    {
        if (!string.IsNullOrEmpty(conf.STARS_Keyword))
            return new StarsConnectionInfo(conf.STARS_IP, conf.STARS_Port, conf.STARS_Node, conf.STARS_Keyword, useKeyWord: true);

        string keyFile = string.IsNullOrEmpty(conf.STARS_Keyfile) ? conf.STARS_Node + ".key" : conf.STARS_Keyfile;
        // カレントディレクトリに無ければ実行ファイルのフォルダを使う
        if (!File.Exists(keyFile)) keyFile = Path.Combine(AppContext.BaseDirectory, keyFile);
        return new StarsConnectionInfo(conf.STARS_IP, conf.STARS_Port, conf.STARS_Node, keyFile);
    }

    /// <summary>
    /// 設定ファイルが書き換えられていれば読み直して、すぐに適用する。
    /// 読めないときや内容に誤りがあるときは、直前の設定を使い続ける。
    /// </summary>
    public void ReloadIfChanged()
    {
        var signature = SysloggerConfig.SignatureOf(_configFile);
        if (signature == _signature) return;

        SysloggerConfig conf;
        try
        {
            conf = SysloggerConfig.Load(_configFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // 内容の誤りは次に書き換えられるまで待つ。読めないだけ(書き込み中など)なら次の回に再び読む。
            if (ex is System.Text.Json.JsonException) _signature = signature;
            if (signature != _failedSignature)
                Console.Error.WriteLine($"{_configFile}: {ex.Message} (keeping the previous settings)");
            _failedSignature = signature;
            return;
        }

        _signature = signature;
        _failedSignature = default;
        _settings = LogSettings.From(conf);
        Console.WriteLine($"{_configFile}: reloaded.");

        var start = _startConfig;
        if ((conf.STARS_IP, conf.STARS_Port, conf.STARS_Node, conf.STARS_Keyword, conf.STARS_Keyfile) !=
            (start.STARS_IP, start.STARS_Port, start.STARS_Node, start.STARS_Keyword, start.STARS_Keyfile))
            Console.Error.WriteLine("Changes to the STARS_* items take effect after restart.");
    }

    private void OnDataReceived(object? sender, StarsCbArgs e)
    {
        var received = DateTime.Now;

        if (e.To == _myNode && e.Command.Equals("getversion", StringComparison.OrdinalIgnoreCase))
        {
            _stars.Send(e.From, $"@{e.Command} {Program.Version}");
            return;
        }

        if (e.To == _myNode && e.Command.Equals("help", StringComparison.OrdinalIgnoreCase))
        {
            _stars.Send(e.From, $"@{e.Command} getversion");
            return;
        }

        var settings = _settings;
        string message = e.RawMessage;
        if (settings.IgnoreWords.Any(word => message.Contains(word))) return;

        if (settings.LimitLength > 0 && message.Length > settings.LimitLength) message = message[..settings.LimitLength];
        WriteLog(settings.LogPath, message, received);
    }

    private static void WriteLog(string logPath, string message, DateTime time)
    {
        string path = Path.Combine(logPath, $"slog{time:yyyy-MM-dd}.txt");
        File.AppendAllText(path, $"{time:yyyy-MM-dd HH:mm:ss.fff} {message}{Environment.NewLine}");
    }

    public void Dispose()
    {
        _stars.DataReceived -= OnDataReceived;
        _stars.Dispose();
    }
}

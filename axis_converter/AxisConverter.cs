using System.Globalization;
using Lib_STARS;

namespace AxisConverterClient;

/// <summary>
/// 軸ノードのパルス値を工学値に変換して、"ノード名.軸名" の軸として公開する。
/// </summary>
internal class AxisConverter
{
    // 切断中の再接続と、値を取得できていない軸の問い合わせを行う間隔。
    const int RetryIntervalMs = 5000;

    // 呼び出し側の待ち時間(AxisNode は 5 秒)より先にエラーを返せる長さにする。
    const int ReplyTimeoutMs = 3000;

    const string NotAvailable = "Er: Value is not available";

    const string NodeCommands = "GetAxisList GetMotorList IsBusy flushdata flushdatatome hello help getversion";

    const string AxisCommands = "GetValue SetValue SetValueREL Preset Stop IsBusy "
        + "GetHighSpeed GetMiddleSpeed GetLowSpeed SetHighSpeed SetMiddleSpeed SetLowSpeed "
        + "SpeedHigh SpeedMiddle SpeedLow GetSpeedSelected hello help getversion";

    readonly ApplicationConfig config;
    readonly string configPath;
    readonly bool debug;
    readonly StarsConnection stars;
    readonly List<PhysicalAxis> axes;
    readonly ManualResetEventSlim finished = new();

    // 軸の状態は、受信スレッドとメインスレッドの両方から使う。
    readonly object gate = new();

    string NodeName => config.StarsConfig.NodeName;

    public AxisConverter(ApplicationConfig config, string configPath, bool debug)
    {
        this.config = config;
        this.configPath = configPath;
        this.debug = debug;

        var server = config.StarsConfig;
        stars = new StarsConnection(new StarsConnectionInfo(
            server.ServerAddress,
            server.ServerPort,
            server.NodeName,
            server.UseKeyWord ? server.KeyWordString : server.KeyFilename,
            server.UseKeyWord));

        axes = config.AxisConvertList.Select(item => new PhysicalAxis(item, config.DecimalPlaces)).ToList();
    }

    public void RequestStop() => finished.Set();

    /// <summary>接続して、終了を指示されるまで動く。切断されたら再接続する。戻り値は終了コード。</summary>
    public int Run()
    {
        using (stars)
        {
            stars.DataReceived += (_, e) =>
            {
                if (debug) Console.WriteLine($"RECV {e.AllMessage}");
                lock (gate) OnMessage(e);
            };
            stars.Disconnected += (_, _) =>
            {
                Log("STARS connection lost.");
                lock (gate)
                {
                    foreach (var axis in axes) axis.Invalidate();
                }
            };

            if (!stars.Connect())
            {
                Log("STARS Connection error.");
                return 1;
            }

            Log($"Connected to STARS as {NodeName}.");
            Subscribe();

            while (!finished.Wait(RetryIntervalMs))
            {
                if (!stars.IsConnected)
                {
                    if (stars.Connect())
                    {
                        Log("Reconnected to STARS.");
                        Subscribe();
                    }
                    continue;
                }

                lock (gate)
                {
                    foreach (var axis in axes.Where(a => a.SourcePulse == null || a.SourceIsBusy == null))
                    {
                        Query(axis);
                    }
                }
            }
        }

        return 0;
    }

    static void Log(string message) => Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}");

    void Send(string message)
    {
        if (debug) Console.WriteLine($"SEND {message}");
        stars.SendMessage(message);
    }

    // 変換元の値と状態、接続と切断の通知を受け取る登録をして、現在の状態を問い合わせる。
    void Subscribe()
    {
        foreach (var node in axes.SelectMany(a => new[] { a.Config.NodeName, a.WatchedNode }).Distinct())
        {
            // STARS bridge 経由のノードは、相手側の System に登録する。
            var axis = axes.First(a => a.Config.NodeName == node || a.WatchedNode == node);
            int bridgeEnd = axis.ControllerName.LastIndexOf('.');
            if (bridgeEnd >= 0)
            {
                string bridge = axis.ControllerName[..bridgeEnd];
                Send($"{bridge}.System flgon {node[(bridge.Length + 1)..]}");
            }
            else
            {
                Send($"System flgon {node}");
            }
        }

        foreach (var axis in axes)
        {
            Query(axis);
        }
    }

    void Query(PhysicalAxis axis)
    {
        Send($"{axis.Config.NodeName} IsBusy");
        Send($"{axis.Config.NodeName} GetValue");
    }

    // 受信スレッドから 1 件ずつ、gate を取った状態で呼ばれる。
    void OnMessage(DataReceivedEventArgs e)
    {
        if (e.Command is "_Connected" or "_Disconnected")
        {
            OnSourceConnection(e);
            return;
        }

        var source = axes.Where(a => a.Config.NodeName == e.From).ToList();
        if (source.Count > 0 && HandleSourceMessage(e, source))
        {
            return;
        }

        // 返答(@...)とイベント(_...)には返事をしない。
        if (e.Command.StartsWith('@') || e.Command.StartsWith('_'))
        {
            return;
        }

        var target = axes.FirstOrDefault(a => e.To == $"{NodeName}.{a.Config.AxisName}");
        if (target != null)
        {
            HandleAxisCommand(e, target);
        }
        else if (e.To == NodeName)
        {
            HandleNodeCommand(e);
        }
        else
        {
            // 呼び出し側が返事を対応付けられるように、宛先の名前で返す。
            Send($"{e.To}>{e.From} @{e.Command} Er: Wrong sub node name");
        }
    }

    // 変換元の装置クライアントが接続・切断した。
    void OnSourceConnection(DataReceivedEventArgs e)
    {
        foreach (var axis in axes.Where(a => a.WatchedNode == e.From || a.Config.NodeName == e.From))
        {
            axis.Invalidate();
            if (e.Command == "_Connected")
            {
                Query(axis);
            }
        }
    }

    // 変換元の軸からの返答とイベントを取り込む。該当するコマンドなら true。エラーの返答は取り込まない。
    bool HandleSourceMessage(DataReceivedEventArgs e, List<PhysicalAxis> source)
    {
        switch (e.Command)
        {
            case "@IsBusy":
            case "_ChangedIsBusy":
                if (e.Parameters is "0" or "1")
                {
                    foreach (var axis in source)
                    {
                        axis.SourceIsBusy = e.Parameters == "1";
                        PublishBusy(axis);
                    }
                }
                return true;

            case "@GetValue":
            case "_ChangedValue":
                if (decimal.TryParse(e.Parameters, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal pulse))
                {
                    foreach (var axis in source)
                    {
                        axis.SourcePulse = pulse;
                        PublishValue(axis);
                    }
                }
                return true;

            default:
                return false;
        }
    }

    void PublishBusy(PhysicalAxis axis)
    {
        bool busy = axis.SourceIsBusy == true;
        if (axis.PublishedBusy == busy) return;

        axis.PublishedBusy = busy;
        Send($"{NodeName}.{axis.Config.AxisName}>System _ChangedIsBusy {(busy ? 1 : 0)}");
    }

    void PublishValue(PhysicalAxis axis)
    {
        if (axis.Value is not decimal value || value == axis.PublishedValue) return;

        axis.PublishedValue = value;
        Send($"{NodeName}.{axis.Config.AxisName}>System _ChangedValue {Format(axis, value)}");
    }

    static string Format(PhysicalAxis axis, decimal value) =>
        value.ToString($"F{axis.DecimalPlaces}", CultureInfo.InvariantCulture);

    // "ノード名.軸名" 宛てのコマンド。
    void HandleAxisCommand(DataReceivedEventArgs e, PhysicalAxis axis)
    {
        string header = $"{e.To}>{e.From} @{e.Command}";

        switch (e.Command)
        {
            case "GetValue":
                Send($"{header} {(axis.Value is decimal present ? Format(axis, present) : NotAvailable)}");
                break;

            case "IsBusy":
                Send($"{header} {(axis.SourceIsBusy is bool busy ? (busy ? "1" : "0") : NotAvailable)}");
                break;

            case "SetValue":
            case "SetValueREL":
            case "Preset":
                HandleValueCommand(e, axis, header);
                break;

            case "Stop":
                _ = RelaySettingAsync(header, "", axis, "Stop", "", needsRemote: false);
                break;

            // 速度は変換せず、変換元の値をそのまま扱う。
            case "SetHighSpeed":
            case "SetMiddleSpeed":
            case "SetLowSpeed":
                _ = RelaySettingAsync(header, e.Parameters, axis, e.Command, e.Parameters);
                break;

            case "SpeedHigh":
            case "SpeedMiddle":
            case "SpeedLow":
                _ = RelaySettingAsync(header, "", axis, e.Command, "");
                break;

            case "GetHighSpeed":
            case "GetMiddleSpeed":
            case "GetLowSpeed":
            case "GetSpeedSelected":
                _ = RelayQueryAsync(header, axis, e.Command);
                break;

            default:
                if (!HandleCommonCommand(e, header, AxisCommands))
                {
                    Send($"{header} Er: Command is wrong");
                }
                break;
        }
    }

    // 工学値を引数に取るコマンド。
    void HandleValueCommand(DataReceivedEventArgs e, PhysicalAxis axis, string header)
    {
        void Reply(string result) => Send($"{header} {e.Parameters} {result}");

        if (!decimal.TryParse(e.Parameters, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value))
        {
            Reply("Er: Parameter is wrong");
            return;
        }

        try
        {
            if (e.Command == "Preset")
            {
                Reply(Preset(axis, value));
                return;
            }

            if (e.Command == "SetValueREL")
            {
                // 現在値が分からないまま相対移動すると、意図しない位置へ動く。
                if (axis.Value is not decimal present)
                {
                    Reply(NotAvailable);
                    return;
                }
                value += present;
            }

            if (!axis.IsWithinLimit(value))
            {
                Reply("Er: Parameter exceeded limit");
                return;
            }

            // 変換元が受け付けたかどうかを返す。
            string pulse = axis.ToPulse(value).ToString(CultureInfo.InvariantCulture);
            _ = RelaySettingAsync(header, e.Parameters, axis, "SetValue", pulse);
        }
        catch (OverflowException)
        {
            Reply("Er: Parameter is wrong");
        }
    }

    // 現在位置が指定の値になるように ZeroPositionPulse を変えて保存する。変換元のパルス値は書き換えない。
    // ソフトリミットは、同じ機械位置を指すように値をずらす。
    string Preset(PhysicalAxis axis, decimal value)
    {
        if (axis.SourcePulse is not decimal pulse || axis.Value is not decimal before) return NotAvailable;
        if (axis.SourceIsBusy != false) return "Er: Busy.";

        var item = axis.Config;
        var (zero, minimum, maximum) = (item.ZeroPositionPulse, item.LimitMinimum, item.LimitMaximum);

        item.ZeroPositionPulse = (long)Math.Round(pulse - (value / item.PulseParameter_mm), MidpointRounding.AwayFromZero);
        decimal shift = axis.ToValue(pulse) - before;
        item.LimitMinimum += shift;
        item.LimitMaximum += shift;

        try
        {
            config.Save(configPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            (item.ZeroPositionPulse, item.LimitMinimum, item.LimitMaximum) = (zero, minimum, maximum);
            Log($"Could not save config file [{configPath}]. {ex.Message}");
            return "Er: Could not save the config file";
        }

        Log($"Preset {item.AxisName}: ZeroPositionPulse {zero} -> {item.ZeroPositionPulse}");
        PublishValue(axis);
        return "Ok:";
    }

    // 変換元にコマンドを送って返答を待つ。
    Task<StarsReply> RequestSourceAsync(PhysicalAxis axis, string command, string parameters, bool needsRemote)
    {
        // pm16 は Remote にしないと、動かしたり設定を変えたりできない。
        if (needsRemote && axis.ControllerName.Contains("pm16"))
        {
            Send($"{axis.ControllerName} Remote");
        }

        if (debug) Console.WriteLine($"SEND {axis.Config.NodeName} {command} {parameters}".TrimEnd());
        return stars.RequestAsync(axis.Config.NodeName, command, parameters, ReplyTimeoutMs);
    }

    // 設定や動作のコマンドを変換元に送り、結果を "<引数> Ok:" または "<引数> Er: ..." で返す。
    async Task RelaySettingAsync(string header, string echo, PhysicalAxis axis, string command, string parameters,
        bool needsRemote = true)
    {
        var reply = await RequestSourceAsync(axis, command, parameters, needsRemote);

        string head = echo.Length > 0 ? $"{header} {echo}" : header;
        Send($"{head} {(reply.IsSuccess ? "Ok:" : ErrorText(axis, reply))}");
    }

    // 問い合わせのコマンドを変換元に送り、返ってきた値をそのまま返す。
    async Task RelayQueryAsync(string header, PhysicalAxis axis, string command)
    {
        var reply = await RequestSourceAsync(axis, command, "", needsRemote: false);

        Send($"{header} {(reply.IsSuccess ? reply.Parameters : ErrorText(axis, reply))}");
    }

    // 変換元の返答から "Er: ..." の部分を取り出す。返答がなければ理由を作る。
    static string ErrorText(PhysicalAxis axis, StarsReply reply)
    {
        int start = reply.Parameters.IndexOf("Er:", StringComparison.Ordinal);
        if (start >= 0) return reply.Parameters[start..];

        return $"Er: {axis.Config.NodeName} {(reply.Parameters.Length > 0 ? reply.Parameters : reply.Status.ToString())}";
    }

    // ノード名宛てのコマンド。
    void HandleNodeCommand(DataReceivedEventArgs e)
    {
        string header = $"{e.To}>{e.From} @{e.Command}";

        if (e.Command == config.TerminationCommand)
        {
            RequestStop();
            return;
        }

        switch (e.Command)
        {
            case "GetAxisList":
            case "GetMotorList":
                Send($"{header} {string.Join(" ", axes.Select(a => a.Config.AxisName))}");
                break;

            case "flushdata":
                FlushData("System");
                break;

            case "flushdatatome":
                FlushData(e.From);
                break;

            case "IsBusy":
                // どれかの軸が動いていれば 1。
                Send($"{header} {(axes.Any(a => a.SourceIsBusy == true) ? 1 : 0)}");
                break;

            default:
                if (!HandleCommonCommand(e, header, $"{NodeCommands} {config.TerminationCommand}"))
                {
                    Send($"{header} Er: Command is wrong");
                }
                break;
        }
    }

    // ノードと軸に共通のコマンド。
    bool HandleCommonCommand(DataReceivedEventArgs e, string header, string commandList)
    {
        switch (e.Command)
        {
            case "hello":
                Send($"{header} Nice to meet you.");
                return true;

            case "help":
                Send($"{header} {commandList}");
                return true;

            case "getversion":
                Send($"{header} {Program.Version}");
                return true;

            default:
                return false;
        }
    }

    void FlushData(string destination)
    {
        foreach (var axis in axes)
        {
            if (axis.Value is decimal value)
            {
                Send($"{NodeName}.{axis.Config.AxisName}>{destination} _ChangedValue {Format(axis, value)}");
            }
        }
    }
}

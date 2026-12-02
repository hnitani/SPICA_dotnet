using System.Text.Json;
using Lib_STARS;
using SimpleScanApp;

namespace SimpleScanWebApp.Services
{
    /// <summary>
    /// 装置の持ち主。STARS への接続、軸、カウンター、スキャンをサーバーに 1 組だけ持ち、全ブラウザで共有する。
    /// ブラウザを閉じてもスキャンは続く。操作はすべて操作権を持つセッションからだけ受け付ける。
    ///
    /// Lib_STARS の軸・カウンターは生成時の SynchronizationContext に通知するため、
    /// 画面の回線に結び付かないよう、装置の操作は Task.Run の中で行う。
    /// </summary>
    public sealed class ScanStation : IDisposable
    {
        const int MaxLog = 50;

        readonly ControlLock control;
        readonly ILogger<ScanStation> logger;
        readonly string settingsPath;
        readonly string keyDirectory;
        readonly AppSettings settings;

        readonly object sync = new object();

        StarsDriver? driver;
        AxisDriver? axis;
        CounterDriver? counter;
        SimpleScanner? scanner;
        CancellationTokenSource? scanCts;
        CancellationTokenSource? axisListCts;

        string[] nodes = Array.Empty<string>();
        string[] axisChildren = Array.Empty<string>();

        bool connecting;
        bool busy;
        bool scanRunning;
        bool disposed;

        string connectionStatus = "Not connected";
        string message = "";
        bool messageIsError;
        string scanStatus = "";
        readonly LinkedList<string> log = new LinkedList<string>();

        int notifyPending;

        public ScanStation(ControlLock control, ILogger<ScanStation> logger, IConfiguration configuration)
        {
            this.control = control;
            this.logger = logger;

            settingsPath = configuration["SimpleScan:SettingsPath"] is { Length: > 0 } path
                ? path
                : Path.Combine(AppContext.BaseDirectory, "SimpleScanWebApp.settings.json");
            keyDirectory = Path.Combine(AppContext.BaseDirectory, "keys");

            settings = AppSettings.Load(settingsPath, out string? warning);
            if (warning != null) Report(warning, true);
        }

        /// <summary>状態が変わったとき(短時間の変化はまとめて通知する)。</summary>
        public event Action? Changed;

        public string KeyDirectory => keyDirectory;

        public IReadOnlyList<ScanResult> Results => scanner?.ScanResults ?? Array.Empty<ScanResult>();

        #region Snapshot

        static T Copy<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value))!;

        UiState ComputeUi()
        {
            return UiStateCalculator.Compute(new UiInputs(
                Connecting: connecting,
                Connected: driver?.IsConnected == true,
                AxisSet: axis != null,
                AxisReady: axis?.IsReady == true,
                CounterSet: counter != null,
                CounterReady: counter?.IsReady == true,
                Busy: busy,
                ScanRunning: scanRunning,
                HasResults: Results.Count > 0));
        }

        public StationSnapshot Snapshot()
        {
            lock (sync)
            {
                return new StationSnapshot
                {
                    Ui = ComputeUi(),
                    ConnectionStatus = connectionStatus,
                    Message = message,
                    MessageIsError = messageIsError,
                    Host = settings.Connection.Host,
                    Port = settings.Connection.Port,
                    NodeName = settings.Connection.NodeName,
                    UseKeyWord = settings.Connection.UseKeyWord,
                    Nodes = nodes,
                    AxisChildren = axisChildren,
                    Devices = Copy(settings.Devices),
                    Manual = Copy(settings.Manual),
                    Scan = Copy(settings.Scan),
                    AxisNode = axis?.NodeName,
                    AxisValue = axis?.PresentValue,
                    AxisBusy = axis?.IsBusy == true,
                    AxisDecimals = axis?.Config.DecimalPlaces,
                    CounterNode = counter?.NodeName,
                    CounterBusy = counter?.IsBusy == true,
                    Channels = counter?.ChNumber ?? 0,
                    Pulse = counter?.Pulse ?? new List<long>(),
                    NetPulse = counter?.NetPulse ?? new List<long>(),
                    Offset = counter?.Offset ?? new List<decimal>(),
                    ScanStatus = scanStatus,
                    Results = Results,
                    Log = log.ToArray()
                };
            }
        }

        #endregion

        #region Notification

        // 受信のたびに全画面を描き直さないよう、50 ms の間の変化は 1 回の通知にまとめる。
        void NotifyChanged()
        {
            if (Interlocked.Exchange(ref notifyPending, 1) == 1) return;

            _ = Task.Run(async () =>
            {
                await Task.Delay(50);
                Interlocked.Exchange(ref notifyPending, 0);

                foreach (var handler in Changed?.GetInvocationList() ?? Array.Empty<Delegate>())
                {
                    try
                    {
                        ((Action)handler)();
                    }
                    catch (Exception e)
                    {
                        logger.LogDebug(e, "A view failed to update.");
                    }
                }
            });
        }

        void AddLog(string text)
        {
            lock (sync)
            {
                log.AddFirst(text);
                while (log.Count > MaxLog) log.RemoveLast();
            }
        }

        void Report(string text, bool isError)
        {
            lock (sync)
            {
                message = text;
                messageIsError = isError;
            }
            AddLog($"{DateTime.Now:HH:mm:ss} {(isError ? "Error: " : "")}{text}");
            if (isError) logger.LogWarning("{Message}", text);
            NotifyChanged();
        }

        #endregion

        #region Guards

        // 画面のボタンの無効化だけに頼らず、サーバー側でも操作権と状態を確認する。
        bool Allowed(string sessionId, Func<UiState, bool> enabled)
        {
            if (disposed) return false;

            if (!control.IsHolder(sessionId))
            {
                Report("操作権がないため、操作できません。", true);
                return false;
            }

            lock (sync)
            {
                return enabled(ComputeUi());
            }
        }

        // 手動の移動・計数やデバイスの初期化などを、同時に 1 つだけ実行する。
        async Task RunExclusiveAsync(Func<Task> operation)
        {
            lock (sync)
            {
                if (busy || scanRunning || connecting) return;
                busy = true;
            }
            NotifyChanged();

            try
            {
                await Task.Run(operation);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                Report(e.Message, true);
            }
            finally
            {
                lock (sync) { busy = false; }
                NotifyChanged();
            }
        }

        void Attempt(Action operation)
        {
            try
            {
                operation();
            }
            catch (Exception e)
            {
                Report(e.Message, true);
            }
        }

        #endregion

        #region Inputs

        /// <summary>入力欄の値の変更。全員の画面に反映される。</summary>
        public void UpdateInputs(string sessionId, Action<AppSettings> change)
        {
            if (!control.IsHolder(sessionId)) return;

            lock (sync) { change(settings); }
            NotifyChanged();
        }

        void SaveSettings()
        {
            try
            {
                lock (sync) { settings.Save(settingsPath); }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Report($"設定を保存できません: {e.Message}", true);
            }
        }

        #endregion

        #region Connection

        /// <summary>keys フォルダにある Keyfile の名前。</summary>
        public IReadOnlyList<string> KeyFiles()
        {
            return Directory.Exists(keyDirectory)
                ? Directory.GetFiles(keyDirectory).Select(f => Path.GetFileName(f)!).Order().ToArray()
                : Array.Empty<string>();
        }

        // 入力と保存内容から接続情報を作る。保存した Keyword は画面に送らない。
        // 別のサーバーへ保存済みの Keyword を送らないよう、接続先を変えたときは入力し直してもらう。
        StarsConnectionInfo? BuildConnectionInfo(ConnectionRequest request)
        {
            var saved = settings.Connection;
            string host = request.Host.Trim();
            string node = request.NodeName.Trim();
            string key = request.KeyInput;

            if (host == "" || node == "" || request.Port < 1 || request.Port > 65535)
            {
                Report("Address、Port、Node を確認してください。", true);
                return null;
            }

            if (key == "")
            {
                bool sameServer = string.Equals(host, saved.Host, StringComparison.OrdinalIgnoreCase)
                    && request.Port == saved.Port
                    && request.UseKeyWord == saved.UseKeyWord;
                if (!sameServer)
                {
                    Report("接続先を変えたときは、Keyword / Keyfile を指定し直してください。", true);
                    return null;
                }
                key = saved.KeyWord;
            }

            string keyOrPath = key;
            if (!request.UseKeyWord)
            {
                // サーバー上の任意のファイルは読ませない。
                if (!KeyFiles().Contains(key))
                {
                    Report($"Keyfile は {keyDirectory} に置いたものを選んでください。", true);
                    return null;
                }
                keyOrPath = Path.Combine(keyDirectory, key);
            }

            lock (sync)
            {
                saved.Host = host;
                saved.Port = request.Port;
                saved.NodeName = node;
                saved.UseKeyWord = request.UseKeyWord;
                saved.KeyWord = key;
            }

            return new StarsConnectionInfo(host, request.Port, node, keyOrPath, request.UseKeyWord);
        }

        static bool SameDestination(StarsConnectionInfo a, StarsConnectionInfo b)
        {
            return string.Equals(a.HostName, b.HostName, StringComparison.OrdinalIgnoreCase)
                && a.Port == b.Port
                && a.NodeName == b.NodeName
                && a.UseKeyWord == b.UseKeyWord
                && a.KeyFileOrWord == b.KeyFileOrWord;
        }

        public async Task ConnectAsync(string sessionId, ConnectionRequest request)
        {
            if (!Allowed(sessionId, ui => ui.ConnectButtonEnabled && ui.ConnectionFieldsEnabled)) return;

            var info = BuildConnectionInfo(request);
            if (info == null) return;

            lock (sync)
            {
                if (connecting) return;
                connecting = true;
                connectionStatus = "Connecting...";
            }
            NotifyChanged();

            bool connected = false;
            try
            {
                connected = await Task.Run(() =>
                {
                    if (driver == null)
                    {
                        driver = new StarsDriver(info);
                        driver.SystemMessageReceived += (s, e) => { AddLog(e.Message); NotifyChanged(); };
                        driver.Connected += (s, e) => SetConnectionStatus("Connected");
                        driver.Disconnected += (s, e) => SetConnectionStatus("Disconnected");
                    }
                    else if (!SameDestination(driver.ConnectionParameters, info))
                    {
                        // 接続先が変わったら、設定済みの軸とカウンターは別のサーバーのものなので解除する。
                        DisposeAxis();
                        DisposeCounter();
                        driver.UpdateConnectionParameters(info);
                    }

                    return driver.Connect();
                });
            }
            catch (Exception e)
            {
                Report(e.Message, true);
            }
            finally
            {
                lock (sync)
                {
                    connecting = false;
                    connectionStatus = connected ? "Connected" : "Connection failed";
                }
                NotifyChanged();
            }

            if (connected)
            {
                SaveSettings();
                Report($"{info.HostName}:{info.Port} に接続しました。", false);
                await RunExclusiveAsync(LoadNodesAsync);
            }
        }

        void SetConnectionStatus(string status)
        {
            lock (sync) { connectionStatus = status; }
            NotifyChanged();
        }

        public void Disconnect(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.ConnectButtonEnabled)) return;

            Attempt(() => driver?.Disconnect());
            SetConnectionStatus("Disconnected");
        }

        public async Task RefreshNodesAsync(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.RefreshEnabled)) return;
            await RunExclusiveAsync(LoadNodesAsync);
        }

        async Task LoadNodesAsync()
        {
            var current = driver;
            if (current == null || !current.IsConnected) return;

            var reply = await current.RequestAsync("System", "listnodes");
            if (!reply.IsSuccess)
            {
                Report($"ノード一覧を取得できません({reply.Status})。", true);
                return;
            }

            string[] list = reply.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(n => !settings.IgnoreNodes.Any(ig => n.StartsWith(ig, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            Array.Sort(list, StringComparer.OrdinalIgnoreCase);

            lock (sync)
            {
                nodes = list;
                var d = settings.Devices;
                if (d.AxisParentNode == null || !list.Contains(d.AxisParentNode)) d.AxisParentNode = list.FirstOrDefault();
                if (d.CounterNode == null || !list.Contains(d.CounterNode)) d.CounterNode = list.FirstOrDefault();
            }

            await LoadAxisChildrenAsync(settings.Devices.AxisParentNode);
        }

        #endregion

        #region Axis

        public async Task SelectAxisParentAsync(string sessionId, string parent)
        {
            if (!Allowed(sessionId, ui => ui.AxisSelectionEnabled)) return;

            lock (sync)
            {
                settings.Devices.AxisParentNode = parent;
                settings.Devices.AxisChildNode = null;
            }
            await Task.Run(() => LoadAxisChildrenAsync(parent));
        }

        // 続けて選び直したとき、先の要求の返答が後から届いて上書きしないよう、前の要求は取り消す。
        async Task LoadAxisChildrenAsync(string? parent)
        {
            var cts = new CancellationTokenSource();
            lock (sync)
            {
                axisListCts?.Cancel();
                axisListCts = cts;
                axisChildren = Array.Empty<string>();
            }
            NotifyChanged();

            var current = driver;
            if (parent == null || current == null || !current.IsConnected) return;

            try
            {
                var reply = await current.RequestAsync(parent, "GetMotorList", cancellationToken: cts.Token);
                lock (sync)
                {
                    if (cts.IsCancellationRequested || !reply.IsSuccess) return;

                    axisChildren = reply.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    var d = settings.Devices;
                    if (d.AxisChildNode == null || !axisChildren.Contains(d.AxisChildNode)) d.AxisChildNode = axisChildren.FirstOrDefault();
                }
                NotifyChanged();
            }
            catch (OperationCanceledException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        string? BuildAxisNode()
        {
            var d = settings.Devices;
            string? node = d.AxisParentNode;
            if (node == null) return null;

            if (d.AxisChildFromList && d.AxisChildNode != null && axisChildren.Contains(d.AxisChildNode))
            {
                node += "." + d.AxisChildNode;
            }
            else if (!d.AxisChildFromList && d.AxisChildManual.Trim() != "")
            {
                node += "." + d.AxisChildManual.Trim();
            }

            return node;
        }

        /// <summary>Set / Modify。設定済みなら解除し、未設定なら初期化する。</summary>
        public async Task ToggleAxisAsync(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.AxisSetButtonEnabled)) return;

            await RunExclusiveAsync(async () =>
            {
                if (axis != null)
                {
                    DisposeAxis();
                    return;
                }

                var current = driver;
                if (current == null || !current.IsConnected) return;

                string? node = BuildAxisNode();
                if (node == null)
                {
                    Report("軸のノードを選んでください。", true);
                    return;
                }

                int decimals = Math.Clamp(settings.Devices.DecimalPlaces, 0, 10);
                var newAxis = new AxisDriver(current, new AxisDriver.AxisDriverConfig(node, decimals));
                bool ready;
                try
                {
                    ready = await newAxis.InitAsync();
                }
                catch
                {
                    newAxis.Dispose();
                    throw;
                }

                if (!ready)
                {
                    newAxis.Dispose();
                    Report($"{node} は軸として応答しません。ノード名を確認してください。", true);
                    return;
                }

                newAxis.ValueChanged += (s, e) => NotifyChanged();
                newAxis.BusyChanged += (s, e) => NotifyChanged();
                newAxis.ReadyChanged += (s, e) => NotifyChanged();
                newAxis.ErrorOccurred += (s, e) => Report(e.Message, true);

                lock (sync)
                {
                    axis = newAxis;
                    ApplyDecimalPlaces(decimals);
                }
                Report($"軸 {node} を設定しました。", false);

                await newAxis.GetPresentValueAsync();
            });
        }

        // 表示より細かい値が残ると実際の位置と表示がずれるので、軸の桁数に丸める。
        void ApplyDecimalPlaces(int decimals)
        {
            decimal Round(decimal v) => Math.Round(v, decimals, MidpointRounding.AwayFromZero);

            settings.Manual.AbsPosition = Round(settings.Manual.AbsPosition);
            settings.Manual.RelStep = Round(settings.Manual.RelStep);
            settings.Scan.Start = Round(settings.Scan.Start);
            settings.Scan.End = Round(settings.Scan.End);
            settings.Scan.Step = Round(settings.Scan.Step);
        }

        void DisposeAxis()
        {
            AxisDriver? old;
            lock (sync)
            {
                old = axis;
                axis = null;
            }
            old?.Dispose();
        }

        public Task MoveAbsAsync(string sessionId)
        {
            return MoveAsync(sessionId, a => a.MoveABS(settings.Manual.AbsPosition));
        }

        public Task MoveRelAsync(string sessionId, int direction)
        {
            return MoveAsync(sessionId, a => a.MoveREL(settings.Manual.RelStep * Math.Sign(direction)));
        }

        async Task MoveAsync(string sessionId, Func<AxisDriver, Task> move)
        {
            if (!Allowed(sessionId, ui => ui.AxisControlEnabled && ui.AxisMoveEnabled)) return;

            var target = axis;
            if (target == null) return;
            await RunExclusiveAsync(() => move(target));
        }

        public void StopAxis(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.AxisStopEnabled)) return;
            Attempt(() => axis?.Stop());
        }

        #endregion

        #region Counter

        public async Task ToggleCounterAsync(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.CounterSetButtonEnabled)) return;

            await RunExclusiveAsync(async () =>
            {
                if (counter != null)
                {
                    DisposeCounter();
                    return;
                }

                var current = driver;
                if (current == null || !current.IsConnected) return;

                string? node = settings.Devices.CounterNode;
                if (node == null)
                {
                    Report("カウンターのノードを選んでください。", true);
                    return;
                }

                var newCounter = new CounterDriver(current, new CounterDriver.CounterDriverConfig(node));
                bool ready;
                try
                {
                    ready = await newCounter.InitAsync();
                }
                catch
                {
                    newCounter.Dispose();
                    throw;
                }

                if (!ready)
                {
                    newCounter.Dispose();
                    Report($"{node} はカウンターとして応答しません。ノード名を確認してください。", true);
                    return;
                }

                newCounter.BusyChanged += (s, e) => NotifyChanged();
                newCounter.ValueChanged += (s, e) => NotifyChanged();
                newCounter.ReadyChanged += (s, e) => NotifyChanged();
                newCounter.ErrorOccurred += (s, e) => Report(e.Message, true);

                lock (sync) { counter = newCounter; }
                Report($"カウンター {node} を設定しました。", false);
            });
        }

        void DisposeCounter()
        {
            CounterDriver? old;
            lock (sync)
            {
                old = counter;
                counter = null;
            }
            old?.Dispose();
        }

        public Task CountAsync(string sessionId)
        {
            return RunCountAsync(sessionId, c => c.Count(settings.Manual.CountDwell));
        }

        public Task CountOffsetAsync(string sessionId)
        {
            return RunCountAsync(sessionId, c => c.CountOffset(settings.Manual.CountDwell));
        }

        async Task RunCountAsync(string sessionId, Func<CounterDriver, Task> count)
        {
            if (!Allowed(sessionId, ui => ui.CounterControlEnabled && ui.CounterCountEnabled)) return;

            var target = counter;
            if (target == null) return;
            if (settings.Manual.CountDwell <= 0)
            {
                Report("計数時間は 0 より大きくしてください。", true);
                return;
            }
            await RunExclusiveAsync(() => count(target));
        }

        public void StopCounter(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.CounterStopEnabled)) return;
            Attempt(() => counter?.Stop());
        }

        #endregion

        #region Scan

        /// <summary>スキャンを開始する。完了を待たずに戻り、ブラウザを閉じても続く。</summary>
        public void StartScan(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.ScanGroupEnabled && ui.ScanButtonEnabled)) return;

            ScanParameters parameters;
            SimpleScanner newScanner;
            CancellationTokenSource cts;
            lock (sync)
            {
                if (scanRunning || busy || axis == null || counter == null) return;

                var s = settings.Scan;
                parameters = new ScanParameters(s.Start, s.End, s.Step, s.Dwell, s.Backlash);
                try
                {
                    SimpleScanner.BuildPositions(parameters);
                    if (s.Dwell <= 0) throw new ArgumentException("Dwell must be greater than zero.");
                }
                catch (ArgumentException e)
                {
                    Report(e.Message, true);
                    return;
                }

                newScanner = new SimpleScanner(axis, counter);
                newScanner.ScanStatusChanged += Scanner_ScanStatusChanged;
                newScanner.ScanResultAdded += (sender, e) => NotifyChanged();
                scanner = newScanner;
                cts = scanCts = new CancellationTokenSource();
                scanRunning = true;
                scanStatus = "Starting";
            }

            SaveSettings();
            Report("スキャンを開始しました。", false);

            _ = Task.Run(async () =>
            {
                try
                {
                    await newScanner.Scan(parameters, cts.Token);
                    Report("スキャンが完了しました。", false);
                }
                catch (OperationCanceledException)
                {
                    Report("スキャンを中断しました。", false);
                }
                catch (Exception e)
                {
                    Report(e.Message, true);
                }
                finally
                {
                    lock (sync)
                    {
                        scanRunning = false;
                        scanCts = null;
                    }
                    cts.Dispose();
                    NotifyChanged();
                }
            });
        }

        void Scanner_ScanStatusChanged(object? sender, ScanStatusChangedEventArgs e)
        {
            lock (sync)
            {
                scanStatus = e.State switch
                {
                    ScanState.Completed => "Completed",
                    ScanState.Canceled => "Canceled",
                    ScanState.Failed => $"Failed {e.Step + 1}/{e.TotalSteps}",
                    ScanState.Backlash => "Backlash",
                    _ => $"{e.State} {e.Step + 1}/{e.TotalSteps}"
                };
            }
            NotifyChanged();
        }

        public void StopScan(string sessionId)
        {
            if (!Allowed(sessionId, ui => ui.ScanStopEnabled)) return;

            lock (sync) { scanCts?.Cancel(); }
        }

        #endregion

        // サーバー終了時。
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;

            lock (sync) { scanCts?.Cancel(); }
            SaveSettings();

            // 軸とカウンターを先に破棄して flgoff を送ってから、接続を閉じる。
            DisposeAxis();
            DisposeCounter();
            driver?.Dispose();
        }
    }
}

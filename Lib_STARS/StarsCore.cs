using System.Diagnostics;

namespace Lib_STARS
{
    public enum StarsReplyStatus
    {
        /// <summary>返答を受け取り、"Er:" ではなかった。</summary>
        Success,
        /// <summary>返答を受け取ったが "Er:" だった(引数の復唱に続く "Er:" を含む)、またはノードが down。</summary>
        Error,
        Timeout,
        Canceled,
        SendFailed,
        /// <summary>未接続、または返答待ちの間に切断された。</summary>
        Disconnected
    }

    public sealed class StarsReply
    {
        public StarsReplyStatus Status { get; }
        public string From { get; }
        public string Command { get; }
        public string Parameters { get; }
        /// <summary>Command と Parameters を連結した文字列。</summary>
        public string Message { get; }

        public bool IsSuccess => Status == StarsReplyStatus.Success;
        /// <summary>サーバーから何らかの返答があった(Success または Error)。</summary>
        public bool HasReply => Status == StarsReplyStatus.Success || Status == StarsReplyStatus.Error;

        public StarsReply(StarsReplyStatus status, string from = "", string command = "", string parameters = "", string message = "")
        {
            Status = status;
            From = from;
            Command = command;
            Parameters = parameters;
            Message = message;
        }
    }

    public class StarsConnection : IDisposable
    {
        readonly StarsInterface3 stars;

        // 0: 切断, 1: 接続。切断イベントが二重に発生しないよう Interlocked で遷移させる。
        int connectionState = 0;
        public bool IsConnected => Volatile.Read(ref connectionState) == 1;

        public StarsConnectionInfo ConnectionParameters { get; private set; }

        public List<string> ReceivedMessageLog { get; private set; } = new List<string>();
        public List<string> SystemMessageLog { get; private set; } = new List<string>();
        public int MaxLogNumber { get; private set; } = 1000;

        volatile bool useKeepAliveMode = false;
        public bool UseKeepAliveMode => useKeepAliveMode;
        public decimal KeepAliveCheckIntervalSeconds { set; get; } = 3600;
        public decimal KeepAliveRetryIntervalSeconds { set; get; } = 600;
        public decimal KeepAliveReplyTimeoutSeconds { get; set; } = 10m;
        public string KeepAliveNode { get; set; } = "System";
        public string KeepAliveCommand { get; set; } = "hello";
        readonly System.Timers.Timer keepAliveTimer;

        readonly object logLock = new object();
        readonly object connectionLock = new object();
        volatile bool disposed = false;

        /// <param name="autoConnect">true のときコンストラクター内で接続する(イベントは購読前なので、結果は IsConnected で確認する)。</param>
        public StarsConnection(StarsConnectionInfo connectionParameters, bool autoConnect = false, bool useKeepAlive = false)
        {
            ConnectionParameters = connectionParameters ?? throw new ArgumentNullException(nameof(connectionParameters));

            stars = new StarsInterface3(ConnectionParameters);
            stars.ErrorReceived += Stars_ErrorReceived;
            stars.Disconnected += Stars_Disconnected;

            keepAliveTimer = new System.Timers.Timer { AutoReset = false };
            keepAliveTimer.Elapsed += KeepAliveTimerElapsed;

            if (autoConnect)
            {
                Connect();
            }

            if (useKeepAlive)
            {
                KeepAliveModeStart();
            }
        }

        #region Events

        public event EventHandler<DataReceivedEventArgs>? DataReceived;
        protected virtual void OnDataReceived(DataReceivedEventArgs e)
        {
            DataReceived?.Invoke(this, e);
        }

        public event EventHandler<SystemMessageReceivedEventArgs>? SystemMessageReceived;
        protected virtual void OnSystemMessageReceived(SystemMessageReceivedEventArgs e)
        {
            SystemMessageReceived?.Invoke(this, e);
        }

        /// <summary>接続が確立したとき(再接続を含む)。Connect() を呼んだスレッドで発生する。</summary>
        public event EventHandler? Connected;
        protected virtual void OnConnected()
        {
            Connected?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>接続が失われたとき(Disconnect() による切断とサーバー側の切断の両方)。</summary>
        public event EventHandler? Disconnected;
        protected virtual void OnDisconnected()
        {
            Disconnected?.Invoke(this, EventArgs.Empty);
        }

        // 購読側の例外で受信処理・タイマー処理が止まらないようにする。
        void Raise(Action raiser)
        {
            try
            {
                raiser();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Exception in event handler: {e}");
            }
        }

        #endregion

        #region Connection

        public bool Connect()
        {
            ThrowIfDisposed();

            bool connectedNow;
            bool ok;
            lock (connectionLock)
            {
                ok = ConnectCore(out connectedNow);
            }

            FlushDeferredSystemMessages();

            if (connectedNow) Raise(() => OnConnected());
            return ok;
        }

        /// <summary>
        /// 接続先を変更する。接続中は変更できない(先に Disconnect() する)。
        /// 変更後の Connect() は新しい接続先に接続する。
        /// </summary>
        public void UpdateConnectionParameters(StarsConnectionInfo connectionParameters)
        {
            ArgumentNullException.ThrowIfNull(connectionParameters);
            ThrowIfDisposed();

            lock (connectionLock)
            {
                if (IsConnected)
                {
                    throw new InvalidOperationException("Cannot change the connection parameters while connected.");
                }

                ConnectionParameters = connectionParameters;
                stars.ConnectionInfo = connectionParameters;
            }
        }

        public bool Disconnect()
        {
            ThrowIfDisposed();

            bool disconnectedNow;
            lock (connectionLock)
            {
                disconnectedNow = DisconnectCore();
            }

            FlushDeferredSystemMessages();

            if (disconnectedNow) Raise(() => OnDisconnected());
            return true;
        }

        public bool Reconnect()
        {
            ThrowIfDisposed();
            AddSystemMessage("Info: STARS Trying Re-Connection");

            bool disconnectedNow;
            bool connectedNow;
            bool ok;
            lock (connectionLock)
            {
                disconnectedNow = DisconnectCore();
                ok = ConnectCore(out connectedNow);
            }

            FlushDeferredSystemMessages();

            if (disconnectedNow) Raise(() => OnDisconnected());
            if (connectedNow) Raise(() => OnConnected());
            return ok;
        }

        // connectionLock を持った状態で呼ぶ。接続済みなら何もせず成功扱い。
        bool ConnectCore(out bool connectedNow)
        {
            connectedNow = false;

            if (IsConnected)
            {
                AddSystemMessage("Info: STARS Already Connected");
                return true;
            }

            try
            {
                // ハンドラ登録前に受信が始まって取りこぼさないよう、コールバックは登録後に開始する。
                stars.Connect(false);
            }
            catch (Exception e)
            {
                AddSystemMessage($"Error: STARS Connection Failed > {e}");
                return false;
            }

            if (!stars.IsConnected)
            {
                AddSystemMessage("Error: STARS Connection Failed");
                return false;
            }

            stars.DataReceived -= Stars_DataReceived;
            stars.DataReceived += Stars_DataReceived;
            Interlocked.Exchange(ref connectionState, 1);
            stars.CallbackOn();

            connectedNow = true;
            AddSystemMessage("Info: STARS Connection Established");
            return true;
        }

        // connectionLock を持った状態で呼ぶ。接続中から切断に遷移したとき true。
        bool DisconnectCore()
        {
            bool wasConnected = Interlocked.Exchange(ref connectionState, 0) == 1;

            stars.DataReceived -= Stars_DataReceived;
            try
            {
                stars.Disconnect();
            }
            catch (Exception e)
            {
                AddSystemMessage($"Error: STARS Disconnection Failed > {e}");
            }

            if (wasConnected)
            {
                FailPendingRequests(StarsReplyStatus.Disconnected);
                AddSystemMessage("Info: STARS Connection Closed");
            }
            return wasConnected;
        }

        // サーバー側からの切断・通信エラー(受信スレッドで呼ばれる)。
        void Stars_Disconnected(object? sender, EventArgs e)
        {
            if (Interlocked.Exchange(ref connectionState, 0) != 1) return;

            stars.DataReceived -= Stars_DataReceived;
            FailPendingRequests(StarsReplyStatus.Disconnected);
            AddSystemMessage("Warning: STARS Connection Lost");
            Raise(() => OnDisconnected());
        }

        void Stars_ErrorReceived(object? sender, StarsErrorArgs e)
        {
            AddSystemMessage($"Error: {e.ErrorMessage}");
        }

        void Stars_DataReceived(object? sender, StarsCbArgs e)
        {
            Debug.WriteLine($"[RECV] {e.AllMessage}");

            AddReceivedMessage(e.AllMessage);

            // 購読側が例外を投げても返答待ちの完了は必ず行う。
            Raise(() => OnDataReceived(new DataReceivedEventArgs(e)));

            CompletePendingRequests(e);
        }

        #endregion

        #region KeepAlive

        public void KeepAliveModeStart()
        {
            ThrowIfDisposed();
            if (useKeepAliveMode) return;

            useKeepAliveMode = true;
            RestartKeepAliveTimer(KeepAliveCheckIntervalSeconds);
            AddSystemMessage("Info: Keep Alive Mode On, Timer Started");
        }

        public void KeepAliveModeStop()
        {
            if (!useKeepAliveMode) return;

            useKeepAliveMode = false;
            try
            {
                keepAliveTimer.Stop();
            }
            catch (ObjectDisposedException)
            {
            }
            AddSystemMessage("Info: Keep Alive Mode Off, Timer Stopped");
        }

        void RestartKeepAliveTimer(decimal seconds)
        {
            if (disposed || !useKeepAliveMode) return;

            try
            {
                keepAliveTimer.Interval = (double)Math.Clamp(seconds * 1000m, 1m, int.MaxValue);
                keepAliveTimer.Start();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        // Elapsed の未処理例外はプロセスを落とすため、最外周で必ず捕捉する。
        async void KeepAliveTimerElapsed(object? sender, System.Timers.ElapsedEventArgs e)
        {
            decimal next = KeepAliveRetryIntervalSeconds;

            try
            {
                if (disposed || !useKeepAliveMode) return;

                if (IsConnected)
                {
                    var reply = await RequestAsync(KeepAliveNode, KeepAliveCommand, "", (int)(KeepAliveReplyTimeoutSeconds * 1000)).ConfigureAwait(false);

                    if (reply.HasReply)
                    {
                        next = KeepAliveCheckIntervalSeconds;
                    }
                    else if (!disposed)
                    {
                        AddSystemMessage($"Warning: STARS KeepAlive No Reply ({reply.Status})");
                        next = Reconnect() ? KeepAliveCheckIntervalSeconds : KeepAliveRetryIntervalSeconds;
                    }
                }
                else if (!disposed)
                {
                    next = Connect() ? KeepAliveCheckIntervalSeconds : KeepAliveRetryIntervalSeconds;
                }
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                try
                {
                    AddSystemMessage($"Error: STARS KeepAlive Failed > {ex}");
                }
                catch
                {
                }
            }

            RestartKeepAliveTimer(next);
            Debug.WriteLine($"Keep alive Timer set {next} sec");
        }

        #endregion

        #region Send / Request

        // 送信に失敗しても再接続はここでは行わない(切断は受信側が検知して Disconnected を発生させる。再接続は KeepAlive または Reconnect() で行う)。
        public bool SendMessage(string str)
        {
            if (disposed || !IsConnected) return false;

            try
            {
                stars.Send(str);
            }
            catch (Exception e)
            {
                AddSystemMessage($"Error: STARS Send Message Failed > {e.Message}");
                return false;
            }

            return true;
        }

        sealed class PendingRequest
        {
            public PendingRequest(string node, string command, string sentParameters)
            {
                Node = node;
                Command = command;
                SentParameters = sentParameters;
            }

            public string Node { get; }
            public string Command { get; }
            public string SentParameters { get; }

            // 返答は "@command Er: ..." のほか、引数を復唱した "@command 引数 Er: ..." の形もある。
            public bool IsErrorReply(string parameters)
            {
                return parameters.StartsWith("Er:", StringComparison.Ordinal)
                    || (SentParameters.Length > 0 && parameters.StartsWith(SentParameters + " Er:", StringComparison.Ordinal));
            }
            public TaskCompletionSource<StarsReply> Completion { get; } = new TaskCompletionSource<StarsReply>(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        readonly List<PendingRequest> pendingRequests = new List<PendingRequest>();
        readonly object pendingLock = new object();

        // 注意: 呼び出し元の SynchronizationContext に戻る(UI から呼んだ場合、await 後にコントロールを触れる)。
        public Task<StarsReply> RequestAsync(string node, string command, string parameters = "", int timeoutMs = 5000, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(node);
            ArgumentException.ThrowIfNullOrWhiteSpace(command);

            string message = string.IsNullOrEmpty(parameters) ? $"{node} {command}" : $"{node} {command} {parameters}";
            return RequestCoreAsync(node, command, message, timeoutMs, cancellationToken);
        }

        async Task<StarsReply> RequestCoreAsync(string node, string command, string message, int timeoutMs, CancellationToken cancellationToken)
        {
            ThrowIfDisposed();
            if (!IsConnected) return new StarsReply(StarsReplyStatus.Disconnected);

            // message は "node command [引数]"。
            int headLength = node.Length + 1 + command.Length;
            string sentParameters = message.Length > headLength ? message.Substring(headLength + 1) : "";
            var pending = new PendingRequest(node, "@" + command, sentParameters);
            lock (pendingLock)
            {
                pendingRequests.Add(pending);
            }

            try
            {
                if (!SendMessage(message))
                {
                    return new StarsReply(IsConnected ? StarsReplyStatus.SendFailed : StarsReplyStatus.Disconnected);
                }

                try
                {
                    return await pending.Completion.Task.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), cancellationToken);
                }
                catch (TimeoutException)
                {
                    return new StarsReply(StarsReplyStatus.Timeout);
                }
                catch (OperationCanceledException)
                {
                    return new StarsReply(StarsReplyStatus.Canceled);
                }
            }
            finally
            {
                lock (pendingLock)
                {
                    pendingRequests.Remove(pending);
                }
            }
        }

        /// <summary>
        /// "node command [parameters]" を送り、返答に reply が含まれれば true。
        /// 返答の中身が必要な場合は RequestAsync を使う。
        /// </summary>
        public async Task<bool> SendMessageAndCheckReplyAsync(string str, int msTimeOut = 5000, string reply = "Ok:", bool caseSensitive = true, CancellationToken cancellationToken = default)
        {
            string[] sentMessage = str.Split();
            if (sentMessage.Length < 2)
                return false;

            var result = await RequestCoreAsync(sentMessage[0], sentMessage[1], str, msTimeOut, cancellationToken);
            return result.HasReply
                && result.Message.IndexOf(reply, caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) != -1;
        }

        void CompletePendingRequests(StarsCbArgs e)
        {
            lock (pendingLock)
            {
                bool replyMatched = false;
                foreach (var p in pendingRequests.ToArray())
                {
                    if (e.Message.Contains($"{p.Node} is down"))
                    {
                        pendingRequests.Remove(p);
                        p.Completion.TrySetResult(new StarsReply(StarsReplyStatus.Error, p.Node, e.Command, e.Parameters, e.Message));
                    }
                    else if (!replyMatched && p.Node == e.From && e.Command == p.Command)
                    {
                        replyMatched = true;
                        pendingRequests.Remove(p);

                        var status = p.IsErrorReply(e.Parameters) ? StarsReplyStatus.Error : StarsReplyStatus.Success;
                        p.Completion.TrySetResult(new StarsReply(status, e.From, e.Command, e.Parameters, e.Message));
                    }
                }
            }
        }

        void FailPendingRequests(StarsReplyStatus status)
        {
            lock (pendingLock)
            {
                foreach (var p in pendingRequests)
                {
                    p.Completion.TrySetResult(new StarsReply(status));
                }
                pendingRequests.Clear();
            }
        }

        #endregion

        #region Log

        void AddReceivedMessage(string str)
        {
            lock (logLock)
            {
                ReceivedMessageLog.Insert(0, $"{DateTime.Now} {str}");
                if (ReceivedMessageLog.Count > MaxLogNumber)
                {
                    ReceivedMessageLog.RemoveRange(MaxLogNumber, ReceivedMessageLog.Count - MaxLogNumber);
                }
            }
        }

        void AddSystemMessage(string str)
        {
            string entry;
            lock (logLock)
            {
                entry = $"{DateTime.Now} {str}";
                SystemMessageLog.Insert(0, entry);
                if (SystemMessageLog.Count > MaxLogNumber)
                {
                    SystemMessageLog.RemoveRange(MaxLogNumber, SystemMessageLog.Count - MaxLogNumber);
                }
            }

            Debug.WriteLine(entry);

            // connectionLock 中に購読側(UI の Invoke など)へ制御を渡すとデッドロックし得るため、
            // ロックを解放してから FlushDeferredSystemMessages() で通知する。
            if (Monitor.IsEntered(connectionLock))
            {
                lock (logLock)
                {
                    deferredSystemMessages.Enqueue(entry);
                }
                return;
            }

            Raise(() => OnSystemMessageReceived(new SystemMessageReceivedEventArgs(entry)));
        }

        readonly Queue<string> deferredSystemMessages = new Queue<string>();

        void FlushDeferredSystemMessages()
        {
            while (true)
            {
                string? entry;
                lock (logLock)
                {
                    if (!deferredSystemMessages.TryDequeue(out entry)) return;
                }
                Raise(() => OnSystemMessageReceived(new SystemMessageReceivedEventArgs(entry)));
            }
        }

        #endregion

        void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            useKeepAliveMode = false;

            keepAliveTimer.Stop();
            keepAliveTimer.Dispose();

            Interlocked.Exchange(ref connectionState, 0);
            stars.DataReceived -= Stars_DataReceived;
            stars.ErrorReceived -= Stars_ErrorReceived;
            stars.Disconnected -= Stars_Disconnected;
            stars.Dispose();

            FailPendingRequests(StarsReplyStatus.Disconnected);
        }
    }

    public class DataReceivedEventArgs : EventArgs
    {
        public string From { get; private set; }
        public string To { get; private set; }
        public string Command { get; private set; }
        public string Parameters { get; private set; }
        public string AllMessage { get; private set; }

        public DataReceivedEventArgs(StarsCbArgs str)
        {
            From = str.From;
            To = str.To;
            Command = str.Command;
            Parameters = str.Parameters;
            AllMessage = str.AllMessage;
        }
    }

    public class SystemMessageReceivedEventArgs : EventArgs
    {
        public string Message { get; private set; }

        public SystemMessageReceivedEventArgs(string str)
        {
            Message = str;
        }
    }

}

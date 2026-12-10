using System.Diagnostics;

namespace Lib_STARS
{
    /// <summary>STARS ノードのコマンドが失敗した(Er: 応答、送信失敗、切断など)。</summary>
    public class StarsCommandException : Exception
    {
        public StarsReply? Reply { get; }

        public StarsCommandException(string message, StarsReply? reply = null) : base(message)
        {
            Reply = reply;
        }
    }

    public class StarsNodeConfig
    {
        public string DisplayName { set; get; } = "";
        public string NodeName { set; get; } = "";

        public StarsNodeConfig() { }

        public StarsNodeConfig(string nodeName, string displayName = "")
        {
            NodeName = nodeName;
            DisplayName = displayName.Length > 0 ? displayName : nodeName;
        }
    }

    public class BusyChangedEventArgs : EventArgs
    {
        public bool IsBusy { get; }

        public BusyChangedEventArgs(bool value)
        {
            IsBusy = value;
        }
    }

    public class ErrorOccurredEventArgs : EventArgs
    {
        public string Message { get; }

        public ErrorOccurredEventArgs(string value)
        {
            Message = value;
        }
    }

    /// <summary>
    /// IsBusy / GetValue を持つ STARS ノード(pm16 の軸、CT のカウンターなど)用クライアントの共通基底。
    /// 初期化(flgon → IsBusy → GetValue)、Busy の追跡、完了待ち、再接続時の再初期化、イベント通知を担当する。
    /// 派生クラスは <see cref="ApplyValue"/> で値の読み取りだけを実装し、デバイス固有の操作を追加する。
    ///
    /// 使い方: 構築後に <see cref="InitAsync"/> を呼び、<see cref="IsReady"/> を確認する。
    /// 時間のかかる操作はタイムアウトで <see cref="TimeoutException"/>、
    /// コマンド失敗(Er: 応答・送信失敗・切断)で <see cref="StarsCommandException"/> を投げる。
    /// </summary>
    public abstract class StarsNodeClient : IDisposable
    {
        protected const int InitTimeoutMs = 3000;

        protected StarsConnection Stars { get; }

        public StarsNodeConfig Config { get; }
        public string DisplayName => Config.DisplayName;
        public string NodeName => Config.NodeName;

        volatile bool isBusy = false;
        public bool IsBusy => isBusy;

        volatile bool isReady = false;
        public bool IsReady => isReady;

        /// <summary>返答を待つコマンド(GetValue など)のタイムアウト。</summary>
        public int CommandTimeoutMs { get; set; } = 5000;

        readonly SynchronizationContext? syncContext = SynchronizationContext.Current;
        readonly SemaphoreSlim initLock = new SemaphoreSlim(1, 1);
        volatile bool initialized = false;

        // GetValue の返答が ApplyValue で受理されたか(返答は DataReceived → 返答待ちの完了の順に処理される)。
        volatile bool valueApplied = false;

        TaskCompletionSource<bool>? finishWaiter;

        volatile bool disposed = false;

        protected StarsNodeClient(StarsConnection starsConnection, StarsNodeConfig config)
        {
            Stars = starsConnection ?? throw new ArgumentNullException(nameof(starsConnection));
            Config = config ?? throw new ArgumentNullException(nameof(config));

            Stars.DataReceived += Stars_DataReceived;
            Stars.Connected += Stars_Connected;
            Stars.Disconnected += Stars_Disconnected;
        }

        #region Events

        public event EventHandler<BusyChangedEventArgs>? BusyChanged;
        protected virtual void OnBusyChanged()
        {
            var handler = BusyChanged;
            var args = new BusyChangedEventArgs(isBusy);
            RaiseOnContext(() => handler?.Invoke(this, args));
        }

        /// <summary>IsReady が変化したとき(初期化の成功・失敗、切断による解除、再接続後の再初期化)。</summary>
        public event EventHandler? ReadyChanged;
        protected virtual void OnReadyChanged()
        {
            var handler = ReadyChanged;
            RaiseOnContext(() => handler?.Invoke(this, EventArgs.Empty));
        }

        void SetReady(bool value)
        {
            if (isReady == value) return;
            isReady = value;
            OnReadyChanged();
        }

        /// <summary>サーバーからの非同期のエラー通知(要求に対する例外とは別)。</summary>
        public event EventHandler<ErrorOccurredEventArgs>? ErrorOccurred;
        protected virtual void OnErrorOccurred(ErrorOccurredEventArgs e)
        {
            var handler = ErrorOccurred;
            RaiseOnContext(() => handler?.Invoke(this, e));
        }

        // 構築時の SynchronizationContext(UI スレッドなど)で通知する。購読側の例外は握りつぶす。
        protected void RaiseOnContext(Action action)
        {
            void Safe()
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    Debug.WriteLine($"Exception in event handler: {e}");
                }
            }

            if (syncContext != null)
            {
                syncContext.Post(_ => Safe(), null);
            }
            else
            {
                Safe();
            }
        }

        #endregion

        #region Initialization

        /// <summary>
        /// flgon の登録と IsBusy / GetValue の取得を行う。両方が Er: でなく返ってきたら <see cref="IsReady"/> が true になる。
        /// 失敗(Er: 応答・タイムアウト)は例外ではなく false を返す。
        /// </summary>
        public async Task<bool> InitAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            initialized = true;

            await initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                SetReady(false);

                if (!Stars.SendMessage($"System flgon {NodeName}"))
                {
                    return false;
                }

                valueApplied = false;
                var busyTask = Stars.RequestAsync(NodeName, "IsBusy", "", InitTimeoutMs, cancellationToken);
                var valueTask = Stars.RequestAsync(NodeName, "GetValue", "", InitTimeoutMs, cancellationToken);
                var busy = await busyTask.ConfigureAwait(false);
                var value = await valueTask.ConfigureAwait(false);

                bool ready = busy.IsSuccess && value.IsSuccess && valueApplied && !disposed;
                SetReady(ready);
                return ready;
            }
            finally
            {
                initLock.Release();
            }
        }

        // 再接続するとサーバー側の flgon 登録が失われるため、初期化をやり直す。
        void Stars_Connected(object? sender, EventArgs e)
        {
            if (disposed || !initialized) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await InitAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception ex)
                {
                    OnErrorOccurred(new ErrorOccurredEventArgs($"{NodeName}: re-initialization failed: {ex.Message}"));
                }
            });
        }

        void Stars_Disconnected(object? sender, EventArgs e)
        {
            SetReady(false);
            CompleteFinish(new StarsCommandException($"{NodeName}: connection lost."));
        }

        #endregion

        #region Value handling

        /// <summary>
        /// GetValue の返答または _ChangedValue の通知を取り込む。取り込めたら true(変更通知は派生クラス側で発生させる)。
        /// 受信スレッドから呼ばれる。
        /// </summary>
        protected abstract bool ApplyValue(string parameters, bool isReply);

        void Stars_DataReceived(object? sender, DataReceivedEventArgs e)
        {
            if (e.From == NodeName)
            {
                switch (e.Command)
                {
                    case "@IsBusy":
                    case "_ChangedIsBusy":
                        if (e.Parameters.Contains("Er:"))
                        {
                            CompleteFinish(new StarsCommandException($"{NodeName}: IsBusy failed: {e.Parameters}"));
                            break;
                        }

                        if (e.Parameters == "0")
                        {
                            isBusy = false;
                            CompleteFinish(null);
                        }
                        else
                        {
                            isBusy = true;
                        }

                        OnBusyChanged();
                        break;

                    case "@GetValue":
                    case "_ChangedValue":
                        if (e.Parameters.Contains("Er:"))
                        {
                            break;
                        }

                        if (ApplyValue(e.Parameters, e.Command == "@GetValue") && e.Command == "@GetValue")
                        {
                            valueApplied = true;
                        }
                        break;
                }
            }

            if (e.Parameters.Contains("Er:") && e.Parameters.Contains(NodeName))
            {
                OnErrorOccurred(new ErrorOccurredEventArgs($"STARS command error: {e.Parameters}"));
            }
        }

        /// <summary>
        /// GetValue を要求し、返答が受理されるまで待つ。
        /// </summary>
        protected async Task RequestValueAsync(CancellationToken cancellationToken = default)
        {
            valueApplied = false;
            await RequestAsync("GetValue", "", cancellationToken: cancellationToken).ConfigureAwait(false);

            if (!valueApplied)
            {
                throw new StarsCommandException($"{NodeName}: unexpected GetValue reply.");
            }
        }

        #endregion

        #region Commands

        /// <summary>"{NodeName} {command}" を送る。返答は待たない。送信できなければ例外。</summary>
        protected void SendOrThrow(string command)
        {
            ThrowIfDisposed();
            if (!Stars.SendMessage($"{NodeName} {command}"))
            {
                throw new InvalidOperationException("STARS command send failed.");
            }
        }

        /// <summary>
        /// コマンドを送って返答を待つ。タイムアウトは <see cref="TimeoutException"/>、
        /// Er: 応答・送信失敗・切断は <see cref="StarsCommandException"/>。
        /// </summary>
        protected async Task<StarsReply> RequestAsync(string command, string parameters = "", int? timeoutMs = null, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            int timeout = timeoutMs ?? CommandTimeoutMs;
            var reply = await Stars.RequestAsync(NodeName, command, parameters, timeout, cancellationToken).ConfigureAwait(false);

            switch (reply.Status)
            {
                case StarsReplyStatus.Success:
                    return reply;
                case StarsReplyStatus.Timeout:
                    throw new TimeoutException($"{NodeName}: no reply to {command} within {timeout} ms.");
                case StarsReplyStatus.Canceled:
                    throw new OperationCanceledException(cancellationToken);
                case StarsReplyStatus.Error:
                    throw new StarsCommandException($"{NodeName}: {command} failed: {reply.Parameters}", reply);
                case StarsReplyStatus.Disconnected:
                    throw new StarsCommandException($"{NodeName}: {command} failed: not connected.", reply);
                default:
                    throw new StarsCommandException($"{NodeName}: {command} failed: {reply.Status}.", reply);
            }
        }

        #endregion

        #region Finish waiting

        /// <summary>
        /// 動作完了(IsBusy が 0 になる通知)の待機を準備する。完了を待つ操作は、コマンドを送る前に呼ぶこと。
        /// </summary>
        protected Task<bool> ArmFinish()
        {
            var waiter = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            // wait: false で待たない場合に失敗が未観測例外にならないようにする。
            _ = waiter.Task.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            var previous = Interlocked.Exchange(ref finishWaiter, waiter);
            previous?.TrySetCanceled();
            return waiter.Task;
        }

        void CompleteFinish(Exception? error)
        {
            var waiter = Interlocked.Exchange(ref finishWaiter, null);
            if (waiter == null) return;

            if (error == null)
            {
                waiter.TrySetResult(true);
            }
            else
            {
                waiter.TrySetException(error);
            }
        }

        /// <summary>
        /// <see cref="ArmFinish"/> で得たタスクの完了を待つ。
        /// タイムアウトは <see cref="TimeoutException"/>、待機中の切断・IsBusy の失敗は <see cref="StarsCommandException"/>。
        /// </summary>
        protected async Task WaitForFinishAsync(Task<bool> finish, int timeoutMs, CancellationToken cancellationToken = default)
        {
            try
            {
                await finish.WaitAsync(TimeSpan.FromMilliseconds(timeoutMs), cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException($"{DisplayName} did not finish within {timeoutMs} ms.");
            }
        }

        #endregion

        protected void ThrowIfDisposed()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposed) return;
            disposed = true;
            isReady = false;

            if (disposing)
            {
                Stars.DataReceived -= Stars_DataReceived;
                Stars.Connected -= Stars_Connected;
                Stars.Disconnected -= Stars_Disconnected;

                try
                {
                    Stars.SendMessage($"System flgoff {NodeName}");
                }
                catch (ObjectDisposedException)
                {
                }

                CompleteFinish(new ObjectDisposedException(GetType().Name));
            }
        }
    }
}

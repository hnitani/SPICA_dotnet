using System.Diagnostics;

namespace Lib_STARS
{
    /// <summary>
    /// 1 軸スキャン。Start から End まで StepSize ごとに軸を動かし、各点でカウンターを読む。
    /// End が刻みに乗らないときは、最後に End 自体の点を追加する。
    ///
    /// イベントは Scan を呼んだ文脈(UI スレッドなど)で、測定の流れに沿って同期的に発生する。
    /// 購読側の例外はスキャンに影響しない。
    /// </summary>
    public class SimpleScanner
    {
        /// <summary>1 回のスキャンで測定できる点数の上限。</summary>
        public const int MaxPoints = 100000;

        readonly AxisDriver axis;
        readonly CounterDriver counter;

        readonly object resultLock = new object();
        readonly List<ScanResult> scanResults = new List<ScanResult>();

        int running = 0;
        public bool IsRunning => Volatile.Read(ref running) == 1;

        /// <summary>これまでに測定した点のスナップショット。新しいスキャンを始めると消える。</summary>
        public IReadOnlyList<ScanResult> ScanResults
        {
            get
            {
                lock (resultLock)
                {
                    return scanResults.ToArray();
                }
            }
        }

        public event EventHandler<ScanStatusChangedEventArgs>? ScanStatusChanged;
        public event EventHandler<ScanResultAddedEventArgs>? ScanResultAdded;

        public SimpleScanner(AxisDriver axisDriver, CounterDriver counterDriver)
        {
            axis = axisDriver ?? throw new ArgumentNullException(nameof(axisDriver));
            counter = counterDriver ?? throw new ArgumentNullException(nameof(counterDriver));
        }

        /// <summary>
        /// スキャンを実行する。キャンセルまたは失敗したときは軸とカウンターに停止を送り、例外を投げる。
        /// </summary>
        /// <exception cref="ArgumentException">パラメーターが不正(刻み幅 0、計数時間 0 以下、点数が多すぎる)。</exception>
        /// <exception cref="InvalidOperationException">実行中、または軸・カウンターが初期化されていない。</exception>
        /// <exception cref="OperationCanceledException">キャンセルされた。</exception>
        /// <exception cref="TimeoutException">移動または計数が時間内に終わらなかった。</exception>
        public async Task Scan(ScanParameters parameters, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            // 呼び出し元のパラメーターは書き換えず、検証と点の計算は内部のコピーで行う。
            decimal[] positions = BuildPositions(parameters);
            decimal dwell = parameters.DwellTimeSeconds;
            if (dwell <= 0) throw new ArgumentException("DwellTimeSeconds must be greater than zero.", nameof(parameters));
            if (parameters.BacklashSteps < 0) throw new ArgumentException("BacklashSteps must not be negative.", nameof(parameters));

            int countTimeout = parameters.CountTimeoutMs ?? (int)Math.Min(int.MaxValue, dwell * 1000m + 60000m);

            if (!axis.IsReady) throw new InvalidOperationException("The axis is not ready. Call InitAsync first.");
            if (!counter.IsReady) throw new InvalidOperationException("The counter is not ready. Call InitAsync first.");

            if (Interlocked.CompareExchange(ref running, 1, 0) != 0)
            {
                throw new InvalidOperationException("A scan is already running.");
            }

            int totalSteps = positions.Length;
            int step = 0;

            try
            {
                lock (resultLock)
                {
                    scanResults.Clear();
                }

                if (parameters.BacklashSteps > 0)
                {
                    // Start から、走査する向きと逆へ戻った位置まで動かしてから、走査の向きに近づく。
                    int direction = Math.Sign(parameters.EndPosition - parameters.StartPosition);
                    decimal backlashStep = Math.Abs(parameters.StepSize);
                    decimal backlashPosition = parameters.StartPosition - direction * backlashStep * parameters.BacklashSteps;

                    RaiseStatus(ScanState.Backlash, 0, totalSteps);
                    await axis.MoveABS(backlashPosition, parameters.MoveTimeoutMs, true, cancellationToken);
                }

                for (step = 0; step < totalSteps; step++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    decimal calcPosition = positions[step];

                    RaiseStatus(ScanState.Moving, step, totalSteps);
                    await axis.MoveABS(calcPosition, parameters.MoveTimeoutMs, true, cancellationToken);
                    // 位置の通知は完了通知より遅れ得るので、移動後に問い合わせて確定させる。
                    decimal actualPosition = await axis.GetPresentValueAsync(cancellationToken);

                    RaiseStatus(ScanState.Counting, step, totalSteps);
                    await counter.Count(dwell, countTimeout, true, cancellationToken);

                    var result = new ScanResult(step, calcPosition, actualPosition, counter.Pulse, counter.NetPulse, DateTimeOffset.Now);
                    lock (resultLock)
                    {
                        scanResults.Add(result);
                    }
                    RaiseResult(result, step, totalSteps);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                StopDevices();
                RaiseStatus(ScanState.Canceled, step, totalSteps);
                throw;
            }
            catch
            {
                StopDevices();
                RaiseStatus(ScanState.Failed, step, totalSteps);
                throw;
            }
            finally
            {
                Volatile.Write(ref running, 0);
            }

            RaiseStatus(ScanState.Completed, totalSteps, totalSteps);
        }

        /// <summary>
        /// 測定する位置の一覧。Start から End へ向かって StepSize ごと、End が刻みに乗らないときは最後に End を加える。
        /// </summary>
        public static decimal[] BuildPositions(ScanParameters parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            decimal start = parameters.StartPosition;
            decimal end = parameters.EndPosition;
            decimal span = end - start;

            if (span == 0)
            {
                return new[] { start };
            }

            if (parameters.StepSize == 0)
            {
                throw new ArgumentException("StepSize cannot be zero.", nameof(parameters));
            }

            decimal step = Math.Abs(parameters.StepSize) * Math.Sign(span);
            decimal intervals = Math.Floor(span / step);

            bool endOffGrid = span % step != 0;
            decimal pointCount = intervals + 1 + (endOffGrid ? 1 : 0);
            if (pointCount > MaxPoints)
            {
                throw new ArgumentException($"The scan has too many points (limit {MaxPoints}).", nameof(parameters));
            }

            var positions = new List<decimal>((int)pointCount);
            for (int k = 0; k <= (int)intervals; k++)
            {
                positions.Add(start + k * step);
            }

            if (endOffGrid)
            {
                positions.Add(end);
            }

            return positions.ToArray();
        }

        void StopDevices()
        {
            try
            {
                axis.Stop();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Stopping the axis failed: {e.Message}");
            }

            try
            {
                counter.Stop();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Stopping the counter failed: {e.Message}");
            }
        }

        void RaiseStatus(ScanState state, int step, int totalSteps)
        {
            Raise(() => ScanStatusChanged?.Invoke(this, new ScanStatusChangedEventArgs(state, step, totalSteps)));
        }

        void RaiseResult(ScanResult result, int index, int totalSteps)
        {
            Raise(() => ScanResultAdded?.Invoke(this, new ScanResultAddedEventArgs(result, index, totalSteps)));
        }

        static void Raise(Action raiser)
        {
            try
            {
                raiser();
            }
            catch (Exception e)
            {
                Debug.WriteLine($"Exception in scanner event handler: {e}");
            }
        }
    }
}

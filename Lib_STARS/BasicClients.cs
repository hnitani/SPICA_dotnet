using System.Globalization;

namespace Lib_STARS
{
    /// <summary>軸の速度の種類。速度の値は種類ごとに装置が保持している。</summary>
    public enum AxisSpeed
    {
        High,
        Middle,
        Low,
    }

    /// <summary>pm16 シリーズおよび互換の軸ノード。</summary>
    public class AxisNode : StarsNodeClient
    {
        const int DefaultTimeoutMs = 600000;

        public new AxisNodeConfig Config { get; }

        readonly object valueLock = new object();
        decimal presentValue = 0m;
        public decimal PresentValue
        {
            get { lock (valueLock) { return presentValue; } }
            private set { lock (valueLock) { presentValue = value; } }
        }

        public AxisNode(StarsConnection starsConnection, AxisNodeConfig configParameter) : base(starsConnection, configParameter)
        {
            Config = configParameter;
        }

        public event EventHandler<ValueChangedEventArgs>? ValueChanged;
        protected virtual void OnValueChanged()
        {
            var handler = ValueChanged;
            var args = new ValueChangedEventArgs(PresentValue);
            RaiseOnContext(() => handler?.Invoke(this, args));
        }

        protected override bool ApplyValue(string parameters, bool isReply)
        {
            if (!decimal.TryParse(parameters, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal num))
            {
                return false;
            }

            PresentValue = num;
            OnValueChanged();
            return true;
        }

        string FormatValue(decimal value)
        {
            return value.ToString($"F{Math.Max(0, Config.DecimalPlaces)}", CultureInfo.InvariantCulture);
        }

        /// <summary>絶対位置へ移動する。wait が true なら完了(または timeoutMs 経過で TimeoutException)まで待つ。</summary>
        public async Task MoveABS(decimal value, int timeoutMs = DefaultTimeoutMs, bool wait = true, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var finish = ArmFinish();

            await SendValueCommandAsync("SetValue", value, cancellationToken).ConfigureAwait(false);

            if (wait)
            {
                await WaitForFinishAsync(finish, timeoutMs, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>相対移動する。wait が true なら完了(または timeoutMs 経過で TimeoutException)まで待つ。</summary>
        public async Task MoveREL(decimal value, int timeoutMs = DefaultTimeoutMs, bool wait = true, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var finish = ArmFinish();

            await SendValueCommandAsync("SetValueREL", value, cancellationToken).ConfigureAwait(false);

            if (wait)
            {
                await WaitForFinishAsync(finish, timeoutMs, cancellationToken).ConfigureAwait(false);
            }
        }

        // 小数点以下の桁数つきの値が受け付けられない場合は、整数に切り捨てた値で再試行する。
        // Busy や範囲外などの拒否では、別の位置へ動かしてしまわないよう再試行しない。
        async Task SendValueCommandAsync(string command, decimal value, CancellationToken cancellationToken)
        {
            string formatted = FormatValue(value);
            string truncated = Math.Truncate(value).ToString(CultureInfo.InvariantCulture);

            try
            {
                await RequestAsync(command, formatted, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (StarsCommandException ex) when (formatted != truncated && ex.Reply?.Status == StarsReplyStatus.Error && ex.Reply.Parameters.Contains("Er: Bad", StringComparison.Ordinal))
            {
                await RequestAsync(command, truncated, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }

        public void Stop()
        {
            SendOrThrow("Stop");
        }

        /// <summary>現在位置を問い合わせて返す(CommandTimeoutMs 以内に返答がなければ TimeoutException)。</summary>
        public async Task<decimal> GetPresentValueAsync(CancellationToken cancellationToken = default)
        {
            await RequestValueAsync(cancellationToken).ConfigureAwait(false);
            return PresentValue;
        }

        /// <summary>現在位置を指定値に設定する(Preset)。</summary>
        public async Task PresetValueAsync(decimal presetValue, CancellationToken cancellationToken = default)
        {
            await RequestAsync("Preset", FormatValue(presetValue), cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 指定した速度(High / Middle / Low)の値を変更する。移動に使う速度の切り替えは <see cref="SelectSpeedAsync"/>。
        /// 設定できる範囲は装置による。範囲外などで拒否されると <see cref="StarsCommandException"/>。
        /// </summary>
        public async Task SetSpeedAsync(AxisSpeed speed, int value, CancellationToken cancellationToken = default)
        {
            await RequestAsync($"Set{SpeedName(speed)}Speed", value.ToString(CultureInfo.InvariantCulture), cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>指定した速度(High / Middle / Low)に設定されている値を問い合わせて返す。</summary>
        public async Task<int> GetSpeedAsync(AxisSpeed speed, CancellationToken cancellationToken = default)
        {
            string command = $"Get{SpeedName(speed)}Speed";
            var reply = await RequestAsync(command, cancellationToken: cancellationToken).ConfigureAwait(false);

            if (!int.TryParse(reply.Parameters, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                throw new StarsCommandException($"{NodeName}: unexpected {command} reply: {reply.Parameters}", reply);
            }

            return value;
        }

        /// <summary>移動に使う速度を High / Middle / Low から選ぶ。PM16C-04 / 04S の軸は未対応(04X と PM16C-16 は対応)。</summary>
        public async Task SelectSpeedAsync(AxisSpeed speed, CancellationToken cancellationToken = default)
        {
            await RequestAsync($"Speed{SpeedName(speed)}", cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>移動に使う速度として選ばれている種類を問い合わせて返す。対応する装置は <see cref="SelectSpeedAsync"/> と同じ。</summary>
        public async Task<AxisSpeed> GetSelectedSpeedAsync(CancellationToken cancellationToken = default)
        {
            var reply = await RequestAsync("GetSpeedSelected", cancellationToken: cancellationToken).ConfigureAwait(false);

            return reply.Parameters.Trim() switch
            {
                "H" => AxisSpeed.High,
                "M" => AxisSpeed.Middle,
                "L" => AxisSpeed.Low,
                _ => throw new StarsCommandException($"{NodeName}: unexpected GetSpeedSelected reply: {reply.Parameters}", reply),
            };
        }

        static string SpeedName(AxisSpeed speed) => speed switch
        {
            AxisSpeed.High => "High",
            AxisSpeed.Middle => "Middle",
            AxisSpeed.Low => "Low",
            _ => throw new ArgumentOutOfRangeException(nameof(speed)),
        };

        public class AxisNodeConfig : StarsNodeConfig
        {
            public int DecimalPlaces { get; set; } = 0;

            public AxisNodeConfig() : base("pm16main.ch5", "Ch5") { }

            public AxisNodeConfig(string nodeName, int decimalPlaces, string displayName = "") : base(nodeName, displayName)
            {
                DecimalPlaces = decimalPlaces;
            }
        }

        public class ValueChangedEventArgs : EventArgs
        {
            public decimal Value { get; }

            public ValueChangedEventArgs(decimal value)
            {
                Value = value;
            }
        }
    }

    /// <summary>CT シリーズのカウンターノード。</summary>
    public class CounterNode : StarsNodeClient
    {
        const int DefaultTimeoutMs = 3600000;
        const int MinValueParameterCount = 8;

        public new CounterNodeConfig Config { get; }

        readonly object valueLock = new object();

        long[] presentPulse = Array.Empty<long>();
        long[] presentNetPulse = Array.Empty<long>();
        decimal[] offsetPulse = Array.Empty<decimal>();

        // 以下は valueLock の下で読み書きする(decimal は非アトミック)。
        decimal lastDwell = 0m;
        bool setOffset = false;
        bool channelsInitialized = false;

        public List<long> Pulse { get { lock (valueLock) { return presentPulse.ToList(); } } }
        public List<long> NetPulse { get { lock (valueLock) { return presentNetPulse.ToList(); } } }
        public List<decimal> Offset { get { lock (valueLock) { return offsetPulse.ToList(); } } }

        int chNumber = 0;
        public int ChNumber { get { lock (valueLock) { return chNumber; } } }

        public CounterNode(StarsConnection starsConnection, CounterNodeConfig configParameter) : base(starsConnection, configParameter)
        {
            Config = configParameter;
        }

        public event EventHandler<ValueChangedEventArgs>? ValueChanged;
        protected virtual void OnValueChanged()
        {
            var handler = ValueChanged;
            var args = new ValueChangedEventArgs(Pulse, NetPulse, Offset);
            RaiseOnContext(() => handler?.Invoke(this, args));
        }

        protected override bool ApplyValue(string parameters, bool isReply)
        {
            string[] fields = parameters.Split(',');
            if (fields.Length < MinValueParameterCount)
            {
                return false;
            }

            var pulses = new long[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                if (!long.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out pulses[i]))
                {
                    return false;
                }
            }

            lock (valueLock)
            {
                if (channelsInitialized)
                {
                    if (pulses.Length != presentPulse.Length)
                    {
                        return false;
                    }
                }
                else
                {
                    chNumber = pulses.Length - 1;
                    presentPulse = new long[pulses.Length];
                    presentNetPulse = new long[pulses.Length];
                    offsetPulse = new decimal[pulses.Length];
                    channelsInitialized = true;
                }

                if (setOffset && isReply)
                {
                    for (int i = 0; i < offsetPulse.Length; i++)
                    {
                        offsetPulse[i] = lastDwell != 0m ? pulses[i] / lastDwell : 0m;
                    }

                    for (int i = 0; i < presentPulse.Length; i++)
                    {
                        presentNetPulse[i] = presentPulse[i] - (long)(offsetPulse[i] * lastDwell);
                    }

                    setOffset = false;
                }
                else
                {
                    for (int i = 0; i < presentPulse.Length; i++)
                    {
                        presentPulse[i] = pulses[i];
                        presentNetPulse[i] = presentPulse[i] - (long)(offsetPulse[i] * lastDwell);
                    }
                }
            }

            OnValueChanged();
            return true;
        }

        static string ToMicroseconds(decimal seconds)
        {
            return Math.Truncate(seconds * 1000000).ToString(CultureInfo.InvariantCulture);
        }

        // 計数が始まらないまま完了を待ち続けないよう、各コマンドの返答を確認する。
        async Task StartCountAsync(decimal timeSeconds, CancellationToken cancellationToken)
        {
            await RequestAsync("SetStopMode", "T", cancellationToken: cancellationToken).ConfigureAwait(false);
            await RequestAsync("SetTimerPreset", ToMicroseconds(timeSeconds), cancellationToken: cancellationToken).ConfigureAwait(false);
            await RequestAsync("CounterReset", cancellationToken: cancellationToken).ConfigureAwait(false);
            await RequestAsync("CountStart", cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>タイマーモードで計数する。wait が true なら完了を待って結果を読み出す(timeoutMs 経過で TimeoutException)。</summary>
        public async Task Count(decimal timeSeconds, int timeoutMs = DefaultTimeoutMs, bool wait = true, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var finish = ArmFinish();
            lock (valueLock) { lastDwell = timeSeconds; }

            await StartCountAsync(timeSeconds, cancellationToken).ConfigureAwait(false);

            if (wait)
            {
                await WaitForFinishAsync(finish, timeoutMs, cancellationToken).ConfigureAwait(false);
                await ReadCount(true, cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task FastCount(bool wait = false, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var finish = ArmFinish();

            await RequestAsync("CounterReset", cancellationToken: cancellationToken).ConfigureAwait(false);
            await RequestAsync("CountStart", cancellationToken: cancellationToken).ConfigureAwait(false);

            if (wait)
            {
                await WaitForFinishAsync(finish, DefaultTimeoutMs, cancellationToken).ConfigureAwait(false);
                await ReadCount(true, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>計数して、その結果をオフセット(1 秒あたりのカウント)として記録する。</summary>
        public async Task CountOffset(decimal timeSeconds, int timeoutMs = DefaultTimeoutMs, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();
            var finish = ArmFinish();
            lock (valueLock) { lastDwell = timeSeconds; }

            await StartCountAsync(timeSeconds, cancellationToken).ConfigureAwait(false);

            await WaitForFinishAsync(finish, timeoutMs, cancellationToken).ConfigureAwait(false);

            lock (valueLock) { setOffset = true; }
            try
            {
                await ReadCount(true, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                lock (valueLock) { setOffset = false; }
            }
        }

        /// <summary>カウント値を読み出す。wait が false なら要求を送るだけで、現在保持している値を返す。</summary>
        public async Task<List<long>> ReadCount(bool wait = true, CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            if (wait)
            {
                await RequestValueAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                SendOrThrow("GetValue");
            }

            return Pulse;
        }

        public void CountSet(decimal time)
        {
            SendOrThrow("SetStopMode T");
            SendOrThrow($"SetTimerPreset {ToMicroseconds(time)}");
        }

        public void CounterReset()
        {
            SendOrThrow("CounterReset");
            SendOrThrow("GetValue");
        }

        public void Stop()
        {
            SendOrThrow("Stop");
        }

        public void SendRawCommand(string command)
        {
            SendOrThrow(command);
        }

        public void GateEnable()
        {
            SendOrThrow("SetGateEnable 1");
        }

        public void GateDisable()
        {
            SendOrThrow("SetGateEnable 0");
        }

        public void PollingEnable(bool enablePolling)
        {
            SendOrThrow($"SetInternalMonitorEnable {(enablePolling ? 1 : 0)}");
        }

        public void AcqModeFul()
        {
            SendOrThrow("devsend GT_ACQ_FUL");
        }

        public void AcqModeDif()
        {
            SendOrThrow("devsend GT_ACQ_DIF");
        }

        public class CounterNodeConfig : StarsNodeConfig
        {
            public CounterNodeConfig() : base("nct08", "CT32") { }

            public CounterNodeConfig(string nodeName, string displayName = "") : base(nodeName, displayName) { }
        }

        public class ValueChangedEventArgs : EventArgs
        {
            public List<long> Pulse { get; }
            public List<long> NetPulse { get; }
            public List<decimal> Offset { get; }

            public ValueChangedEventArgs(List<long> value, List<long> netValue, List<decimal> offset)
            {
                Pulse = value;
                NetPulse = netValue;
                Offset = offset;
            }
        }
    }
}

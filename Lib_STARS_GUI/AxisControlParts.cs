using System.Reflection;
using Lib_STARS;

namespace Lib_STARS_GUI
{
    /// <summary>
    /// 1 軸分の現在値表示と、絶対移動・相対移動・停止の操作パネル。
    /// エラーや接続の状態は、ほかの操作(STOP など)を妨げないように、パネル内に表示する。
    /// 軸のノードが後から接続した場合や、再接続した場合は、自動で状態を読み直す。
    /// </summary>
    public partial class AxisControlParts : UserControl
    {
        // 応答のない軸へ問い合わせ直す間隔と、速度の選択状態を読み直す間隔。
        const int RetryIntervalMs = 3000;
        const int SpeedPollIntervalMs = 2000;

        // 移動を受け付けた直後、Busy の通知が届くまでボタンを押せないままにする時間。
        const int AfterMoveHoldMs = 200;

        AxisNode? axis;
        StarsConnection? stars;
        AxisConfig param = new();

        readonly System.Windows.Forms.Timer timer = new() { Interval = 200 };
        readonly ToolTip toolTip = new();

        // 受信スレッドから書き換える状態。
        volatile bool sourceOffline;
        volatile bool needsRefresh = true;

        bool initializing;
        bool connectFailed;
        bool commandPending;
        bool speedSupported;
        bool targetInitialized;
        bool pollingSpeed;
        int speedVersion;
        long nextInitTime;
        long nextSpeedPollTime;
        string errorMessage = "";

        public string AxisName => param.AxisName;
        public string NodeName => param.NodeName;
        public decimal PresentValue => axis?.PresentValue ?? 0m;
        public string UnitLabel => param.UnitLabel;
        public int DecimalPlaces => param.DecimalPlaces;

        // 軸の親ノード。このノードの接続と切断を監視する。
        string ControllerName
        {
            get
            {
                int dot = param.NodeName.LastIndexOf('.');
                return dot < 0 ? param.NodeName : param.NodeName[..dot];
            }
        }

        public AxisControlParts()
        {
            InitializeComponent();

            // CheckedChanged は装置の状態の反映でも発生するので、操作による変更だけを拾える Click を使う。
            radioButton_spdH.Click += (_, _) => SelectSpeed(AxisSpeed.High);
            radioButton_spdM.Click += (_, _) => SelectSpeed(AxisSpeed.Middle);
            radioButton_spdL.Click += (_, _) => SelectSpeed(AxisSpeed.Low);

            // ダブルクリックでその速度の値を設定する。
            EnableDoubleClick(radioButton_spdH);
            EnableDoubleClick(radioButton_spdM);
            EnableDoubleClick(radioButton_spdL);
            radioButton_spdH.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.High); };
            radioButton_spdM.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.Middle); };
            radioButton_spdL.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) EditSpeed(AxisSpeed.Low); };

            // 現在値の表示欄をダブルクリックするとプリセットする。
            textBox_value.MouseDoubleClick += (_, e) => { if (e.Button == MouseButtons.Left) Preset(); };

            // エラー表示はクリックで消せる。
            label_status.Click += (_, _) => errorMessage = "";

            timer.Tick += (_, _) => UpdateDisp();
            Disposed += (_, _) =>
            {
                timer.Dispose();
                toolTip.Dispose();
                if (stars != null)
                {
                    stars.DataReceived -= Stars_DataReceived;
                    stars.Connected -= Stars_Connected;
                }
                axis?.Dispose();
            };
        }

        public async Task InitializeAsync(StarsConnection stars, AxisConfig config)
        {
            this.stars = stars;
            param = config;

            groupBox_axis.Enabled = false;
            groupBox_axis.Text = param.AxisName;
            label_unit.Text = param.UnitLabel;
            numericUpDown_step.DecimalPlaces = param.DecimalPlaces;
            numericUpDown_target.DecimalPlaces = param.DecimalPlaces;

            stars.DataReceived += Stars_DataReceived;
            stars.Connected += Stars_Connected;
            axis = new AxisNode(stars, new AxisNode.AxisNodeConfig(param.NodeName, param.DecimalPlaces, param.AxisName));

            // 応答を待つ間も状態を表示できるように、先にタイマーを動かす。
            timer.Start();
            await ConnectAxisAsync();
        }

        // 受信スレッドから呼ばれる。
        void Stars_DataReceived(object? sender, DataReceivedEventArgs e)
        {
            if (e.From != ControllerName && e.From != param.NodeName) return;

            if (e.Command == "_Disconnected")
            {
                sourceOffline = true;
            }
            else if (e.Command == "_Connected")
            {
                sourceOffline = false;
                needsRefresh = true;
            }
        }

        // STARS に再接続すると、イベントの登録は失われている。
        void Stars_Connected(object? sender, EventArgs e)
        {
            sourceOffline = false;
            needsRefresh = true;
        }

        // 軸の状態を読み込む。応答がなければ、あとで UpdateDisp から呼び直す。
        async Task ConnectAxisAsync()
        {
            if (axis == null || stars == null || initializing) return;

            initializing = true;
            nextInitTime = Environment.TickCount64 + RetryIntervalMs;
            try
            {
                // ノードの接続と切断の通知を受け取る。STARS bridge 経由の場合は、相手側の System に登録する。
                string controller = ControllerName;
                int dot = controller.LastIndexOf('.');
                stars.SendMessage(dot < 0
                    ? $"System flgon {controller}"
                    : $"{controller[..dot]}.System flgon {controller[(dot + 1)..]}");

                needsRefresh = false;
                if (!await axis.InitAsync() || IsDisposed)
                {
                    needsRefresh = true;
                    connectFailed = true;
                    return;
                }
                connectFailed = false;

                if (!targetInitialized)
                {
                    targetInitialized = true;
                    numericUpDown_target.Value = Math.Clamp(axis.PresentValue, numericUpDown_target.Minimum, numericUpDown_target.Maximum);
                }

                speedSupported = true;
                await ShowSelectedSpeedAsync();
            }
            catch (Exception ex)
            {
                needsRefresh = true;
                connectFailed = true;
                if (!IsDisposed) errorMessage = ex.Message;
            }
            finally
            {
                initializing = false;
            }
        }

        void UpdateDisp()
        {
            if (axis == null || stars == null) return;

            bool available = stars.IsConnected && !sourceOffline && axis.IsReady;
            groupBox_axis.Enabled = available && !axis.IsBusy && !commandPending;
            textBox_value.Text = axis.PresentValue.ToString($"F{param.DecimalPlaces}");

            ShowStatus(!stars.IsConnected ? "Not connected to STARS"
                : sourceOffline ? $"{ControllerName} is disconnected"
                : !axis.IsReady ? (connectFailed ? $"No response from {param.NodeName}" : $"Connecting to {param.NodeName}...")
                : errorMessage);

            if (!stars.IsConnected || sourceOffline) return;

            long now = Environment.TickCount64;
            if (needsRefresh || !axis.IsReady)
            {
                if (now >= nextInitTime) _ = ConnectAxisAsync();
            }
            else if (speedSupported && !axis.IsBusy && !commandPending && now >= nextSpeedPollTime)
            {
                // 速度の選択は変化の通知がないので、定期的に読み直す。
                _ = ShowSelectedSpeedAsync();
            }
        }

        void ShowStatus(string message)
        {
            if (label_status.Text != message)
            {
                label_status.Text = message;
                toolTip.SetToolTip(label_status, message);
            }
            label_status.Visible = message.Length > 0;
        }

        // 装置で選ばれている速度をラジオボタンに反映する。
        // 速度の選択に対応していない軸(PM16C-04 / 04S など)では、ラジオボタンを無効にする。
        async Task ShowSelectedSpeedAsync()
        {
            if (axis == null || pollingSpeed) return;

            pollingSpeed = true;
            nextSpeedPollTime = Environment.TickCount64 + SpeedPollIntervalMs;
            int version = speedVersion;
            try
            {
                var selected = await axis.GetSelectedSpeedAsync();

                // 問い合わせ中に操作された場合は、古い状態で上書きしない。
                if (IsDisposed || version != speedVersion) return;

                radioButton_spdH.Checked = selected == AxisSpeed.High;
                radioButton_spdM.Checked = selected == AxisSpeed.Middle;
                radioButton_spdL.Checked = selected == AxisSpeed.Low;
                SetSpeedButtonsEnabled(true);
            }
            catch (StarsCommandException)
            {
                if (IsDisposed) return;
                speedSupported = false;
                radioButton_spdH.Checked = radioButton_spdM.Checked = radioButton_spdL.Checked = false;
                SetSpeedButtonsEnabled(false);
            }
            catch (Exception ex) when (ex is TimeoutException or ObjectDisposedException)
            {
                // 次の読み直しに任せる。
            }
            finally
            {
                pollingSpeed = false;
            }
        }

        void SetSpeedButtonsEnabled(bool enabled)
        {
            radioButton_spdH.Enabled = radioButton_spdM.Enabled = radioButton_spdL.Enabled = enabled;
        }

        // ダブルクリックできるように、ここではパネルを無効にしない。
        private async void SelectSpeed(AxisSpeed speed)
        {
            if (axis == null) return;

            speedVersion++;
            errorMessage = "";
            try
            {
                await axis.SelectSpeedAsync(speed);
            }
            catch (Exception ex)
            {
                if (IsDisposed) return;
                errorMessage = ex.Message;

                // 変更できなかったので、次の更新で装置の状態に表示を戻す。
                nextSpeedPollTime = 0;
            }
        }

        // RadioButton は既定ではダブルクリックのイベントが発生せず、有効にする公開 API もない。
        static void EnableDoubleClick(RadioButton radioButton)
        {
            typeof(Control)
                .GetMethod("SetStyle", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(radioButton, new object[] { ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, true });
        }

        private async void EditSpeed(AxisSpeed speed)
        {
            if (axis == null) return;

            errorMessage = "";
            try
            {
                int current = await axis.GetSpeedAsync(speed);
                if (IsDisposed) return;

                // 設定できる範囲は装置によるので、ここでは絞らずに装置側の判定に任せる。
                using var dialog = new ValueInputDialog(param.AxisName, $"{speed} speed:", current, 0, int.MaxValue);
                if (dialog.ShowDialog(this) != DialogResult.OK) return;

                await axis.SetSpeedAsync(speed, (int)dialog.Value);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) errorMessage = ex.Message;
            }
        }

        // 軸は動かさず、現在位置の値を書き換える。
        private void Preset()
        {
            if (axis == null) return;

            using var dialog = new ValueInputDialog(param.AxisName, $"Preset present value ({param.UnitLabel}):", axis.PresentValue,
                numericUpDown_target.Minimum, numericUpDown_target.Maximum, param.DecimalPlaces, "Preset");
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            decimal value = dialog.Value;
            RunCommand(async node =>
            {
                await node.PresetValueAsync(value);

                // 装置が通知しなくても表示が追従するように、読み直す。
                await node.GetPresentValueAsync();
            });
        }

        // 装置への指示を 1 つ実行する。終わるまで、次の指示は受け付けない。
        private async void RunCommand(Func<AxisNode, Task> command)
        {
            if (axis == null || commandPending) return;

            commandPending = true;
            groupBox_axis.Enabled = false;
            errorMessage = "";
            try
            {
                await command(axis);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) errorMessage = ex.Message;
            }
            finally
            {
                commandPending = false;
            }
        }

        // 移動の完了は待たない。移動中は IsBusy でパネルが無効になる。
        void StartMove(Func<AxisNode, Task> start)
        {
            RunCommand(async node =>
            {
                await start(node);
                await Task.Delay(AfterMoveHoldMs);
            });
        }

        private void ButtonAbs_Click(object? sender, EventArgs e)
        {
            decimal target = numericUpDown_target.Value;
            StartMove(node => node.MoveABS(target, wait: false));
        }

        private void ButtonCcw_Click(object? sender, EventArgs e)
        {
            decimal step = numericUpDown_step.Value;
            StartMove(node => node.MoveREL(-step, wait: false));
        }

        private void ButtonCw_Click(object? sender, EventArgs e)
        {
            decimal step = numericUpDown_step.Value;
            StartMove(node => node.MoveREL(step, wait: false));
        }

        private void ButtonStop_Click(object? sender, EventArgs e)
        {
            try
            {
                axis?.Stop();
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
            }
        }
    }
}

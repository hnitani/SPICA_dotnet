using Lib_STARS;

namespace SimpleScanApp
{
    // 画面の全体: 状態、設定の保存と復元、共通のヘルパー。
    // 機能ごとの処理は Form1.Connection.cs / Form1.Axis.cs / Form1.Counter.cs / Form1.Scan.cs。
    public partial class Form1 : Form
    {
        StarsConnection? starsConnection;
        AxisNode? axis;
        CounterNode? counter;
        SimpleScanner? scanner;
        CancellationTokenSource? scanCts;

        readonly string settingsPath;
        AppSettings settings;

        // 画面の状態(UiStateCalculator の入力)
        bool connecting;
        bool busy;
        bool scanRunning;

        bool suppressDisplayUpdate;

        /// <summary>true のとき、エラーや確認のダイアログを出さずステータスバーだけに表示する(自動テスト用)。</summary>
        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool SuppressDialogs { get; set; }

        public Form1() : this(AppSettings.DefaultPath)
        {
        }

        /// <param name="settingsPath">設定ファイルの場所(テストでは一時ファイルを指定する)。</param>
        public Form1(string settingsPath)
        {
            this.settingsPath = settingsPath;
            InitializeComponent();

            settings = AppSettings.Load(settingsPath, out string? warning);
            ApplySettings();

            InitChart();
            checkBox_net.CheckedChanged += (s, e) => RebuildPlot();
            radioButton_net.CheckedChanged += radioButton_net_CheckedChanged;
            comboBox_scanch.SelectedIndexChanged += (s, e) => RebuildPlot();

            var toolTip = new ToolTip();
            toolTip.SetToolTip(textBox_keyword, "Double-click to choose a key file");
            toolTip.SetToolTip(radioButton_axischild_list, "Choose the child node from the list");
            toolTip.SetToolTip(radioButton_axischild_manual, "Type the child node name");
            toolTip.SetToolTip(checkBox_net, "Plot net counts (offset subtracted) instead of raw counts");

            FormClosing += Form1_FormClosing;

            UpdateUiState();
            if (warning != null) SetStatus(warning);
        }

        private void Form1_Load(object? sender, EventArgs e)
        {
        }

        private void Form1_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (scanRunning)
            {
                var answer = SuppressDialogs ? DialogResult.Yes : MessageBox.Show("A scan is running. Stop it and exit?", "Exit", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                scanCts?.Cancel();
            }

            SaveSettings();

            // 軸とカウンターを先に破棄して flgoff を送ってから、接続を閉じる。
            DisposeAxis();
            DisposeCounter();
            starsConnection?.Dispose();
            starsConnection = null;
        }

        #region Settings

        static void SetNumeric(NumericUpDown control, decimal value)
        {
            control.Value = Math.Clamp(value, control.Minimum, control.Maximum);
        }

        // 保存した設定をコントロールへ反映する。ノードの選択は、一覧を取得したあとに RestoreSelection で反映する。
        void ApplySettings()
        {
            var c = settings.Connection;
            textBox_server.Text = c.Host;
            SetNumeric(numericUpDown_port, c.Port);
            textBox_node.Text = c.NodeName;
            checkBox_usekeyword.Checked = c.UseKeyWord;
            textBox_keyword.Text = c.KeyWord;

            var d = settings.Devices;
            radioButton_axischild_list.Checked = d.AxisChildFromList;
            radioButton_axischild_manual.Checked = !d.AxisChildFromList;
            textBox_axischild.Text = d.AxisChildManual;
            SetNumeric(numericUpDown_decimals, d.DecimalPlaces);

            var m = settings.Manual;
            SetNumeric(numericUpDown_abs, m.AbsPosition);
            SetNumeric(numericUpDown_rel, m.RelStep);
            SetNumeric(numericUpDown_countdwell, m.CountDwell);
            radioButton_net.Checked = m.ShowNet;
            radioButton_gross.Checked = !m.ShowNet;

            var s = settings.Scan;
            SetNumeric(numericUpDown_start, s.Start);
            SetNumeric(numericUpDown_end, s.End);
            SetNumeric(numericUpDown_step, s.Step);
            SetNumeric(numericUpDown_scandwell, s.Dwell);
            SetNumeric(numericUpDown_backlash, s.Backlash);
            checkBox_net.Checked = s.ShowNet;
        }

        // コントロールの現在値を設定オブジェクトへ集める。
        void CollectSettings()
        {
            var c = settings.Connection;
            c.Host = textBox_server.Text;
            c.Port = (int)numericUpDown_port.Value;
            c.NodeName = textBox_node.Text;
            c.UseKeyWord = checkBox_usekeyword.Checked;
            c.KeyWord = textBox_keyword.Text;

            var d = settings.Devices;
            d.AxisParentNode = comboBox_axisparent.SelectedItem?.ToString() ?? d.AxisParentNode;
            d.AxisChildFromList = radioButton_axischild_list.Checked;
            d.AxisChildNode = comboBox_axischild.SelectedItem?.ToString() ?? d.AxisChildNode;
            d.AxisChildManual = textBox_axischild.Text;
            d.DecimalPlaces = (int)numericUpDown_decimals.Value;
            d.CounterNode = comboBox_counter.SelectedItem?.ToString() ?? d.CounterNode;

            var m = settings.Manual;
            m.AbsPosition = numericUpDown_abs.Value;
            m.RelStep = numericUpDown_rel.Value;
            m.CountDwell = numericUpDown_countdwell.Value;
            m.ShowNet = radioButton_net.Checked;

            var s = settings.Scan;
            s.Start = numericUpDown_start.Value;
            s.End = numericUpDown_end.Value;
            s.Step = numericUpDown_step.Value;
            s.Dwell = numericUpDown_scandwell.Value;
            s.Backlash = (int)numericUpDown_backlash.Value;
            s.Channel = Math.Max(0, comboBox_scanch.SelectedIndex);
            s.ShowNet = checkBox_net.Checked;
        }

        void SaveSettings()
        {
            try
            {
                CollectSettings();
                settings.Save(settingsPath);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 実行ファイルのフォルダに書けない場合など。終了を妨げない。
                SetStatus($"Could not save the settings: {e.Message}");
            }
        }

        // ComboBox の選択を、候補の中から優先順に復元する(どれもなければ先頭)。
        static void RestoreSelection(ComboBox combo, params string?[] preferred)
        {
            foreach (var name in preferred)
            {
                if (name == null) continue;
                int index = combo.Items.IndexOf(name);
                if (index >= 0)
                {
                    combo.SelectedIndex = index;
                    return;
                }
            }

            if (combo.Items.Count > 0) combo.SelectedIndex = 0;
        }

        #endregion

        #region UI state

        // 画面の有効・無効をまとめて決める。状態が変わるたびにここだけを呼ぶ。
        void UpdateUiState()
        {
            if (IsDisposed || Disposing) return;

            var state = UiStateCalculator.Compute(new UiInputs(
                Connecting: connecting,
                Connected: starsConnection?.IsConnected == true,
                AxisSet: axis != null,
                AxisReady: axis?.IsReady == true,
                CounterSet: counter != null,
                CounterReady: counter?.IsReady == true,
                Busy: busy,
                ScanRunning: scanRunning,
                HasResults: scanner?.ScanResults.Count > 0));

            button_connect.Enabled = state.ConnectButtonEnabled;
            button_connect.Text = state.ConnectButtonText;
            textBox_server.Enabled = state.ConnectionFieldsEnabled;
            numericUpDown_port.Enabled = state.ConnectionFieldsEnabled;
            textBox_node.Enabled = state.ConnectionFieldsEnabled;
            checkBox_usekeyword.Enabled = state.ConnectionFieldsEnabled;
            textBox_keyword.Enabled = state.ConnectionFieldsEnabled;

            groupBox_devices.Enabled = state.DeviceSelectEnabled;
            button_refresh.Enabled = state.RefreshEnabled;
            comboBox_axisparent.Enabled = state.AxisSelectionEnabled;
            comboBox_axischild.Enabled = state.AxisSelectionEnabled;
            radioButton_axischild_list.Enabled = state.AxisSelectionEnabled;
            radioButton_axischild_manual.Enabled = state.AxisSelectionEnabled;
            textBox_axischild.Enabled = state.AxisSelectionEnabled;
            numericUpDown_decimals.Enabled = state.AxisSelectionEnabled;
            button_axisset.Enabled = state.AxisSetButtonEnabled;
            button_axisset.Text = state.AxisSetButtonText;
            comboBox_counter.Enabled = state.CounterSelectionEnabled;
            button_counterset.Enabled = state.CounterSetButtonEnabled;
            button_counterset.Text = state.CounterSetButtonText;

            groupBox_axis.Enabled = state.AxisControlEnabled;
            button_moveabs.Enabled = state.AxisMoveEnabled;
            button_cw.Enabled = state.AxisMoveEnabled;
            button_ccw.Enabled = state.AxisMoveEnabled;
            numericUpDown_abs.Enabled = state.AxisMoveEnabled;
            numericUpDown_rel.Enabled = state.AxisMoveEnabled;
            button_axisstop.Enabled = state.AxisStopEnabled;

            groupBox_counter.Enabled = state.CounterControlEnabled;
            button_count.Enabled = state.CounterCountEnabled;
            button_countoffset.Enabled = state.CounterCountEnabled;
            numericUpDown_countdwell.Enabled = state.CounterCountEnabled;
            button_counterstop.Enabled = state.CounterStopEnabled;

            groupBox_scan.Enabled = state.ScanGroupEnabled;
            numericUpDown_start.Enabled = state.ScanInputsEnabled;
            numericUpDown_end.Enabled = state.ScanInputsEnabled;
            numericUpDown_step.Enabled = state.ScanInputsEnabled;
            numericUpDown_scandwell.Enabled = state.ScanInputsEnabled;
            numericUpDown_backlash.Enabled = state.ScanInputsEnabled;
            comboBox_scanch.Enabled = state.ScanInputsEnabled;
            button_scan.Enabled = state.ScanButtonEnabled;
            button_scanstop.Enabled = state.ScanStopEnabled;

            button_savecsv.Enabled = state.SaveCsvEnabled;
        }

        #endregion

        #region Helpers

        // 他のスレッド(受信スレッドなど)から呼ばれても UI スレッドで実行する。フォームが閉じた後は何もしない。
        void OnUi(Action action)
        {
            if (IsDisposed) return;

            // ハンドル作成前(コンストラクター内など)は、構築したスレッドで直接実行する。
            if (!IsHandleCreated)
            {
                action();
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(action);
                }
                catch (InvalidOperationException)
                {
                    // 閉じる途中でハンドルが失われた
                }
            }
            else
            {
                action();
            }
        }

        void SetStatus(string message)
        {
            OnUi(() => toolStripStatusLabel_message.Text = message);
        }

        // 操作の失敗(タイムアウト・コマンドエラー・切断)は例外で届くので、イベントハンドラーの最外周で受けて表示する。
        void ShowError(Exception ex)
        {
            if (IsDisposed) return;

            SetStatus($"Error: {ex.Message}");
            if (!SuppressDialogs)
            {
                MessageBox.Show(this, ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // 手動の移動・計数やデバイスの初期化などを、同時に 1 つだけ実行する。実行中は他の操作のボタンが無効になる。
        async Task RunExclusiveAsync(Func<Task> operation)
        {
            if (busy || scanRunning) return;

            busy = true;
            UpdateUiState();
            try
            {
                await operation();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ShowError(ex);
            }
            finally
            {
                busy = false;
                UpdateUiState();
            }
        }

        #endregion
    }
}

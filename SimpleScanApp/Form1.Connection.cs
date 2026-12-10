using Lib_STARS;

namespace SimpleScanApp
{
    // STARS サーバーへの接続とノード一覧。
    public partial class Form1
    {
        StarsConnectionInfo BuildConnectionInfo()
        {
            return new StarsConnectionInfo(
                textBox_server.Text.Trim(),
                (int)numericUpDown_port.Value,
                textBox_node.Text.Trim(),
                textBox_keyword.Text,
                checkBox_usekeyword.Checked);
        }

        static bool SameDestination(StarsConnectionInfo a, StarsConnectionInfo b)
        {
            return string.Equals(a.HostName, b.HostName, StringComparison.OrdinalIgnoreCase)
                && a.Port == b.Port
                && a.NodeName == b.NodeName
                && a.UseKeyWord == b.UseKeyWord
                && a.KeyFileOrWord == b.KeyFileOrWord;
        }

        private async void button_connect_Click(object sender, EventArgs e)
        {
            try
            {
                await ToggleConnectionAsync();
            }
            catch (Exception ex)
            {
                connecting = false;
                UpdateUiState();
                ShowError(ex);
            }
        }

        async Task ToggleConnectionAsync()
        {
            if (starsConnection is { IsConnected: true })
            {
                starsConnection.Disconnect();
                textBox_connstatus.Text = "Disconnected";
                UpdateUiState();
                return;
            }

            var info = BuildConnectionInfo();
            if (starsConnection == null)
            {
                starsConnection = new StarsConnection(info);
                starsConnection.SystemMessageReceived += StarsConnection_SystemMessageReceived;
                starsConnection.Connected += StarsConnection_Connected;
                starsConnection.Disconnected += StarsConnection_Disconnected;
            }
            else if (!SameDestination(starsConnection.ConnectionParameters, info))
            {
                // 接続先が変わったときは、設定済みの軸・カウンターは別のサーバーのものなので解除する。
                // 接続先が同じなら、同じドライバーで再接続し、軸とカウンターは自動的に初期化し直される。
                DisposeAxis();
                DisposeCounter();
                starsConnection.UpdateConnectionParameters(info);
            }

            var driver = starsConnection;
            connecting = true;
            textBox_connstatus.Text = "Connecting...";
            UpdateUiState();

            bool connected;
            try
            {
                connected = await Task.Run(() => driver.Connect());
            }
            finally
            {
                connecting = false;
            }

            textBox_connstatus.Text = connected ? "Connected" : "Connection failed";
            UpdateUiState();

            if (connected)
            {
                SaveSettings();
                await RunExclusiveAsync(RefreshNodesAsync);
            }
        }

        // 以下の 3 つのイベントは受信スレッドやタイマーのスレッドで発生するので、OnUi で UI スレッドへ渡す。
        private void StarsConnection_SystemMessageReceived(object? sender, SystemMessageReceivedEventArgs e)
        {
            SetStatus(e.Message);
        }

        private void StarsConnection_Connected(object? sender, EventArgs e)
        {
            OnUi(() =>
            {
                textBox_connstatus.Text = "Connected";
                UpdateUiState();
            });
        }

        // サーバー側の切断でも発生する。
        private void StarsConnection_Disconnected(object? sender, EventArgs e)
        {
            OnUi(() =>
            {
                textBox_connstatus.Text = "Disconnected";
                UpdateUiState();
            });
        }

        /// <summary>Keyfile の選択ダイアログの代わり(自動テスト用)。選ばなかったときは null を返す。</summary>
        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Func<string?>? KeyFilePicker { get; set; }

        // Keyword 欄をダブルクリックすると Keyfile を選べる。選ぶと Keyword ではなく Keyfile を使う設定になる。
        // (接続中は欄が無効なので、ダブルクリックは届かない。)
        private void textBox_keyword_DoubleClick(object? sender, EventArgs e)
        {
            string? path;
            if (KeyFilePicker != null)
            {
                path = KeyFilePicker();
            }
            else
            {
                using var dialog = new OpenFileDialog { Title = "Select a key file" };
                path = dialog.ShowDialog(this) == DialogResult.OK ? dialog.FileName : null;
            }

            if (path != null)
            {
                textBox_keyword.Text = path;
                checkBox_usekeyword.Checked = false;
            }
        }

        private async void button_refresh_Click(object sender, EventArgs e)
        {
            await RunExclusiveAsync(RefreshNodesAsync);
        }

        // System listnodes の応答("@listnodes node1 node2 ...")から、軸とカウンターの選択肢を作る。
        async Task RefreshNodesAsync()
        {
            if (starsConnection == null || !starsConnection.IsConnected) return;

            var reply = await starsConnection.RequestAsync("System", "listnodes");
            if (!reply.IsSuccess)
            {
                SetStatus($"Could not get the node list ({reply.Status}).");
                return;
            }

            string[] nodes = reply.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(n => !settings.IgnoreNodes.Any(ig => n.StartsWith(ig, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            Array.Sort(nodes, StringComparer.OrdinalIgnoreCase);

            // 現在の選択、なければ保存してあった選択を優先して残す。
            string? currentAxis = comboBox_axisparent.SelectedItem?.ToString();
            string? currentCounter = comboBox_counter.SelectedItem?.ToString();

            comboBox_counter.Items.Clear();
            comboBox_counter.Items.AddRange(nodes);
            RestoreSelection(comboBox_counter, currentCounter, settings.Devices.CounterNode);

            comboBox_axisparent.Items.Clear();
            comboBox_axisparent.Items.AddRange(nodes);
            // 選択の変更で comboBox_axisparent_SelectedIndexChanged が子ノードの一覧を取得する。
            RestoreSelection(comboBox_axisparent, currentAxis, settings.Devices.AxisParentNode);
        }
    }
}

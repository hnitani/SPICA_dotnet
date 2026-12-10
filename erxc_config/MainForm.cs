using Lib_STARS;

namespace ErxcConfigClient;

/// <summary>
/// erxc (エンコーダカウンタ ER4C/ER2C) の設定クライアント。
/// 各チャンネルの GetRawValue / GetValue と、サブノード Offset / Factor / Average の値を表示し、
/// 後者 3 つはグリッド上で編集して SetValue で書き換える (erxc 側が erxc.json にも保存する)。
/// </summary>
public sealed class MainForm : Form
{
    const int ReqTimeoutMs = 10000;     // Average が大きいと GetValue に時間がかかる
    const int ColCh = 0, ColRaw = 1, ColOffset = 3;
    static readonly string[] EditSuffix = { "", "", "", "Offset", "Factor", "Average", "Calc" };

    readonly Settings settings = Settings.Load();
    StarsConnection? driver;
    bool refreshing;
    string? editOriginal;

    readonly TextBox txtHost = new() { Width = 130 };
    readonly NumericUpDown numPort = new() { Minimum = 1, Maximum = 65535, Width = 60 };
    readonly TextBox txtMyNode = new() { Width = 70 };
    readonly CheckBox chkKeyWord = new() { Text = "Keyword", AutoSize = true };
    readonly TextBox txtKey = new() { Width = 110 };
    readonly TextBox txtErxc = new() { Width = 70 };
    readonly Button btnConnect = new() { Text = "Connect", AutoSize = true };
    readonly Button btnRefresh = new() { Text = "Refresh", AutoSize = true, Enabled = false };
    readonly CheckBox chkAuto = new() { Text = "Auto (s)", AutoSize = true };
    readonly NumericUpDown numSec = new() { Minimum = 1, Maximum = 3600, Width = 50 };
    readonly DataGridView grid = new();
    readonly ToolStripStatusLabel lblStatus = new() { Text = "Disconnected" };
    readonly System.Windows.Forms.Timer timer = new();

    public MainForm()
    {
        Text = "erxc config client";
        ClientSize = new Size(820, 360);
        MinimumSize = new Size(640, 260);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(4) };
        void Add(string label, Control c)
        {
            top.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(6, 6, 0, 0) });
            top.Controls.Add(c);
        }
        Add("Server", txtHost);
        Add("Port", numPort);
        Add("My node", txtMyNode);
        top.Controls.Add(chkKeyWord);
        top.Controls.Add(txtKey);
        Add("erxc node", txtErxc);
        top.Controls.Add(btnConnect);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        bar.Controls.AddRange(new Control[] { btnRefresh, chkAuto, numSec });

        grid.Dock = DockStyle.Fill;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        string[] heads = { "Ch", "GetRawValue", "GetValue", "Offset", "Factor", "Average", "Calc" };
        for (int i = 0; i < heads.Length; i++)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = heads[i],
                ReadOnly = i < ColOffset,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                DefaultCellStyle = { BackColor = i < ColOffset ? SystemColors.Control : SystemColors.Window },
            });
        }
        grid.CellBeginEdit += (_, a) => editOriginal = grid[a.ColumnIndex, a.RowIndex].Value as string;
        grid.CellEndEdit += Grid_CellEndEdit;

        var status = new StatusStrip();
        status.Items.Add(lblStatus);

        Controls.Add(grid);
        Controls.Add(bar);
        Controls.Add(top);
        Controls.Add(status);

        txtHost.Text = settings.Host;
        numPort.Value = settings.Port;
        txtMyNode.Text = settings.NodeName;
        chkKeyWord.Checked = settings.UseKeyWord;
        txtKey.Text = settings.KeyWord;
        txtErxc.Text = settings.ErxcNode;
        chkAuto.Checked = settings.AutoRefresh;
        numSec.Value = Math.Clamp(settings.RefreshSeconds, 1, 3600);

        btnConnect.Click += async (_, _) => await GuardAsync(ToggleConnectAsync);
        btnRefresh.Click += async (_, _) => await GuardAsync(RefreshAsync);
        chkAuto.CheckedChanged += (_, _) => UpdateTimer();
        numSec.ValueChanged += (_, _) => UpdateTimer();
        timer.Tick += async (_, _) => await GuardAsync(RefreshAsync, silent: true);
        FormClosing += (_, _) =>
        {
            SaveSettings();
            timer.Stop();
            driver?.Dispose();
        };
        ConnectionChanged();
    }

    // ------------------------------------------------------------------
    // 接続
    // ------------------------------------------------------------------
    bool Connected => driver is { IsConnected: true };

    void ConnectionChanged()
    {
        bool c = Connected;
        btnConnect.Text = c ? "Disconnect" : "Connect";
        foreach (Control x in new Control[] { txtHost, numPort, txtMyNode, chkKeyWord, txtKey, txtErxc })
            x.Enabled = !c;
        btnRefresh.Enabled = c;
        UpdateTimer();
    }

    void UpdateTimer()
    {
        timer.Stop();
        if (Connected && chkAuto.Checked)
        {
            timer.Interval = (int)numSec.Value * 1000;
            timer.Start();
        }
    }

    void SaveSettings()
    {
        settings.Host = txtHost.Text.Trim();
        settings.Port = (int)numPort.Value;
        settings.NodeName = txtMyNode.Text.Trim();
        settings.UseKeyWord = chkKeyWord.Checked;
        settings.KeyWord = txtKey.Text;
        settings.ErxcNode = txtErxc.Text.Trim();
        settings.AutoRefresh = chkAuto.Checked;
        settings.RefreshSeconds = (int)numSec.Value;
        settings.Save();
    }

    async Task ToggleConnectAsync()
    {
        if (Connected)
        {
            driver!.Disconnect();
            return;
        }

        SaveSettings();
        var info = new StarsConnectionInfo(settings.Host, settings.Port, settings.NodeName, settings.KeyWord, settings.UseKeyWord);
        driver?.Dispose();
        var d = new StarsConnection(info);
        driver = d;
        d.Disconnected += (_, _) => { if (IsHandleCreated && !IsDisposed) BeginInvoke(OnDisconnected); };

        lblStatus.Text = "Connecting...";
        btnConnect.Enabled = false;
        bool ok;
        try { ok = await Task.Run(() => d.Connect()); }
        finally { btnConnect.Enabled = true; }
        if (!ok)
        {
            lblStatus.Text = "Connection failed";
            ConnectionChanged();
            return;
        }

        lblStatus.Text = "Connected";
        ConnectionChanged();

        // チャンネル一覧: "<erxc> listnodes" → "@listnodes G M2 C D"
        var reply = await d.RequestAsync(settings.ErxcNode, "listnodes", "", ReqTimeoutMs);
        if (!reply.IsSuccess)
        {
            lblStatus.Text = $"{settings.ErxcNode} listnodes failed: {Describe(reply)}";
            return;
        }
        grid.Rows.Clear();
        foreach (var ch in reply.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            grid.Rows.Add(ch, "", "", "", "", "", "");
        await RefreshAsync();
    }

    void OnDisconnected()
    {
        lblStatus.Text = "Disconnected";
        ConnectionChanged();
    }

    // ------------------------------------------------------------------
    // 値の取得
    // ------------------------------------------------------------------
    string NodeOf(int row, string suffix = "")
    {
        string n = $"{settings.ErxcNode}.{grid.Rows[row].Cells[ColCh].Value}";
        return suffix.Length == 0 ? n : $"{n}.{suffix}";
    }

    static string Describe(StarsReply r) => r.HasReply ? r.Parameters : r.Status.ToString();

    async Task RefreshAsync()
    {
        if (!Connected || refreshing) return;
        refreshing = true;
        try
        {
            lblStatus.Text = "Reading...";
            for (int row = 0; row < grid.Rows.Count; row++)
            {
                var d = driver!;
                var replies = await Task.WhenAll(
                    d.RequestAsync(NodeOf(row), "GetRawValue", "", ReqTimeoutMs),
                    d.RequestAsync(NodeOf(row), "GetValue", "", ReqTimeoutMs),
                    d.RequestAsync(NodeOf(row, "Offset"), "GetValue", "", ReqTimeoutMs),
                    d.RequestAsync(NodeOf(row, "Factor"), "GetValue", "", ReqTimeoutMs),
                    d.RequestAsync(NodeOf(row, "Average"), "GetValue", "", ReqTimeoutMs),
                    d.RequestAsync(NodeOf(row, "Calc"), "GetValue", "", ReqTimeoutMs));
                if (row >= grid.Rows.Count) break;
                for (int i = 0; i < replies.Length; i++)
                {
                    var cell = grid.Rows[row].Cells[ColRaw + i];
                    if (cell.IsInEditMode) continue;    // 編集中のセルは上書きしない
                    cell.Value = replies[i].IsSuccess ? replies[i].Parameters : "Er: " + Describe(replies[i]);
                }
            }
            lblStatus.Text = $"Updated {DateTime.Now:HH:mm:ss}";
        }
        finally { refreshing = false; }
    }

    // ------------------------------------------------------------------
    // 値の書き換え (Offset / Factor / Average セルの編集)
    // ------------------------------------------------------------------
    async void Grid_CellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        int col = e.ColumnIndex, row = e.RowIndex;
        if (col < ColOffset || row < 0) return;
        var cell = grid[col, row];
        string text = (cell.Value as string ?? "").Trim();
        string? original = editOriginal;
        if (text.Length == 0 || text == original || !Connected)
        {
            cell.Value = original;
            return;
        }

        string node = NodeOf(row, EditSuffix[col]);
        var answer = MessageBox.Show(this,
            $"{node} を変更しますか?\n\n{original}  →  {text}",
            Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            cell.Value = original;
            lblStatus.Text = "Canceled";
            return;
        }
        try
        {
            lblStatus.Text = $"Setting {node} = {text} ...";
            var r = await driver!.RequestAsync(node, "SetValue", text, ReqTimeoutMs);
            if (r.IsSuccess)
            {
                lblStatus.Text = $"Set {node} = {text}";
                cell.Value = text;
                await RefreshAsync();   // 反映後の値 (Offset は正規化される) と GetValue を読み直す
            }
            else
            {
                cell.Value = original;
                lblStatus.Text = $"Set {node} failed: {Describe(r)}";
                MessageBox.Show(this, $"{node} への設定に失敗しました。\n{Describe(r)}", Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            cell.Value = original;
            ShowError(ex);
        }
    }

    async Task GuardAsync(Func<Task> action, bool silent = false)
    {
        try { await action(); }
        catch (Exception ex)
        {
            if (silent) lblStatus.Text = ex.Message;
            else ShowError(ex);
        }
    }

    void ShowError(Exception ex)
    {
        lblStatus.Text = ex.Message;
        MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}

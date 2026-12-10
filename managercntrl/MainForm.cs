using Lib_STARS;

namespace ManagerCntrl;

/// <summary>
/// STARS Device Manager 操作クライアント (STARS_perl/managercntrl の移植)。
/// "manager" および "manager-xxx" ノードから listnodes でデバイス一覧を集め、
/// 選択したデバイスに対して execute / terminate / restart を送り、getpid で状態を表示する。
/// </summary>
public sealed class MainForm : Form
{
    const int ReqTimeoutMs = 10000;

    readonly Settings settings = Settings.Load();
    StarsConnection? driver;

    readonly TextBox txtHost = new() { Width = 130 };
    readonly NumericUpDown numPort = new() { Minimum = 1, Maximum = 65535, Width = 60 };
    readonly TextBox txtMyNode = new() { Width = 100 };
    readonly CheckBox chkKeyWord = new() { Text = "Keyword", AutoSize = true };
    readonly TextBox txtKey = new() { Width = 110 };
    readonly Button btnConnect = new() { Text = "Connect", AutoSize = true };
    readonly Button btnReload = new() { Text = "Reload list", AutoSize = true, Enabled = false };
    readonly Button btnExecute = new() { Text = "Execute", AutoSize = true, Enabled = false };
    readonly Button btnTerminate = new() { Text = "Terminate", AutoSize = true, Enabled = false };
    readonly Button btnRestart = new() { Text = "Restart", AutoSize = true, Enabled = false };
    readonly ListView list = new()
    {
        View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false,
        Dock = DockStyle.Fill, GridLines = true,
    };
    readonly Label lblManager = new() { Text = "Manager:", AutoSize = true };
    readonly Label lblDevice = new() { Text = "Device:", AutoSize = true };
    readonly Label lblState = new() { Text = "Status:", AutoSize = true };
    readonly ToolStripStatusLabel lblStatus = new() { Text = "Disconnected" };

    sealed record Entry(string Manager, string Device);

    public MainForm()
    {
        Text = "STARS Device Manager";
        ClientSize = new Size(640, 400);
        MinimumSize = new Size(560, 300);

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
        top.Controls.Add(btnConnect);

        list.Columns.Add("Manager", 150);
        list.Columns.Add("Device", 150);
        list.Columns.Add("Status", 160);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, Width = 190, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Padding = new Padding(6),
        };
        foreach (var b in new[] { btnExecute, btnTerminate, btnRestart, btnReload })
        {
            b.Width = 170;
            right.Controls.Add(b);
        }
        right.Controls.AddRange(new Control[] { lblManager, lblDevice, lblState });

        var status = new StatusStrip();
        status.Items.Add(lblStatus);

        Controls.Add(list);
        Controls.Add(right);
        Controls.Add(top);
        Controls.Add(status);

        txtHost.Text = settings.Host;
        numPort.Value = settings.Port;
        txtMyNode.Text = settings.NodeName;
        chkKeyWord.Checked = settings.UseKeyWord;
        txtKey.Text = settings.KeyWord;

        btnConnect.Click += async (_, _) => await GuardAsync(ToggleConnectAsync);
        btnReload.Click += async (_, _) => await GuardAsync(LoadListAsync);
        btnExecute.Click += async (_, _) => await GuardAsync(() => CommandAsync("execute"));
        btnTerminate.Click += async (_, _) => await GuardAsync(() => CommandAsync("terminate"));
        btnRestart.Click += async (_, _) => await GuardAsync(() => CommandAsync("restart"));
        list.SelectedIndexChanged += async (_, _) => await GuardAsync(OnSelectedAsync, silent: true);
        FormClosing += (_, _) =>
        {
            SaveSettings();
            driver?.Dispose();
        };
        ConnectionChanged();
    }

    bool Connected => driver is { IsConnected: true };

    Entry? Selected => list.SelectedItems.Count > 0 ? list.SelectedItems[0].Tag as Entry : null;

    void ConnectionChanged()
    {
        bool c = Connected;
        btnConnect.Text = c ? "Disconnect" : "Connect";
        foreach (Control x in new Control[] { txtHost, numPort, txtMyNode, chkKeyWord, txtKey })
            x.Enabled = !c;
        btnReload.Enabled = c;
        UpdateButtons();
    }

    void UpdateButtons()
    {
        bool on = Connected && Selected != null;
        btnExecute.Enabled = btnTerminate.Enabled = btnRestart.Enabled = on;
    }

    void SaveSettings()
    {
        settings.Host = txtHost.Text.Trim();
        settings.Port = (int)numPort.Value;
        settings.NodeName = txtMyNode.Text.Trim();
        settings.UseKeyWord = chkKeyWord.Checked;
        settings.KeyWord = txtKey.Text;
        settings.Save();
    }

    static string Describe(StarsReply r) => r.HasReply ? r.Parameters : r.Status.ToString();

    // 対象は "manager" と "manager-xxx" (自分自身の manager-cntrl は除く)
    static bool IsManagerNode(string n) =>
        n.Equals("manager", StringComparison.OrdinalIgnoreCase)
        || (n.StartsWith("manager-", StringComparison.OrdinalIgnoreCase)
            && !n.Equals("manager-cntrl", StringComparison.OrdinalIgnoreCase));

    async Task ToggleConnectAsync()
    {
        if (Connected)
        {
            driver!.Disconnect();
            return;
        }

        SaveSettings();
        // キーファイルの相対パスはカレントディレクトリではなく実行ファイルのフォルダを基準にする
        string key = settings.UseKeyWord ? settings.KeyWord : Path.Combine(AppContext.BaseDirectory, settings.KeyWord);
        var info = new StarsConnectionInfo(settings.Host, settings.Port, settings.NodeName, key, settings.UseKeyWord);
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
        await LoadListAsync();
    }

    void OnDisconnected()
    {
        lblStatus.Text = "Disconnected";
        ConnectionChanged();
    }

    async Task LoadListAsync()
    {
        var d = driver;
        if (d is not { IsConnected: true }) return;
        lblStatus.Text = "Loading...";
        var nodes = await d.RequestAsync("System", "listnodes", "", ReqTimeoutMs);
        if (!nodes.IsSuccess)
        {
            lblStatus.Text = $"System listnodes failed: {Describe(nodes)}";
            return;
        }
        var managers = nodes.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(IsManagerNode).ToList();

        var items = new List<ListViewItem>();
        foreach (var m in managers)
        {
            var r = await d.RequestAsync(m, "listnodes", "", ReqTimeoutMs);
            if (!r.IsSuccess) continue;
            foreach (var dev in r.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                items.Add(new ListViewItem(new[] { m, dev, "" }) { Tag = new Entry(m, dev) });
        }
        list.BeginUpdate();
        list.Items.Clear();
        list.Items.AddRange(items.ToArray());
        list.EndUpdate();
        ShowSelection();
        lblStatus.Text = $"{managers.Count} manager(s), {items.Count} device(s)";
    }

    void ShowSelection()
    {
        var e = Selected;
        lblManager.Text = "Manager: " + e?.Manager;
        lblDevice.Text = "Device: " + e?.Device;
        lblState.Text = "Status:";
        UpdateButtons();
    }

    async Task OnSelectedAsync()
    {
        ShowSelection();
        lblStatus.Text = "";
        await GetPidStatusAsync();
    }

    async Task GetPidStatusAsync()
    {
        var e = Selected;
        if (e == null || driver is not { IsConnected: true } d) return;
        var r = await d.RequestAsync(e.Manager, "getpid", e.Device, ReqTimeoutMs);
        string text;
        if (!r.IsSuccess)
        {
            lblStatus.Text = Describe(r);
            text = "Unknown";
        }
        else
        {
            var tok = r.Parameters.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // getpid の応答は PID (0 なら停止中)。Perl 版同様 "<dev> <pid>" 形式にも対応する
            string pid = tok.Length > 1 ? tok[1] : tok.Length == 1 ? tok[0] : "0";
            text = pid != "0" ? $"Running PID={pid}" : "Terminated";
        }
        if (Selected == e) lblState.Text = "Status: " + text;
        foreach (ListViewItem it in list.Items)
            if (ReferenceEquals(it.Tag, e)) it.SubItems[2].Text = text;
    }

    async Task CommandAsync(string cmd)
    {
        var e = Selected;
        if (e == null || driver is not { IsConnected: true } d) return;
        lblStatus.Text = $"{e.Manager} {cmd} {e.Device} ...";
        var r = await d.RequestAsync(e.Manager, cmd, e.Device, ReqTimeoutMs);
        lblStatus.Text = r.IsSuccess ? $"{cmd} {e.Device}: {Describe(r)}" : $"{cmd} {e.Device} failed: {Describe(r)}";
        await GetPidStatusAsync();
    }

    async Task GuardAsync(Func<Task> action, bool silent = false)
    {
        try { await action(); }
        catch (Exception ex)
        {
            lblStatus.Text = ex.Message;
            if (!silent) MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

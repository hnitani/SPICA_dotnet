using Lib_STARS;

namespace MonoConfigClient;

/// <summary>
/// mono の回折格子の設定 (mono.json の gratings) を書き換えるクライアント。
/// 1 行 = 1 つの回折格子。セルを編集すると mono.Config SetValue で書き換える
/// (mono 側が mono.json に保存し、選択中の回折格子ならすぐに反映する)。
/// </summary>
public sealed class MainForm : Form
{
    const int ReqTimeoutMs = 10000;
    const int ColName = 0;
    /// <summary>gratings の項目 (mono.Config の項目名)。列の並び。</summary>
    static readonly string[] Keys =
        { "N0", "AOffsetG", "AOffsetM", "rA", "rB", "n20", "GxPosition", "GEncoderOffset", "M2EncoderOffset" };

    readonly Settings settings = Settings.Load();
    StarsConnection? driver;
    bool working;                 // 通信中 (操作を重ねない)
    string selected = "";         // mono で選択中の回折格子
    string? editOriginal;

    readonly TextBox txtHost = new() { Width = 130 };
    readonly NumericUpDown numPort = new() { Minimum = 1, Maximum = 65535, Width = 60 };
    readonly TextBox txtMyNode = new() { Width = 90 };
    readonly CheckBox chkKeyWord = new() { Text = "Keyword", AutoSize = true };
    readonly TextBox txtKey = new() { Width = 110 };
    readonly TextBox txtMono = new() { Width = 70 };
    readonly Button btnConnect = new() { Text = "Connect", AutoSize = true };
    readonly Button btnRefresh = new() { Text = "Refresh", AutoSize = true };
    readonly Button btnAdd = new() { Text = "Add section...", AutoSize = true };
    readonly Button btnRemove = new() { Text = "Remove section", AutoSize = true };
    readonly Label lblSelected = new() { AutoSize = true, Margin = new Padding(12, 6, 0, 0) };
    readonly DataGridView grid = new();
    readonly ToolStripStatusLabel lblStatus = new() { Text = "Disconnected" };

    public MainForm()
    {
        Text = "mono config client";
        ClientSize = new Size(1000, 320);
        MinimumSize = new Size(700, 260);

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
        Add("mono node", txtMono);
        top.Controls.Add(btnConnect);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        bar.Controls.AddRange(new Control[] { btnRefresh, btnAdd, btnRemove, lblSelected });

        grid.Dock = DockStyle.Fill;
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.RowHeadersVisible = false;
        grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Section",
            ReadOnly = true,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = { BackColor = SystemColors.Control },
        });
        foreach (var key in Keys)
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = key,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            });
        grid.CellBeginEdit += (_, a) => editOriginal = grid[a.ColumnIndex, a.RowIndex].Value as string;
        grid.CellEndEdit += Grid_CellEndEdit;
        grid.CurrentCellChanged += (_, _) => UpdateEnabled();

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
        txtMono.Text = settings.MonoNode;

        btnConnect.Click += async (_, _) => await GuardAsync(ToggleConnectAsync);
        btnRefresh.Click += async (_, _) => await GuardAsync(() => WorkAsync(LoadAsync));
        btnAdd.Click += async (_, _) => await GuardAsync(AddSectionAsync);
        btnRemove.Click += async (_, _) => await GuardAsync(RemoveSectionAsync);
        FormClosing += (_, _) =>
        {
            SaveSettings();
            driver?.Dispose();
        };
        UpdateEnabled();
    }

    // ------------------------------------------------------------------
    // 接続
    // ------------------------------------------------------------------
    bool Connected => driver is { IsConnected: true };

    string ConfigNode => $"{settings.MonoNode}.Config";

    void UpdateEnabled()
    {
        bool c = Connected;
        btnConnect.Text = c ? "Disconnect" : "Connect";
        btnConnect.Enabled = !working;
        foreach (Control x in new Control[] { txtHost, numPort, txtMyNode, chkKeyWord, txtKey, txtMono })
            x.Enabled = !c && !working;
        btnRefresh.Enabled = c && !working;
        btnAdd.Enabled = c && !working && grid.Rows.Count > 0;
        string? current = CurrentSection;
        btnRemove.Enabled = c && !working && current != null && current != selected;
        grid.ReadOnly = !c || working;
        if (!grid.ReadOnly) grid.Columns[ColName].ReadOnly = true;
    }

    string? CurrentSection => grid.CurrentRow?.Cells[ColName].Value as string;

    void SaveSettings()
    {
        settings.Host = txtHost.Text.Trim();
        settings.Port = (int)numPort.Value;
        settings.NodeName = txtMyNode.Text.Trim();
        settings.UseKeyWord = chkKeyWord.Checked;
        settings.KeyWord = txtKey.Text;
        settings.MonoNode = txtMono.Text.Trim();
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

        await WorkAsync(async () =>
        {
            lblStatus.Text = "Connecting...";
            Clear();
            if (!await Task.Run(() => d.Connect()))
            {
                lblStatus.Text = "Connection failed";
                return;
            }
            await LoadAsync();
        });
    }

    void OnDisconnected()
    {
        lblStatus.Text = "Disconnected";
        UpdateEnabled();
    }

    /// <summary>通信を伴う操作を、他の操作を受け付けない状態で行う。</summary>
    async Task WorkAsync(Func<Task> action)
    {
        if (working) return;
        working = true;
        UpdateEnabled();
        UseWaitCursor = true;
        try { await action(); }
        finally
        {
            working = false;
            UseWaitCursor = false;
            UpdateEnabled();
        }
    }

    // ------------------------------------------------------------------
    // mono との通信
    // ------------------------------------------------------------------
    /// <summary>
    /// "node command args..." を送る。mono の応答は "@command args... 本文" なので、引数の部分を除いて本文を返す。
    /// 本文が "Er:" で始まるか、応答が無ければ ok = false。
    /// </summary>
    async Task<(bool ok, string body)> AskAsync(string node, string command, params string[] args)
    {
        string sent = string.Join(" ", args);
        var reply = await driver!.RequestAsync(node, command, sent, ReqTimeoutMs);
        if (!reply.HasReply) return (false, reply.Status.ToString());
        string body = reply.Parameters;
        if (sent.Length > 0)
        {
            if (body.StartsWith(sent + " ", StringComparison.Ordinal)) body = body[(sent.Length + 1)..];
            else if (!body.Contains("Er:")) return (false, $"Unexpected reply: {body}");
        }
        return (!body.Contains("Er:"), body);
    }

    /// <summary>一覧の表示を消す (読めていない内容を操作させない)。</summary>
    void Clear()
    {
        grid.Rows.Clear();
        selected = "";
        lblSelected.Text = "";
    }

    /// <summary>一覧と値をすべて読み直す。</summary>
    async Task LoadAsync()
    {
        lblStatus.Text = "Reading...";
        var list = await AskAsync(settings.MonoNode, "ListLinesValue");
        var current = await AskAsync(settings.MonoNode, "GetLinesValue");
        if (!list.ok || !current.ok)
        {
            Clear();
            lblStatus.Text = $"{settings.MonoNode} did not respond: {(list.ok ? current.body : list.body)}";
            return;
        }

        var rows = new List<object[]>();
        foreach (var name in list.body.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var row = new object[Keys.Length + 1];
            row[ColName] = name;
            for (int i = 0; i < Keys.Length; i++)
            {
                var r = await AskAsync(ConfigNode, "GetValue", name, Keys[i]);
                if (!r.ok && i == 0)
                {
                    // Config ノードの無い古い mono や、停止している場合に同じ失敗を繰り返さない
                    Clear();
                    lblStatus.Text = $"{ConfigNode} GetValue failed: {r.body}";
                    return;
                }
                row[i + 1] = r.body;
            }
            rows.Add(row);
        }

        string? keepSection = CurrentSection;
        int keepColumn = grid.CurrentCell?.ColumnIndex ?? 1;
        selected = current.body;
        grid.Rows.Clear();
        foreach (var row in rows)
        {
            int index = grid.Rows.Add(row);
            if ((string)row[ColName] == selected)
                grid.Rows[index].Cells[ColName].Style.Font = new Font(grid.Font, FontStyle.Bold);
            if ((string)row[ColName] == keepSection)
                grid.CurrentCell = grid[keepColumn, index];
        }
        lblSelected.Text = $"Selected grating: {selected}";
        lblStatus.Text = $"Updated {DateTime.Now:HH:mm:ss}";
    }

    // ------------------------------------------------------------------
    // 値の書き換え (セルの編集)
    // ------------------------------------------------------------------
    async void Grid_CellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        int col = e.ColumnIndex, row = e.RowIndex;
        if (col <= ColName || row < 0) return;
        var cell = grid[col, row];
        string text = (cell.Value as string ?? "").Trim();
        string? original = editOriginal;
        if (text.Length == 0 || text == original || !Connected || working)
        {
            cell.Value = original;
            return;
        }
        if (text.Any(char.IsWhiteSpace))
        {
            cell.Value = original;
            lblStatus.Text = "Bad value.";
            return;
        }

        string name = (string)grid[ColName, row].Value!;
        string key = Keys[col - 1];
        string note = name == selected ? "\n\n選択中の回折格子なので、すぐに反映されます。" : "";
        if (!Confirm($"{name} の {key} を変更して mono.json に保存しますか?\n\n{original}  →  {text}{note}"))
        {
            cell.Value = original;
            lblStatus.Text = "Canceled";
            return;
        }

        await GuardAsync(() => WorkAsync(async () =>
        {
            var r = await AskAsync(ConfigNode, "SetValue", name, key, text);
            if (!r.ok)
            {
                cell.Value = original;
                Failed($"{name} {key} の変更", r.body);
                return;
            }
            var read = await AskAsync(ConfigNode, "GetValue", name, key);    // mono が持つ値を表示する
            cell.Value = read.ok ? read.body : text;
            lblStatus.Text = $"Set {name} {key} = {cell.Value}";
        }));
    }

    // ------------------------------------------------------------------
    // 項目の追加と削除
    // ------------------------------------------------------------------
    async Task AddSectionAsync()
    {
        string? name = AskName($"追加する名前を入力してください (英数字と _ - )。\n値は選択中の {selected} をコピーします。");
        if (name == null) return;
        await WorkAsync(async () =>
        {
            var r = await AskAsync(ConfigNode, "AddSection", name);
            if (!r.ok)
            {
                Failed($"{name} の追加", r.body);
                return;
            }
            await LoadAsync();
            lblStatus.Text = $"Added {name}";
        });
    }

    async Task RemoveSectionAsync()
    {
        string? name = CurrentSection;
        if (name == null) return;
        if (!Confirm($"{name} を mono.json から削除しますか?")) return;
        await WorkAsync(async () =>
        {
            var r = await AskAsync(ConfigNode, "RemoveSection", name);
            if (!r.ok)
            {
                Failed($"{name} の削除", r.body);
                return;
            }
            await LoadAsync();
            lblStatus.Text = $"Removed {name}";
        });
    }

    /// <summary>名前を入力するダイアログ。取り消しや空欄なら null。</summary>
    string? AskName(string message)
    {
        using var dialog = new Form
        {
            Text = "Add section",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
        };
        var box = new TextBox { Width = 240 };
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true };
        buttons.Controls.AddRange(new Control[] { ok, cancel });
        var panel = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Padding = new Padding(10) };
        panel.Controls.AddRange(new Control[] { new Label { Text = message, AutoSize = true }, box, buttons });
        dialog.Controls.Add(panel);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return null;
        string name = box.Text.Trim();
        if (name.Any(char.IsWhiteSpace))
        {
            Failed($"{name} の追加", "Bad name.");
            return null;
        }
        return name.Length == 0 ? null : name;
    }

    // ------------------------------------------------------------------
    bool Confirm(string message) =>
        MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    void Failed(string what, string reason)
    {
        lblStatus.Text = $"{what} failed: {reason}";
        MessageBox.Show(this, $"{what}に失敗しました。\n{reason}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    async Task GuardAsync(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            lblStatus.Text = ex.Message;
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

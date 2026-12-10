using System.Text;
using System.Text.Json;
using Lib_STARS;
using Lib_STARS_GUI;

namespace AxisControlApp
{
    public partial class Form1 : Form
    {
        // STARS との接続が切れたときに、再接続を試みる間隔。
        const int ReconnectIntervalMs = 3000;

        // 部品の周りの余白。
        const int Gap = 8;

        readonly ApplicationConfig config = new();
        readonly string configName;

        StarsConnection? stars;

        readonly List<AxisControlParts> axisPanels = new();

        readonly System.Windows.Forms.Timer reconnectTimer = new() { Interval = ReconnectIntervalMs };
        bool reconnecting;

        // コンストラクター内では閉じられないので、起動に失敗したら Load で閉じる。
        readonly bool ready;

        public Form1(string configName)
        {
            InitializeComponent();
            this.configName = configName;
            FormClosed += (_, _) => CloseConnection();

            var configfile = Path.Combine(AppContext.BaseDirectory, configName + ".json");

            try
            {
                if (!File.Exists(configfile))
                {
                    File.WriteAllText(configfile, JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true }));
                    MessageBox.Show($"Could not find config file [{configfile}]. New config file created. Please restart application.");
                    return;
                }

                config = JsonSerializer.Deserialize<ApplicationConfig>(File.ReadAllText(configfile))
                    ?? throw new JsonException("The config file is empty.");
                config.Validate();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not read config file [{configfile}].\r\n{ex.Message}");
                return;
            }

            var server = config.StarsConfig;
            stars = new StarsConnection(new StarsConnectionInfo(
                server.ServerAddress,
                server.ServerPort,
                server.NodeName,
                server.UseKeyWord ? server.KeyWordString : server.KeyFilename,
                server.UseKeyWord), autoConnect: true);

            if (!stars.IsConnected)
            {
                MessageBox.Show("Failed to connect STARS server.");
                return;
            }

            ready = true;
            Text = config.FormTitle;
            reconnectTimer.Tick += (_, _) => Reconnect();
        }

        private async void Form1_Load(object? sender, EventArgs e)
        {
            if (!ready)
            {
                Close();
                return;
            }

            var picture = CreatePicture();
            var list = CreateAxisList(picture?.Right ?? 0);
            FitToContents(list, picture);

            reconnectTimer.Start();
            await Task.WhenAll(axisPanels.Select((panel, i) => panel.InitializeAsync(stars!, config.AxisConfig[i])));
        }

        // 画像があれば左上に表示する。相対パスは、設定ファイルと同じく実行ファイルのフォルダが基準。
        PictureBox? CreatePicture()
        {
            var candidates = new[] { config.ImagePath, configName + ".bmp", configName + ".jpg", configName + ".png" };

            string? path = candidates
                .Where(name => name.Length > 0)
                .Select(name => Path.Combine(AppContext.BaseDirectory, name))
                .FirstOrDefault(File.Exists);
            if (path == null) return null;

            var picture = new PictureBox
            {
                Location = new Point(LogicalToDeviceUnits(12), LogicalToDeviceUnits(12)),
                Size = LogicalToDeviceUnits(new Size(300, 225)),
                ImageLocation = path,
                SizeMode = PictureBoxSizeMode.Zoom,
            };
            Controls.Add(picture);
            return picture;
        }

        // 軸のパネルを縦に並べる。入りきらないときはスクロールする。
        FlowLayoutPanel CreateAxisList(int left)
        {
            var list = new FlowLayoutPanel
            {
                Location = new Point(left + Gap, Gap),
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
            };
            Controls.Add(list);

            foreach (var _ in config.AxisConfig)
            {
                var panel = new AxisControlParts();
                axisPanels.Add(panel);
                list.Controls.Add(panel);
            }

            return list;
        }

        // 画面の大きさを超えない範囲で、すべてのパネルが見える大きさにする。
        void FitToContents(FlowLayoutPanel list, PictureBox? picture)
        {
            var panel = axisPanels[0];
            int rowHeight = panel.Height + panel.Margin.Vertical;
            int width = panel.Width + panel.Margin.Horizontal + SystemInformation.VerticalScrollBarWidth;

            // 下端のボタンに必要な高さ。
            int bottom = ClientSize.Height - button_quit.Top + Gap;

            var screen = Screen.FromControl(this).WorkingArea;
            int available = screen.Height - (Height - ClientSize.Height) - bottom - Gap * 2;

            int height = Math.Min(rowHeight * axisPanels.Count + Gap, Math.Max(rowHeight, available));
            if (picture != null) height = Math.Max(height, picture.Bottom);

            ClientSize = new Size(list.Left + width + Gap, Gap + height + bottom);
            list.Size = new Size(width, height);
            list.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            CenterToScreen();
        }

        // 切断されていたら接続し直す。各軸のパネルは、接続できると状態を読み直す。
        async void Reconnect()
        {
            var connection = stars;
            if (connection == null || reconnecting) return;

            if (connection.IsConnected)
            {
                Text = config.FormTitle;
                return;
            }

            reconnecting = true;
            Text = $"{config.FormTitle} (reconnecting to STARS...)";
            try
            {
                // 接続は時間がかかることがあるので、画面を止めないように別スレッドで行う。
                if (await Task.Run(connection.Connect) && !IsDisposed)
                {
                    Text = config.FormTitle;
                }
            }
            catch (ObjectDisposedException)
            {
                // 終了中。
            }
            finally
            {
                reconnecting = false;
            }
        }

        void CloseConnection()
        {
            reconnectTimer.Dispose();

            foreach (var panel in axisPanels)
            {
                panel.Dispose();
            }

            stars?.Dispose();
            stars = null;
        }

        private void ButtonQuit_Click(object? sender, EventArgs e)
        {
            Close();
        }

        private void ButtonCopy_Click(object? sender, EventArgs e)
        {
            //copy parameter to clipboard

            var str = new StringBuilder();

            for (int i = 0; i < axisPanels.Count; i++)
            {
                var panel = axisPanels[i];
                str.AppendLine($"Axis {i + 1}, {panel.AxisName}, {panel.NodeName}, {panel.PresentValue.ToString($"F{panel.DecimalPlaces}")}, {panel.UnitLabel}");
            }

            if (str.Length > 0)
            {
                Clipboard.SetText(str.ToString());
            }
        }
    }
}

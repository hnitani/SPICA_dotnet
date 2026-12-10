using System.Text;
using System.Text.Json;
using Lib_STARS;
using Lib_STARS_GUI;

namespace AxisControlApp
{
    public partial class Form1 : Form
    {
        readonly ApplicationConfig config = new();

        StarsConnection? stars;

        Point offset = new Point(13, 13);

        readonly List<AxisControlParts> axisPanels = new();

        // コンストラクター内では閉じられないので、起動に失敗したら Load で閉じる。
        readonly bool ready;

        public Form1(string configName)
        {
            InitializeComponent();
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
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Could not read config file [{configfile}].\r\n{ex.Message}");
                return;
            }

            if (config.AxisConfig.Count == 0)
            {
                MessageBox.Show("There is no Axis setting in config file.");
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
            Height = offset.Y + config.AxisConfig.Count * 80 + 79;

            var imageList = new List<string>();
            if (config.ImagePath != "")
            {
                imageList.Add(config.ImagePath);
            }
            imageList.Add(configName + ".bmp");
            imageList.Add(configName + ".jpg");
            imageList.Add(configName + ".png");

            foreach (var imgpath in imageList)
            {
                if (Path.Exists(imgpath))
                {
                    var pict = new PictureBox();
                    pict.Location = new Point(12, 12);
                    pict.Size = new Size(300, 225);
                    pict.ImageLocation = imgpath;
                    pict.SizeMode = PictureBoxSizeMode.Zoom;
                    Controls.Add(pict);

                    offset.X += pict.Width;
                    Width += pict.Width;
                    break;
                }
            }
        }

        private async void Form1_Load(object? sender, EventArgs e)
        {
            if (!ready)
            {
                Close();
                return;
            }

            for (int i = 0; i < config.AxisConfig.Count; i++)
            {
                var panel = new AxisControlParts() { Location = new Point(offset.X, offset.Y + i * 80) };
                axisPanels.Add(panel);
                Controls.Add(panel);
            }

            await Task.WhenAll(axisPanels.Select((panel, i) => panel.InitializeAsync(stars!, config.AxisConfig[i])));
        }

        void CloseConnection()
        {
            foreach (var panel in axisPanels)
            {
                panel.Dispose();
            }

            stars?.Dispose();
            stars = null;
        }

        private void button1_Click(object? sender, EventArgs e)
        {
            Close();
        }

        private void button2_Click(object? sender, EventArgs e)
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

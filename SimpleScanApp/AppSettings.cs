using System.Text.Json;

namespace SimpleScanApp
{
    /// <summary>
    /// 実行ファイルと同じフォルダの JSON に保存するアプリ設定。
    /// 注意: Keyword も平文で保存される。
    /// </summary>
    public sealed class AppSettings
    {
        public const string FileName = "SimpleScanApp.settings.json";

        public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

        static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        public ConnectionSettings Connection { get; set; } = new ConnectionSettings();

        /// <summary>ノード一覧に表示しないノード名(前方一致)。</summary>
        public List<string> IgnoreNodes { get; set; } = new List<string> { "term", "Debugger", "clientBridge", "manager", "System" };

        public DeviceSettings Devices { get; set; } = new DeviceSettings();
        public ManualSettings Manual { get; set; } = new ManualSettings();
        public ScanSettings Scan { get; set; } = new ScanSettings();

        public sealed class ConnectionSettings
        {
            public string Host { get; set; } = "xafs-src.kek.jp";
            public int Port { get; set; } = 6057;
            public string NodeName { get; set; } = "term1";
            public bool UseKeyWord { get; set; } = true;
            /// <summary>UseKeyWord が true のときは Keyword、false のときは Keyfile のパス。</summary>
            public string KeyWord { get; set; } = "stars";
        }

        public sealed class DeviceSettings
        {
            public string? AxisParentNode { get; set; }
            /// <summary>true: 子ノードを一覧から選ぶ、false: 手入力。</summary>
            public bool AxisChildFromList { get; set; } = true;
            public string? AxisChildNode { get; set; }
            public string AxisChildManual { get; set; } = "";
            public int DecimalPlaces { get; set; } = 3;
            public string? CounterNode { get; set; }
        }

        public sealed class ManualSettings
        {
            public decimal AbsPosition { get; set; } = 0;
            public decimal RelStep { get; set; } = 0;
            public decimal CountDwell { get; set; } = 1;
            /// <summary>true: Net、false: Gross。</summary>
            public bool ShowNet { get; set; } = true;
        }

        public sealed class ScanSettings
        {
            public decimal Start { get; set; } = 0;
            public decimal End { get; set; } = 10;
            public decimal Step { get; set; } = 1;
            public decimal Dwell { get; set; } = 1;
            public int Backlash { get; set; } = 0;
            public int Channel { get; set; } = 0;
            public bool ShowNet { get; set; } = false;
        }

        /// <summary>
        /// 設定を読み込む。ファイルがなければ既定値。読めないとき(壊れた JSON など)も既定値を返し、理由を warning に入れる。
        /// </summary>
        public static AppSettings Load(string path, out string? warning)
        {
            warning = null;

            if (!File.Exists(path))
            {
                return new AppSettings();
            }

            try
            {
                string json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (settings == null)
                {
                    warning = "The settings file is empty. Defaults are used.";
                    return new AppSettings();
                }

                settings.Normalize();
                return settings;
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                warning = $"Could not read the settings file ({e.Message}). Defaults are used.";
                return new AppSettings();
            }
        }

        /// <summary>一時ファイルに書いてから置き換える(書き込み中に落ちても、前の設定を壊さない)。</summary>
        public void Save(string path)
        {
            string json = JsonSerializer.Serialize(this, JsonOptions);
            string temp = path + ".tmp";

            File.WriteAllText(temp, json);
            File.Move(temp, path, overwrite: true);
        }

        // JSON に null や範囲外の値が書かれていても、アプリが落ちないように整える。
        void Normalize()
        {
            Connection ??= new ConnectionSettings();
            Devices ??= new DeviceSettings();
            Manual ??= new ManualSettings();
            Scan ??= new ScanSettings();
            IgnoreNodes ??= new List<string>();

            Connection.Host ??= "";
            Connection.NodeName ??= "";
            Connection.KeyWord ??= "";
            if (Connection.Port < 1 || Connection.Port > 65535) Connection.Port = 6057;

            Devices.AxisChildManual ??= "";
            if (Devices.DecimalPlaces < 0 || Devices.DecimalPlaces > 10) Devices.DecimalPlaces = 3;

            if (Scan.Backlash < 0) Scan.Backlash = 0;
            if (Scan.Channel < 0) Scan.Channel = 0;
            if (Scan.Dwell <= 0) Scan.Dwell = 1;
            if (Manual.CountDwell <= 0) Manual.CountDwell = 1;

            IgnoreNodes.RemoveAll(string.IsNullOrWhiteSpace);
        }
    }
}

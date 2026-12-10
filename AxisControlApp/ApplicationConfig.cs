using Lib_STARS_GUI;

namespace AxisControlApp
{
    /// <summary>設定ファイル(既定は config.json)の内容。</summary>
    public class ApplicationConfig
    {
        public string FormTitle { get; set; } = "Common Axis Controller";

        public StarsConfig StarsConfig { get; set; } = new();

        public List<AxisConfig> AxisConfig { get; set; } = new() { new AxisConfig(), new AxisConfig() };

        public string ImagePath { get; set; } = "";
    }

    public class StarsConfig
    {
        public string ServerAddress { get; set; } = "127.0.0.1";
        public int ServerPort { get; set; } = 6057;
        public string NodeName { get; set; } = "term1";
        public string KeyFilename { get; set; } = "";
        public string KeyWordString { get; set; } = "stars";
        public bool UseKeyWord { get; set; } = true;
    }
}

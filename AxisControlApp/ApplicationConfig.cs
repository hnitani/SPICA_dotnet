using Lib_STARS_GUI;

namespace AxisControlApp
{
    /// <summary>設定ファイル(既定は config.json)の内容。</summary>
    public class ApplicationConfig
    {
        const int MaxDecimalPlaces = 10;

        public string FormTitle { get; set; } = "Common Axis Controller";

        public StarsConfig StarsConfig { get; set; } = new();

        public List<AxisConfig> AxisConfig { get; set; } = new() { new AxisConfig(), new AxisConfig() };

        public string ImagePath { get; set; } = "";

        /// <summary>誤りがあれば、内容を説明する <see cref="InvalidDataException"/> を投げる。</summary>
        public void Validate()
        {
            static void Require(bool condition, string message)
            {
                if (!condition) throw new InvalidDataException(message);
            }

            Require(FormTitle != null, "FormTitle must not be null.");
            Require(ImagePath != null, "ImagePath must not be null.");
            Require(StarsConfig != null, "StarsConfig is missing.");
            Require(!string.IsNullOrWhiteSpace(StarsConfig!.ServerAddress), "StarsConfig.ServerAddress is empty.");
            Require(StarsConfig.ServerPort is >= 1 and <= 65535, "StarsConfig.ServerPort must be from 1 to 65535.");
            Require(!string.IsNullOrWhiteSpace(StarsConfig.NodeName), "StarsConfig.NodeName is empty.");
            Require((StarsConfig.UseKeyWord ? StarsConfig.KeyWordString : StarsConfig.KeyFilename) != null, "StarsConfig has no key.");
            Require(AxisConfig is { Count: > 0 }, "There is no Axis setting in config file.");

            for (int i = 0; i < AxisConfig!.Count; i++)
            {
                var axis = AxisConfig[i];
                string label = $"AxisConfig[{i}]";
                Require(axis != null, $"{label} is empty.");
                Require(axis!.AxisName != null && axis.UnitLabel != null, $"{label}: AxisName and UnitLabel must not be null.");
                Require(!string.IsNullOrWhiteSpace(axis.NodeName) && !axis.NodeName.Any(char.IsWhiteSpace), $"{label}: NodeName is empty or contains spaces.");
                Require(axis.DecimalPlaces is >= 0 and <= MaxDecimalPlaces, $"{label}: DecimalPlaces must be from 0 to {MaxDecimalPlaces}.");
            }
        }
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

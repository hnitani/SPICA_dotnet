namespace Lib_STARS_GUI
{
    /// <summary><see cref="AxisControlParts"/> で操作する 1 軸の設定。</summary>
    public class AxisConfig
    {
        public string AxisName { get; set; } = "Axis";
        public string NodeName { get; set; } = "slit.height";
        public int DecimalPlaces { get; set; } = 3;
        public string UnitLabel { get; set; } = "mm";
    }
}

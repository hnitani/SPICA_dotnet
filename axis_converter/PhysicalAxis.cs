namespace AxisConverterClient;

/// <summary>変換元の軸ノード(パルス値)と、それを変換して公開する軸の状態。</summary>
internal class PhysicalAxis
{
    public AxisConvertConfig Config { get; }

    /// <summary>公開する値の小数点以下の桁数。</summary>
    public int DecimalPlaces { get; }

    /// <summary>変換元の親ノード(コントローラ)。親がなければ空。</summary>
    public string ControllerName { get; }

    /// <summary>接続と切断を監視するノード。</summary>
    public string WatchedNode => ControllerName.Length > 0 ? ControllerName : Config.NodeName;

    /// <summary>変換元の現在値(パルス)。まだ取得できていなければ null。</summary>
    public decimal? SourcePulse { get; set; }

    /// <summary>変換元が動作中か。まだ取得できていなければ null。</summary>
    public bool? SourceIsBusy { get; set; }

    /// <summary>最後に通知した値。</summary>
    public decimal? PublishedValue { get; set; }

    /// <summary>最後に通知した Busy 状態。</summary>
    public bool PublishedBusy { get; set; }

    /// <summary>公開する工学値。変換元の値がなければ null。</summary>
    public decimal? Value => SourcePulse is decimal pulse ? ToValue(pulse) : null;

    public PhysicalAxis(AxisConvertConfig config, int defaultDecimalPlaces)
    {
        Config = config;
        DecimalPlaces = config.DecimalPlaces ?? defaultDecimalPlaces;

        int dot = config.NodeName.LastIndexOf('.');
        ControllerName = dot < 0 ? "" : config.NodeName[..dot];
    }

    /// <summary>変換元の状態が分からなくなった(切断など)。</summary>
    public void Invalidate()
    {
        SourcePulse = null;
        SourceIsBusy = null;
        PublishedValue = null;
    }

    public decimal ToValue(decimal pulse) => (pulse - Config.ZeroPositionPulse) * Config.PulseParameter_mm;

    /// <summary>工学値に最も近いパルス位置。</summary>
    public long ToPulse(decimal value) =>
        (long)Math.Round((value / Config.PulseParameter_mm) + Config.ZeroPositionPulse, MidpointRounding.AwayFromZero);

    public bool IsWithinLimit(decimal value) =>
        !Config.UseSoftLimit || (value >= Config.LimitMinimum && value <= Config.LimitMaximum);
}

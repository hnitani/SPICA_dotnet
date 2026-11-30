namespace SimpleScanApp
{
    /// <summary>画面の状態を決める入力。</summary>
    public readonly record struct UiInputs(
        bool Connecting,
        bool Connected,
        bool AxisSet,
        bool AxisReady,
        bool CounterSet,
        bool CounterReady,
        /// <summary>手動の移動・計数、デバイスの初期化など、単独で実行する操作が動いている。</summary>
        bool Busy,
        bool ScanRunning,
        bool HasResults);

    /// <summary>各コントロールの有効・無効と表示。</summary>
    public sealed record UiState
    {
        public bool ConnectButtonEnabled { get; init; }
        public string ConnectButtonText { get; init; } = "";
        public bool ConnectionFieldsEnabled { get; init; }

        public bool DeviceSelectEnabled { get; init; }
        public bool RefreshEnabled { get; init; }
        public bool AxisSelectionEnabled { get; init; }
        public bool AxisSetButtonEnabled { get; init; }
        public string AxisSetButtonText { get; init; } = "";
        public bool CounterSelectionEnabled { get; init; }
        public bool CounterSetButtonEnabled { get; init; }
        public string CounterSetButtonText { get; init; } = "";

        public bool AxisControlEnabled { get; init; }
        public bool AxisMoveEnabled { get; init; }
        public bool AxisStopEnabled { get; init; }

        public bool CounterControlEnabled { get; init; }
        public bool CounterCountEnabled { get; init; }
        public bool CounterStopEnabled { get; init; }

        public bool ScanGroupEnabled { get; init; }
        public bool ScanInputsEnabled { get; init; }
        public bool ScanButtonEnabled { get; init; }
        public bool ScanStopEnabled { get; init; }
        public bool SaveCsvEnabled { get; init; }
    }

    public static class UiStateCalculator
    {
        public static UiState Compute(UiInputs i)
        {
            bool idle = !i.Connecting && !i.ScanRunning && !i.Busy;
            bool deviceSelect = i.Connected && idle;

            bool axisUsable = i.Connected && i.AxisSet && i.AxisReady && !i.Connecting && !i.ScanRunning;
            bool counterUsable = i.Connected && i.CounterSet && i.CounterReady && !i.Connecting && !i.ScanRunning;
            bool scanUsable = i.Connected && i.AxisSet && i.AxisReady && i.CounterSet && i.CounterReady && !i.Connecting && !i.Busy;

            return new UiState
            {
                ConnectButtonEnabled = idle,
                ConnectButtonText = i.Connected ? "Disconnect" : "Connect",
                ConnectionFieldsEnabled = !i.Connected && !i.Connecting,

                DeviceSelectEnabled = deviceSelect,
                // 設定済みのデバイスがあるときは、ノード一覧を作り直すと選択が実際の使用中のものとずれるため更新しない
                RefreshEnabled = deviceSelect && !i.AxisSet && !i.CounterSet,
                AxisSelectionEnabled = deviceSelect && !i.AxisSet,
                AxisSetButtonEnabled = deviceSelect,
                AxisSetButtonText = i.AxisSet ? "Modify" : "Set",
                CounterSelectionEnabled = deviceSelect && !i.CounterSet,
                CounterSetButtonEnabled = deviceSelect,
                CounterSetButtonText = i.CounterSet ? "Modify" : "Set",

                AxisControlEnabled = axisUsable,
                AxisMoveEnabled = !i.Busy,
                AxisStopEnabled = axisUsable,

                CounterControlEnabled = counterUsable,
                CounterCountEnabled = !i.Busy,
                CounterStopEnabled = counterUsable,

                ScanGroupEnabled = scanUsable,
                ScanInputsEnabled = !i.ScanRunning,
                ScanButtonEnabled = !i.ScanRunning,
                ScanStopEnabled = i.ScanRunning,
                // 切断後でも保存できる
                SaveCsvEnabled = i.HasResults && !i.ScanRunning
            };
        }
    }
}

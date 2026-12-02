using Lib_STARS;
using SimpleScanApp;

namespace SimpleScanWebApp.Services
{
    /// <summary>画面に表示する、ある時点の状態。Keyword は含めない。</summary>
    public sealed record StationSnapshot
    {
        public required UiState Ui { get; init; }
        public required string ConnectionStatus { get; init; }
        public required string Message { get; init; }
        public required bool MessageIsError { get; init; }

        public required string Host { get; init; }
        public required int Port { get; init; }
        public required string NodeName { get; init; }
        public required bool UseKeyWord { get; init; }

        public required string[] Nodes { get; init; }
        public required string[] AxisChildren { get; init; }

        public required AppSettings.DeviceSettings Devices { get; init; }
        public required AppSettings.ManualSettings Manual { get; init; }
        public required AppSettings.ScanSettings Scan { get; init; }

        public required string? AxisNode { get; init; }
        public required decimal? AxisValue { get; init; }
        public required bool AxisBusy { get; init; }
        /// <summary>軸を設定済みのときの小数点以下の桁数。</summary>
        public required int? AxisDecimals { get; init; }

        public required string? CounterNode { get; init; }
        public required bool CounterBusy { get; init; }
        public required int Channels { get; init; }
        public required IReadOnlyList<long> Pulse { get; init; }
        public required IReadOnlyList<long> NetPulse { get; init; }
        public required IReadOnlyList<decimal> Offset { get; init; }

        public required string ScanStatus { get; init; }
        public required IReadOnlyList<ScanResult> Results { get; init; }

        public required IReadOnlyList<string> Log { get; init; }
    }

    /// <summary>接続の入力。KeyInput が空なら保存済みの Keyword / Keyfile を使う。</summary>
    public sealed record ConnectionRequest(string Host, int Port, string NodeName, bool UseKeyWord, string KeyInput);
}

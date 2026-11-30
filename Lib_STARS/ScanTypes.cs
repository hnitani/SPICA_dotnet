namespace Lib_STARS
{
    public enum ScanState
    {
        /// <summary>バックラッシュ除去のために開始位置の手前へ移動している。</summary>
        Backlash,
        Moving,
        Counting,
        Completed,
        /// <summary>キャンセルされ、軸とカウンターに停止を送った。</summary>
        Canceled,
        /// <summary>例外で中断された(軸とカウンターには停止を送った)。</summary>
        Failed
    }

    public class ScanParameters
    {
        public decimal StartPosition { get; set; } = 0;
        public decimal EndPosition { get; set; } = 0;
        /// <summary>刻み幅。符号は無視され、Start から End へ向かう向きになる。</summary>
        public decimal StepSize { get; set; } = 0;
        public decimal DwellTimeSeconds { get; set; } = 1.0m;
        /// <summary>
        /// バックラッシュ除去。0 より大きいとき、Start から逆向きに StepSize × この値だけ手前へ移動してから測定を始める。
        /// </summary>
        public int BacklashSteps { get; set; } = 0;
        /// <summary>1 点の移動の完了を待つ上限(ミリ秒)。</summary>
        public int MoveTimeoutMs { get; set; } = 600000;
        /// <summary>1 点の計数の完了を待つ上限(ミリ秒)。null のときは DwellTimeSeconds + 60 秒。</summary>
        public int? CountTimeoutMs { get; set; }

        public ScanParameters(decimal startPosition, decimal endPosition, decimal stepSize, decimal dwellTimeSeconds, int backlashSteps = 0)
        {
            StartPosition = startPosition;
            EndPosition = endPosition;
            StepSize = stepSize;
            DwellTimeSeconds = dwellTimeSeconds;
            BacklashSteps = backlashSteps;
        }
    }

    public sealed class ScanResult
    {
        /// <summary>何点目か(0 始まり)。</summary>
        public int Index { get; }
        /// <summary>指令した位置。</summary>
        public decimal CalcPosition { get; }
        /// <summary>移動後に問い合わせた実際の位置。</summary>
        public decimal Position { get; }
        public IReadOnlyList<long> Count { get; }
        public IReadOnlyList<long> NetCount { get; }
        public DateTimeOffset Timestamp { get; }

        public ScanResult(int index, decimal calcPosition, decimal position, IReadOnlyList<long> count, IReadOnlyList<long> netCount, DateTimeOffset timestamp)
        {
            Index = index;
            CalcPosition = calcPosition;
            Position = position;
            Count = count;
            NetCount = netCount;
            Timestamp = timestamp;
        }
    }

    public class ScanStatusChangedEventArgs : EventArgs
    {
        public ScanState State { get; }
        /// <summary>現在の点(0 始まり)。Completed では TotalSteps と同じ。</summary>
        public int Step { get; }
        public int TotalSteps { get; }

        public ScanStatusChangedEventArgs(ScanState state, int step, int totalSteps)
        {
            State = state;
            Step = step;
            TotalSteps = totalSteps;
        }
    }

    public class ScanResultAddedEventArgs : EventArgs
    {
        public ScanResult Result { get; }
        public int Index { get; }
        public int TotalSteps { get; }

        public ScanResultAddedEventArgs(ScanResult result, int index, int totalSteps)
        {
            Result = result;
            Index = index;
            TotalSteps = totalSteps;
        }
    }
}

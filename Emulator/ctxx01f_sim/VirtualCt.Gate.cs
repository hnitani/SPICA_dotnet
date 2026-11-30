using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Ctxx01fSim;

// 内蔵 RAM へのデータ収集 (ゲート同期 / ゲートエッジ同期 / ゲートタイマ同期)。
// 1 周期ごとに全カウンタとタイマの値を 1 件保存する。
internal sealed partial class VirtualCt
{
    private const int MaxData = 10000;             // データ番号 0-9999

    private enum Collect { Off, Gate, Edge, Timer }

    private readonly long[]?[] _data;              // [番号] = 全カウンタ + タイマ
    private Collect _collect;
    private bool _difference;                      // GT_ACQ_DIF
    private int _dataNo;                           // 次に保存する番号
    private int _endNo = MaxData - 1;              // 収集を終える番号
    private long _gateRun = 10000, _gateOff = 10000;   // GTRUN / GTOFF (us)
    private double _phase;                         // 現在の周期の経過時間 (us)
    private bool _recorded;                        // 現在の周期の分を保存済み
    private readonly Dictionary<int, long> _previous = new();   // 差分モードの前回の値

    private void StartCollection(Collect mode)
    {
        if (_collect != Collect.Off) return;
        if (mode != Collect.Timer && !_gateInput) return;     // 外部ゲート無効では収集できない
        _collect = mode;
        _running = true;
        _phase = 0;
        _recorded = false;
        _previous.Clear();
        for (int i = 0; i <= _n; i++) _previous[i] = i < _n ? Value(i) : TimerValue;
    }

    /// <summary>
    /// ゲートが ON の間だけ数え、OFF になるときに保存する。エッジ同期は数え続けて、周期の終わりに保存する。
    /// ゲートタイマ同期は GTRUN / GTOFF、ほかは設定ファイルの外部ゲートの時間を使う。
    /// </summary>
    private void UpdateCollection(double us)
    {
        long on = _collect == Collect.Timer ? _gateRun : _cfg.GateOnTime;
        long off = _collect == Collect.Timer ? _gateOff : _cfg.GateOffTime;
        double period = Math.Max(1, on + off);
        // 保存の時点 (周期の始まりから)
        double saveAt = _collect == Collect.Edge ? period : Math.Max(1, on);

        while (us > 0 && _collect != Collect.Off)
        {
            bool counting = _collect == Collect.Edge || _phase < saveAt;
            double boundary = !_recorded ? saveAt : period;
            double step = Math.Min(us, boundary - _phase);
            if (counting) Advance(step);
            _phase += step;
            us -= step;

            if (!_recorded && _phase >= saveAt - 1e-9)
            {
                Record();
                _recorded = true;
            }
            if (_phase >= period - 1e-9)
            {
                _phase = 0;
                _recorded = false;
            }
        }
    }

    private void Record()
    {
        var row = new long[_n + 1];
        for (int i = 0; i <= _n; i++)
        {
            long now = i < _n ? Value(i) : TimerValue;
            row[i] = _difference ? now - _previous[i] : now;
            _previous[i] = now;
        }
        if (_dataNo < MaxData) _data[_dataNo] = row;
        _dataNo++;
        if (_dataNo > _endNo || _dataNo >= MaxData) Stop();
    }

    private string CollectStatus() => _collect switch
    {
        Collect.Gate => "Gate mode ON",
        Collect.Edge => "Gate Edge mode ON",
        Collect.Timer => "Timer Gate mode ON",
        _ => "Gate mode OFF",
    };

    /// <summary>全データの消去。実機は数十秒かかり、その間は通信できない。</summary>
    private void ClearData()
    {
        Array.Clear(_data);
        _dataNo = 0;
        _busyUntil = Stopwatch.GetTimestamp() + (long)(_cfg.ClearTime * Stopwatch.Frequency);
    }

    /// <summary>
    /// from から to 番号までのデータ。1 行が 1 件で、最後の行は "EOF"。
    /// channels は出力するカウンタの番号。hex はカウンタ 8 桁・タイマ 10 桁の 16 進。
    /// </summary>
    private string Download(int from, int to, IReadOnlyList<int> channels, bool timer, bool hex)
    {
        var sb = new StringBuilder();
        for (int no = from; no <= to && no < MaxData; no++)
        {
            var row = _data[no];
            var values = new List<string>();
            foreach (int ch in channels) values.Add(Format(row?[ch] ?? 0, hex ? 8 : 5, hex));
            if (timer) values.Add(Format(row?[_n] ?? 0, hex ? 10 : 5, hex));
            sb.Append(string.Join(", ", values)).Append("\r\n");
        }
        return sb.Append("EOF").ToString();
    }

    private static string Format(long v, int digits, bool hex) => hex
        // 差分モードの負の値は、下位の桁を 2 の補数で出す
        ? ((ulong)v & ((1UL << (4 * digits)) - 1)).ToString("X" + digits, CultureInfo.InvariantCulture)
        : v.ToString("D" + digits, CultureInfo.InvariantCulture);
}

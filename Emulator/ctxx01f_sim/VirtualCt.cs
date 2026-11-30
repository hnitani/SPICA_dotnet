using System.Diagnostics;

namespace Ctxx01fSim;

/// <summary>
/// 仮想の CT08-01F 〜 CT64-01F 本体。装置コマンドを 1 つ受けて応答を返す。通信は SimServer。
/// コマンドの書式と応答は (N,D)CT08-64-01F 取扱説明書による。
/// 動作中は、各カウンタが指定の速度で増え、タイマが経過時間 (us) を数える。
/// このファイルは状態と計数。データ収集は VirtualCt.Gate.cs、コマンドは VirtualCt.Commands.cs。
/// 状態はメモリだけに持つ。スレッドセーフではない (SimServer の 1 本のスレッドから使う)。
/// </summary>
internal sealed partial class VirtualCt
{
    private const int PresetChannel = 7;
    private const double CounterModulus = 4294967296.0;          // 32 ビット
    private const double TimerModulus = 1099511627776.0;         // 40 ビット

    private readonly SimConfig _cfg;
    private readonly int _n;                       // チャネル数
    private readonly double[] _rate;
    private readonly double[] _count;              // 現在のカウント値 (小数部は次の計数へ持ち越す)
    private readonly bool[] _overflow;
    private double _timer;                         // us
    private bool _timerOverflow;

    private bool _running;
    private char _stopMode = 'N';                  // T: タイマ停止 C: カウンタ停止 N: 停止しない
    private long _counterPreset = 1_000_000;       // cts
    private long _timerPreset = 1_000_000;         // us
    private bool _gateInput = true;
    private long _lastTick = Stopwatch.GetTimestamp();
    private long _busyUntil;                       // CLGSAL の間は応答しない

    public VirtualCt(SimConfig cfg)
    {
        _cfg = cfg;
        _n = cfg.ChannelCount;
        _rate = new double[_n];
        _count = new double[_n];
        _overflow = new bool[_n];
        for (int i = 0; i < _n; i++)
        {
            var c = cfg.Channel(i);
            _rate[i] = c.Rate;
            _count[i] = c.InitialCount;
        }
        _data = new long[MaxData][];
    }

    /// <summary>応答できない状態 (全データのクリア中)。</summary>
    public bool Busy => Stopwatch.GetTimestamp() < _busyUntil;

    /// <summary>経過時間を計数とデータ収集に反映する。</summary>
    public void Update()
    {
        long now = Stopwatch.GetTimestamp();
        double us = Stopwatch.GetElapsedTime(_lastTick, now).TotalMicroseconds;
        _lastTick = now;
        if (!_running) return;
        if (_collect != Collect.Off) UpdateCollection(us);
        else Count(us);
    }

    /// <summary>us の間だけ数える。停止の条件に達したら、そこで止まる。</summary>
    private void Count(double us)
    {
        if (_stopMode == 'T' && _timer + us >= _timerPreset)
        {
            us = Math.Max(0, _timerPreset - _timer);
            _running = false;
        }
        else if (_stopMode == 'C' && _rate[PresetChannel] > 0
                 && _count[PresetChannel] + _rate[PresetChannel] * us / 1e6 >= _counterPreset)
        {
            us = Math.Max(0, _counterPreset - _count[PresetChannel]) / _rate[PresetChannel] * 1e6;
            _running = false;
        }
        Advance(us);
    }

    private void Advance(double us)
    {
        for (int i = 0; i < _n; i++)
        {
            _count[i] += _rate[i] * us / 1e6;
            if (_count[i] < CounterModulus) continue;
            _count[i] %= CounterModulus;
            _overflow[i] = true;
        }
        _timer += us;
        if (_timer >= TimerModulus)
        {
            _timer %= TimerModulus;
            _timerOverflow = true;
        }
    }

    private long Value(int ch) => (long)(_count[ch] + 1e-6);

    private long TimerValue => (long)(_timer + 1e-6);

    /// <summary>停止の条件に達している間は、スタートできない。</summary>
    private bool Expired() =>
        _stopMode == 'T' && TimerValue >= _timerPreset || _stopMode == 'C' && Value(PresetChannel) >= _counterPreset;

    private void Start()
    {
        if (!_running && !Expired()) _running = true;
    }

    private void Stop()
    {
        _running = false;
        _collect = Collect.Off;
    }

    private void Clear(int ch)
    {
        _count[ch] = 0;
        _overflow[ch] = false;
    }

    private void ClearTimer()
    {
        _timer = 0;
        _timerOverflow = false;
    }

    private void ClearAll()
    {
        for (int i = 0; i < _n; i++) Clear(i);
        ClearTimer();
    }
}

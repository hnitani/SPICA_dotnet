using System.Diagnostics;
using System.Globalization;

namespace Pm16c04Sim;

/// <summary>
/// 仮想の PM16C-04 シリーズ本体。装置コマンドを 1 つ受けて応答を返し、停止の通知 (STOPx) をためる。通信は SimServer。
/// コマンドの書式と応答は PM16C-04XD(L) 取扱説明書 (リモートモード操作編) による。移動は一定速度 (加減速なし)。
/// 16 チャネルのうち、コントローラ A-D に割り当てた 4 チャネルだけが同時に動ける。
/// 状態はメモリだけに持つ。スレッドセーフではない (SimServer の 1 本のスレッドから使う)。
/// </summary>
internal sealed partial class VirtualPm16c04
{
    private const int Channels = 16;
    private const long PosLimit32 = 2147483647;
    private const long PosLimit24 = 8388607;
    private const int MaxSpeed = 5_000_000;

    private enum StopCause { None, Slow, Fast, Limit }

    /// <summary>1 チャネル分の状態。移動中の位置は経過時間から計算する。</summary>
    private sealed class Motor
    {
        public long Position;          // 停止中の位置
        public bool Moving;            // パルス出力中
        public bool Held;              // PAUSE ON 中で出力を待っている
        public long From, Target;
        public double Duration;        // 移動にかかる秒数
        public double Speed;           // 移動中の速度 (pps)
        public long StartTick;         // Stopwatch のタイムスタンプ
        public bool StopsOnLimit;      // Target がリミットで切られた
        public bool HomeSearch;        // 到達したら原点検出済みにする
        public StopCause Cause;
        public object? Srq;            // 停止したら STOPx を送る接続 (指定が無ければ null)
        public bool RsSrq, GpibSrq;    // RS232C / GP-IB の SRQ 指定 (保持するだけ)

        public long CwLimit, CcwLimit, Home;   // 仮想センサの位置
        public int SpeedL, SpeedM, SpeedH;
        public char SpeedSel = 'H';
        public int Backlash;
        public string Hold = "ON";             // ON = ホールドオフ信号なし
        public int HoldTime = 80;              // HOLDTM (ms)
        public string Setup = "1010";          // SETMT
        public string LsSetup = "01110000";    // SETLS
        public int LsByte;                     // S4xD / S5xD (旧コマンドの LS 設定)
        public string HpMode = "0000";         // SETHP
        public string StopMode = "00";         // STOPMD
        public long DigitalCw, DigitalCcw;
        public long? HomeData;                 // 原点位置 (未検出なら null)
        public int HomeOffset = 100;
        public int RateCode = 13;
        public int JogPulse = 1;
        public long LocalAbs, LocalRel, LocalPreset;   // ローカル操作用の値
        public bool LocalActive, LocalBacklash;
        public string Comment = "";
        public string TimingMode = "5";
        public long TimingStart = 1000, TimingEnd = 10000, TimingInterval = 200;
        public bool TimingReady, AcsReady;
        public readonly Dictionary<int, string> Acs = new();

        public bool Busy => Moving || Held;
    }

    private readonly Motor[] _m = new Motor[Channels];
    private readonly int[] _pos = [0, 1, 2, 3];      // コントローラ A-D に割り当てたチャネル
    private readonly string _version;
    private readonly string _hardwareVersion;
    private readonly bool _isX;                      // PM16C-04X 系 (拡張コマンドあり)
    private readonly long _posLimit;
    private bool _remote = true;
    private bool _pause;
    private readonly List<(Motor motor, Action start)> _held = new();   // PAUSE ON 中に受けた移動

    private object _source = new();                             // 処理中のコマンドを送ってきた接続
    private readonly List<(object to, string line)> _notices = new();

    public VirtualPm16c04(SimConfig cfg)
    {
        _version = cfg.Version;
        _hardwareVersion = cfg.HardwareVersion;
        _isX = cfg.Version.Contains("PM16C-04X", StringComparison.Ordinal);
        _posLimit = _isX ? PosLimit32 : PosLimit24;
        for (int i = 0; i < Channels; i++)
        {
            var c = cfg.Channel(i);
            _m[i] = new Motor
            {
                Position = Math.Clamp(c.InitialPosition, -_posLimit, _posLimit),
                CwLimit = c.CwLimit,
                CcwLimit = c.CcwLimit,
                Home = c.HomePosition,
                DigitalCw = 1_000_000,
                DigitalCcw = -1_000_000,
                SpeedL = c.LowSpeed,
                SpeedM = c.MiddleSpeed,
                SpeedH = c.HighSpeed,
            };
        }
    }

    /// <summary>コマンドを 1 つ実行する。応答が無ければ null。source はコマンドを送ってきた接続。</summary>
    public string? Handle(string cmd, object source)
    {
        _source = source;
        return Execute(cmd);
    }

    /// <summary>目標に達した移動を終わらせ、たまった通知 (送り先と内容) を取り出す。</summary>
    public (object to, string line)[] Poll()
    {
        Update();
        if (_notices.Count == 0) return [];
        var n = _notices.ToArray();
        _notices.Clear();
        return n;
    }

    // ------------------------------------------------------------------
    // コントローラ A-D の割り当て
    // ------------------------------------------------------------------
    private Motor At(int position) => _m[_pos[position]];

    /// <summary>
    /// コントローラ position にチャネル ch を割り当てる。動作中なら何もしない。
    /// ch が別の停止中のコントローラにあれば入れ替える。
    /// </summary>
    private bool Select(int position, int ch)
    {
        if (_pos[position] == ch) return true;
        if (At(position).Busy || _m[ch].Busy) return false;
        int other = Array.IndexOf(_pos, ch);
        if (other >= 0) _pos[other] = _pos[position];
        _pos[position] = ch;
        return true;
    }

    /// <summary>ch を動かせるコントローラを用意する。割り当てが無ければ、停止中の先頭のコントローラに割り当てる。</summary>
    private bool Assign(int ch)
    {
        if (Array.IndexOf(_pos, ch) >= 0) return true;
        for (int i = 0; i < 4; i++)
            if (!At(i).Busy) return Select(i, ch);
        return false;                                  // 4 台が動作中
    }

    // ------------------------------------------------------------------
    // 移動
    // ------------------------------------------------------------------
    private static long Current(Motor m)
    {
        if (!m.Moving) return m.Position;
        double t = Stopwatch.GetElapsedTime(m.StartTick).TotalSeconds;
        return t >= m.Duration ? m.Target : m.From + (long)((m.Target - m.From) * (t / m.Duration));
    }

    private void Update()
    {
        for (int i = 0; i < Channels; i++)
        {
            var m = _m[i];
            if (!m.Moving || Stopwatch.GetElapsedTime(m.StartTick).TotalSeconds < m.Duration) continue;
            m.Cause = m.StopsOnLimit ? StopCause.Limit : StopCause.None;
            if (m.HomeSearch && m.Target == m.Home)
            {
                m.HomeData = m.Home;
                m.HpMode = $"01{(m.Target >= m.From ? '0' : '1')}{m.HpMode[3]}";
            }
            Finish(m, m.Target);
            Notify(i);
        }
    }

    private static void Finish(Motor m, long position)
    {
        m.Position = position;
        m.Moving = false;
        m.HomeSearch = false;
    }

    private void Notify(int ch)
    {
        if (_m[ch].Srq is not { } to) return;
        _m[ch].Srq = null;                       // 1 回送ると解除される
        _notices.Add((to, $"STOP{ch:X}"));
    }

    private void Halt(int ch, StopCause cause)
    {
        var m = _m[ch];
        if (m.Held)                              // 保留中の移動は取り消す
        {
            m.Held = false;
            _held.RemoveAll(h => h.motor == m);
        }
        else if (m.Moving) Finish(m, Current(m));
        else return;
        m.Cause = cause;
        Notify(ch);
    }

    private void HaltAll(StopCause cause)
    {
        for (int i = 0; i < Channels; i++) Halt(i, cause);
    }

    /// <summary>移動を始める。動作中、ドライブ無効、空きコントローラが無いときは無視する。</summary>
    private void Move(int ch, long target, bool homeSearch = false)
    {
        var m = _m[ch];
        if (m.Busy || m.Setup[0] == '0' || !Assign(ch)) return;
        Start(m, () => Begin(m, target, homeSearch));
    }

    /// <summary>すぐに、または PAUSE OFF のときに begin を実行する。</summary>
    private void Start(Motor m, Action begin)
    {
        m.AcsReady = false;                       // 動作を始めると解除される
        if (!_pause)
        {
            begin();
            return;
        }
        m.Held = true;
        _held.Add((m, begin));
    }

    private void SetPause(bool on)
    {
        _pause = on;
        if (on) return;
        foreach (var (motor, start) in _held)
        {
            motor.Held = false;
            start();
        }
        _held.Clear();
    }

    private void Begin(Motor m, long target, bool homeSearch)
    {
        long from = m.Position;
        long goal = Math.Clamp(target, -_posLimit, _posLimit);
        bool cw = goal >= from;
        bool limited = false;

        // 有効なリミットの手前で止める (すでにリミット上なら動かない)
        if (cw && m.LsSetup[3] == '1' && goal > m.CwLimit) { goal = Math.Max(from, m.CwLimit); limited = true; }
        if (!cw && m.LsSetup[2] == '1' && goal < m.CcwLimit) { goal = Math.Min(from, m.CcwLimit); limited = true; }
        if (m.LsSetup[0] == '1')
        {
            if (cw && goal > m.DigitalCw) { goal = Math.Max(from, m.DigitalCw); limited = true; }
            if (!cw && goal < m.DigitalCcw) { goal = Math.Min(from, m.DigitalCcw); limited = true; }
        }

        m.From = from;
        m.Target = goal;
        m.Speed = SelectedSpeed(m);
        m.Duration = Math.Abs(goal - from) / m.Speed;
        m.StartTick = Stopwatch.GetTimestamp();
        m.StopsOnLimit = limited;
        m.HomeSearch = homeSearch;
        m.Cause = StopCause.None;
        m.Moving = true;
    }

    private static int SelectedSpeed(Motor m) => m.SpeedSel switch { 'L' => m.SpeedL, 'M' => m.SpeedM, _ => m.SpeedH };

    /// <summary>移動中の速度を変える。現在位置から新しい速度で移動し直す。</summary>
    private static void ChangeSpeed(Motor m, long speed)
    {
        if (!m.Moving) return;
        long now = Current(m);
        double rest = m.Duration - Stopwatch.GetElapsedTime(m.StartTick).TotalSeconds;
        m.Duration = Math.Max(0, rest) * m.Speed / speed;
        m.From = now;
        m.StartTick = Stopwatch.GetTimestamp();
        m.Speed = speed;
    }

    private void Jog(int ch, int sign) => Move(ch, _m[ch].Position + sign);

    private void Scan(int ch, int sign) => Move(ch, sign * _posLimit);

    /// <summary>進行方向に原点センサがあればそこで、無ければリミットで止まる。</summary>
    private void ScanToHome(int ch, int sign)
    {
        var m = _m[ch];
        if ((m.Home - m.Position) * sign > 0) Move(ch, m.Home, homeSearch: true);
        else Scan(ch, sign);
    }

    private void FindHome(int ch) => Move(ch, _m[ch].Home, homeSearch: true);

    private void ReturnHome(int ch)
    {
        if (_m[ch].HomeData != null) FindHome(ch);
    }

    // ------------------------------------------------------------------
    // 状態の表現
    // ------------------------------------------------------------------
    /// <summary>符号付きの 10 進数。digits 桁に満たなければ 0 で埋める。</summary>
    private static string Signed(long v, int digits = 7) =>
        (v < 0 ? "-" : "+") + Math.Abs(v).ToString("D" + digits, CultureInfo.InvariantCulture);

    private static string Digits(long v, int digits) => v.ToString("D" + digits, CultureInfo.InvariantCulture);

    private static char Direction(Motor m) => !m.Moving ? 'S' : m.Target >= m.From ? 'P' : 'N';

    /// <summary>b3: ホールドオフ b2: HPLS b1: CCWLS b0: CWLS</summary>
    private static int LimitBits(Motor m, bool hard = true, bool soft = true)
    {
        long p = Current(m);
        int v = 0;
        if (hard)
        {
            if (p == m.Home) v |= 4;
            if (p <= m.CcwLimit) v |= 2;
            if (p >= m.CwLimit) v |= 1;
        }
        if (soft && m.LsSetup[0] == '1')
        {
            if (p <= m.DigitalCcw) v |= 2;
            if (p >= m.DigitalCw) v |= 1;
        }
        if (hard && m.Hold == "OFF") v |= 8;
        return v;
    }

    /// <summary>b7: 急停止 b6: 減速停止 b5: リミット停止 b1: パルス出力中 b0: BUSY</summary>
    private static int MotorBits(Motor m)
    {
        if (m.Moving) return 0x03;
        if (m.Held) return 0x01;
        return m.Cause switch { StopCause.Fast => 0x80, StopCause.Slow => 0x40, StopCause.Limit => 0x20, _ => 0 };
    }

    private char RemoteFlag => _remote ? 'R' : 'L';

    private string Selected => string.Concat(_pos.Select(p => p.ToString("X")));

    /// <summary>STS? の応答。</summary>
    private string Status()
    {
        var shown = _pos.Select(p => _m[p]).ToArray();
        return $"{RemoteFlag}{Selected}/{string.Concat(shown.Select(Direction))}/"
               + $"{string.Concat(shown.Select(m => LimitBits(m).ToString("X")))}/"
               + $"{string.Concat(shown.Select(m => MotorBits(m).ToString("X2")))}/"
               + string.Join("/", shown.Select(m => Signed(Current(m))));
    }

    /// <summary>STSx? の応答。割り当ての無いチャネルは LS と MCC の状態が "-"。</summary>
    private string ChannelStatus(int ch)
    {
        var m = _m[ch];
        bool shown = Array.IndexOf(_pos, ch) >= 0;
        string ls = shown ? LimitBits(m).ToString("X") : "-";
        string mcc = shown ? MotorBits(m).ToString("X2") : "--";
        return $"{RemoteFlag}{ch:X}{Direction(m)}{ls}{mcc}{Signed(Current(m))}";
    }
}

using System.Diagnostics;
using System.Globalization;

namespace Pm16c16Sim;

/// <summary>
/// 仮想の PM16C-16 本体。装置コマンドを 1 つ受けて応答を返し、停止の通知 (STOPx) をためる。通信は SimServer。
/// コマンドの書式と応答は PM16C-16A 取扱説明書による。移動は一定速度 (加減速なし)。
/// 状態はメモリだけに持つ。スレッドセーフではない (SimServer の 1 本のスレッドから使う)。
/// </summary>
internal sealed partial class VirtualPm16c16
{
    private const int Channels = 16;
    private const long PosLimit = 2147483647;
    private const int MaxSpeed = 10_000_000;

    private enum StopCause { None, Slow, Fast, Limit }

    /// <summary>1 チャネル分の状態。移動中の位置は経過時間から計算する。</summary>
    private sealed class Motor
    {
        public long Position;          // 停止中の位置
        public bool Moving;
        public long From, Target;
        public double Speed;           // 移動中の速度 (pps)
        public long StartTick;         // Stopwatch のタイムスタンプ
        public bool StopsOnLimit;      // Target がリミットで切られた
        public bool HomeSearch;        // 到達したら原点検出済みにする
        public StopCause Cause;
        public object? Srq;            // 停止したら STOPx を送る接続 (指定が無ければ null)

        public long CwLimit, CcwLimit, Home;   // 仮想センサの位置
        public int SpeedL, SpeedM, SpeedH;
        public char SpeedSel = 'H';
        public int Backlash = 100;
        public string Hold = "ON";             // ON = ホールドオフ信号なし
        public string Setup = "1011";          // SETMT
        public string LsSetup = "01110000";    // SETLS
        public string HpMode = "0000";         // SETHP
        public string StopMode = "00";         // STOPMD
        public long DigitalCw = 1_000_000, DigitalCcw = -1_000_000;
        public long? HomeData;                 // 原点位置 (未検出なら null)
        public int HomeOffset = 100;
        public int RateCode = 13;
        public int JogPulse = 1;
        public string TimingMode = "0";
        public long TimingStart, TimingEnd;
        public long TimingInterval = 200;
        public bool TimingReady, AcsReady;
        public readonly Dictionary<int, string> Acs = new();
    }

    private readonly Motor[] _m = new Motor[Channels];
    private readonly string _version;
    private bool _remote = true;
    private bool _pause;
    private readonly List<Action> _held = new();   // PAUSE ON 中に受けた移動
    private bool _allRep;
    private bool _timingFixed;
    private string _display = "0123";
    private string _timingChannels = "0123";

    private object _source = new();                             // 処理中のコマンドを送ってきた接続
    private readonly List<(object to, string line)> _notices = new();

    public VirtualPm16c16(SimConfig cfg)
    {
        _version = cfg.Version;
        for (int i = 0; i < Channels; i++)
        {
            var c = cfg.Channel(i);
            _m[i] = new Motor
            {
                Position = c.InitialPosition,
                CwLimit = c.CwLimit,
                CcwLimit = c.CcwLimit,
                Home = c.HomePosition,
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
    // 移動
    // ------------------------------------------------------------------
    private static long Current(Motor m)
    {
        if (!m.Moving) return m.Position;
        double done = Stopwatch.GetElapsedTime(m.StartTick).TotalSeconds * m.Speed;
        long dist = m.Target - m.From;
        return done >= Math.Abs(dist) ? m.Target : m.From + Math.Sign(dist) * (long)done;
    }

    private void Update()
    {
        for (int i = 0; i < Channels; i++)
        {
            var m = _m[i];
            if (!m.Moving || Current(m) != m.Target) continue;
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
        if (!m.Moving) return;
        m.Cause = cause;
        Finish(m, Current(m));
        Notify(ch);
    }

    private bool Move(int ch, long target, bool homeSearch = false)
    {
        var m = _m[ch];
        if (m.Moving || m.Setup[0] == '0') return false;
        if (_pause)
        {
            _held.Add(() => Begin(m, target, homeSearch));
            return true;
        }
        Begin(m, target, homeSearch);
        return true;
    }

    private static void Begin(Motor m, long target, bool homeSearch)
    {
        long from = m.Position;
        long goal = Math.Clamp(target, -PosLimit, PosLimit);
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
        m.Speed = m.SpeedSel switch { 'L' => m.SpeedL, 'M' => m.SpeedM, _ => m.SpeedH };
        m.StartTick = Stopwatch.GetTimestamp();
        m.StopsOnLimit = limited;
        m.HomeSearch = homeSearch;
        m.Cause = StopCause.None;
        m.Moving = true;
    }

    // ------------------------------------------------------------------
    // 状態の表現
    // ------------------------------------------------------------------
    private static string Pos(long v, int digits = 10) =>
        (v < 0 ? "-" : "+") + Math.Abs(v).ToString("D" + digits, CultureInfo.InvariantCulture);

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
        if (m.Hold == "OFF") v |= 8;
        return v;
    }

    /// <summary>b7: 急停止 b6: 減速停止 b5: リミット停止 b1: パルス出力中 b0: BUSY</summary>
    private static int MotorBits(Motor m)
    {
        if (m.Moving) return 0x03;
        return m.Cause switch { StopCause.Fast => 0x80, StopCause.Slow => 0x40, StopCause.Limit => 0x20, _ => 0 };
    }

    private char RemoteFlag => _remote ? 'R' : 'L';

    private string Status(int ch)
    {
        var m = _m[ch];
        return $"{RemoteFlag}{ch:X}{Direction(m)}{LimitBits(m):X}{MotorBits(m):X2}{Pos(Current(m))}";
    }

    private string DisplayStatus()
    {
        var shown = _display.Select(c => _m[Convert.ToInt32(c.ToString(), 16)]).ToArray();
        return $"{RemoteFlag}{_display}/{string.Concat(shown.Select(Direction))}/"
               + $"{string.Concat(shown.Select(m => LimitBits(m).ToString("X")))}/"
               + $"{string.Concat(shown.Select(m => MotorBits(m).ToString("X2")))}/"
               + string.Join("/", shown.Select(m => Pos(Current(m))));
    }
}

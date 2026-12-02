using Lib_STARS;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Nd261Client;

/// <summary>
/// 旧 nd261 (Perl) の C# 移植。HEIDENHAIN ND261 エンコーダ表示器を NPort(TCP) 経由で読み、STARS ノード &lt;ノード名&gt; として公開する。
/// </summary>
internal sealed class Nd261App : IDisposable
{
    // 装置へ送る「値を送れ」の 1 バイト (STX)
    private const string ReadRequest = "\x02";
    // 応答の例: "  +  12.3456 mm": 符号と数値 (空白区切り) の後に空白が続く
    private static readonly Regex ValueRe = new(@"^\s*([+\-])\s*(\S+)\s", RegexOptions.Compiled);

    private readonly string _nodeName;
    private readonly Nd261Config _cfg;
    private readonly bool _debug;
    private string _error = "";

    private TcpSerialClient? _enc;
    private StarsClient? _tak;
    private readonly AutoResetEvent _signal = new(false);
    private volatile bool _stop;

    public Nd261App(string nodeName, Nd261Config cfg, bool debug)
    {
        _nodeName = nodeName;
        _cfg = cfg;
        _debug = debug;
    }

    public void RequestStop() { _stop = true; _signal.Set(); }

    private static string Now() => $"[{DateTime.Now:yyyy/MM/dd HH:mm:ss.fff}] ";

    // ------------------------------------------------------------------
    // 起動・メインループ
    // ------------------------------------------------------------------
    public int Run()
    {
        _enc = TcpSerialClient.Open(_cfg.DeviceIpAddr, _cfg.DevicePort);
        if (_enc == null) throw new Nd261Exception("Could not connect Encoder");
        _enc.RcvTimeout = _cfg.DeviceTimeout;

        if (_debug) Console.WriteLine($"### Connecting to {_cfg.Server} as {_nodeName}.###");
        _tak = StarsClient.Connect(_nodeName, _cfg.Server, _cfg.StarsPort, _cfg.KeyFile, _signal);
        if (_tak == null) throw new Nd261Exception("Could not connect Stars server");

        while (!_stop)
        {
            _signal.WaitOne(10);

            bool alive = _tak.Pump((from, to, mess) =>
            {
                try { Handler(from, to, mess); }
                catch (Exception ex) { Console.Error.WriteLine($"{Now()}handler error: {ex}"); }
            });
            if (!alive)
            {
                Console.Error.WriteLine("STARS connection closed.");
                return 1;
            }
            if (_enc.IsClosed)
            {
                Console.Error.WriteLine("Device connection closed.");
                return 1;
            }
        }
        return 0;
    }

    // ------------------------------------------------------------------
    // STARS からのコマンド
    // ------------------------------------------------------------------
    private void Send(string s)
    {
        _tak!.Send(s);
        if (_debug) Console.WriteLine($"STARS SND: {s}");
    }

    private static readonly Dictionary<string, string> CommandNames = new[]
    {
        "hello", "help", "getversion", "GetValue",
    }.ToDictionary(c => c, StringComparer.OrdinalIgnoreCase);

    /// <summary>先頭のコマンド名を正規の綴り (GetValue など) にそろえる。未知の語はそのまま。</summary>
    private static string CanonCommand(string mess)
    {
        int sp = mess.IndexOfAny(new[] { ' ', '\t' });
        string head = sp < 0 ? mess : mess[..sp];
        return CommandNames.TryGetValue(head, out var canon) ? canon + (sp < 0 ? "" : mess[sp..]) : mess;
    }

    private void Handler(string from, string to, string origMess)
    {
        // コマンド名は大文字小文字を区別しない。返答には受け取った文字列をそのまま使う
        string mess = CanonCommand(origMess);
        if (_debug) Console.WriteLine($"STARS RCV: {from}>{to} {origMess}");

        if (to != _nodeName)
        {
            Send($"{_nodeName}>{from} @{origMess} Er: {to} is down.");
            return;
        }

        string? rt;
        _error = "";
        if (mess == "hello") rt = "nice to meet you.";
        else if (mess == "help") rt = "help hello getversion GetValue";
        else if (mess == "getversion") rt = Program.Version;
        else if (mess == "GetValue") rt = GetValue();
        else if (mess.StartsWith('_') || mess.StartsWith('@')) return;
        else { _error = "Bad command or parameter."; rt = null; }

        if (string.IsNullOrEmpty(rt) && _error.Length == 0) _error = "Bad command or parameter.";
        if (string.IsNullOrEmpty(rt)) Send($"{to}>{from} @{origMess} Er: {_error}");
        else Send($"{to}>{from} @{origMess} {rt}");
    }

    // ------------------------------------------------------------------
    // 装置とのやり取り
    // ------------------------------------------------------------------
    /// <summary>装置から値を AverageCount 回読んで平均し、DigitNum 桁で返す。失敗なら null。</summary>
    private string? GetValue()
    {
        double total = 0;
        for (int i = 0; i < _cfg.AverageCount; i++)
        {
            _enc!.Drain();      // 前回タイムアウト後に遅れて届いた応答を捨てる (応答の取り違え防止)
            if (_debug) Console.Write("WT: (STX)\nRD: ");
            _enc.Out(ReadRequest);
            string rt = _enc.ReadLine();
            if (rt.Length == 0)
            {
                if (_debug) Console.WriteLine("Device error.");
                _error = "Device error.";
                return null;
            }
            if (_debug) Console.WriteLine(rt);

            var m = ValueRe.Match(rt);
            if (!m.Success
                || !double.TryParse(m.Groups[1].Value + m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                || !double.IsFinite(v))
            {
                if (_debug) Console.WriteLine($"Device returned bad format.: {rt}");
                _error = "Device returned bad format.";
                return null;
            }
            if (_cfg.Invert) v = -v;
            if (_debug) Console.WriteLine($"{_nodeName} Value[{i}]=>{v.ToString(CultureInfo.InvariantCulture)}");
            total += v;
        }
        double avg = total / _cfg.AverageCount;
        if (_debug) Console.WriteLine($"{_nodeName} AveragedValue {total.ToString(CultureInfo.InvariantCulture)}/{_cfg.AverageCount}={avg.ToString(CultureInfo.InvariantCulture)}");
        return avg.ToString("F" + _cfg.DigitNum, CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        _tak?.Dispose();
        _enc?.Dispose();
    }
}

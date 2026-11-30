using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Lib_STARS;

/// <summary>
/// シリアル→TCP変換器 (NPort など) 越しに機器と通信する TCP クライアント (旧 nportserv.pm / nportsvr.pl / nportserv.py などの移植)。
/// タイムアウトの単位は秒。
/// </summary>
public sealed class TcpSerialClient : IDisposable
{
    /// <summary>1 回の受信待ちの上限 (秒)。nportserv.pm の RCVTIMEOUT は 3。</summary>
    public double RcvTimeout { get; set; } = 3;

    private static readonly Regex LineRx = new(@"([^\r\n]*)\r*\n", RegexOptions.Compiled);

    private readonly TcpClient _tcp;
    private readonly NetworkStream _ns;
    private readonly byte[] _rx = new byte[4096];
    private readonly StringBuilder _pending = new();   // 呼び出しをまたいで保持する受信データ

    /// <summary>相手が切断した/通信エラーになった。</summary>
    public bool IsClosed { get; private set; }

    /// <summary>
    /// 直近の失敗理由。読み取り (In / ReadLine / ReadNextLine / ReadLineWithin / ReadUntil) は呼ぶたびに更新し、成功なら ""、失敗なら
    /// "Timeout" / "Connection closed from remote" / "Recv error.[例外名]"。Out は失敗したとき例外名を入れる。
    /// </summary>
    public string LastError { get; private set; } = "";

    /// <summary>送受信の文字コード。</summary>
    public Encoding TextEncoding { get; set; } = Encoding.Latin1;

    private TcpSerialClient(TcpClient tcp)
    {
        _tcp = tcp;
        _ns = tcp.GetStream();
    }

    /// <summary>接続する。失敗なら null。</summary>
    public static TcpSerialClient? Open(string host, int port) => Open(host, port, 10000, out _);

    /// <summary>接続する。失敗なら null で、error に "Timeout" か例外名が入る。</summary>
    public static TcpSerialClient? Open(string host, int port, int connectTimeoutMs, out string error)
    {
        error = "";
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            if (!tcp.ConnectAsync(host, port).Wait(connectTimeoutMs))
            {
                tcp.Dispose();
                error = "Timeout";
                return null;
            }
            return new TcpSerialClient(tcp);
        }
        catch (Exception ex)
        {
            tcp.Dispose();
            error = (ex.InnerException ?? ex).GetType().Name;
            return null;
        }
    }

    /// <summary>受信バッファに残っている古いデータ(遅れて届いた応答など)を読み捨てる。</summary>
    public void Drain()
    {
        _pending.Clear();
        try
        {
            while (!IsClosed && _tcp.Available > 0)
            {
                if (_ns.Read(_rx, 0, _rx.Length) == 0) { IsClosed = true; return; }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            IsClosed = true;
        }
    }

    /// <summary>そのまま送る。送れなければ false。</summary>
    public bool Out(string s)
    {
        if (IsClosed) return false;
        try
        {
            var b = TextEncoding.GetBytes(s);
            _ns.Write(b, 0, b.Length);
            _ns.Flush();
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            IsClosed = true;
            LastError = ex.GetType().Name;
            return false;
        }
    }

    /// <summary>受信できるデータがあるか、相手が切断している (装置からの自発的なデータ検出用)。待たない。</summary>
    public bool Readable()
    {
        try { return _tcp.Client.Poll(0, SelectMode.SelectRead); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { return false; }
    }

    /// <summary>
    /// 1 行 (LF 終端、CR は読み捨て) 読む。読み込んだ分のうち最初の 1 行だけ返し、残りは捨てる (nportsvr.pl)。
    /// 1 回の待ちが timeoutSec を超える(または切断)と "" を返し、理由は LastError に入る。
    /// </summary>
    public string ReadLine(double timeoutSec = 0) =>
        Receive(timeoutSec, s =>
        {
            var m = LineRx.Match(s);
            return m.Success ? m.Groups[1].Value : null;
        });

    /// <summary>
    /// delimiter で終わるまで読み、delimiter を除いて返す。
    /// 1 回の待ちが timeoutSec を超える(または切断)と "" を返す。
    /// </summary>
    public string In(string delimiter, double timeoutSec = 0) =>
        Receive(timeoutSec, s => s.EndsWith(delimiter, StringComparison.Ordinal) ? s[..^delimiter.Length] : null);

    /// <summary>
    /// CR LF で区切った次の 1 行を返す (nportserv.py)。残りは次の呼び出しまで保持し、空行は読み飛ばす。
    /// タイムアウトなら ""、切断・受信エラーなら null。timeoutSec が負なら RcvTimeout、0 なら待たない。
    /// </summary>
    public string? ReadNextLine(double timeoutSec = -1)
    {
        LastError = "";
        if (timeoutSec < 0) timeoutSec = RcvTimeout;
        while (true)
        {
            if (PopLine() is { } line) return line;
            if (IsClosed) { LastError = "Connection closed from remote"; return null; }
            if (!Fill(_pending, timeoutSec)) return IsClosed ? null : "";
        }
    }

    /// <summary>
    /// CR LF までの 1 行を、全体で timeoutSec 以内に読む。受信済みの残りは捨てる (nctx の nportserv.pm)。
    /// 時間内に行がそろわなければ "" で、途中まで受信した分は次の呼び出しへ持ち越す。
    /// </summary>
    public string ReadLineWithin(double timeoutSec = 0)
    {
        LastError = "";
        if (timeoutSec <= 0) timeoutSec = RcvTimeout;
        long end = Environment.TickCount64 + (long)(timeoutSec * 1000);
        while (true)
        {
            string s = _pending.ToString();
            int idx = s.IndexOf("\r\n", StringComparison.Ordinal);
            if (idx >= 0)
            {
                _pending.Clear();
                return s[..idx];
            }
            double left = (end - Environment.TickCount64) / 1000.0;
            if (IsClosed) { LastError = "Connection closed from remote"; return ""; }
            if (left <= 0) { LastError = "Timeout"; return ""; }
            if (!Fill(_pending, left)) return "";
        }
    }

    /// <summary>
    /// pattern (正規表現) が現れるまで受信し、受信した文字列をそのまま返す。
    /// 最初の待ちは timeoutSec、以降は 0.01 秒で、待ちが切れたらそこまでの分を返す。
    /// </summary>
    public string ReadUntil(string pattern, double timeoutSec = 0)
    {
        LastError = "";
        if (timeoutSec <= 0) timeoutSec = RcvTimeout;
        var acc = new StringBuilder();
        while (true)
        {
            if (_pending.Length == 0)
            {
                if (IsClosed) { LastError = "Connection closed from remote"; break; }
                if (!Fill(_pending, timeoutSec)) break;
            }
            acc.Append(_pending);
            _pending.Clear();
            if (Regex.IsMatch(acc.ToString(), pattern)) break;
            timeoutSec = 0.01;
        }
        return acc.ToString();
    }

    private string? PopLine()
    {
        while (true)
        {
            string s = _pending.ToString();
            int idx = s.IndexOf("\r\n", StringComparison.Ordinal);
            if (idx < 0) return null;
            _pending.Remove(0, idx + 2);
            if (idx > 0) return s[..idx];
        }
    }

    /// <summary>extract が null 以外を返すまで受信を続ける。</summary>
    private string Receive(double timeoutSec, Func<string, string?> extract)
    {
        LastError = "";
        if (timeoutSec <= 0) timeoutSec = RcvTimeout;
        var acc = new StringBuilder();
        while (!IsClosed)
        {
            if (!Fill(acc, timeoutSec)) return "";
            if (extract(acc.ToString()) is { } result) return result;
        }
        LastError = "Connection closed from remote";
        return "";
    }

    /// <summary>1 回だけ待って受信し、into に足す。受信できなければ false (理由は LastError)。</summary>
    private bool Fill(StringBuilder into, double timeoutSec)
    {
        try
        {
            int us = (int)Math.Min(int.MaxValue, timeoutSec * 1_000_000);
            if (!_tcp.Client.Poll(us, SelectMode.SelectRead)) { LastError = "Timeout"; return false; }
            int n = _ns.Read(_rx, 0, _rx.Length);
            if (n == 0) { IsClosed = true; LastError = "Connection closed from remote"; return false; }
            into.Append(TextEncoding.GetString(_rx, 0, n));
            return true;
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            IsClosed = true;
            LastError = $"Recv error.[{ex.GetType().Name}]";
            return false;
        }
    }

    public void Dispose() => _tcp.Dispose();
}

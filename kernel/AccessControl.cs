using System.Text.RegularExpressions;
using static StarsKernel.PerlCompat;

namespace StarsKernel;

/// <summary>ホスト許可、ノード鍵、コマンド許可/拒否、再接続可否の判定(ソケットに依存しない)。</summary>
internal sealed class AccessControl
{
    private static readonly Regex FirstWordRegex = new(@"^([^ \t\n\r\f\v]+)( |$)", RegexOptions.Compiled);

    private readonly ServerConfig _config;

    public AccessControl(ServerConfig config) => _config = config;

    /// <summary>接続元が kernel.json の AllowHosts で許可されているか(空の場合は拒否)。</summary>
    public bool IsHostAllowed(string host, string ip) =>
        CheckHost("AllowHosts", _config.AllowHosts, host, ip, false);

    /// <summary>ノード別の接続元チェック(kernel.json の NodeAllowHosts。指定が無い・空なら許可)。</summary>
    public bool IsNodeHostAllowed(string node, string host, string ip)
    {
        var list = _config.NodeAllowHostsOf(node);
        return list == null || CheckHost("NodeAllowHosts." + node, list, host, ip, true);
    }

    /// <summary>
    /// &lt;node&gt;.key の、鍵番号に対応する行と一致するか。
    /// 空行(空白だけの行を含む)は鍵に数えず読み飛ばす。送られてきた鍵が空のときは常に不一致。
    /// </summary>
    public bool IsNodeKeyValid(string node, int keyNumber, string value)
    {
        string? file = FindKeyFile(node + ".key");
        var lines = file == null ? null : ReadLines(file);
        if (lines == null || value.Length == 0) return false;
        var keys = lines.Where(l => l.Trim().Length > 0).ToList();
        if (keys.Count == 0) return false;
        return keys[keyNumber % keys.Count] == value;
    }

    /// <summary>
    /// keys フォルダ内のファイルを、大文字小文字を区別せずに探す(完全一致を優先)。
    /// 大文字小文字を区別するファイルシステムでも、ノード名の表記ゆれで鍵が見つからなくならないようにする。
    /// </summary>
    private string? FindKeyFile(string fileName)
    {
        string exact = _config.KeyDir + fileName;
        if (Exists(exact)) return exact;
        try
        {
            foreach (var f in Directory.EnumerateFiles(_config.KeyDir))
                if (Path.GetFileName(f).Equals(fileName, StringComparison.OrdinalIgnoreCase)) return f;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>コマンドが拒否されるか(kernel.json の CommandDeny / CommandAllow)。buf は宛先名の後ろ。</summary>
    public bool IsCommandDenied(string from, string to, string buf)
    {
        if (_config.CmdDeny.Count > 0 && IsDeniedByDenyList(from, to, buf)) return true;
        if (_config.CmdAllow.Count > 0 && IsDeniedByAllowList(from, to, buf)) return true;
        return false;
    }

    private bool IsDeniedByDenyList(string from, string to, string buf)
    {
        var m = FirstWordRegex.Match(buf);
        if (!m.Success) return true;
        string target = $"{from}>{to} {m.Groups[1].Value}";
        foreach (var chk in _config.CmdDeny) if (IsMatch(target, chk, RegexOptions.IgnoreCase)) return true;
        return false;
    }

    private bool IsDeniedByAllowList(string from, string to, string buf)
    {
        var m = FirstWordRegex.Match(buf);
        if (!m.Success) return true;
        string target = $"{from}>{to} {m.Groups[1].Value}";
        foreach (var chk in _config.CmdAllow) if (IsMatch(target, chk, RegexOptions.IgnoreCase)) return false;
        return true;
    }

    /// <summary>同名ノードが接続中のとき、後から来た接続で置き換えてよいか。</summary>
    public bool CanReconnect(string node, string host)
    {
        var deny = _config.ReconnectableDeny;
        var allow = _config.ReconnectableAllow;
        if (deny.Count == 0 && allow.Count == 0) return false;
        if (deny.Count > 0 && deny.Any(chk => LineMatches(chk, node, host))) return false;
        if (allow.Count > 0 && !allow.Any(chk => LineMatches(chk, node, host))) return false;
        return true;
    }

    /// <summary>設定1行が「ノード名」または「ノード名 ホスト名」に一致するか(値は文字どおりに比較)。</summary>
    private static bool LineMatches(string chk, string node, string host) =>
        IsMatch(chk, $"^{Regex.Escape(node)}{Ws}+{Regex.Escape(host)}$", RegexOptions.IgnoreCase) ||
        IsMatch(chk, $"^{Regex.Escape(node)}$", RegexOptions.IgnoreCase);

    /// <summary>
    /// 許可一覧の各項目(正規表現。* は .+ に置換)と host / ip を照合する。
    /// 有効な項目が1つも無い・一覧が読めない場合は unchecked_ を返す。
    /// </summary>
    private static bool CheckHost(string source, IReadOnlyList<string>? lines, string host, string ip, bool unchecked_)
    {
        var check = new List<string> { host };
        if (host != ip) check.Add(ip);
        Logger.Debug("checkhost", ("source", source), ("host", host), ("ip", ip));

        if (lines == null) return unchecked_;

        foreach (var raw in lines)
        {
            if (raw.StartsWith('#')) continue;
            if (raw == "" || Regex.IsMatch(raw, "^" + Ws + "+$")) continue;
            unchecked_ = false;
            string pattern = raw.Replace("*", ".+");
            foreach (var con in check)
            {
                // ホスト名は大文字小文字を区別しない
                if (IsMatch(con, "^" + pattern + "$", RegexOptions.IgnoreCase))
                {
                    Logger.Debug("checkhost_matched", ("pattern", pattern));
                    return true;
                }
            }
        }
        return unchecked_;
    }
}

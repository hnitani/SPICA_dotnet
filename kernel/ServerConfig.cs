namespace StarsKernel;

/// <summary>
/// 実行中の設定。<see cref="KernelConfig"/>(kernel.json)を保持し、ファイルが書き換えられたら読み直す。
/// 読み直しに失敗したときは、直前の内容を使い続ける。
/// </summary>
internal sealed class ServerConfig
{
    public string LibDir { get; }
    public string KeyDir { get; }
    public string ConfigPath { get; }

    private KernelConfig _current;
    private string _signature;
    private Dictionary<string, string> _aliasToReal = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _realToAlias = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, List<string>> _nodeAllowHosts = new(StringComparer.OrdinalIgnoreCase);

    public ServerConfig(string libDir, string keyDir, KernelConfig initial)
    {
        if (!Path.EndsInDirectorySeparator(libDir)) libDir += "/";
        if (keyDir == "") keyDir = libDir;
        if (!Path.EndsInDirectorySeparator(keyDir)) keyDir += "/";
        LibDir = libDir;
        KeyDir = keyDir;
        ConfigPath = Path.Combine(libDir, KernelConfig.FileName);
        _signature = SignatureNow();
        _current = initial;
        BuildTables();
    }

    public IReadOnlyList<string> AllowHosts => _current.AllowHosts;
    public IReadOnlyList<string> CmdDeny => _current.CommandDeny;
    public IReadOnlyList<string> CmdAllow => _current.CommandAllow;
    public IReadOnlyList<string> ReconnectableDeny => _current.ReconnectableDeny;
    public IReadOnlyList<string> ReconnectableAllow => _current.ReconnectableAllow;

    /// <summary>ノードの接続元の制限(NodeAllowHosts)。指定が無ければ null。</summary>
    public IReadOnlyList<string>? NodeAllowHostsOf(string node) => _nodeAllowHosts.GetValueOrDefault(node);

    /// <summary>共有ノード名(ShareNodes)か。</summary>
    public bool IsShareNode(string name) => IsListed(_current.ShareNodes, name);

    /// <summary>Debugger ノード(全メッセージのコピーを受け取るノード)か。</summary>
    public bool IsDebuggerNode(string name) => IsListed(_current.DebuggerNodes, name);

    /// <summary>管理者ノード(System disconnect を実行できる)か。</summary>
    public bool IsAdminNode(string name) => IsListed(_current.AdminNodes, name);

    private static bool IsListed(List<string> list, string name) =>
        list.Any(l => l.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>エイリアスなら実ノード名、そうでなければそのまま返す。</summary>
    public string ResolveAlias(string name) => _aliasToReal.TryGetValue(name, out var real) ? real : name;

    /// <summary>実ノード名にエイリアスがあればそれを、なければそのまま返す。</summary>
    public string AliasOf(string real) => _realToAlias.TryGetValue(real, out var alias) ? alias : real;

    public string ListAliases() =>
        string.Concat(_aliasToReal.Select(kv => $" {kv.Key},{kv.Value}"));

    /// <summary>kernel.json が書き換えられていれば読み直す。</summary>
    public void ReloadIfChanged()
    {
        if (_signature != SignatureNow()) Reload();
    }

    /// <summary>kernel.json を読み直す。失敗したときは直前の内容のまま。</summary>
    private void Reload()
    {
        // 失敗しても、ファイルがもう一度変わるまでは読み直さない(警告を繰り返さない)
        _signature = SignatureNow();
        var loaded = KernelConfig.Load(ConfigPath, out string error);
        if (loaded == null)
        {
            Logger.Warn("config_reload_failed", ("error", error), ("effect", "keeping the previous settings"));
            return;
        }
        _current = loaded;
        BuildTables();
        LogSummary();
    }

    public void LogSummary() =>
        Logger.Info("config_loaded",
            ("file", ConfigPath),
            ("allow_hosts", _current.AllowHosts.Count),
            ("node_allow_hosts", _nodeAllowHosts.Count),
            ("command_deny", CmdDeny.Count), ("command_allow", CmdAllow.Count),
            ("reconnectable_deny", ReconnectableDeny.Count), ("reconnectable_allow", ReconnectableAllow.Count),
            ("aliases", _aliasToReal.Count),
            ("share_nodes", string.Join(" ", _current.ShareNodes)),
            ("debugger_nodes", string.Join(" ", _current.DebuggerNodes)),
            ("admin_nodes", string.Join(" ", _current.AdminNodes)));

    /// <summary>名前を大文字小文字を区別せずに引くための表を作る。</summary>
    private void BuildTables()
    {
        _nodeAllowHosts = new Dictionary<string, List<string>>(_current.NodeAllowHosts, StringComparer.OrdinalIgnoreCase);

        var a2r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var r2a = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (alias, real) in _current.Aliases)
        {
            a2r[alias] = real;
            r2a[real] = alias;
        }
        _aliasToReal = a2r;
        _realToAlias = r2a;
    }

    /// <summary>ファイルの状態(更新日時+サイズ)。</summary>
    private string SignatureNow()
    {
        try
        {
            var i = new FileInfo(ConfigPath);
            return i.Exists ? $"{i.LastWriteTimeUtc.Ticks}:{i.Length}" : "-";
        }
        catch (Exception) { return "?"; }
    }
}

namespace MonoClient;

/// <summary>
/// common2.pl (ソフトウェア変数を STARS コマンドで GetValue できるようにする仕組み) の移植。
/// 値は mono.json で設定する。SetValue は Perl版でも "Operation prohibited"。
/// </summary>
internal sealed class ParamStore
{
    private readonly Ctx _c;
    private readonly Common _cm;

    private sealed record Param(string StNode, Func<double> Get);

    private readonly List<Param> _params;
    private readonly Dictionary<string, Param> _byName = new();

    public ParamStore(Ctx c)
    {
        _c = c;
        _cm = c.Cm;
        // common2.pl の __DATA__ と同じ並び
        _params = new List<Param>
        {
            new("XG0", () => _cm.XG0),
            new("LG", () => _cm.LG),
            new("ThG0", () => _cm.ThG0),
            new("hc", () => _cm.hc),
            new("K0", () => _cm.K0),
            new("N0", () => _cm.N0),
            new("POffsetG", () => _cm.POffsetG),
            new("EPOffsetG", () => _cm.EPOffsetG),
            new("AOffsetG", () => _cm.AOffsetG),
            new("A2PFactorG", () => _cm.A2PFactorG),
            new("Gr.Speed.LimitMaximum", () => _cm.G_Speed_Max),
            new("Gr.Speed.LimitMinimum", () => _cm.G_Speed_Min),
            new("rA", () => _cm.rA),
            new("rB", () => _cm.rB),
            new("n20", () => _cm.n20),
        };
        foreach (var p in _params) _byName[p.StNode] = p;
    }

    // ---- common2.pl ------------------------------------------------------
    /// <summary>loadtable_node2pgparam: パラメータノードを Command に登録する。</summary>
    public void LoadTable()
    {
        foreach (var p in _params)
        {
            _c.Command[p.StNode] = Handler;
            if (_c.Debug) Console.WriteLine($"[Info] Node2PGParam {p.StNode} ---> org={Perl.Str(p.Get())}");
        }
    }

    /// <summary>node2pgparam_handler</summary>
    private string? Handler(string from, string to, string mess)
    {
        string stnode = StripNodePrefix(to);
        if (!_byName.ContainsKey(stnode)) return null;

        if (mess == "GetValue") return Get(stnode);
        if (Perl.IsMatch(mess, @"^SetValue ([0-9.+\-]+)$")) return "Er: Operation prohibited.";
        if (mess.StartsWith('_') || mess.StartsWith('@')) return null;
        _c.Error = "Bad command or parameter.";
        return "";
    }

    private string StripNodePrefix(string to)
    {
        string p = _c.NodeName + ".";
        int i = to.IndexOf(p, StringComparison.Ordinal);
        return i >= 0 ? to.Remove(i, p.Length) : to;
    }

    /// <summary>get_node2pgparam。未定義なら Error を設定して ""。</summary>
    private string Get(string stnode)
    {
        if (_byName.TryGetValue(stnode, out var p)) return Perl.Str(p.Get());
        _c.Error = $"Undefined param '{stnode}'.";
        return "";
    }
}

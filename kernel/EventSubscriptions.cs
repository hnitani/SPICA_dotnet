namespace StarsKernel;

/// <summary>
/// flgon/flgoff で登録されるイベント通知先。owner(通知を受け取る側。"Dev1.pm1" のように
/// ドット付きもあり得る)ごとに、監視対象ノード名の集合を持つ。
/// </summary>
internal sealed class EventSubscriptions
{
    public enum RemoveResult { ListVoid, NotInList, Removed }

    private readonly Dictionary<string, HashSet<string>> _targets = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>登録する。既に登録済みなら false。</summary>
    public bool Add(string owner, string target)
    {
        if (!_targets.TryGetValue(owner, out var set))
            _targets[owner] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return set.Add(target);
    }

    public RemoveResult Remove(string owner, string target)
    {
        if (!_targets.TryGetValue(owner, out var set)) return RemoveResult.ListVoid;
        if (!set.Remove(target)) return RemoveResult.NotInList;
        if (set.Count == 0) _targets.Remove(owner);
        return RemoveResult.Removed;
    }

    /// <summary>target を監視している owner の一覧(列挙中に変更しても安全なコピー)。</summary>
    public List<string> OwnersWatching(string target) =>
        _targets.Where(kv => kv.Value.Contains(target)).Select(kv => kv.Key).ToList();

    /// <summary>ノード自身(および "node.xxx" 形式)の登録をすべて削除する。</summary>
    public void RemoveOwnersOf(string node)
    {
        string prefix = node + ".";
        foreach (var key in _targets.Keys.ToList())
            if (key.Equals(node, StringComparison.OrdinalIgnoreCase) || key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) _targets.Remove(key);
    }
}

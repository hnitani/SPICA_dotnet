using System.Collections.Concurrent;
using System.Net;

namespace StarsKernel;

/// <summary>
/// 逆引き(IP → ホスト名)。メインループ(単一スレッド)を DNS で長時間止めないよう、
/// 結果のキャッシュと問い合わせのタイムアウトを持つ。失敗・タイムアウト時は IP をそのまま返す。
/// </summary>
internal static class HostResolver
{
    private static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan SuccessTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailureTtl = TimeSpan.FromMinutes(1);

    private static readonly ConcurrentDictionary<string, (string Host, DateTime Expires)> Cache = new();

    /// <summary>
    /// 逆引きする。キャッシュにあれば完了済みの Task を返し、無ければ非同期で問い合わせる。
    /// 失敗・タイムアウト時は IP をそのまま返す(Task は例外で終わらない)。
    /// </summary>
    public static Task<string> GetHostNameAsync(string ip)
    {
        if (ip == "") return Task.FromResult(ip);
        if (Cache.TryGetValue(ip, out var hit) && hit.Expires > DateTime.UtcNow)
            return Task.FromResult(hit.Host);
        return LookupAsync(ip);
    }

    private static async Task<string> LookupAsync(string ip)
    {
        string host = ip;
        TimeSpan ttl = FailureTtl;
        try
        {
            using var cts = new CancellationTokenSource(LookupTimeout);
            var entry = await Dns.GetHostEntryAsync(ip, cts.Token).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(entry.HostName))
            {
                host = entry.HostName;
                ttl = SuccessTtl;
            }
        }
        catch (Exception) { /* 逆引き不可・タイムアウトは IP で代用 */ }

        Cache[ip] = (host, DateTime.UtcNow + ttl);
        return host;
    }
}

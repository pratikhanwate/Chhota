using System.Collections.Concurrent;

namespace Chhota.Data;

/// <summary>Used when no SQL Server connection string is set, so the app runs with zero setup.</summary>
public sealed class InMemoryUrlStore : IUrlStore
{
    private readonly ConcurrentDictionary<string, ShortLink> _links = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<Click> _clicks = new();
    private long _lastId;

    public Task<long> NextIdAsync(CancellationToken ct = default) =>
        Task.FromResult(Interlocked.Increment(ref _lastId));

    public Task<bool> TryAddAsync(ShortLink link, CancellationToken ct = default) =>
        Task.FromResult(_links.TryAdd(link.Code, link));

    public Task<ShortLink?> FindAsync(string code, CancellationToken ct = default) =>
        Task.FromResult(_links.GetValueOrDefault(code));

    public Task AddClicksAsync(IReadOnlyList<Click> clicks, CancellationToken ct = default)
    {
        foreach (var click in clicks) _clicks.Enqueue(click);
        return Task.CompletedTask;
    }

    public Task<ClickStats> GetStatsAsync(long urlId, DateOnly since, CancellationToken ct = default)
    {
        var clicks = _clicks.Where(c => c.UrlId == urlId).ToList();

        var days = clicks
            .GroupBy(c => DateOnly.FromDateTime(c.ClickedAt.UtcDateTime))
            .Where(g => g.Key >= since)
            .OrderBy(g => g.Key)
            .Select(g => new DayCount(g.Key, g.Count()))
            .ToList();

        var referrers = clicks
            .GroupBy(c => c.Referrer ?? "Direct")
            .Select(g => new ReferrerCount(g.Key, g.Count()))
            .OrderByDescending(r => r.Clicks).ThenBy(r => r.Referrer)
            .Take(5)
            .ToList();

        return Task.FromResult(new ClickStats(clicks.Count, days, referrers));
    }
}

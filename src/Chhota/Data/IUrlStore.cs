namespace Chhota.Data;

public sealed record ShortLink(
    long Id, string Code, string LongUrl, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt)
{
    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;
}

public sealed record Click(long UrlId, DateTimeOffset ClickedAt, string? Referrer);

public sealed record DayCount(DateOnly Day, int Clicks);
public sealed record ReferrerCount(string Referrer, int Clicks);
public sealed record ClickStats(
    long Total, IReadOnlyList<DayCount> Days, IReadOnlyList<ReferrerCount> Referrers);

public interface IUrlStore
{
    Task<long> NextIdAsync(CancellationToken ct = default);

    /// <summary>Returns false when the code is already taken.</summary>
    Task<bool> TryAddAsync(ShortLink link, CancellationToken ct = default);

    Task<ShortLink?> FindAsync(string code, CancellationToken ct = default);
    Task AddClicksAsync(IReadOnlyList<Click> clicks, CancellationToken ct = default);

    /// <summary>Daily counts from <paramref name="since"/> on (UTC days), plus all-time totals.</summary>
    Task<ClickStats> GetStatsAsync(long urlId, DateOnly since, CancellationToken ct = default);
}

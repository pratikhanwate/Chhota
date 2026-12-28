using System.Text.Json;
using Chhota.Data;
using Microsoft.Extensions.Caching.Distributed;

namespace Chhota.Links;

/// <summary>
/// Caches lookups, including "no such code" for a short time so that bots
/// guessing codes don't reach the database. If the cache is down, lookups
/// fall through to the store and redirects keep working.
/// </summary>
public sealed class LinkCache(IDistributedCache cache, TimeProvider clock, ILogger<LinkCache> logger)
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);
    private static readonly TimeSpan MissingAge = TimeSpan.FromSeconds(30);

    public readonly record struct Lookup(bool Found, ShortLink? Link);

    public async Task<Lookup> GetAsync(string code, CancellationToken ct)
    {
        try
        {
            var bytes = await cache.GetAsync(Key(code), ct);
            return bytes is null
                ? default
                : new Lookup(true, JsonSerializer.Deserialize<ShortLink?>(bytes));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Cache read failed");
            return default;
        }
    }

    /// <summary>Pass a null link to remember that the code doesn't exist.</summary>
    public async Task SetAsync(string code, ShortLink? link, CancellationToken ct)
    {
        var age = link is null ? MissingAge : MaxAge;

        // Never cache a link past its own expiry.
        if (link?.ExpiresAt is { } expiresAt)
        {
            var remaining = expiresAt - clock.GetUtcNow();
            if (remaining <= TimeSpan.Zero) return;
            if (remaining < age) age = remaining;
        }

        try
        {
            await cache.SetAsync(
                Key(code),
                JsonSerializer.SerializeToUtf8Bytes(link),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = age },
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Cache write failed");
        }
    }

    private static string Key(string code) => $"link:{code}";
}

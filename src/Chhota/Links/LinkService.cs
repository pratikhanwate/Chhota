using Chhota.Data;

namespace Chhota.Links;

public sealed record CreateLinkRequest(string? LongUrl, string? Alias = null, DateTimeOffset? ExpiresAt = null);

public enum CreateStatus { Created, Invalid, AliasTaken }

/// <summary>On failure, <paramref name="Field"/> names the request field the error is about.</summary>
public sealed record CreateResult(
    CreateStatus Status, ShortLink? Link = null, string? Field = null, string? Error = null);

public sealed class LinkService(IUrlStore store, LinkCache cache, TimeProvider clock)
{
    public async Task<CreateResult> CreateAsync(
        CreateLinkRequest request, string ownHost, CancellationToken ct = default)
    {
        if (LinkRules.CheckUrl(request.LongUrl, ownHost, out var longUrl) is { } urlError)
            return new(CreateStatus.Invalid, Field: "longUrl", Error: urlError);

        var alias = string.IsNullOrWhiteSpace(request.Alias) ? null : request.Alias.Trim();
        if (alias is not null && LinkRules.CheckAlias(alias) is { } aliasError)
            return new(CreateStatus.Invalid, Field: "alias", Error: aliasError);

        var now = clock.GetUtcNow();
        if (request.ExpiresAt <= now)
            return new(CreateStatus.Invalid, Field: "expiresAt", Error: "Choose an expiry in the future.");

        var id = await store.NextIdAsync(ct);
        var link = new ShortLink(
            id, alias ?? ShortCode.FromId(id), longUrl, now, request.ExpiresAt?.ToUniversalTime());

        if (!await store.TryAddAsync(link, ct))
            return new(CreateStatus.AliasTaken, Field: "alias", Error: "That name is taken. Try another.");

        // Also overwrites a cached "no such code" if someone tried it earlier.
        await cache.SetAsync(link.Code, link, ct);
        return new(CreateStatus.Created, link);
    }

    /// <summary>Returns expired links too, so callers can tell "expired" from "never existed".</summary>
    public async Task<ShortLink?> FindAsync(string code, CancellationToken ct = default)
    {
        var cached = await cache.GetAsync(code, ct);
        if (cached.Found) return cached.Link;

        var link = await store.FindAsync(code, ct);
        await cache.SetAsync(code, link, ct);
        return link;
    }
}

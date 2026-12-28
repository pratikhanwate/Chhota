using Chhota.Data;

namespace Chhota.Links;

public sealed record LinkResponse(
    string Code, string ShortUrl, string LongUrl, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);

public sealed record StatsResponse(LinkResponse Link, ClickStats Clicks);

public static class LinkEndpoints
{
    public const string CreatePolicy = "create-link";
    private const int StatsDays = 14;

    public static void MapLinks(this WebApplication app)
    {
        // The pattern excludes dots, so static files such as /app.js don't match.
        const string code = "{code:regex(^[A-Za-z0-9_-]{{3,20}}$)}";

        app.MapPost("/api/urls", CreateAsync).RequireRateLimiting(CreatePolicy);
        app.MapGet($"/api/urls/{code}/stats", GetStatsAsync);
        app.MapMethods($"/{code}", ["GET", "HEAD"], RedirectAsync);
    }

    private static async Task<IResult> CreateAsync(
        CreateLinkRequest request, LinkService links, HttpContext http, IConfiguration config, CancellationToken ct)
    {
        var baseUrl = BaseUrl(http, config);
        var result = await links.CreateAsync(request, new Uri(baseUrl).Host, ct);

        if (result.Status == CreateStatus.Created)
        {
            var body = ToResponse(result.Link!, baseUrl);
            return Results.Created(body.ShortUrl, body);
        }

        return Results.ValidationProblem(
            new Dictionary<string, string[]> { [result.Field!] = [result.Error!] },
            statusCode: result.Status == CreateStatus.AliasTaken
                ? StatusCodes.Status409Conflict
                : StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> GetStatsAsync(
        string code, LinkService links, IUrlStore store, TimeProvider clock,
        HttpContext http, IConfiguration config, CancellationToken ct)
    {
        if (await links.FindAsync(code, ct) is not { } link)
            return Results.Problem("No link uses that code.", statusCode: StatusCodes.Status404NotFound);

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var since = today.AddDays(1 - StatsDays);
        var stats = await store.GetStatsAsync(link.Id, since, ct);

        // Fill in the days without clicks so clients can plot the list directly.
        var byDay = stats.Days.ToDictionary(d => d.Day, d => d.Clicks);
        var days = Enumerable.Range(0, StatsDays)
            .Select(i => since.AddDays(i))
            .Select(day => new DayCount(day, byDay.GetValueOrDefault(day)))
            .ToList();

        return Results.Ok(new StatsResponse(ToResponse(link, BaseUrl(http, config)), stats with { Days = days }));
    }

    private static async Task<IResult> RedirectAsync(
        string code, LinkService links, ClickQueue clicks, TimeProvider clock, HttpContext http, CancellationToken ct)
    {
        var link = await links.FindAsync(code, ct);
        var now = clock.GetUtcNow();

        if (link is null)
            return Results.Problem("No link uses that code.", statusCode: StatusCodes.Status404NotFound);
        if (link.IsExpired(now))
            return Results.Problem("This link has expired.", statusCode: StatusCodes.Status410Gone);

        // HEAD requests are mostly link checkers and previews, not people.
        if (HttpMethods.IsGet(http.Request.Method))
            clicks.Add(new Click(link.Id, now, ReferrerHost(http.Request)));

        // 302 plus no-store: a cached redirect would hide repeat clicks and outlive expiry.
        http.Response.Headers.CacheControl = "no-store";
        return Results.Redirect(link.LongUrl);
    }

    // Host only. Full referrer URLs can carry personal data.
    private static string? ReferrerHost(HttpRequest request) =>
        Uri.TryCreate(request.Headers.Referer, UriKind.Absolute, out var uri) && uri.Host.Length is > 0 and <= 255
            ? uri.Host
            : null;

    private static string BaseUrl(HttpContext http, IConfiguration config) =>
        config["PublicBaseUrl"] is { Length: > 0 } configured
            ? configured.TrimEnd('/')
            : $"{http.Request.Scheme}://{http.Request.Host}";

    private static LinkResponse ToResponse(ShortLink link, string baseUrl) =>
        new(link.Code, $"{baseUrl}/{link.Code}", link.LongUrl, link.CreatedAt, link.ExpiresAt);
}

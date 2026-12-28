using Chhota.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace Chhota.Tests;

/// <summary>Runs only when CHHOTA_TEST_SQL holds a connection string, as it does in CI.</summary>
public sealed class SqlFactAttribute : FactAttribute
{
    public static string? ConnectionString => Environment.GetEnvironmentVariable("CHHOTA_TEST_SQL");

    public SqlFactAttribute()
    {
        if (string.IsNullOrEmpty(ConnectionString)) Skip = "Set CHHOTA_TEST_SQL to run against SQL Server.";
    }
}

public class SqlUrlStoreTests
{
    [SqlFact]
    public async Task Stores_links_and_counts_clicks()
    {
        var connectionString = SqlFactAttribute.ConnectionString!;
        await SqlSchema.EnsureCreatedAsync(connectionString, NullLogger.Instance);
        await SqlSchema.EnsureCreatedAsync(connectionString, NullLogger.Instance); // safe to repeat

        await using var db = SqlClientFactory.Instance.CreateDataSource(connectionString);
        var store = new SqlUrlStore(db);

        var now = DateTimeOffset.UtcNow;
        var id = await store.NextIdAsync();
        var code = $"Ab-{id}";
        var link = new ShortLink(id, code, "https://example.com/नमस्ते", now, now.AddDays(1));

        Assert.True(await store.TryAddAsync(link));
        Assert.Equal(link, await store.FindAsync(code));

        // Same code is refused; the same letters in another case are a different code.
        Assert.False(await store.TryAddAsync(link with { Id = await store.NextIdAsync() }));
        Assert.True(await store.TryAddAsync(link with { Id = await store.NextIdAsync(), Code = $"aB-{id}" }));

        await store.AddClicksAsync([new(id, now, "github.com"), new(id, now, "github.com"), new(id, now, null)]);
        var stats = await store.GetStatsAsync(id, DateOnly.FromDateTime(now.UtcDateTime));

        Assert.Equal(3L, stats.Total);
        Assert.Equal(3, stats.Days.Single().Clicks);
        Assert.Equal(new ReferrerCount("github.com", 2), stats.Referrers[0]);
        Assert.Equal(new ReferrerCount("Direct", 1), stats.Referrers[1]);
    }
}

using System.Data.Common;
using System.Text.Json;

namespace Chhota.Data;

public sealed class SqlUrlStore(DbDataSource db) : IUrlStore
{
    public async Task<long> NextIdAsync(CancellationToken ct = default)
    {
        await using var cmd = db.CreateCommand("SELECT NEXT VALUE FOR dbo.UrlSeq;");
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    public async Task<bool> TryAddAsync(ShortLink link, CancellationToken ct = default)
    {
        // The unique constraint decides who wins, so two simultaneous requests
        // for the same alias can never both succeed.
        await using var cmd = db.CreateCommand("""
            BEGIN TRY
                INSERT dbo.Urls (Id, Code, LongUrl, CreatedAt, ExpiresAt)
                VALUES (@id, @code, @longUrl, @createdAt, @expiresAt);
                SELECT 1;
            END TRY
            BEGIN CATCH
                IF ERROR_NUMBER() NOT IN (2601, 2627) THROW;
                SELECT 0;
            END CATCH
            """);
        Add(cmd, "@id", link.Id);
        Add(cmd, "@code", link.Code);
        Add(cmd, "@longUrl", link.LongUrl);
        Add(cmd, "@createdAt", link.CreatedAt);
        Add(cmd, "@expiresAt", link.ExpiresAt);
        return (int)(await cmd.ExecuteScalarAsync(ct))! == 1;
    }

    public async Task<ShortLink?> FindAsync(string code, CancellationToken ct = default)
    {
        // The parameter arrives as NVARCHAR; the CAST keeps this an index seek.
        await using var cmd = db.CreateCommand("""
            SELECT Id, Code, LongUrl, CreatedAt, ExpiresAt
            FROM dbo.Urls
            WHERE Code = CAST(@code AS VARCHAR(20));
            """);
        Add(cmd, "@code", code);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new ShortLink(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetFieldValue<DateTimeOffset>(3),
            reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4));
    }

    public async Task AddClicksAsync(IReadOnlyList<Click> clicks, CancellationToken ct = default)
    {
        // One round trip for the whole batch.
        await using var cmd = db.CreateCommand("""
            INSERT dbo.Clicks (UrlId, ClickedAt, Referrer)
            SELECT UrlId, ClickedAt, Referrer
            FROM OPENJSON(@clicks) WITH
            (
                UrlId     BIGINT,
                ClickedAt DATETIMEOFFSET,
                Referrer  NVARCHAR(255)
            );
            """);
        Add(cmd, "@clicks", JsonSerializer.Serialize(clicks));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<ClickStats> GetStatsAsync(long urlId, DateOnly since, CancellationToken ct = default)
    {
        await using var cmd = db.CreateCommand("""
            SELECT COUNT_BIG(*) FROM dbo.Clicks WHERE UrlId = @urlId;

            SELECT CAST(ClickedAt AS DATE) AS Day, COUNT(*)
            FROM dbo.Clicks
            WHERE UrlId = @urlId AND ClickedAt >= @since
            GROUP BY CAST(ClickedAt AS DATE)
            ORDER BY Day;

            SELECT TOP (5) COALESCE(Referrer, N'Direct') AS Source, COUNT(*) AS Total
            FROM dbo.Clicks
            WHERE UrlId = @urlId
            GROUP BY COALESCE(Referrer, N'Direct')
            ORDER BY Total DESC, Source;
            """);
        Add(cmd, "@urlId", urlId);
        Add(cmd, "@since", new DateTimeOffset(since.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));

        await using var reader = await cmd.ExecuteReaderAsync(ct);

        await reader.ReadAsync(ct);
        var total = reader.GetInt64(0);

        var days = new List<DayCount>();
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
            days.Add(new DayCount(DateOnly.FromDateTime(reader.GetDateTime(0)), reader.GetInt32(1)));

        var referrers = new List<ReferrerCount>();
        await reader.NextResultAsync(ct);
        while (await reader.ReadAsync(ct))
            referrers.Add(new ReferrerCount(reader.GetString(0), reader.GetInt32(1)));

        return new ClickStats(total, days, referrers);
    }

    private static void Add(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }
}

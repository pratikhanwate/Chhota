using System.Data.Common;
using Microsoft.Data.SqlClient;

namespace Chhota.Data;

public static class SqlSchema
{
    /// <summary>
    /// Creates the database and tables if missing. Retries, because under
    /// docker compose the app can be ready before SQL Server is.
    /// </summary>
    public static async Task EnsureCreatedAsync(
        string connectionString, ILogger logger, int attempts = 20, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await CreateAsync(connectionString, ct);
                return;
            }
            catch (DbException ex) when (attempt < attempts)
            {
                logger.LogWarning("Database not ready (attempt {Attempt}/{Attempts}): {Message}",
                    attempt, attempts, ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
    }

    private static async Task CreateAsync(string connectionString, CancellationToken ct)
    {
        var builder = new SqlConnectionStringBuilder(connectionString);
        var database = builder.InitialCatalog;
        if (string.IsNullOrWhiteSpace(database))
            throw new InvalidOperationException("The SqlServer connection string must name a Database.");

        builder.InitialCatalog = "master";
        await using (var master = SqlClientFactory.Instance.CreateDataSource(builder.ConnectionString))
        await using (var create = master.CreateCommand("""
            IF DB_ID(@name) IS NULL
            BEGIN
                DECLARE @sql NVARCHAR(300) = N'CREATE DATABASE ' + QUOTENAME(@name);
                EXEC (@sql);
            END
            """))
        {
            var name = create.CreateParameter();
            name.ParameterName = "@name";
            name.Value = database;
            create.Parameters.Add(name);
            await create.ExecuteNonQueryAsync(ct);
        }

        using var stream = typeof(SqlSchema).Assembly.GetManifestResourceStream("schema.sql")!;
        using var script = new StreamReader(stream);

        await using var db = SqlClientFactory.Instance.CreateDataSource(connectionString);
        await using var cmd = db.CreateCommand(await script.ReadToEndAsync(ct));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}

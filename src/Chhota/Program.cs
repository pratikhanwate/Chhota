using System.Data.Common;
using System.Threading.RateLimiting;
using Chhota.Data;
using Chhota.Links;
using Microsoft.Data.SqlClient;

var builder = WebApplication.CreateBuilder(args);

// Both connection strings are optional. Without them the app runs entirely in memory.
var sqlServer = builder.Configuration.GetConnectionString("SqlServer");
var redis = builder.Configuration.GetConnectionString("Redis");

if (!string.IsNullOrWhiteSpace(sqlServer))
{
    builder.Services.AddSingleton<DbDataSource>(_ => SqlClientFactory.Instance.CreateDataSource(sqlServer));
    builder.Services.AddSingleton<IUrlStore, SqlUrlStore>();
}
else
{
    builder.Services.AddSingleton<IUrlStore, InMemoryUrlStore>();
}

if (!string.IsNullOrWhiteSpace(redis))
    builder.Services.AddStackExchangeRedisCache(options => options.Configuration = redis);
else
    builder.Services.AddDistributedMemoryCache();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<LinkCache>();
builder.Services.AddSingleton<LinkService>();
builder.Services.AddSingleton<ClickQueue>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ClickQueue>());
builder.Services.AddProblemDetails();

var createsPerMinute = builder.Configuration.GetValue("CreatesPerMinute", 20);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(LinkEndpoints.CreatePolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = createsPerMinute, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();

if (!string.IsNullOrWhiteSpace(sqlServer))
    await SqlSchema.EnsureCreatedAsync(sqlServer, app.Logger);
else
    app.Logger.LogWarning("No SqlServer connection string: links are kept in memory and lost on restart");

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapLinks();

app.Run();

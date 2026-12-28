using Chhota.Data;
using Chhota.Links;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Chhota.Tests;

public class LinkServiceTests
{
    private const string Host = "chhota.test";
    private readonly InMemoryUrlStore _store = new();

    private LinkService Service(IDistributedCache? cache = null) => new(
        _store,
        new LinkCache(
            cache ?? new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            TimeProvider.System,
            NullLogger<LinkCache>.Instance),
        TimeProvider.System);

    [Fact]
    public async Task Created_link_can_be_found()
    {
        var service = Service();
        var result = await service.CreateAsync(new("https://example.com/page"), Host);

        Assert.Equal(CreateStatus.Created, result.Status);
        Assert.Equal("https://example.com/page", (await service.FindAsync(result.Link!.Code))?.LongUrl);
    }

    [Fact]
    public async Task Only_one_of_many_simultaneous_requests_gets_an_alias()
    {
        var service = Service();
        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() =>
            service.CreateAsync(new($"https://example.com/{i}", "resume"), Host))));

        Assert.Equal(1, results.Count(r => r.Status == CreateStatus.Created));
        Assert.Equal(49, results.Count(r => r.Status == CreateStatus.AliasTaken));
    }

    [Fact]
    public async Task Aliases_are_case_sensitive()
    {
        var service = Service();
        await service.CreateAsync(new("https://example.com/1", "Resume"), Host);
        var second = await service.CreateAsync(new("https://example.com/2", "resume"), Host);

        Assert.Equal(CreateStatus.Created, second.Status);
    }

    [Fact]
    public async Task Alias_works_even_if_it_was_looked_up_before_it_existed()
    {
        var service = Service();
        Assert.Null(await service.FindAsync("resume")); // caches "no such code"
        await service.CreateAsync(new("https://example.com", "resume"), Host);

        Assert.NotNull(await service.FindAsync("resume"));
    }

    [Fact]
    public async Task Past_expiry_is_rejected()
    {
        var result = await Service().CreateAsync(
            new("https://example.com", ExpiresAt: DateTimeOffset.UtcNow.AddMinutes(-1)), Host);

        Assert.Equal(CreateStatus.Invalid, result.Status);
        Assert.Equal("expiresAt", result.Field);
    }

    [Fact]
    public async Task Links_still_work_when_the_cache_is_down()
    {
        var service = Service(new BrokenCache());
        var result = await service.CreateAsync(new("https://example.com"), Host);

        Assert.NotNull(await service.FindAsync(result.Link!.Code));
    }

    private sealed class BrokenCache : IDistributedCache
    {
        private static InvalidOperationException Down => new("Cache is down");
        public byte[]? Get(string key) => throw Down;
        public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => throw Down;
        public void Refresh(string key) => throw Down;
        public Task RefreshAsync(string key, CancellationToken token = default) => throw Down;
        public void Remove(string key) => throw Down;
        public Task RemoveAsync(string key, CancellationToken token = default) => throw Down;
        public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => throw Down;
        public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options,
            CancellationToken token = default) => throw Down;
    }
}

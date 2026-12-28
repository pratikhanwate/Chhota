using System.Threading.Channels;
using Chhota.Data;

namespace Chhota.Links;

/// <summary>
/// Takes click tracking off the redirect path. Redirects drop a click into a
/// bounded in-memory channel; this service writes them to the store in batches.
/// Under extreme load clicks are dropped, so redirects are never slowed.
/// </summary>
public sealed class ClickQueue(IUrlStore store, ILogger<ClickQueue> logger) : BackgroundService
{
    private const int MaxBatch = 500;
    private static readonly TimeSpan BatchWindow = TimeSpan.FromSeconds(1);

    private readonly Channel<Click> _channel = Channel.CreateBounded<Click>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public void Add(Click click) => _channel.Writer.TryWrite(click);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Ends when StopAsync completes the writer, after draining what's left.
        while (await _channel.Reader.WaitToReadAsync(CancellationToken.None))
        {
            // Let a batch build up, but don't wait during shutdown.
            await Task.Delay(BatchWindow, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

            var batch = new List<Click>();
            while (batch.Count < MaxBatch && _channel.Reader.TryRead(out var click)) batch.Add(click);

            try
            {
                await store.AddClicksAsync(batch, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Lost {Count} clicks", batch.Count);
            }
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.TryComplete();
        return base.StopAsync(cancellationToken);
    }
}

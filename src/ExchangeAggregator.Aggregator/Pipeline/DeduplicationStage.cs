using ExchangeAggregator.Aggregator.Dedup;
using ExchangeAggregator.Aggregator.Monitoring;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Aggregator.Realtime;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Pipeline;

/// <summary>
/// Этап с единственным читателем: читает нормализованные тики из канала ingest,
/// отбрасывает дубликаты, передаёт уникальные тики в канал storage. Также
/// периодически зачищает просроченные записи дедупликации, чтобы память не росла.
///
/// Намеренно игнорирует собственный stoppingToken BackgroundService в основном
/// цикле чтения/передачи: при остановке ExchangeSupervisor останавливает все
/// коннекторы и затем завершает writer канала Ingest, что позволяет ReadAllAsync
/// дочитать все уже накопленные тики и завершиться естественным образом - ни один
/// тик "в полёте" не теряется. См. BatchWriterService - там аналогичное поведение
/// ниже по потоку.
/// </summary>
public sealed class DeduplicationStage(
    TickChannels channels,
    IDeduplicator deduplicator,
    Metrics metrics,
    LiveTickHub liveHub,
    IOptions<AggregatorOptions> options,
    ILogger<DeduplicationStage> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var purgeInterval = TimeSpan.FromSeconds(Math.Max(5, options.Value.DedupWindowSeconds * 2));
        using var purgeTimer = new PeriodicTimer(purgeInterval);
        var purgeTask = RunPurgeLoopAsync(purgeTimer, stoppingToken);

        try
        {
            await foreach (var tick in channels.Ingest.Reader.ReadAllAsync(CancellationToken.None))
            {
                metrics.IncReceived();

                if (deduplicator.TryAdmit(tick.DedupKey, DateTimeOffset.UtcNow))
                {
                    liveHub.Publish(tick);
                    await channels.Storage.Writer.WriteAsync(tick, CancellationToken.None);
                }
                else
                {
                    metrics.IncDuplicates();
                }
            }
        }
        finally
        {
            channels.Storage.Writer.TryComplete();
        }

        await purgeTask;
    }

    private async Task RunPurgeLoopAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var removed = deduplicator.PurgeExpired(DateTimeOffset.UtcNow);
                if (removed > 0)
                {
                    logger.LogDebug("Dedup purge removed {Removed} expired entries", removed);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // идёт остановка
        }
    }
}

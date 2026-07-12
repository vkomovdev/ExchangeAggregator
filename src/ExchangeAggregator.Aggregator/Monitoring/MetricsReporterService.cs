using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Aggregator.Pipeline;
using ExchangeAggregator.Aggregator.Storage;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Monitoring;

/// <summary>Периодически логирует однострочную сводку состояния: счётчики throughput и заполненность очередей.</summary>
public sealed class MetricsReporterService(
    Metrics metrics,
    TickChannels channels,
    BatchWriterService batchWriter,
    IOptions<AggregatorOptions> options,
    ILogger<MetricsReporterService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(1, options.Value.MetricsIntervalSeconds));
        using var timer = new PeriodicTimer(interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var ingestFill = channels.Ingest.Reader.Count;
                var storageFill = channels.Storage.Reader.Count;
                var capacity = options.Value.ChannelCapacity;

                logger.LogInformation(
                    "Received={Received} Unique={Unique} Duplicates={Duplicates} ParseFailures={ParseFailures} " +
                    "Written={Written} DbDropped={DbDropped} Reconnects={Reconnects} | " +
                    "IngestQueue={IngestFill}/{Capacity} StorageQueue={StorageFill}/{Capacity} OverflowBatches={Overflow}",
                    metrics.Received, metrics.Received - metrics.Duplicates, metrics.Duplicates, metrics.ParseFailures,
                    metrics.Written, metrics.DbDropped, metrics.Reconnects,
                    ingestFill, capacity, storageFill, capacity, batchWriter.OverflowBatchCount);
            }
        }
        catch (OperationCanceledException)
        {
            // идёт остановка
        }
    }
}

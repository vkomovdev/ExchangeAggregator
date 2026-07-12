using System.Collections.Concurrent;
using System.Threading.Channels;
using ExchangeAggregator.Aggregator.Monitoring;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Aggregator.Pipeline;
using ExchangeAggregator.Common;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Storage;

/// <summary>
/// Читает канал storage, группирует тики в батчи по размеру или по времени
/// (что наступит раньше) и пишет каждый батч в Postgres.
///
/// Обработка ошибок БД: неудавшийся батч повторяется ограниченное число раз
/// с backoff. Если БД всё ещё недоступна после этого, батч кладётся в
/// ограниченный in-memory overflow-буфер и повторяется на следующем цикле
/// сброса (так временный сбой самовосстанавливается без потери данных).
/// Только когда сам overflow-буфер заполнен, батч отбрасывается - и в этом
/// случае это логируется как ошибка и учитывается через Metrics.DbDropped,
/// а не проглатывается молча.
///
/// Остановка: этот сервис намеренно игнорирует собственный stoppingToken
/// BackgroundService в основном цикле и вместо этого дочитывает канал storage
/// до его завершения (см. DeduplicationStage, который завершает канал после
/// того, как полностью дочитана сторона ingest). HostOptions.ShutdownTimeout
/// Generic Host (настраивается из AggregatorOptions.ShutdownDrainTimeoutSeconds)
/// служит внешней границей того, сколько времени может занять это дочитывание.
/// </summary>
public sealed class BatchWriterService(
    TickChannels channels,
    ITickRepository repository,
    Metrics metrics,
    IOptions<AggregatorOptions> options,
    ILogger<BatchWriterService> logger) : BackgroundService
{
    private readonly ConcurrentQueue<IReadOnlyList<NormalizedTick>> _overflow = new();

    public int OverflowBatchCount => _overflow.Count;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await EnsureSchemaWithRetryAsync(stoppingToken);

        var reader = channels.Storage.Reader;
        var maxSize = options.Value.BatchMaxSize;
        var maxDelay = TimeSpan.FromMilliseconds(options.Value.BatchMaxDelayMs);

        while (true)
        {
            var batch = await CollectBatchAsync(reader, maxSize, maxDelay);

            if (batch.Count > 0)
            {
                await FlushWithRetryAsync(batch);
            }

            if (reader.Completion.IsCompleted && batch.Count == 0)
            {
                break;
            }
        }

        logger.LogInformation(
            "Batch writer stopped. Written={Written} DbDropped={Dropped} OverflowBatchesRemaining={Overflow}",
            metrics.Written, metrics.DbDropped, _overflow.Count);
    }

    private async Task EnsureSchemaWithRetryAsync(CancellationToken ct)
    {
        var delay = TimeSpan.FromSeconds(1);
        while (true)
        {
            try
            {
                await repository.EnsureSchemaAsync(ct);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Database not ready yet, retrying schema init in {Delay}s", delay.TotalSeconds);
                await Task.Delay(delay, ct);
                delay = TimeSpan.FromSeconds(Math.Min(30, delay.TotalSeconds * 2));
            }
        }
    }

    private static async Task<List<NormalizedTick>> CollectBatchAsync(
        ChannelReader<NormalizedTick> reader, int maxSize, TimeSpan maxDelay)
    {
        var batch = new List<NormalizedTick>(maxSize);
        var deadline = DateTime.UtcNow + maxDelay;

        while (batch.Count < maxSize)
        {
            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) break;

            using var timeoutCts = new CancellationTokenSource(remaining);
            try
            {
                if (!await reader.WaitToReadAsync(timeoutCts.Token))
                {
                    break; // канал завершён, новых данных больше не будет
                }
            }
            catch (OperationCanceledException)
            {
                break; // наступил дедлайн сброса, отправляем то, что накопили
            }

            while (batch.Count < maxSize && reader.TryRead(out var tick))
            {
                batch.Add(tick);
            }
        }

        return batch;
    }

    private async Task FlushWithRetryAsync(List<NormalizedTick> batch)
    {
        // Держим overflow впереди свежих батчей, чтобы повторы шли в порядке
        // поступления и буфер не рос, пока БД на самом деле в порядке.
        await TryDrainOverflowAsync();

        for (var attempt = 1; attempt <= options.Value.DbMaxRetries; attempt++)
        {
            try
            {
                await repository.WriteBatchAsync(batch, CancellationToken.None);
                metrics.AddWritten(batch.Count);
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "DB write failed (attempt {Attempt}/{Max}), batch size {Size}",
                    attempt, options.Value.DbMaxRetries, batch.Count);

                if (attempt < options.Value.DbMaxRetries)
                {
                    var delay = TimeSpan.FromMilliseconds(options.Value.DbRetryBaseDelayMs * Math.Pow(2, attempt - 1));
                    await Task.Delay(delay);
                }
            }
        }

        if (_overflow.Count < options.Value.OverflowBufferCapacity)
        {
            _overflow.Enqueue(batch);
            logger.LogError(
                "DB unavailable after {Max} attempts - buffered batch of {Size} ticks for later retry ({OverflowCount}/{Capacity} batches in overflow)",
                options.Value.DbMaxRetries, batch.Count, _overflow.Count, options.Value.OverflowBufferCapacity);
        }
        else
        {
            metrics.AddDbDropped(batch.Count);
            logger.LogError(
                "DB unavailable and overflow buffer is full - DROPPING {Size} ticks. Total dropped so far: {Dropped}",
                batch.Count, metrics.DbDropped);
        }
    }

    private async Task TryDrainOverflowAsync()
    {
        while (_overflow.TryPeek(out var pending))
        {
            try
            {
                await repository.WriteBatchAsync(pending, CancellationToken.None);
                metrics.AddWritten(pending.Count);
                _overflow.TryDequeue(out _);
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Overflow buffer still failing to flush ({Count} batches pending)", _overflow.Count);
                break; // БД всё ещё недоступна; попробуем снова на следующем цикле сброса
            }
        }
    }
}

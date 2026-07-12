using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Storage;

public interface ITickRepository
{
    Task EnsureSchemaAsync(CancellationToken ct);

    Task WriteBatchAsync(IReadOnlyList<NormalizedTick> batch, CancellationToken ct);

    /// <summary>Последние тики для первоначальной отрисовки графика в UI (до подключения к live-потоку).</summary>
    Task<IReadOnlyList<NormalizedTick>> GetRecentAsync(string? ticker, int limit, CancellationToken ct);

    /// <summary>
    /// Общее число строк в таблице ticks - по всем перезапускам процесса, в отличие
    /// от Metrics.Written, который живёт только в памяти текущего процесса и
    /// обнуляется при каждом рестарте.
    /// </summary>
    Task<long> CountAsync(CancellationToken ct);
}

using ExchangeAggregator.Common;
using Npgsql;
using NpgsqlTypes;

namespace ExchangeAggregator.Aggregator.Storage;

/// <summary>
/// Пакетно записывает тики в Postgres с помощью бинарного COPY, что значительно
/// дешевле, чем один INSERT на строку, при целевой нагрузке (500-1000 тиков/сек).
/// </summary>
public sealed class PostgresTickRepository(NpgsqlDataSource dataSource) : ITickRepository
{
    private const string TableName = "ticks";

    public async Task EnsureSchemaAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            CREATE TABLE IF NOT EXISTS {TableName} (
                id          BIGSERIAL PRIMARY KEY,
                ticker      TEXT NOT NULL,
                price       NUMERIC NOT NULL,
                volume      NUMERIC NOT NULL,
                ts          TIMESTAMPTZ NOT NULL,
                source      TEXT NOT NULL,
                received_at TIMESTAMPTZ NOT NULL DEFAULT now()
            );
            CREATE INDEX IF NOT EXISTS ix_ticks_ticker_ts ON {TableName} (ticker, ts);
            """;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task WriteBatchAsync(IReadOnlyList<NormalizedTick> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;

        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var importer = await conn.BeginBinaryImportAsync(
            $"COPY {TableName} (ticker, price, volume, ts, source) FROM STDIN (FORMAT BINARY)", ct);

        foreach (var tick in batch)
        {
            await importer.StartRowAsync(ct);
            await importer.WriteAsync(tick.Ticker, NpgsqlDbType.Text, ct);
            await importer.WriteAsync(tick.Price, NpgsqlDbType.Numeric, ct);
            await importer.WriteAsync(tick.Volume, NpgsqlDbType.Numeric, ct);
            await importer.WriteAsync(tick.Timestamp, NpgsqlDbType.TimestampTz, ct);
            await importer.WriteAsync(tick.Source, NpgsqlDbType.Text, ct);
        }

        await importer.CompleteAsync(ct);
    }

    public async Task<IReadOnlyList<NormalizedTick>> GetRecentAsync(string? ticker, int limit, CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = string.IsNullOrWhiteSpace(ticker)
            ? $"SELECT ticker, price, volume, ts, source FROM {TableName} ORDER BY ts DESC LIMIT @limit"
            : $"SELECT ticker, price, volume, ts, source FROM {TableName} WHERE ticker = @ticker ORDER BY ts DESC LIMIT @limit";
        cmd.Parameters.AddWithValue("limit", limit);
        if (!string.IsNullOrWhiteSpace(ticker))
        {
            cmd.Parameters.AddWithValue("ticker", ticker);
        }

        var result = new List<NormalizedTick>(limit);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new NormalizedTick
            {
                Ticker = reader.GetString(0),
                Price = reader.GetDecimal(1),
                Volume = reader.GetDecimal(2),
                Timestamp = reader.GetFieldValue<DateTimeOffset>(3),
                Source = reader.GetString(4)
            });
        }

        result.Reverse(); // от старых к новым, удобно для графика
        return result;
    }

    public async Task<long> CountAsync(CancellationToken ct)
    {
        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT count(*) FROM {TableName}";
        return (long)(await cmd.ExecuteScalarAsync(ct))!;
    }
}

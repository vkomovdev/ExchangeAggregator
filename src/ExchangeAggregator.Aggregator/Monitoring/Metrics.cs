namespace ExchangeAggregator.Aggregator.Monitoring;

/// <summary>Счётчики на весь процесс, обновляются через Interlocked из множества конкурентных вызывающих.</summary>
public sealed class Metrics
{
    private long _received;
    private long _duplicates;
    private long _parseFailures;
    private long _written;
    private long _dbDropped;
    private long _reconnects;

    public void IncReceived() => Interlocked.Increment(ref _received);
    public void IncDuplicates() => Interlocked.Increment(ref _duplicates);
    public void IncParseFailures() => Interlocked.Increment(ref _parseFailures);
    public void AddWritten(int count) => Interlocked.Add(ref _written, count);
    public void AddDbDropped(int count) => Interlocked.Add(ref _dbDropped, count);
    public void IncReconnects() => Interlocked.Increment(ref _reconnects);

    public long Received => Interlocked.Read(ref _received);
    public long Duplicates => Interlocked.Read(ref _duplicates);
    public long ParseFailures => Interlocked.Read(ref _parseFailures);
    public long Written => Interlocked.Read(ref _written);
    public long DbDropped => Interlocked.Read(ref _dbDropped);
    public long Reconnects => Interlocked.Read(ref _reconnects);
}

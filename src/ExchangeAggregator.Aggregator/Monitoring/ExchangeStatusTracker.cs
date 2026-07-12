using System.Collections.Concurrent;

namespace ExchangeAggregator.Aggregator.Monitoring;

public enum ExchangeConnectionState
{
    Connecting,
    Connected,
    Reconnecting,
    Stopped
}

public sealed record ExchangeStatusSnapshot(
    string Name,
    ExchangeConnectionState State,
    DateTimeOffset? LastMessageAt,
    int ReconnectCount,
    string? LastError);

/// <summary>
/// Отслеживает текущее состояние подключения к каждой бирже для UI/мониторинга.
/// Обновляется коннекторами конкурентно (по одному на биржу), поэтому используется
/// потокобезопасный ConcurrentDictionary с неизменяемыми record-снимками на запись.
/// </summary>
public sealed class ExchangeStatusTracker
{
    private sealed class MutableStatus
    {
        public ExchangeConnectionState State;
        public DateTimeOffset? LastMessageAt;
        public int ReconnectCount;
        public string? LastError;
    }

    private readonly ConcurrentDictionary<string, MutableStatus> _statuses = new();

    private MutableStatus GetOrAdd(string name) => _statuses.GetOrAdd(name, _ => new MutableStatus());

    public void SetState(string name, ExchangeConnectionState state)
    {
        var status = GetOrAdd(name);
        lock (status) { status.State = state; }
    }

    public void RecordMessage(string name)
    {
        var status = GetOrAdd(name);
        lock (status) { status.LastMessageAt = DateTimeOffset.UtcNow; }
    }

    public void RecordReconnect(string name, string? error)
    {
        var status = GetOrAdd(name);
        lock (status)
        {
            status.ReconnectCount++;
            status.LastError = error;
        }
    }

    public IReadOnlyList<ExchangeStatusSnapshot> GetAll()
    {
        return _statuses.Select(kvp =>
        {
            var s = kvp.Value;
            lock (s)
            {
                return new ExchangeStatusSnapshot(kvp.Key, s.State, s.LastMessageAt, s.ReconnectCount, s.LastError);
            }
        }).OrderBy(s => s.Name).ToList();
    }
}

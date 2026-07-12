namespace ExchangeAggregator.Aggregator.Dedup;

public interface IDeduplicator
{
    /// <summary>
    /// Возвращает true и принимает ключ, если он не встречался в пределах окна
    /// дедупликации; возвращает false, если это дубликат. Потокобезопасен при
    /// конкурентных вызовах.
    /// </summary>
    bool TryAdmit(string key, DateTimeOffset now);

    /// <summary>Удаляет записи, чьё окно истекло, ограничивая рост памяти. Возвращает число удалённых.</summary>
    int PurgeExpired(DateTimeOffset now);
}

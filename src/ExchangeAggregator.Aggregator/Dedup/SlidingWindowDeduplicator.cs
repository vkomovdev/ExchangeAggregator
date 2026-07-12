using System.Collections.Concurrent;

namespace ExchangeAggregator.Aggregator.Dedup;

/// <summary>
/// Потокобезопасный дедупликатор со скользящим окном. Ключ считается дубликатом,
/// если он уже был принят в течение последнего <paramref name="window"/>. Реализован
/// как lock-free CAS-цикл поверх ConcurrentDictionary, чтобы множество коннекторов
/// могли вызывать TryAdmit конкурентно, не конкурируя за общую блокировку.
///
/// Память ограничивается периодической зачисткой (см. PurgeExpired), которую должен
/// регулярно вызывать фоновый сервис - иначе словарь рос бы бесконечно по мере
/// поступления новых ключей.
/// </summary>
public sealed class SlidingWindowDeduplicator(TimeSpan window) : IDeduplicator
{
    private readonly ConcurrentDictionary<string, long> _expiryByKey = new();

    public bool TryAdmit(string key, DateTimeOffset now)
    {
        var nowTicks = now.UtcTicks;
        var newExpiry = now.Add(window).UtcTicks;

        while (true)
        {
            if (_expiryByKey.TryGetValue(key, out var existingExpiry))
            {
                if (existingExpiry > nowTicks)
                {
                    return false; // всё ещё в пределах окна: дубликат
                }

                // Запись истекла: пробуем атомарно её обновить. Если параллельно
                // сюда попал другой поток - повторяем, результат должен быть согласованным.
                if (_expiryByKey.TryUpdate(key, newExpiry, existingExpiry))
                {
                    return true;
                }

                continue;
            }

            if (_expiryByKey.TryAdd(key, newExpiry))
            {
                return true;
            }

            // Другой поток вставил запись конкурентно между TryGetValue и TryAdd; повторяем.
        }
    }

    public int PurgeExpired(DateTimeOffset now)
    {
        var nowTicks = now.UtcTicks;
        var removed = 0;
        foreach (var (key, expiry) in _expiryByKey)
        {
            if (expiry <= nowTicks && _expiryByKey.TryRemove(new KeyValuePair<string, long>(key, expiry)))
            {
                removed++;
            }
        }
        return removed;
    }

    public int Count => _expiryByKey.Count;
}

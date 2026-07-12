using ExchangeAggregator.Aggregator.Dedup;

namespace ExchangeAggregator.Tests.Dedup;

public class SlidingWindowDeduplicatorTests
{
    [Fact]
    public void TryAdmit_SameKeyWithinWindow_SecondCallIsRejected()
    {
        var dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(5));
        var now = DateTimeOffset.UtcNow;

        Assert.True(dedup.TryAdmit("k1", now));
        Assert.False(dedup.TryAdmit("k1", now.AddSeconds(1)));
    }

    [Fact]
    public void TryAdmit_SameKeyAfterWindowExpires_IsAdmittedAgain()
    {
        var dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(5));
        var now = DateTimeOffset.UtcNow;

        Assert.True(dedup.TryAdmit("k1", now));
        Assert.True(dedup.TryAdmit("k1", now.AddSeconds(6)));
    }

    [Fact]
    public void PurgeExpired_RemovesOnlyEntriesPastTheirWindow()
    {
        var dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(5));
        var now = DateTimeOffset.UtcNow;

        dedup.TryAdmit("expired", now);
        dedup.TryAdmit("still-fresh", now.AddSeconds(10));

        var removed = dedup.PurgeExpired(now.AddSeconds(10).AddMilliseconds(1));

        Assert.Equal(1, removed);
        // "still-fresh" всё ещё в пределах своего окна относительно `now`, поэтому
        // при повторном появлении сразу же он должен считаться дубликатом.
        Assert.False(dedup.TryAdmit("still-fresh", now.AddSeconds(10).AddMilliseconds(1)));
    }

    /// <summary>
    /// Ломающий сценарий: много потоков конкурентно бьют по TryAdmit с смесью
    /// различных и совпадающих ключей. Выиграть должен ровно один вызывающий на
    /// каждый уникальный ключ - это свойство, которое должен гарантировать
    /// CAS-цикл в TryAdmit под конкуренцией, так что при ошибке мы увидим либо
    /// потерянные допуски (меньше winners, чем distinctKeys), либо двойные
    /// допуски (больше одного winner на ключ).
    /// </summary>
    [Fact]
    public async Task TryAdmit_ConcurrentWritesFromManyThreads_AdmitsEachDistinctKeyExactlyOnce()
    {
        var dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(30));
        const int distinctKeys = 200;
        const int attemptsPerKey = 50;
        var now = DateTimeOffset.UtcNow;

        var winners = new int[distinctKeys];

        var tasks = Enumerable.Range(0, distinctKeys * attemptsPerKey).Select(i => Task.Run(() =>
        {
            var keyIndex = i % distinctKeys;
            if (dedup.TryAdmit($"key-{keyIndex}", now))
            {
                Interlocked.Increment(ref winners[keyIndex]);
            }
        }));

        await Task.WhenAll(tasks);

        Assert.All(winners, w => Assert.Equal(1, w));
        Assert.Equal(distinctKeys, dedup.Count);
    }
}

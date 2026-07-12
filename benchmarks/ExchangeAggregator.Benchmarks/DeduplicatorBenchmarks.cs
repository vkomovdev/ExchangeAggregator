using BenchmarkDotNet.Attributes;
using ExchangeAggregator.Aggregator.Dedup;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Benchmarks;

/// <summary>
/// Однопоточная стоимость операций на горячем пути дедупликации: построение
/// самого ключа дедупликации и оба исхода TryAdmit (новый ключ vs. отказ по
/// уже виденному). См. DeduplicatorConcurrencyBenchmarks - поведение при
/// конкурентных писателях, то есть сценарий, который на самом деле важен для
/// CAS-based дизайна.
/// </summary>
[MemoryDiagnoser]
public class DeduplicatorBenchmarks
{
    private SlidingWindowDeduplicator _dedup = null!;
    private readonly NormalizedTick _sampleTick = new()
    {
        Ticker = "AAPL",
        Price = 123.45m,
        Volume = 100m,
        Timestamp = DateTimeOffset.UtcNow,
        Source = "Bybit"
    };

    [IterationSetup]
    public void Setup() => _dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(5));

    [Benchmark(Baseline = true)]
    public string BuildDedupKey() => _sampleTick.DedupKey;

    [Benchmark]
    public bool TryAdmit_FreshKey()
    {
        var now = DateTimeOffset.UtcNow;
        return _dedup.TryAdmit(Guid.NewGuid().ToString(), now);
    }

    [Benchmark]
    public bool TryAdmit_AlreadySeenKey_RejectionPath()
    {
        var now = DateTimeOffset.UtcNow;
        _dedup.TryAdmit("stable-key", now);
        return _dedup.TryAdmit("stable-key", now);
    }
}

/// <summary>
/// Имитирует N коннекторов бирж, конкурентно записывающих разные тики
/// через один и тот же дедупликатор - сценарий, ради которого существует
/// CAS retry-цикл в SlidingWindowDeduplicator.TryAdmit. Вынесено отдельно от
/// DeduplicatorBenchmarks, чтобы перебор [Params] не размножал заодно и
/// однопоточные бенчмарки выше.
/// </summary>
[MemoryDiagnoser]
public class DeduplicatorConcurrencyBenchmarks
{
    private const int KeysPerThread = 2_000;

    private SlidingWindowDeduplicator _dedup = null!;

    [Params(1, 2, 4, 8)]
    public int Concurrency { get; set; }

    [IterationSetup]
    public void Setup() => _dedup = new SlidingWindowDeduplicator(TimeSpan.FromSeconds(5));

    [Benchmark]
    public void TryAdmit_ConcurrentDistinctKeys()
    {
        var now = DateTimeOffset.UtcNow;
        Parallel.For(0, Concurrency, new ParallelOptions { MaxDegreeOfParallelism = Concurrency }, t =>
        {
            for (var i = 0; i < KeysPerThread; i++)
            {
                _dedup.TryAdmit($"K-{t}-{i}", now);
            }
        });
    }
}

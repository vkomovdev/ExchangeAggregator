using BenchmarkDotNet.Attributes;
using ExchangeAggregator.Aggregator.Parsing;

namespace ExchangeAggregator.Benchmarks;

/// <summary>
/// Каждое входящее WebSocket-сообщение разбирается один раз в цикле чтения
/// коннектора, прежде чем попасть в общий пайплайн - при целевой нагрузке
/// (суммарно 500-1000 тиков/сек) это выполняется несколько сотен раз в секунду
/// на биржу, поэтому аллокации здесь важнее, чем чистое время CPU.
/// </summary>
[MemoryDiagnoser]
public class ParserBenchmarks
{
    private const string BybitMessage = """{"ticker":"AAPL","price":123.45,"volume":100,"timestampMs":1700000000000}""";
    private const string BinanceMessage = """{"symbol":"AAPL","p":"123.45","qty":100,"ts":"2026-07-12T10:00:00.123Z"}""";
    private const string PolygonMessage = """{"instrument":"AAPL","last":123.45,"size":100,"timestamp":1700000000.123}""";

    private readonly BybitQuoteParser _bybit = new();
    private readonly BinanceQuoteParser _binance = new();
    private readonly PolygonQuoteParser _polygon = new();

    [Benchmark(Baseline = true)]
    public bool Bybit_TryParse() => _bybit.TryParse(BybitMessage, out _);

    [Benchmark]
    public bool Binance_TryParse() => _binance.TryParse(BinanceMessage, out _);

    [Benchmark]
    public bool Polygon_TryParse() => _polygon.TryParse(PolygonMessage, out _);
}

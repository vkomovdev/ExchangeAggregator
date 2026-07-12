using ExchangeAggregator.Aggregator.Parsing;

namespace ExchangeAggregator.Tests.Parsing;

public class BinanceQuoteParserTests
{
    private readonly BinanceQuoteParser _parser = new();

    [Fact]
    public void TryParse_ValidMessage_ProducesNormalizedTick()
    {
        var raw = """{"symbol":"AAPL","p":"123.45","qty":100,"ts":"2026-07-12T10:00:00.123Z"}""";

        var ok = _parser.TryParse(raw, out var tick);

        Assert.True(ok);
        Assert.Equal("AAPL", tick.Ticker);
        Assert.Equal(123.45m, tick.Price);
        Assert.Equal(100m, tick.Volume);
        Assert.Equal("Binance", tick.Source);
        Assert.Equal(new DateTimeOffset(2026, 7, 12, 10, 0, 0, 123, TimeSpan.Zero), tick.Timestamp);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"symbol":"AAPL","p":"not-a-number","qty":1,"ts":"2026-07-12T10:00:00Z"}""")]
    [InlineData("""{"symbol":"AAPL","p":"1.0","qty":1,"ts":"not-a-date"}""")]
    [InlineData("""{"symbol":"AAPL","p":"1.0"}""")]
    public void TryParse_MalformedOrIncomplete_ReturnsFalse(string raw)
    {
        var ok = _parser.TryParse(raw, out _);

        Assert.False(ok);
    }
}

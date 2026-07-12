using ExchangeAggregator.Aggregator.Parsing;

namespace ExchangeAggregator.Tests.Parsing;

public class BybitQuoteParserTests
{
    private readonly BybitQuoteParser _parser = new();

    [Fact]
    public void TryParse_ValidMessage_ProducesNormalizedTick()
    {
        var raw = """{"ticker":"AAPL","price":123.45,"volume":100,"timestampMs":1700000000000}""";

        var ok = _parser.TryParse(raw, out var tick);

        Assert.True(ok);
        Assert.Equal("AAPL", tick.Ticker);
        Assert.Equal(123.45m, tick.Price);
        Assert.Equal(100m, tick.Volume);
        Assert.Equal("Bybit", tick.Source);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000000000), tick.Timestamp);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"ticker":"AAPL"}""")]
    [InlineData("""{"ticker":"","price":1,"volume":1,"timestampMs":1}""")]
    public void TryParse_MalformedOrIncomplete_ReturnsFalse(string raw)
    {
        var ok = _parser.TryParse(raw, out _);

        Assert.False(ok);
    }
}

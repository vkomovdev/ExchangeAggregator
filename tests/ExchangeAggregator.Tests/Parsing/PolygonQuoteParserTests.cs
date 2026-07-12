using ExchangeAggregator.Aggregator.Parsing;

namespace ExchangeAggregator.Tests.Parsing;

public class PolygonQuoteParserTests
{
    private readonly PolygonQuoteParser _parser = new();

    [Fact]
    public void TryParse_ValidMessage_ProducesNormalizedTick()
    {
        var raw = """{"instrument":"AAPL","last":123.45,"size":100,"timestamp":1700000000.123}""";

        var ok = _parser.TryParse(raw, out var tick);

        Assert.True(ok);
        Assert.Equal("AAPL", tick.Ticker);
        Assert.Equal(123.45m, tick.Price);
        Assert.Equal(100m, tick.Volume);
        Assert.Equal("Polygon", tick.Source);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1700000000123), tick.Timestamp);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"instrument":"AAPL"}""")]
    [InlineData("""{"instrument":"","last":1,"size":1,"timestamp":1.0}""")]
    public void TryParse_MalformedOrIncomplete_ReturnsFalse(string raw)
    {
        var ok = _parser.TryParse(raw, out _);

        Assert.False(ok);
    }
}

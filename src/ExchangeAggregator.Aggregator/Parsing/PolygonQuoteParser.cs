using System.Text.Json;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Parsing;

/// <summary>{"instrument":"AAPL","last":123.45,"size":100,"timestamp":1690000000.123} (fractional Unix seconds)</summary>
public sealed class PolygonQuoteParser : IQuoteParser
{
    public string Name => "Polygon";

    public bool TryParse(string rawMessage, out NormalizedTick tick)
    {
        tick = null!;
        try
        {
            using var doc = JsonDocument.Parse(rawMessage);
            var root = doc.RootElement;

            var ticker = root.GetProperty("instrument").GetString();
            var price = root.GetProperty("last").GetDecimal();
            var volume = root.GetProperty("size").GetDecimal();
            var timestampSeconds = root.GetProperty("timestamp").GetDouble();

            if (string.IsNullOrWhiteSpace(ticker)) return false;

            var millis = (long)Math.Round(timestampSeconds * 1000.0);

            tick = new NormalizedTick
            {
                Ticker = ticker,
                Price = price,
                Volume = volume,
                Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(millis),
                Source = Name
            };
            return true;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }
}

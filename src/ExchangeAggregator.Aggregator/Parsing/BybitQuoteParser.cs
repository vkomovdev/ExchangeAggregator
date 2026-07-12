using System.Text.Json;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Parsing;

/// <summary>{"ticker":"AAPL","price":123.45,"volume":100,"timestampMs":1690000000000}</summary>
public sealed class BybitQuoteParser : IQuoteParser
{
    public string Name => "Bybit";

    public bool TryParse(string rawMessage, out NormalizedTick tick)
    {
        tick = null!;
        try
        {
            using var doc = JsonDocument.Parse(rawMessage);
            var root = doc.RootElement;

            var ticker = root.GetProperty("ticker").GetString();
            var price = root.GetProperty("price").GetDecimal();
            var volume = root.GetProperty("volume").GetDecimal();
            var timestampMs = root.GetProperty("timestampMs").GetInt64();

            if (string.IsNullOrWhiteSpace(ticker)) return false;

            tick = new NormalizedTick
            {
                Ticker = ticker,
                Price = price,
                Volume = volume,
                Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs),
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

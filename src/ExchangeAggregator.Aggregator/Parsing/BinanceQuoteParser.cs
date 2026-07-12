using System.Globalization;
using System.Text.Json;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Parsing;

/// <summary>{"symbol":"AAPL","p":"123.45","qty":100,"ts":"2026-07-12T10:00:00.123Z"}</summary>
public sealed class BinanceQuoteParser : IQuoteParser
{
    public string Name => "Binance";

    public bool TryParse(string rawMessage, out NormalizedTick tick)
    {
        tick = null!;
        try
        {
            using var doc = JsonDocument.Parse(rawMessage);
            var root = doc.RootElement;

            var ticker = root.GetProperty("symbol").GetString();
            var priceStr = root.GetProperty("p").GetString();
            var volume = root.GetProperty("qty").GetDecimal();
            var tsStr = root.GetProperty("ts").GetString();

            if (string.IsNullOrWhiteSpace(ticker) || string.IsNullOrWhiteSpace(priceStr) || string.IsNullOrWhiteSpace(tsStr))
                return false;

            if (!decimal.TryParse(priceStr, NumberStyles.Number, CultureInfo.InvariantCulture, out var price))
                return false;

            if (!DateTimeOffset.TryParse(tsStr, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var timestamp))
                return false;

            tick = new NormalizedTick
            {
                Ticker = ticker,
                Price = price,
                Volume = volume,
                Timestamp = timestamp,
                Source = Name
            };
            return true;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }
}

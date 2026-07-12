using System.Text.Json;
using System.Globalization;

namespace ExchangeAggregator.Simulator.Profiles;

/// <summary>
/// Формат "Binance": цена строкой, "qty" вместо volume,
/// таймстамп строкой в ISO-8601. Имена полей и типы намеренно отличаются от Bybit.
/// {"symbol":"AAPL","p":"123.45","qty":100,"ts":"2026-07-12T10:00:00.123Z"}
/// </summary>
public sealed class BinanceProfile : IExchangeProfile
{
    public string Name => "Binance";

    public string FormatMessage(SimulatedQuote quote) => JsonSerializer.Serialize(new
    {
        symbol = quote.Ticker,
        p = quote.Price.ToString(CultureInfo.InvariantCulture),
        qty = quote.Volume,
        ts = quote.Timestamp.ToString("O")
    });
}

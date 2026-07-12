using System.Text.Json;

namespace ExchangeAggregator.Simulator.Profiles;

/// <summary>
/// Формат "Bybit": цена числом, таймстамп в миллисекундах Unix-времени.
/// {"ticker":"AAPL","price":123.45,"volume":100,"timestampMs":1690000000000}
/// </summary>
public sealed class BybitProfile : IExchangeProfile
{
    public string Name => "Bybit";

    public string FormatMessage(SimulatedQuote quote) => JsonSerializer.Serialize(new
    {
        ticker = quote.Ticker,
        price = quote.Price,
        volume = quote.Volume,
        timestampMs = quote.Timestamp.ToUnixTimeMilliseconds()
    });
}

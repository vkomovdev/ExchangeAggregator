using System.Text.Json;

namespace ExchangeAggregator.Simulator.Profiles;

/// <summary>
/// Формат "Polygon": поля "last"/"size", таймстамп в дробных секундах Unix-времени.
/// {"instrument":"AAPL","last":123.45,"size":100,"timestamp":1690000000.123}
/// </summary>
public sealed class PolygonProfile : IExchangeProfile
{
    public string Name => "Polygon";

    public string FormatMessage(SimulatedQuote quote) => JsonSerializer.Serialize(new
    {
        instrument = quote.Ticker,
        last = quote.Price,
        size = quote.Volume,
        timestamp = quote.Timestamp.ToUnixTimeMilliseconds() / 1000.0
    });
}

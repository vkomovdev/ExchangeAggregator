using ExchangeAggregator.Aggregator.Parsing;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Tests.Connectivity;

/// <summary>Парсер только для тестов: считает само сырое сообщение тикером - для простых проверок.</summary>
public sealed class PassthroughParser : IQuoteParser
{
    public string Name => "Test";

    public bool TryParse(string rawMessage, out NormalizedTick tick)
    {
        tick = new NormalizedTick
        {
            Ticker = rawMessage,
            Price = 1,
            Volume = 1,
            Timestamp = DateTimeOffset.UtcNow,
            Source = Name
        };
        return true;
    }
}

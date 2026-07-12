using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Parsing;

/// <summary>
/// Разбирает сырое сообщение конкретной биржи в унифицированный вид NormalizedTick.
/// Чтобы добавить новую биржу: реализовать этот интерфейс, назвать его именем биржи
/// и добавить одну запись в конфигурацию - больше нигде в коде менять ничего не нужно.
/// </summary>
public interface IQuoteParser
{
    /// <summary>Должно совпадать с соответствующим ExchangeEndpointOptions.Name.</summary>
    string Name { get; }

    bool TryParse(string rawMessage, out NormalizedTick tick);
}

namespace ExchangeAggregator.Aggregator.Parsing;

/// <summary>
/// Находит нужный IQuoteParser для биржи по имени. Все зарегистрированные парсеры
/// собираются через DI, поэтому подключение новой биржи - это одна строка регистрации в DI.
/// </summary>
public sealed class QuoteParserRegistry
{
    private readonly Dictionary<string, IQuoteParser> _byName;

    public QuoteParserRegistry(IEnumerable<IQuoteParser> parsers)
    {
        _byName = parsers.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IQuoteParser Resolve(string exchangeName)
    {
        if (_byName.TryGetValue(exchangeName, out var parser)) return parser;
        throw new InvalidOperationException(
            $"No IQuoteParser registered for exchange '{exchangeName}'. Known parsers: {string.Join(", ", _byName.Keys)}");
    }
}

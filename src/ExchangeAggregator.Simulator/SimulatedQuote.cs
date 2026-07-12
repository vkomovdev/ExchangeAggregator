namespace ExchangeAggregator.Simulator;

/// <summary>
/// Внутреннее представление сгенерированной котировки, не зависящее от формата,
/// до её сериализации в формат конкретной биржи.
/// </summary>
public sealed record SimulatedQuote(string Ticker, decimal Price, decimal Volume, DateTimeOffset Timestamp);

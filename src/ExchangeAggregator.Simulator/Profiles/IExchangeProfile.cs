namespace ExchangeAggregator.Simulator.Profiles;

/// <summary>
/// Форматирует сгенерированную котировку в собственный формат конкретной биржи.
/// Добавление нового имитатора биржи означает добавление новой реализации здесь -
/// больше ничего в имитаторе менять не нужно.
/// </summary>
public interface IExchangeProfile
{
    string Name { get; }
    string FormatMessage(SimulatedQuote quote);
}

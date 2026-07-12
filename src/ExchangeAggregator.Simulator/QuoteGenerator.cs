namespace ExchangeAggregator.Simulator;

/// <summary>
/// Генерирует поток котировок по случайному блужданию для фиксированного набора тикеров.
/// Намеренно не потокобезопасен: Next() вызывается только из единственного цикла рассылки.
/// </summary>
public sealed class QuoteGenerator(IReadOnlyList<string> tickers)
{
    private readonly Random _random = new();
    private readonly Dictionary<string, decimal> _lastPrices =
        tickers.ToDictionary(t => t, _ => (decimal)Random.Shared.Next(50, 500));

    public SimulatedQuote Next()
    {
        var ticker = tickers[_random.Next(tickers.Count)];
        var drift = (decimal)(_random.NextDouble() - 0.5) * 0.5m;
        var newPrice = Math.Max(1m, _lastPrices[ticker] + drift);
        _lastPrices[ticker] = newPrice;

        var volume = _random.Next(1, 1000);
        return new SimulatedQuote(ticker, Math.Round(newPrice, 2), volume, DateTimeOffset.UtcNow);
    }
}

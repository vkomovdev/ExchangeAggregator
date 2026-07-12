namespace ExchangeAggregator.Common;

/// <summary>
/// Унифицированное внутреннее представление одной котировки биржи после парсинга
/// и нормализации из специфичного для конкретной биржи формата.
/// </summary>
public sealed record NormalizedTick
{
    public required string Ticker { get; init; }
    public required decimal Price { get; init; }
    public required decimal Volume { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public required string Source { get; init; }

    /// <summary>
    /// Ключ дедупликации. Два тика с одного источника, по одному и тому же
    /// инструменту, с одинаковым таймстампом от биржи и одинаковыми
    /// ценой/объёмом считаются одним и тем же событием (например,
    /// повторно присланный дубликат после переподключения).
    /// </summary>
    public string DedupKey => $"{Source}|{Ticker}|{Timestamp:O}|{Price}|{Volume}";
}

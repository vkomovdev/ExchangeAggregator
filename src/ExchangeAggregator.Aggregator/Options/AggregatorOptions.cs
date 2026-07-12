namespace ExchangeAggregator.Aggregator.Options;

public sealed class ExchangeEndpointOptions
{
    /// <summary>Должно совпадать с IQuoteParser.Name (например, "Bybit", "Binance", "Polygon").</summary>
    public required string Name { get; init; }
    public required string Uri { get; init; }
}

public sealed class AggregatorOptions
{
    public List<ExchangeEndpointOptions> Exchanges { get; init; } = [];

    /// <summary>Дубликаты тиков (с одинаковым ключом дедупликации), увиденные в этом окне, отбрасываются.</summary>
    public int DedupWindowSeconds { get; init; } = 5;

    /// <summary>Если данных по соединению нет столько времени - считаем его зависшим и принудительно переподключаемся.</summary>
    public int IdleTimeoutSeconds { get; init; } = 10;

    public int ReconnectBaseDelayMs { get; init; } = 500;
    public int ReconnectMaxDelayMs { get; init; } = 30_000;

    /// <summary>Ограниченная ёмкость каналов ingest/storage - обеспечивает backpressure.</summary>
    public int ChannelCapacity { get; init; } = 20_000;

    public int BatchMaxSize { get; init; } = 200;
    public int BatchMaxDelayMs { get; init; } = 500;

    /// <summary>Сколько раз повторить неудавшийся батч, прежде чем отправить его в overflow-буфер.</summary>
    public int DbMaxRetries { get; init; } = 3;
    public int DbRetryBaseDelayMs { get; init; } = 200;

    /// <summary>Лимит батчей, хранимых в памяти в ожидании восстановления БД; сверх лимита тики отбрасываются со счётчиком.</summary>
    public int OverflowBufferCapacity { get; init; } = 50;

    public int MetricsIntervalSeconds { get; init; } = 5;

    /// <summary>Сколько времени graceful shutdown ждёт дозаписи ещё не сохранённых тиков в БД.</summary>
    public int ShutdownDrainTimeoutSeconds { get; init; } = 15;

    public required string PostgresConnectionString { get; init; }

    // Пусто по умолчанию из-за того же биндер-гочи, что и в SimulatorOptions.Tickers
    // (см. комментарий там): непустой массив по умолчанию задваивается при биндинге
    // конфигурации. Откат к дефолтным origins - в Program.cs.
    public string[] UiCorsOrigins { get; init; } = [];
}

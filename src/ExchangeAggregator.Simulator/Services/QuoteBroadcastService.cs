using ExchangeAggregator.Simulator.Profiles;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Simulator.Services;

public sealed class SimulatorOptions
{
    public static readonly string[] DefaultTickers = ["AAPL", "MSFT", "GOOG", "TSLA", "AMZN"];

    public string Profile { get; set; } = "Bybit";
    public int RatePerSecond { get; set; } = 250;

    // Намеренно оставлено пустым по умолчанию: биндер конфигурации дописывает
    // элементы к уже заполненному массиву по умолчанию, а не заменяет его,
    // поэтому здесь пусто, а в коде - откат к DefaultTickers, если не задано.
    public string[] Tickers { get; set; } = [];
}

/// <summary>
/// Управляет потоком котировок: генерирует котировку, рассылает её всем подключённым
/// клиентам и применяет любой отложенный запрос на внесение сбоя на каждом тике.
/// </summary>
public sealed class QuoteBroadcastService(
    IExchangeProfile profile,
    ConnectionRegistry registry,
    FaultController faults,
    IOptions<SimulatorOptions> options,
    ILogger<QuoteBroadcastService> logger) : BackgroundService
{
    private readonly QuoteGenerator _generator = new(
        options.Value.Tickers.Length > 0 ? options.Value.Tickers : SimulatorOptions.DefaultTickers);
    private readonly RecentQuoteBuffer _recent = new(64);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rate = Math.Max(1, options.Value.RatePerSecond);
        var interval = TimeSpan.FromSeconds(1.0 / rate);
        logger.LogInformation("{Profile} simulator streaming at ~{Rate} ticks/sec", profile.Name, rate);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (faults.IsPaused)
                {
                    await Task.Delay(200, stoppingToken);
                    continue;
                }

                var quote = _generator.Next();
                _recent.Add(quote);
                await registry.BroadcastAsync(profile.FormatMessage(quote), stoppingToken);

                if (faults.ConsumeDuplicateRequest(out var dupCount))
                {
                    logger.LogWarning("Fault injection: replaying {Count} duplicate quote(s)", dupCount);
                    foreach (var dup in _recent.TakeLast(dupCount))
                    {
                        await registry.BroadcastAsync(profile.FormatMessage(dup), stoppingToken);
                    }
                }

                if (faults.ConsumeDisconnectRequest())
                {
                    logger.LogWarning("Fault injection: forcibly closing {Count} connection(s)", registry.Count);
                    await registry.CloseAllAsync(stoppingToken);
                }

                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}

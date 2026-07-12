using ExchangeAggregator.Aggregator.Monitoring;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Aggregator.Parsing;
using ExchangeAggregator.Aggregator.Pipeline;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Connectivity;

/// <summary>
/// Владеет одним ExchangeConnector на каждую настроенную биржу и запускает их все
/// конкурентно и независимо друг от друга. Падение или бесконечный цикл переподключения
/// в одном коннекторе не может остановить или заблокировать любой другой - каждый
/// работает как своя собственная Task, а сам ExchangeConnector никогда не выпускает
/// исключение из RunAsync, кроме как при отмене.
/// </summary>
public sealed class ExchangeSupervisor(
    TickChannels channels,
    QuoteParserRegistry parsers,
    Metrics metrics,
    ExchangeStatusTracker statusTracker,
    IOptions<AggregatorOptions> options,
    ILoggerFactory loggerFactory) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var exchanges = options.Value.Exchanges;
        if (exchanges.Count == 0)
        {
            loggerFactory.CreateLogger<ExchangeSupervisor>().LogWarning("No exchanges configured - nothing to connect to");
            return;
        }

        var tasks = exchanges.Select(endpoint =>
        {
            var connector = new ExchangeConnector(
                endpoint,
                parsers.Resolve(endpoint.Name),
                channels.Ingest.Writer,
                metrics,
                options.Value,
                statusTracker,
                loggerFactory.CreateLogger<ExchangeConnector>());

            return RunIsolatedAsync(connector, endpoint.Name, stoppingToken);
        }).ToList();

        try
        {
            await Task.WhenAll(tasks);
        }
        finally
        {
            // Все коннекторы перестали производить данные - сигнализируем дальше по
            // потоку, что новых тиков не будет, чтобы пайплайн смог дочитать и завершиться.
            channels.Ingest.Writer.TryComplete();
        }
    }

    private async Task RunIsolatedAsync(ExchangeConnector connector, string exchangeName, CancellationToken ct)
    {
        try
        {
            await connector.RunAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // ожидаемо при остановке
        }
        catch (Exception ex)
        {
            // На всякий случай: ExchangeConnector уже перехватывает свои ошибки внутри себя
            // и не бросает исключения, кроме как при отмене, но баг здесь не должен
            // молча убить задачу этого коннектора или остаться незамеченным.
            loggerFactory.CreateLogger<ExchangeSupervisor>()
                .LogError(ex, "[{Exchange}] Connector task terminated unexpectedly", exchangeName);
        }
    }
}

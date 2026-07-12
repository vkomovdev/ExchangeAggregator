using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using ExchangeAggregator.Aggregator.Connectivity;
using ExchangeAggregator.Aggregator.Monitoring;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace ExchangeAggregator.Tests.Connectivity;

/// <summary>
/// Ломающий сценарий: соединение с одной биржей многократно разрывается, пока
/// параллельно работает второе, здоровое соединение. Коннектор нестабильной
/// биржи должен переподключаться (более одного раза) с backoff, а здоровый
/// коннектор - и это как раз то место, где легко ошибиться - должен всё это
/// время продолжать доставлять тики, совершенно не завися от цикла
/// переподключения другого коннектора.
/// </summary>
public class ExchangeConnectorReconnectTests
{
    [Fact]
    public async Task FlakyExchange_ReconnectsRepeatedly_WithoutStallingTheHealthyExchange()
    {
        await using var healthy = new FakeExchangeServer();
        await using var flaky = new FakeExchangeServer();

        var options = new AggregatorOptions
        {
            PostgresConnectionString = "unused",
            IdleTimeoutSeconds = 3600, // фактически отключено: этот тест проверяет явные разрывы, а не обнаружение простоя
            ReconnectBaseDelayMs = 30,
            ReconnectMaxDelayMs = 100
        };

        var channel = Channel.CreateUnbounded<NormalizedTick>();
        var metrics = new Metrics();
        var statusTracker = new ExchangeStatusTracker();
        var parser = new PassthroughParser();
        var received = new ConcurrentBag<NormalizedTick>();
        var readerTask = Task.Run(async () =>
        {
            await foreach (var tick in channel.Reader.ReadAllAsync())
            {
                received.Add(tick);
            }
        });

        var healthyConnector = new ExchangeConnector(
            new ExchangeEndpointOptions { Name = "Healthy", Uri = healthy.Uri },
            parser, channel.Writer, metrics, options, statusTracker, NullLogger<ExchangeConnector>.Instance);
        var flakyConnector = new ExchangeConnector(
            new ExchangeEndpointOptions { Name = "Flaky", Uri = flaky.Uri },
            parser, channel.Writer, metrics, options, statusTracker, NullLogger<ExchangeConnector>.Instance);

        using var cts = new CancellationTokenSource();
        var healthyTask = healthyConnector.RunAsync(cts.Token);
        var flakyTask = flakyConnector.RunAsync(cts.Token);

        try
        {
            await WaitUntilAsync(() => healthy.ConnectedClientCount == 1 && flaky.ConnectedClientCount == 1);

            // Базовый случай: обе биржи доставляют данные.
            await healthy.BroadcastAsync("HEALTHY-0");
            await flaky.BroadcastAsync("FLAKY-0");
            await WaitUntilAsync(() => Has(received, "HEALTHY-0") && Has(received, "FLAKY-0"));

            // Первый сбой только на нестабильной бирже.
            await flaky.DisconnectAllAsync();

            // Здоровая биржа должна продолжать работать, пока другая переподключается.
            await healthy.BroadcastAsync("HEALTHY-1");
            await WaitUntilAsync(() => Has(received, "HEALTHY-1"));

            await WaitUntilAsync(() => flaky.ConnectedClientCount == 1, timeoutMs: 5000);
            await flaky.BroadcastAsync("FLAKY-1");
            await WaitUntilAsync(() => Has(received, "FLAKY-1"));

            // Второй сбой: переподключение должно работать больше одного раза, а не только в первый.
            await flaky.DisconnectAllAsync();
            await healthy.BroadcastAsync("HEALTHY-2");
            await WaitUntilAsync(() => Has(received, "HEALTHY-2"));

            await WaitUntilAsync(() => flaky.ConnectedClientCount == 1, timeoutMs: 5000);
            await flaky.BroadcastAsync("FLAKY-2");
            await WaitUntilAsync(() => Has(received, "FLAKY-2"));

            Assert.True(metrics.Reconnects >= 2, $"expected at least 2 reconnects, got {metrics.Reconnects}");
            Assert.True(Has(received, "HEALTHY-0") && Has(received, "HEALTHY-1") && Has(received, "HEALTHY-2"),
                "healthy exchange stalled or lost ticks while the flaky exchange was reconnecting");
        }
        finally
        {
            cts.Cancel();
            channel.Writer.TryComplete();
            await Task.WhenAll(Swallow(healthyTask), Swallow(flakyTask), Swallow(readerTask));
        }
    }

    private static bool Has(ConcurrentBag<NormalizedTick> bag, string ticker) => bag.Any(t => t.Ticker == ticker);

    private static async Task Swallow(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 2000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs)
            {
                throw new TimeoutException($"Condition not met within {timeoutMs}ms");
            }
            await Task.Delay(20);
        }
    }
}

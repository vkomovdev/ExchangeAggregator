using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;
using ExchangeAggregator.Aggregator.Monitoring;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Aggregator.Parsing;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Connectivity;

/// <summary>
/// Управляет полным жизненным циклом WebSocket-соединения с одной биржей: подключение,
/// чтение, обнаружение простаивающих/зависших соединений и переподключение с
/// экспоненциальным backoff. Один экземпляр на каждую настроенную биржу; сбой или
/// разрыв здесь никак не затрагивает коннектор любой другой биржи.
/// </summary>
public sealed class ExchangeConnector(
    ExchangeEndpointOptions endpoint,
    IQuoteParser parser,
    ChannelWriter<NormalizedTick> ingestWriter,
    Metrics metrics,
    AggregatorOptions options,
    ExchangeStatusTracker statusTracker,
    ILogger<ExchangeConnector> logger)
{
    private DateTimeOffset _lastMessageAt = DateTimeOffset.UtcNow;

    /// <summary>Работает до отмены <paramref name="ct"/>, при сбое переподключается бесконечно.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var attempt = 0;

        while (!ct.IsCancellationRequested)
        {
            using var socket = new ClientWebSocket();
            string? lastError = null;
            try
            {
                statusTracker.SetState(endpoint.Name, ExchangeConnectionState.Connecting);
                logger.LogInformation("[{Exchange}] Connecting to {Uri} (attempt {Attempt})", endpoint.Name, endpoint.Uri, attempt + 1);
                await socket.ConnectAsync(new Uri(endpoint.Uri), ct);
                logger.LogInformation("[{Exchange}] Connected", endpoint.Name);
                statusTracker.SetState(endpoint.Name, ExchangeConnectionState.Connected);
                statusTracker.RecordMessage(endpoint.Name);
                attempt = 0; // сбрасываем backoff только после успешного подключения
                _lastMessageAt = DateTimeOffset.UtcNow;

                using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var watchdogTask = RunIdleWatchdogAsync(idleCts);
                var receiveTask = ReceiveLoopAsync(socket, idleCts.Token, ct);

                await Task.WhenAny(watchdogTask, receiveTask);
                await idleCts.CancelAsync();
                await Task.WhenAll(SwallowCancellation(watchdogTask), SwallowCancellation(receiveTask));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[{Exchange}] Connection error", endpoint.Name);
                lastError = ex.Message;
            }
            finally
            {
                if (socket.State == WebSocketState.Open)
                {
                    try
                    {
                        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "shutdown", CancellationToken.None);
                    }
                    catch
                    {
                        // делаем всё возможное; соединение всё равно будет отброшено
                    }
                }
            }

            if (ct.IsCancellationRequested) break;

            metrics.IncReconnects();
            statusTracker.SetState(endpoint.Name, ExchangeConnectionState.Reconnecting);
            statusTracker.RecordReconnect(endpoint.Name, lastError);
            attempt++;
            var delay = ComputeBackoffDelay(attempt);
            logger.LogInformation("[{Exchange}] Reconnecting in {Delay}ms", endpoint.Name, delay.TotalMilliseconds);
            try
            {
                await Task.Delay(delay, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        statusTracker.SetState(endpoint.Name, ExchangeConnectionState.Stopped);
        logger.LogInformation("[{Exchange}] Connector stopped", endpoint.Name);
    }

    private async Task ReceiveLoopAsync(ClientWebSocket socket, CancellationToken idleLinkedToken, CancellationToken shutdownToken)
    {
        var buffer = new byte[16 * 1024];
        var messageBuffer = new ArraySegment<byte>(buffer);

        while (socket.State == WebSocketState.Open && !idleLinkedToken.IsCancellationRequested)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(messageBuffer, idleLinkedToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    logger.LogInformation("[{Exchange}] Server closed connection: {Status} {Description}", endpoint.Name, result.CloseStatus, result.CloseStatusDescription);
                    return;
                }
                ms.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            _lastMessageAt = DateTimeOffset.UtcNow;
            statusTracker.RecordMessage(endpoint.Name);
            var text = Encoding.UTF8.GetString(ms.ToArray());

            if (parser.TryParse(text, out var tick))
            {
                if (!ingestWriter.TryWrite(tick))
                {
                    // Канал Ingest заполнен (backpressure ниже по потоку) - применяем
                    // backpressure и к этому коннектору, вместо того чтобы молча отбросить тик.
                    await ingestWriter.WriteAsync(tick, shutdownToken);
                }
            }
            else
            {
                metrics.IncParseFailures();
                logger.LogWarning("[{Exchange}] Failed to parse message: {Message}", endpoint.Name, Truncate(text));
            }
        }
    }

    private async Task RunIdleWatchdogAsync(CancellationTokenSource idleCts)
    {
        var idleTimeout = TimeSpan.FromSeconds(options.IdleTimeoutSeconds);
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
            while (await timer.WaitForNextTickAsync(idleCts.Token))
            {
                if (DateTimeOffset.UtcNow - _lastMessageAt > idleTimeout)
                {
                    logger.LogWarning("[{Exchange}] No data for {Timeout}s - treating connection as hung, forcing reconnect",
                        endpoint.Name, idleTimeout.TotalSeconds);
                    await idleCts.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // норма: либо идёт остановка, либо раньше завершился цикл чтения
        }
    }

    private TimeSpan ComputeBackoffDelay(int attempt)
    {
        var baseDelay = options.ReconnectBaseDelayMs;
        var maxDelay = options.ReconnectMaxDelayMs;
        var exponential = Math.Min(maxDelay, baseDelay * Math.Pow(2, attempt - 1));
        var jitter = Random.Shared.Next(0, 250);
        return TimeSpan.FromMilliseconds(Math.Min(maxDelay, exponential + jitter));
    }

    private static async Task SwallowCancellation(Task task)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static string Truncate(string s) => s.Length <= 200 ? s : s[..200] + "...";
}

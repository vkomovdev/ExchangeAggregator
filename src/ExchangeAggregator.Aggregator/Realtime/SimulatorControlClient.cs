using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Common;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Realtime;

/// <summary>
/// Проксирует команды внесения сбоя (disconnect/duplicate/pause) от UI-панели
/// управления к control-эндпоинту нужного имитатора биржи. Открывает
/// короткоживущее WebSocket-соединение на каждую команду - это редкая,
/// управляемая вручную операция, а не часть горячего пути, поэтому простоты
/// ради не держим постоянное соединение.
/// </summary>
public sealed class SimulatorControlClient(IOptions<AggregatorOptions> options)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SendAsync(string exchangeName, string command, int count, int seconds, CancellationToken ct)
    {
        var endpoint = options.Value.Exchanges.FirstOrDefault(e =>
            string.Equals(e.Name, exchangeName, StringComparison.OrdinalIgnoreCase));

        if (endpoint is null)
        {
            throw new ArgumentException($"Unknown exchange '{exchangeName}'");
        }

        // endpoint.Uri указывает на .../stream - control-эндпоинт того же имитатора
        // всегда лежит рядом, по пути /control.
        var streamUri = new Uri(endpoint.Uri);
        var controlUri = new UriBuilder(streamUri) { Path = "/control" }.Uri;

        using var socket = new ClientWebSocket();
        await socket.ConnectAsync(controlUri, ct);

        var payload = JsonSerializer.Serialize(new FaultCommand { Command = command, Count = count, Seconds = seconds }, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(payload);
        await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
    }
}

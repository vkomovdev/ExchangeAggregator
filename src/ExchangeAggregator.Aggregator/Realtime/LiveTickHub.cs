using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ExchangeAggregator.Common;

namespace ExchangeAggregator.Aggregator.Realtime;

/// <summary>
/// Рассылает нормализованные тики UI-клиентам, подключённым по WebSocket
/// (/ws/live), для живых графиков в дашборде. Не участвует в основном
/// пайплайне обработки - это чисто наблюдательный побочный канал: сбой или
/// переполнение здесь никогда не должно влиять на прод-путь тика к БД,
/// поэтому запись в сокеты клиентов - best-effort, без backpressure.
/// Потокобезопасен: клиенты могут подключаться/отключаться конкурентно с рассылкой.
/// </summary>
public sealed class LiveTickHub
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();

    public Guid Add(WebSocket socket)
    {
        var id = Guid.NewGuid();
        _clients[id] = socket;
        return id;
    }

    public void Remove(Guid id) => _clients.TryRemove(id, out _);

    public int ClientCount => _clients.Count;

    public void Publish(NormalizedTick tick)
    {
        if (_clients.IsEmpty) return;

        var json = JsonSerializer.Serialize(tick, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);

        foreach (var (id, socket) in _clients)
        {
            if (socket.State != WebSocketState.Open)
            {
                _clients.TryRemove(id, out _);
                continue;
            }

            // Fire-and-forget по конструкции: UI-поток не должен блокировать или
            // замедлять критический путь дедупликации/записи. Ошибки просто
            // приводят к отключению этого клиента.
            _ = SendAsync(id, socket, bytes);
        }
    }

    private async Task SendAsync(Guid id, WebSocket socket, byte[] bytes)
    {
        try
        {
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        }
        catch
        {
            _clients.TryRemove(id, out _);
        }
    }
}

using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace ExchangeAggregator.Simulator.Services;

/// <summary>
/// Отслеживает текущие подключённые WebSocket-клиенты /stream и рассылает им сообщения.
/// Потокобезопасен: соединения могут добавляться/удаляться параллельно с рассылкой.
/// </summary>
public sealed class ConnectionRegistry
{
    private readonly ConcurrentDictionary<Guid, WebSocket> _connections = new();

    public Guid Add(WebSocket socket)
    {
        var id = Guid.NewGuid();
        _connections[id] = socket;
        return id;
    }

    public void Remove(Guid id) => _connections.TryRemove(id, out _);

    public int Count => _connections.Count;

    public async Task BroadcastAsync(string message, CancellationToken ct)
    {
        if (_connections.IsEmpty) return;

        var bytes = Encoding.UTF8.GetBytes(message);
        foreach (var (id, socket) in _connections)
        {
            if (socket.State != WebSocketState.Open)
            {
                _connections.TryRemove(id, out _);
                continue;
            }

            try
            {
                await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            catch (Exception) when (ct.IsCancellationRequested)
            {
                // идёт остановка, игнорируем
            }
            catch (Exception)
            {
                // Клиент отвалился или сокет сломался при отправке; убираем его,
                // а сам объект WebSocket приберёт владеющий accept-цикл.
                _connections.TryRemove(id, out _);
            }
        }
    }

    /// <summary>Принудительно закрывает все соединения, имитируя разрыв со стороны биржи.</summary>
    public async Task CloseAllAsync(CancellationToken ct)
    {
        foreach (var (id, socket) in _connections)
        {
            _connections.TryRemove(id, out _);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.EndpointUnavailable, "Simulated fault", ct);
                }
            }
            catch
            {
                // делаем всё возможное, но не гарантируем
            }
            finally
            {
                socket.Dispose();
            }
        }
    }
}

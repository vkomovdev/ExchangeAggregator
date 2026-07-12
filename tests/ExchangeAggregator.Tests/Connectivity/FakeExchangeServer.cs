using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;

namespace ExchangeAggregator.Tests.Connectivity;

/// <summary>
/// Минимальный in-process WebSocket-сервер, используемый только в тестах для
/// имитации биржи, которая может разрывать соединения по запросу, независимо
/// от настоящего проекта ExchangeAggregator.Simulator.
/// </summary>
public sealed class FakeExchangeServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentDictionary<Guid, WebSocket> _clients = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _acceptLoop;

    public int Port { get; }
    public string Uri => $"ws://127.0.0.1:{Port}/stream";
    public int ConnectedClientCount => _clients.Count;

    public FakeExchangeServer()
    {
        Port = GetFreeTcpPort();
        _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        _listener.Start();
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    private static int GetFreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync();
            }
            catch
            {
                break; // listener остановлен
            }

            if (!ctx.Request.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = 400;
                ctx.Response.Close();
                continue;
            }

            var wsCtx = await ctx.AcceptWebSocketAsync(subProtocol: null);
            var id = Guid.NewGuid();
            _clients[id] = wsCtx.WebSocket;
            _ = DrainClientAsync(id, wsCtx.WebSocket);
        }
    }

    private async Task DrainClientAsync(Guid id, WebSocket socket)
    {
        var buffer = new byte[1024];
        try
        {
            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(buffer, CancellationToken.None);
                if (result.MessageType == WebSocketMessageType.Close) break;
            }
        }
        catch
        {
            // клиент отвалился
        }
        finally
        {
            _clients.TryRemove(id, out _);
        }
    }

    public async Task BroadcastAsync(string message)
    {
        var bytes = Encoding.UTF8.GetBytes(message);
        foreach (var (_, socket) in _clients)
        {
            if (socket.State != WebSocketState.Open) continue;
            try
            {
                await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
            }
            catch
            {
                // делаем всё возможное; DrainClientAsync сам приберёт за собой
            }
        }
    }

    /// <summary>Имитирует принудительный разрыв всех подключённых клиентов со стороны биржи.</summary>
    public async Task DisconnectAllAsync()
    {
        foreach (var (id, socket) in _clients)
        {
            _clients.TryRemove(id, out _);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.EndpointUnavailable, "simulated fault", CancellationToken.None);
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

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        await DisconnectAllAsync();
        _listener.Close();
        try { await _acceptLoop; } catch { /* игнорируем */ }
    }
}

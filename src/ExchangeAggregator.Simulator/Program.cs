using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using ExchangeAggregator.Common;
using ExchangeAggregator.Simulator.Profiles;
using ExchangeAggregator.Simulator.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<SimulatorOptions>(builder.Configuration.GetSection("Simulator"));
builder.Services.AddSingleton<IExchangeProfile>(_ =>
    ProfileFactory.Create(builder.Configuration["Simulator:Profile"] ?? "Bybit"));
builder.Services.AddSingleton<ConnectionRegistry>();
builder.Services.AddSingleton<FaultController>();
builder.Services.AddHostedService<QuoteBroadcastService>();

var app = builder.Build();
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

var profile = app.Services.GetRequiredService<IExchangeProfile>();

app.MapGet("/", () => Results.Ok(new { exchange = profile.Name, status = "up" }));

app.Map("/stream", async (HttpContext ctx, ConnectionRegistry registry, ILogger<Program> logger) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    var id = registry.Add(socket);
    logger.LogInformation("Client connected to {Profile} stream ({Count} active)", profile.Name, registry.Count);

    var buffer = new byte[1024];
    try
    {
        // Вычитываем (и игнорируем) любые кадры от клиента до закрытия сокета; это
        // односторонний поток, но читать нужно, чтобы вовремя увидеть кадр закрытия.
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ctx.RequestAborted);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                break;
            }
        }
    }
    catch (OperationCanceledException)
    {
        // приложение останавливается / клиент оборвал соединение
    }
    catch (WebSocketException)
    {
        // соединение разорвано (в том числе нашим же имитированным сбоем)
    }
    finally
    {
        registry.Remove(id);
        logger.LogInformation("Client disconnected from {Profile} stream ({Count} active)", profile.Name, registry.Count);
    }
});

app.Map("/control", async (HttpContext ctx, FaultController faults, ILogger<Program> logger) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    var buffer = new byte[4096];
    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, ctx.RequestAborted);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                break;
            }

            var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
            try
            {
                var cmd = JsonSerializer.Deserialize<FaultCommand>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (cmd is null) continue;

                switch (cmd.Command.ToLowerInvariant())
                {
                    case "disconnect":
                        faults.RequestDisconnect();
                        break;
                    case "duplicate":
                        faults.RequestDuplicate(cmd.Count);
                        break;
                    case "pause":
                        faults.RequestPause(cmd.Seconds);
                        break;
                    default:
                        logger.LogWarning("Unknown control command: {Command}", cmd.Command);
                        break;
                }
            }
            catch (JsonException ex)
            {
                logger.LogWarning(ex, "Malformed control command payload");
            }
        }
    }
    catch (OperationCanceledException)
    {
    }
    catch (WebSocketException)
    {
    }
});

app.Run();

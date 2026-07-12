namespace ExchangeAggregator.Common;

/// <summary>
/// Команда, принимаемая control-эндпоинтом имитатора (/control) для внесения сбоев
/// с целью проверки устойчивости агрегатора. Передаётся как JSON по отдельному WebSocket.
/// </summary>
public sealed record FaultCommand
{
    public required string Command { get; init; } // "disconnect" | "duplicate" | "pause"
    public int Count { get; init; } = 1;
    public int Seconds { get; init; } = 5;
}

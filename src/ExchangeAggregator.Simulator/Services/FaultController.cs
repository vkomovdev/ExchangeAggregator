namespace ExchangeAggregator.Simulator.Services;

/// <summary>
/// Хранит запросы на внесение сбоя, поступившие через control-эндпоинт /control
/// и потребляемые циклом рассылки. Использует простые interlocked-примитивы,
/// поскольку писатель (обработчик control-команд) и единственный читатель
/// (цикл рассылки) работают в разных потоках/задачах.
/// </summary>
public sealed class FaultController
{
    private int _pendingDisconnect;
    private int _pendingDuplicateCount;
    private long _pauseUntilTicks;

    public void RequestDisconnect() => Interlocked.Exchange(ref _pendingDisconnect, 1);

    public void RequestDuplicate(int count) => Interlocked.Exchange(ref _pendingDuplicateCount, Math.Max(1, count));

    public void RequestPause(int seconds) =>
        Interlocked.Exchange(ref _pauseUntilTicks, DateTimeOffset.UtcNow.AddSeconds(seconds).UtcTicks);

    public bool IsPaused => DateTimeOffset.UtcNow.UtcTicks < Interlocked.Read(ref _pauseUntilTicks);

    public bool ConsumeDisconnectRequest() => Interlocked.Exchange(ref _pendingDisconnect, 0) == 1;

    public bool ConsumeDuplicateRequest(out int count)
    {
        count = Interlocked.Exchange(ref _pendingDuplicateCount, 0);
        return count > 0;
    }
}

namespace ExchangeAggregator.Simulator.Services;

/// <summary>
/// Кольцевой буфер фиксированного размера с последними отправленными котировками,
/// используется для повторной отправки настоящих дубликатов по запросу (fault injection).
/// Один писатель (цикл рассылки).
/// </summary>
public sealed class RecentQuoteBuffer(int capacity)
{
    private readonly SimulatedQuote?[] _buffer = new SimulatedQuote?[capacity];
    private int _index;
    private int _count;

    public void Add(SimulatedQuote quote)
    {
        _buffer[_index] = quote;
        _index = (_index + 1) % _buffer.Length;
        _count = Math.Min(_count + 1, _buffer.Length);
    }

    public IReadOnlyList<SimulatedQuote> TakeLast(int n)
    {
        n = Math.Min(n, _count);
        var result = new List<SimulatedQuote>(n);
        for (var i = 0; i < n; i++)
        {
            var idx = (_index - 1 - i + _buffer.Length) % _buffer.Length;
            var q = _buffer[idx];
            if (q is not null) result.Add(q);
        }
        return result;
    }
}

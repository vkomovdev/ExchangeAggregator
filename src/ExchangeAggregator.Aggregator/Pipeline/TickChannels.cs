using System.Threading.Channels;
using ExchangeAggregator.Aggregator.Options;
using ExchangeAggregator.Common;
using Microsoft.Extensions.Options;

namespace ExchangeAggregator.Aggregator.Pipeline;

/// <summary>
/// Два ограниченных канала образуют основу пайплайна:
///   коннекторы -> Ingest -> [этап дедупликации] -> Storage -> [batch writer] -> БД
/// Оба ограничены, чтобы медленный этап ниже по потоку (БД, дедупликация) создавал
/// backpressure выше по потоку, а не допускал неограниченный рост памяти.
/// </summary>
public sealed class TickChannels
{
    public Channel<NormalizedTick> Ingest { get; }
    public Channel<NormalizedTick> Storage { get; }

    public TickChannels(IOptions<AggregatorOptions> options)
    {
        var capacity = options.Value.ChannelCapacity;

        Ingest = Channel.CreateBounded<NormalizedTick>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true, // читает только этап дедупликации
            SingleWriter = false // пишут конкурентно много коннекторов бирж
        });

        Storage = Channel.CreateBounded<NormalizedTick>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true, // читает только batch writer
            SingleWriter = true  // пишет только этап дедупликации
        });
    }
}

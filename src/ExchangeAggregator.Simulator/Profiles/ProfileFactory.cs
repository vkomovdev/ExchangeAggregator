namespace ExchangeAggregator.Simulator.Profiles;

public static class ProfileFactory
{
    public static IExchangeProfile Create(string name) => name.ToLowerInvariant() switch
    {
        "bybit" => new BybitProfile(),
        "binance" => new BinanceProfile(),
        "polygon" => new PolygonProfile(),
        _ => throw new ArgumentException($"Unknown exchange profile '{name}'. Expected Bybit, Binance or Polygon.")
    };
}

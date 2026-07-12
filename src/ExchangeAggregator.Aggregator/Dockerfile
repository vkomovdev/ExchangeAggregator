FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ExchangeAggregator.Common/ src/ExchangeAggregator.Common/
COPY src/ExchangeAggregator.Aggregator/ src/ExchangeAggregator.Aggregator/
RUN dotnet publish src/ExchangeAggregator.Aggregator/ExchangeAggregator.Aggregator.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# Npgsql probes for GSSAPI/Kerberos support at connect time; without this the
# process still works (it logs a harmless warning and falls back) but it's
# noise worth silencing.
RUN apt-get update && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
ENTRYPOINT ["dotnet", "ExchangeAggregator.Aggregator.dll"]

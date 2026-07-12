FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/ExchangeAggregator.Common/ src/ExchangeAggregator.Common/
COPY src/ExchangeAggregator.Simulator/ src/ExchangeAggregator.Simulator/
RUN dotnet publish src/ExchangeAggregator.Simulator/ExchangeAggregator.Simulator.csproj -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
ENTRYPOINT ["dotnet", "ExchangeAggregator.Simulator.dll"]

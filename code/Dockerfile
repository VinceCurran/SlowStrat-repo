FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /app
COPY . .
RUN dotnet restore
RUN dotnet publish -c Release -o /publish

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app
COPY --from=build /publish .

ENV SLACK_BOT_TOKEN=""
ENV SLACK_APP_TOKEN=""
ENV EventStore="Postgres"

ENTRYPOINT ["dotnet", "SlackStrategyGame.dll"]

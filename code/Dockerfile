# Build stage
FROM mcr.microsoft.com/dotnet/sdk:6.0 AS build
WORKDIR /app

# Copy everything and restore dependencies
COPY . . 
RUN dotnet restore
RUN dotnet publish -c Release -o /publish

# Runtime stage (Linux container)
FROM mcr.microsoft.com/dotnet/aspnet:6.0 AS runtime
WORKDIR /app
COPY --from=build /publish .

# Optionally set bot token at runtime
ENV SLACK_BOT_TOKEN=""

ENTRYPOINT ["dotnet", "SlackStrategyGame.dll"]
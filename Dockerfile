# syntax=docker/dockerfile:1

# Build stage: pinned SDK restores and publishes the MVC UI.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/TaskFlow.UI/TaskFlow.UI.csproj src/TaskFlow.UI/
RUN dotnet restore src/TaskFlow.UI/TaskFlow.UI.csproj

COPY src/ src/
RUN dotnet publish src/TaskFlow.UI/TaskFlow.UI.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

# Runtime stage: pinned ASP.NET runtime, non-root user, no secrets or local files copied.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER $APP_UID
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "TaskFlow.UI.dll"]

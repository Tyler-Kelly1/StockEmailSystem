# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Least privilege: JobWorker builds ZERO EmailDelivery and ZERO AWSSDK.SimpleEmailV2 references.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/StockEmailSystem.Domain/StockEmailSystem.Domain.csproj src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/StockEmailSystem.Infrastructure.csproj src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.DataService/StockEmailSystem.DataService.csproj src/StockEmailSystem.DataService/
COPY src/StockEmailSystem.DataBuilder/StockEmailSystem.DataBuilder.csproj src/StockEmailSystem.DataBuilder/
COPY src/StockEmailSystem.EmailFactory/StockEmailSystem.EmailFactory.csproj src/StockEmailSystem.EmailFactory/
COPY src/StockEmailSystem.Scheduler/StockEmailSystem.Scheduler.csproj src/StockEmailSystem.Scheduler/
COPY src/StockEmailSystem.JobWorker/StockEmailSystem.JobWorker.csproj src/StockEmailSystem.JobWorker/

RUN dotnet restore src/StockEmailSystem.JobWorker/StockEmailSystem.JobWorker.csproj

COPY src/StockEmailSystem.Domain/ src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/ src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.DataService/ src/StockEmailSystem.DataService/
COPY src/StockEmailSystem.DataBuilder/ src/StockEmailSystem.DataBuilder/
COPY src/StockEmailSystem.EmailFactory/ src/StockEmailSystem.EmailFactory/
COPY src/StockEmailSystem.Scheduler/ src/StockEmailSystem.Scheduler/
COPY src/StockEmailSystem.JobWorker/ src/StockEmailSystem.JobWorker/

RUN dotnet publish src/StockEmailSystem.JobWorker/StockEmailSystem.JobWorker.csproj \
    -c Release \
    -o /app/publish \
    -p:UseAppHost=false \
    --no-restore

# Uses aspnet:10.0 solely to satisfy Microsoft.AspNetCore.App shared framework referenced by
# Infrastructure/DataService/Hangfire.AspNetCore. JobWorker is a Microsoft.NET.Sdk.Worker
# Generic Host with ZERO HTTP server, ZERO Kestrel listener, and ZERO exposed ports.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build --chown=app:app /app/publish ./
RUN mkdir -p /app/logs && chown -R app:app /app/logs

USER app
ENTRYPOINT ["dotnet", "StockEmailSystem.JobWorker.dll"]

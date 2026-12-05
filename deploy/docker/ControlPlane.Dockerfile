# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props ./
COPY src/StockEmailSystem.Domain/StockEmailSystem.Domain.csproj src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/StockEmailSystem.Infrastructure.csproj src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.DataService/StockEmailSystem.DataService.csproj src/StockEmailSystem.DataService/
COPY src/StockEmailSystem.EmailFactory/StockEmailSystem.EmailFactory.csproj src/StockEmailSystem.EmailFactory/
COPY src/StockEmailSystem.EmailDelivery/StockEmailSystem.EmailDelivery.csproj src/StockEmailSystem.EmailDelivery/
COPY src/StockEmailSystem.Scheduler/StockEmailSystem.Scheduler.csproj src/StockEmailSystem.Scheduler/
COPY src/StockEmailSystem.ControlPlane/StockEmailSystem.ControlPlane.csproj src/StockEmailSystem.ControlPlane/

RUN dotnet restore src/StockEmailSystem.ControlPlane/StockEmailSystem.ControlPlane.csproj

COPY src/StockEmailSystem.Domain/ src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/ src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.DataService/ src/StockEmailSystem.DataService/
COPY src/StockEmailSystem.EmailFactory/ src/StockEmailSystem.EmailFactory/
COPY src/StockEmailSystem.EmailDelivery/ src/StockEmailSystem.EmailDelivery/
COPY src/StockEmailSystem.Scheduler/ src/StockEmailSystem.Scheduler/
COPY src/StockEmailSystem.ControlPlane/ src/StockEmailSystem.ControlPlane/

RUN dotnet publish src/StockEmailSystem.ControlPlane/StockEmailSystem.ControlPlane.csproj \
    -c Release \
    -o /app/publish \
    -p:UseAppHost=false \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build --chown=app:app /app/publish ./
RUN mkdir -p /app/logs /app/emails && chown -R app:app /app/logs /app/emails

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER app
ENTRYPOINT ["dotnet", "StockEmailSystem.ControlPlane.dll"]

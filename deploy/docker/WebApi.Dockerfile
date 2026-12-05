# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution/build metadata and project files for optimal restore caching
COPY Directory.Build.props Directory.Packages.props ./
COPY src/StockEmailSystem.Domain/StockEmailSystem.Domain.csproj src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/StockEmailSystem.Infrastructure.csproj src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.UserConfig/StockEmailSystem.UserConfig.csproj src/StockEmailSystem.UserConfig/
COPY src/StockEmailSystem.WebApi/StockEmailSystem.WebApi.csproj src/StockEmailSystem.WebApi/

RUN dotnet restore src/StockEmailSystem.WebApi/StockEmailSystem.WebApi.csproj

COPY src/StockEmailSystem.Domain/ src/StockEmailSystem.Domain/
COPY src/StockEmailSystem.Infrastructure/ src/StockEmailSystem.Infrastructure/
COPY src/StockEmailSystem.UserConfig/ src/StockEmailSystem.UserConfig/
COPY src/StockEmailSystem.WebApi/ src/StockEmailSystem.WebApi/

RUN dotnet publish src/StockEmailSystem.WebApi/StockEmailSystem.WebApi.csproj \
    -c Release \
    -o /app/publish \
    -p:UseAppHost=false \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build --chown=app:app /app/publish ./
RUN mkdir -p /app/logs && chown -R app:app /app/logs

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

USER app
ENTRYPOINT ["dotnet", "StockEmailSystem.WebApi.dll"]

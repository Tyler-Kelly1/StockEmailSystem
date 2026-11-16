using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Clients.Databento;
using StockEmailSystem.Domain.Common;

namespace StockEmailSystem.UnitTests;

public sealed class DatabentoClientTests
{
    [Theory]
    [InlineData("2026-11-16T02:25:00Z", "2026-11-13", "2026-11-14")] // Sunday evening ET (Monday UTC) -> Friday Nov 13
    [InlineData("2026-11-16T13:00:00Z", "2026-11-13", "2026-11-14")] // Monday 08:00 ET -> Friday Nov 13
    [InlineData("2026-11-17T13:00:00Z", "2026-11-16", "2026-11-17")] // Tuesday 08:00 ET -> Monday Nov 16
    [InlineData("2026-11-27T13:00:00Z", "2026-11-25", "2026-11-26")] // Friday after Thanksgiving -> Wednesday Nov 25
    public void UsEquityMarketCalendar_GetQueryWindow_EndsAtPreviousTradingDayExclusive(
        string utcIso,
        string expectedPrevTradingDay,
        string expectedEndExclusive)
    {
        var utcNow = DateTimeOffset.Parse(utcIso);

        var prevTradingDay = UsEquityMarketCalendar.GetPreviousTradingDay(utcNow);
        var (_, endExclusive) = UsEquityMarketCalendar.GetQueryWindow(utcNow, 10);

        prevTradingDay.ToString("yyyy-MM-dd").Should().Be(expectedPrevTradingDay);
        endExclusive.ToString("yyyy-MM-dd").Should().Be(expectedEndExclusive);
    }

    [Fact]
    public async Task GetPriceSnapshotsAsync_OnSundayNightEst_QueriesUpToFridayTradingDayExclusive()
    {
        // Arrange: 2026-11-16 02:25Z = 2026-11-15 21:25 ET (Sunday) -> end must be 2026-11-14 (never 2026-11-15)
        var ndjson = """
            {"hd":{"ts_event":"2026-11-13T00:00:00.000000000Z","rtype":35,"publisher_id":1,"instrument_id":1},"open":"410.00","high":"416.00","low":"409.00","close":"415.00","volume":100000,"symbol":"MSFT"}
            """;

        var handler = new CaptureHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
        });

        var client = CreateClient(handler, new DateTimeOffset(2026, 11, 16, 2, 25, 0, TimeSpan.Zero));
        var msft = TickerSymbol.Create("MSFT").Value;

        // Act
        var snapshots = await client.GetPriceSnapshotsAsync([msft]);

        // Assert
        handler.RequestedUris.Should().ContainSingle();
        handler.RequestedUris[0].Should().Contain("end=2026-11-14");
        snapshots.Should().ContainKey(msft);
        snapshots[msft].Close.Should().Be(415.00m);
    }

    [Fact]
    public async Task GetPriceSnapshotsAsync_WhenDatabentoReturnsDataEndAfterAvailableEnd_ClampsToAvailableEndAndRetries()
    {
        // Arrange
        var error422 = """
            {"detail":{"case":"data_end_after_available_end","message":"end after available_end","status_code":422,"payload":{"available_end":"2026-11-14T00:00:00.000000000Z"}}}
            """;
        var ndjson = """
            {"hd":{"ts_event":"2026-11-13T00:00:00.000000000Z","rtype":35,"publisher_id":1,"instrument_id":1},"open":"136.00","high":"139.00","low":"135.00","close":"138.35","volume":500000,"symbol":"NVDA"}
            """;

        var attempt = 0;
        var handler = new CaptureHttpMessageHandler(_ =>
        {
            attempt++;
            return attempt == 1
                ? new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
                {
                    Content = new StringContent(error422, Encoding.UTF8, "application/json")
                }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(ndjson, Encoding.UTF8, "application/x-ndjson")
                };
        });

        var client = CreateClient(handler, new DateTimeOffset(2026, 11, 17, 13, 0, 0, TimeSpan.Zero));
        var nvda = TickerSymbol.Create("NVDA").Value;

        // Act
        var snapshots = await client.GetPriceSnapshotsAsync([nvda]);

        // Assert
        handler.RequestedUris.Should().HaveCount(2);
        handler.RequestedUris[1].Should().Contain("end=2026-11-14T00%3A00%3A00Z");
        snapshots.Should().ContainKey(nvda);
        snapshots[nvda].Close.Should().Be(138.35m);
    }

    private static DatabentoClient CreateClient(HttpMessageHandler handler, DateTimeOffset utcNow)
    {
        var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://hist.databento.com")
        };

        return new DatabentoClient(
            httpClient,
            Options.Create(new ApiKeysOptions { Databento = "test-databento-key" }),
            Options.Create(new DatabentoOptions()),
            Options.Create(new DataSourcesOptions()),
            new FixedTimeProvider(utcNow),
            NullLogger<DatabentoClient>.Instance);
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow) => _utcNow = utcNow;

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }

    private sealed class CaptureHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public CaptureHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
            _responder = responder;

        public List<string> RequestedUris { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestedUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return Task.FromResult(_responder(request));
        }
    }
}

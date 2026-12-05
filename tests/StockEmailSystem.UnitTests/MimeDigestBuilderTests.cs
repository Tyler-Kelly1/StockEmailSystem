using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Delivery;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.UnitTests;

public sealed class MimeDigestBuilderTests : IDisposable
{
    private readonly string _tempOutputDir = Path.Combine(
        Path.GetTempPath(),
        "StockEmailSystem_MimeBuilderTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task RenderToRawMimeAsync_RendersSelectedSourcesDegradedBadgeAndUnavailableNoticeBlock()
    {
        // Arrange
        var options = Options.Create(new EmailFactoryOptions
        {
            FromName = "Stock Digest Bot",
            FromAddress = "digest@example.com",
            DefaultToAddress = "tyler@example.com",
            OutputDirectory = _tempOutputDir,
            IncludeListUnsubscribeHeader = true
        });

        var builder = new MimeDigestBuilder(options);
        var writer = new FileSystemEmailWriter(options, NullLogger<FileSystemEmailWriter>.Instance);

        var correlationId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 12, 3);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var generatedAtUtc = new DateTimeOffset(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

        var nvda = ServiceName.Create("NVDA_TICKER").Value;
        var nvdaTicker = TickerSymbol.Create("NVDA").Value;
        var msft = ServiceName.Create("MSFT_TICKER").Value;

        var payload = new DigestEmailPayload(
            CorrelationId: correlationId,
            GeneratedAtUtc: generatedAtUtc,
            EtDate: etDate,
            TimeSlot: slot,
            ServiceBlocks:
            [
                new ServiceDigestBlock(
                    Service: nvda,
                    SelectedDataSources: [DataSourceIds.ApifySentiment, DataSourceIds.Databento],
                    Analysis: new ModularLlmReport("NVDA Price Rally", "Closed higher on strong volume.", ["Closed $138.35"], [], "BULLISH", 75, "deepseek-chat"),
                    SourcePayloads:
                    [
                        new DataSourceRawPayload(
                            DataSourceIds.Databento, nvda, etDate, slot, "{\"close\":138.35}", generatedAtUtc,
                            PriceSnapshot: new StockPriceSnapshot(nvdaTicker, generatedAtUtc, 135m, 140m, 134m, 138.35m, 135m, 2.48m, 1_500_000L))
                    ],
                    DegradedSources: [DataSourceIds.ApifySentiment],
                    IsUnavailable: false),
                new ServiceDigestBlock(
                    Service: msft,
                    SelectedDataSources: [DataSourceIds.Databento],
                    Analysis: new ModularLlmReport("MSFT Unavailable", "Source timeout", [], [], null, null, "unavailable"),
                    SourcePayloads: [],
                    DegradedSources: [DataSourceIds.Databento],
                    IsUnavailable: true,
                    UnavailableReason: "Databento timed out after retries.")
            ],
            ExecutiveSummary: new DigestExecutiveSummary(2, 0, 1, 1, 0, 0, "Market & Intelligence Digest (2 Services) - 08:00 ET"),
            RecipientUserName: "Tyler",
            RecipientEmail: "tyler@example.com");

        // Act
        var rendered = await builder.RenderToRawMimeAsync(payload);
        var filePath = await writer.WriteRawMimeAsync(rendered.RawMime, correlationId, generatedAtUtc);

        // Assert
        rendered.Subject.Should().Contain("NVDA_TICKER").And.Contain("MSFT_TICKER");
        rendered.RawMime.Should().NotBeNullOrWhiteSpace();
        File.Exists(filePath).Should().BeTrue();

        var parsed = await MimeMessage.LoadAsync(filePath);
        parsed.HtmlBody.Should().Contain("Price Snapshot (Databento)");
        parsed.HtmlBody.Should().Contain("Partial data &mdash; unavailable: ApifySentiment");
        parsed.HtmlBody.Should().Contain("Service temporarily unavailable:");
        parsed.HtmlBody.Should().Contain("Databento timed out after retries.");

        parsed.TextBody.Should().Contain("Warning: Partial data — unavailable: ApifySentiment");
        parsed.TextBody.Should().Contain("SERVICE TEMPORARILY UNAVAILABLE");
        parsed.TextBody.Should().Contain("Databento timed out after retries.");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempOutputDir))
        {
            Directory.Delete(_tempOutputDir, recursive: true);
        }
    }
}

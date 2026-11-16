using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MimeKit;
using NSubstitute;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Email;
using StockEmailSystem.Domain.MarketData;
using StockEmailSystem.EmailFactory.Configuration;
using StockEmailSystem.EmailFactory.Delivery;
using StockEmailSystem.EmailFactory.Orchestration;
using StockEmailSystem.EmailFactory.Rendering;

namespace StockEmailSystem.UnitTests;

public sealed class EmailFactoryOrchestratorTests : IDisposable
{
    private readonly string _tempOutputDir = Path.Combine(
        Path.GetTempPath(),
        "StockEmailSystem_EmailFactoryTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SendDigestAsync_WritesModularMultipartEmlRenderingOnlySelectedSources()
    {
        // Arrange
        var options = Options.Create(new EmailFactoryOptions
        {
            FromName = "Stock Digest Bot",
            FromAddress = "digest@example.com",
            DefaultToAddress = "tyler@example.com",
            OutputDirectory = _tempOutputDir,
            IncludeListUnsubscribeHeader = true,
            SaveEmlCopy = true,
            EnableEmailDelivery = true
        });

        var builder = new MimeDigestBuilder(options);
        var writer = new FileSystemEmailWriter(options, NullLogger<FileSystemEmailWriter>.Instance);
        var deliveryClient = Substitute.For<IEmailDeliveryClient>();
        var orchestrator = new EmailFactoryOrchestrator(
            builder,
            writer,
            deliveryClient,
            options,
            NullLogger<EmailFactoryOrchestrator>.Instance);

        var correlationId = Guid.NewGuid();
        var etDate = new DateOnly(2026, 11, 15);
        var slot = TriggerTimeSlot.Create("08:00").Value;
        var generatedAtUtc = new DateTimeOffset(2026, 11, 15, 13, 0, 0, TimeSpan.Zero);

        var msft = ServiceName.Create("MSFT_TICKER").Value;
        var msftTicker = TickerSymbol.Create("MSFT").Value;
        var testMock = ServiceName.Create("TEST_MOCK").Value;

        var payload = new DigestEmailPayload(
            CorrelationId: correlationId,
            GeneratedAtUtc: generatedAtUtc,
            EtDate: etDate,
            TimeSlot: slot,
            ServiceBlocks:
            [
                new ServiceDigestBlock(
                    Service: msft,
                    SelectedDataSources: [DataSourceIds.Databento],
                    Analysis: new ModularLlmReport("MSFT Steady", "Price-only summary.", ["Closed $420.10"], [], "BULLISH", 72, "deepseek-chat"),
                    SourcePayloads:
                    [
                        new DataSourceRawPayload(
                            DataSourceIds.Databento, msft, etDate, slot, "{\"close\":420.10}", generatedAtUtc,
                            PriceSnapshot: new StockPriceSnapshot(msftTicker, generatedAtUtc, 418m, 422m, 417m, 420.10m, 415m, 1.2289m, 900_000L))
                    ]),
                new ServiceDigestBlock(
                    Service: testMock,
                    SelectedDataSources: [DataSourceIds.ArbitraryDataClient],
                    Analysis: new ModularLlmReport("Mock Test Alert", "Test source fired cleanly.", ["Mock message verified"], [], null, null, "deepseek-chat"),
                    SourcePayloads:
                    [
                        new DataSourceRawPayload(
                            DataSourceIds.ArbitraryDataClient, testMock, etDate, slot, "{\"message\":\"SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source\"}", generatedAtUtc,
                            ArbitraryData: new ArbitraryDataPayload(DataSourceIds.ArbitraryDataClient, testMock, "SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source", generatedAtUtc))
                    ])
            ],
            ExecutiveSummary: new DigestExecutiveSummary(2, 1, 1, 1, 0, 0, "Market & Intelligence Digest (2 Services) - 08:00 ET"),
            RecipientUserName: "Tyler",
            RecipientEmail: "tyler.s.kelly1010@gmail.com");

        // Act
        await orchestrator.SendDigestAsync(payload);

        // Assert
        var emlFiles = Directory.GetFiles(_tempOutputDir, "*.eml");
        emlFiles.Should().ContainSingle();

        var parsed = await MimeMessage.LoadAsync(emlFiles[0]);
        parsed.Subject.Should().Contain("MSFT_TICKER").And.Contain("TEST_MOCK");
        parsed.HtmlBody.Should().NotBeNull();
        var htmlBody = parsed.HtmlBody!;
        htmlBody.Should().Contain("Price Snapshot (Databento)");
        htmlBody.Should().Contain("SELL EVERYTHING NOW! NOT A DRILL. Just kidding this is a test source");
        htmlBody.Should().NotContain("Sentiment data unavailable");
        parsed.TextBody.Should().NotBeNull();
        var textBody = parsed.TextBody!;
        textBody.Should().Contain("MSFT_TICKER").And.Contain("TEST_MOCK");

        await deliveryClient.Received(1).SendEmailAsync(
            Arg.Is<MimeMessage>(m => m.Subject != null && m.Subject.Contains("MSFT_TICKER")),
            correlationId,
            Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempOutputDir))
        {
            Directory.Delete(_tempOutputDir, recursive: true);
        }
    }
}

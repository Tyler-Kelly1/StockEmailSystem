using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StockEmailSystem.DataService.Abstractions;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.DataRequestSystem;
using StockEmailSystem.DataService.Endpoints;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Entities;
using StockEmailSystem.Domain.MarketData;

namespace StockEmailSystem.UnitTests;

public sealed class WebhookCompletionProcessorTests
{
    private static readonly DateOnly EtDate = new(2026, 12, 3);
    private static readonly DateTimeOffset NowUtc = new(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleWebhookAsync_WhenSucceeded_WritesRawCacheMarksCompletedAndResumesReadyJobs()
    {
        // Arrange
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var cache = Substitute.For<IDistributedDataCache>();
        var apifyClient = Substitute.For<IApifyClient>();
        var enqueuer = Substitute.For<IJobEnqueuer>();

        var dataSourceClient = Substitute.For<IDataSourceClient>();
        dataSourceClient.Metadata.Returns(new DataSourceMetadata(
            DataSourceIds.ApifySentiment, "https://apify", "Read sentiment", true, TimeSpan.FromHours(3)));
        var router = new DataRequestRouter([dataSourceClient]);

        var run = new InFlightWebhookRun
        {
            RunId = "run-ok-1",
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = EtDate,
            TimeSlot = "08:00",
            DefaultDatasetId = "dataset-1",
            ServicesJson = "[\"NVDA_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = NowUtc.AddMinutes(5)
        };

        var nvdaTicker = TickerSymbol.Create("NVDA").Value;
        webhookStore.GetByRunIdAsync("run-ok-1", Arg.Any<CancellationToken>()).Returns(run);
        apifyClient.GetDatasetItemsAsync("dataset-1", Arg.Any<CancellationToken>())
            .Returns(new Dictionary<TickerSymbol, SentimentPayload>
            {
                [nvdaTicker] = new SentimentPayload(nvdaTicker, "NVIDIA", 1, 500, 1200, 2, 400, 25m, 1, 2.4m, "BULLISH", "reddit", NowUtc)
            });

        var readyJobId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        webhookStore.MarkRunCompletedAsync("run-ok-1", Arg.Any<CancellationToken>()).Returns(true);
        webhookStore.GetReadyJobsToResumeForRunAsync("run-ok-1", Arg.Any<CancellationToken>())
            .Returns([new ReadyWebhookJobResume(readyJobId, EtDate, "08:00", correlationId, ReleaseImmediately: true)]);

        var processor = new WebhookCompletionProcessor(
            webhookStore, cache, apifyClient, router, enqueuer, new FixedTimeProvider(NowUtc), NullLogger<WebhookCompletionProcessor>.Instance);

        // Act
        var result = await processor.HandleWebhookAsync(new ApifyWebhookPayload(RunId: "run-ok-1", Status: "SUCCEEDED"));

        // Assert
        result.Matched.Should().BeTrue();
        result.Status.Should().Be("SUCCEEDED");
        result.CorrelatedServiceCount.Should().Be(1);

        await cache.Received(1).MarkRawReadyAsync(
            Arg.Is<DataSourceRawPayload>(p => p.DataSourceId == DataSourceIds.ApifySentiment && p.Service.Value == "NVDA_TICKER"),
            TimeSpan.FromHours(3),
            null,
            Arg.Any<CancellationToken>());

        enqueuer.Received(1).EnqueueUserJob(readyJobId, EtDate, "08:00", correlationId, true);
    }

    [Fact]
    public async Task HandleWebhookAsync_WhenAlreadyCompleted_IsIdempotentNoOp()
    {
        // Arrange
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var cache = Substitute.For<IDistributedDataCache>();
        var apifyClient = Substitute.For<IApifyClient>();
        var enqueuer = Substitute.For<IJobEnqueuer>();
        var router = new DataRequestRouter([]);

        webhookStore.GetByRunIdAsync("run-done", Arg.Any<CancellationToken>())
            .Returns(new InFlightWebhookRun
            {
                RunId = "run-done",
                Status = WebhookRunStatus.Completed
            });

        var processor = new WebhookCompletionProcessor(
            webhookStore, cache, apifyClient, router, enqueuer, new FixedTimeProvider(NowUtc), NullLogger<WebhookCompletionProcessor>.Instance);

        // Act
        var result = await processor.HandleWebhookAsync(new ApifyWebhookPayload(RunId: "run-done", Status: "SUCCEEDED"));

        // Assert
        result.Matched.Should().BeTrue();
        result.Status.Should().Be("ALREADY_PROCESSED");
        await apifyClient.DidNotReceive().GetDatasetItemsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        enqueuer.DidNotReceive().EnqueueUserJob(Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<bool>());
    }

    [Fact]
    public async Task HandleWebhookAsync_WhenFailed_MarksRawFailedAndResumesJobsForGracefulDegradation()
    {
        // Arrange
        var webhookStore = Substitute.For<IWebhookRunStore>();
        var cache = Substitute.For<IDistributedDataCache>();
        var apifyClient = Substitute.For<IApifyClient>();
        var enqueuer = Substitute.For<IJobEnqueuer>();
        var router = new DataRequestRouter([]);

        webhookStore.GetByRunIdAsync("run-fail", Arg.Any<CancellationToken>())
            .Returns(new InFlightWebhookRun
            {
                RunId = "run-fail",
                DataSourceId = DataSourceIds.ApifySentiment,
                EtDate = EtDate,
                TimeSlot = "08:00",
                ServicesJson = "[\"NVDA_TICKER\"]",
                Status = WebhookRunStatus.AwaitingWebhook
            });

        var readyJobId = Guid.NewGuid();
        var correlationId = Guid.NewGuid();
        webhookStore.MarkRunFailedAsync("run-fail", Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        webhookStore.GetReadyJobsToResumeForRunAsync("run-fail", Arg.Any<CancellationToken>())
            .Returns([new ReadyWebhookJobResume(readyJobId, EtDate, "08:00", correlationId, false)]);

        var processor = new WebhookCompletionProcessor(
            webhookStore, cache, apifyClient, router, enqueuer, new FixedTimeProvider(NowUtc), NullLogger<WebhookCompletionProcessor>.Instance);

        // Act
        var result = await processor.HandleWebhookAsync(new ApifyWebhookPayload(RunId: "run-fail", Status: "FAILED"));

        // Assert
        result.Matched.Should().BeTrue();
        await cache.Received(1).MarkRawFailedAsync(
            DataSourceIds.ApifySentiment, ServiceName.Create("NVDA_TICKER").Value, EtDate, TriggerTimeSlot.Create("08:00").Value,
            Arg.Any<string>(), TimeSpan.FromSeconds(30), Arg.Any<TimeSpan?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
        enqueuer.Received(1).EnqueueUserJob(readyJobId, EtDate, "08:00", correlationId, false);
    }

    [Theory]
    [InlineData("secret-123", "secret-123", false, true)]
    [InlineData("  secret-123  ", "secret-123", true, true)]
    [InlineData("wrong-secret", "secret-123", false, false)]
    [InlineData("wrong-secret", "secret-123", true, false)]
    [InlineData("", "secret-123", false, false)]
    [InlineData(null, "secret-123", true, false)]
    [InlineData(null, null, false, true)]
    [InlineData("anything", "", false, true)]
    [InlineData(null, null, true, false)]
    [InlineData("anything", "", true, false)]
    public void IsWebhookSecretValid_ValidatesConstantTimeSecretAndFailsClosedInProduction(
        string? provided,
        string? expected,
        bool isProduction,
        bool isValid)
    {
        ApifyWebhookEndpoints.IsWebhookSecretValid(provided, expected, isProduction).Should().Be(isValid);
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Abstractions;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.Entities;

namespace StockEmailSystem.UnitTests;

public sealed class ApifyWebhookPollingServiceTests
{
    [Fact]
    public async Task PollPendingRunsOnceAsync_WhenRunSucceeded_TriggersWebhookHandlerFromDurableStore()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);
        var pendingRun = new InFlightWebhookRun
        {
            RunId = "apify-run-123",
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = new DateOnly(2026, 12, 3),
            TimeSlot = "08:00",
            DefaultDatasetId = "dataset-abc",
            ServicesJson = "[\"NVDA_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = now.AddMinutes(5),
            CreatedAtUtc = now.AddMinutes(-1),
            UpdatedAtUtc = now.AddMinutes(-1)
        };

        var webhookRunStore = Substitute.For<IWebhookRunStore>();
        webhookRunStore.GetPendingRunsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<InFlightWebhookRun>>([pendingRun]));

        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetRunStatusAsync("apify-run-123", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("apify-run-123", "SUCCEEDED", "dataset-abc"));

        var webhookHandler = Substitute.For<IApifyWebhookHandler>();
        webhookHandler.HandleWebhookAsync(Arg.Any<ApifyWebhookPayload>(), null, Arg.Any<CancellationToken>())
            .Returns(new WebhookProcessingResult(true, "apify-run-123", null, "SUCCEEDED", 1));

        var services = new ServiceCollection();
        services.AddScoped(_ => webhookRunStore);
        services.AddScoped(_ => apifyClient);
        services.AddScoped(_ => webhookHandler);
        using var provider = services.BuildServiceProvider();

        var pollingService = new ApifyWebhookPollingService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ApifyOptions { EnablePollingFallback = true, WebhookCallbackUrl = null }),
            new FixedTimeProvider(now),
            NullLogger<ApifyWebhookPollingService>.Instance);

        // Act
        await pollingService.PollPendingRunsOnceAsync();

        // Assert
        await webhookHandler.Received(1).HandleWebhookAsync(
            Arg.Is<ApifyWebhookPayload>(p =>
                p.RunId == "apify-run-123" &&
                p.DefaultDatasetId == "dataset-abc" &&
                p.Status == "SUCCEEDED"),
            null,
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PollPendingRunsOnceAsync_WhenRunStillRunningAndNotTimedOut_DoesNotTriggerHandler()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);
        var pendingRun = new InFlightWebhookRun
        {
            RunId = "apify-run-running",
            DataSourceId = DataSourceIds.ApifySentiment,
            EtDate = new DateOnly(2026, 12, 3),
            TimeSlot = "08:00",
            DefaultDatasetId = "dataset-xyz",
            ServicesJson = "[\"NVDA_TICKER\"]",
            Status = WebhookRunStatus.AwaitingWebhook,
            TimeoutAtUtc = now.AddMinutes(4),
            CreatedAtUtc = now.AddMinutes(-1),
            UpdatedAtUtc = now.AddMinutes(-1)
        };

        var webhookRunStore = Substitute.For<IWebhookRunStore>();
        webhookRunStore.GetPendingRunsAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<InFlightWebhookRun>>([pendingRun]));

        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetRunStatusAsync("apify-run-running", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("apify-run-running", "RUNNING", "dataset-xyz"));

        var webhookHandler = Substitute.For<IApifyWebhookHandler>();

        var services = new ServiceCollection();
        services.AddScoped(_ => webhookRunStore);
        services.AddScoped(_ => apifyClient);
        services.AddScoped(_ => webhookHandler);
        using var provider = services.BuildServiceProvider();

        var pollingService = new ApifyWebhookPollingService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ApifyOptions { EnablePollingFallback = true, WebhookCallbackUrl = null }),
            new FixedTimeProvider(now),
            NullLogger<ApifyWebhookPollingService>.Instance);

        // Act
        await pollingService.PollPendingRunsOnceAsync();

        // Assert
        await webhookHandler.DidNotReceive().HandleWebhookAsync(
            Arg.Any<ApifyWebhookPayload>(),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}

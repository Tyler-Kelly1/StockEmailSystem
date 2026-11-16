using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using StockEmailSystem.DataService.Clients.Apify;
using StockEmailSystem.DataService.Configuration;
using StockEmailSystem.DataService.Ingestion;
using StockEmailSystem.Domain.Common;
using StockEmailSystem.Domain.DataSources;
using StockEmailSystem.Domain.Schedules;

namespace StockEmailSystem.UnitTests;

public sealed class ApifyWebhookPollingServiceTests
{
    [Fact]
    public async Task PollPendingRunsOnceAsync_WhenRunIsRunning_DoesNotTriggerWebhookHandler()
    {
        // Arrange
        var store = new ApifyInFlightRunStore(TimeProvider.System, NullLogger<ApifyInFlightRunStore>.Instance);
        var correlationId = Guid.NewGuid();
        var nvda = ServiceName.Create("NVDA_TICKER").Value;

        store.RegisterPendingRun(
            runId: "run_running_1",
            correlationId: correlationId,
            defaultDatasetId: "ds_1",
            etDate: new DateOnly(2026, 11, 15),
            timeSlot: TriggerTimeSlot.Create("08:00").Value,
            pendingSelections: [ServiceSourceSelection.Create(nvda, [DataSourceIds.ApifySentiment])],
            cachedRawBySource: new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(),
            syncFetchTask: Task.FromResult<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>>(
                new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>()));

        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetRunStatusAsync("run_running_1", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("run_running_1", "RUNNING", "ds_1"));

        var webhookHandler = Substitute.For<IApifyWebhookHandler>();
        using var provider = BuildServiceProvider(apifyClient, webhookHandler);

        var service = new ApifyWebhookPollingService(
            store,
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ApifyOptions()),
            TimeProvider.System,
            NullLogger<ApifyWebhookPollingService>.Instance);

        // Act
        await service.PollPendingRunsOnceAsync();

        // Assert
        await webhookHandler.DidNotReceive().HandleWebhookAsync(
            Arg.Any<ApifyWebhookPayload>(),
            Arg.Any<Guid?>(),
            Arg.Any<CancellationToken>());
        store.GetPendingRuns().Should().ContainSingle(r => r.RunId == "run_running_1");
    }

    [Fact]
    public async Task PollPendingRunsOnceAsync_WhenRunSucceeds_DispatchesWebhookHandler()
    {
        // Arrange
        var store = new ApifyInFlightRunStore(TimeProvider.System, NullLogger<ApifyInFlightRunStore>.Instance);
        var correlationId = Guid.NewGuid();
        var nvda = ServiceName.Create("NVDA_TICKER").Value;

        store.RegisterPendingRun(
            runId: "run_done_1",
            correlationId: correlationId,
            defaultDatasetId: "ds_old",
            etDate: new DateOnly(2026, 11, 15),
            timeSlot: TriggerTimeSlot.Create("08:00").Value,
            pendingSelections: [ServiceSourceSelection.Create(nvda, [DataSourceIds.ApifySentiment])],
            cachedRawBySource: new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>(),
            syncFetchTask: Task.FromResult<IReadOnlyDictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>>(
                new Dictionary<string, IReadOnlyDictionary<ServiceName, DataSourceRawPayload>>()));

        var apifyClient = Substitute.For<IApifyClient>();
        apifyClient.GetRunStatusAsync("run_done_1", Arg.Any<CancellationToken>())
            .Returns(new ApifyRunStatus("run_done_1", "SUCCEEDED", "ds_final"));

        var webhookHandler = Substitute.For<IApifyWebhookHandler>();
        webhookHandler.HandleWebhookAsync(
                Arg.Any<ApifyWebhookPayload>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>())
            .Returns(new WebhookProcessingResult(true, "run_done_1", correlationId, "SUCCEEDED", 1));

        using var provider = BuildServiceProvider(apifyClient, webhookHandler);

        var service = new ApifyWebhookPollingService(
            store,
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new ApifyOptions()),
            TimeProvider.System,
            NullLogger<ApifyWebhookPollingService>.Instance);

        // Act
        await service.PollPendingRunsOnceAsync();

        // Assert
        await webhookHandler.Received(1).HandleWebhookAsync(
            Arg.Is<ApifyWebhookPayload>(p =>
                p.RunId == "run_done_1" &&
                p.CorrelationId == correlationId &&
                p.DefaultDatasetId == "ds_final" &&
                p.Status == "SUCCEEDED" &&
                p.EventType == "ACTOR.RUN.SUCCEEDED"),
            correlationId,
            Arg.Any<CancellationToken>());
    }

    private static ServiceProvider BuildServiceProvider(
        IApifyClient apifyClient,
        IApifyWebhookHandler webhookHandler)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => apifyClient);
        services.AddScoped(_ => webhookHandler);
        return services.BuildServiceProvider();
    }
}
